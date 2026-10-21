using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NexRestore {
 /// <summary>分步底部弹窗：内容横向滑动切换，高度随内容平滑过渡。</summary>
 public sealed class BottomSheet : Grid {
  public const double SheetWidth = 620;
  public const double ContentWidth = SheetWidth - 48;

  readonly Border scrim;
  readonly Border shell;
  readonly Grid host;
  readonly TranslateTransform outTransform = new TranslateTransform(0, 0);
  FrameworkElement current;
  int index = -1;

  public Func<int, FrameworkElement> Factory;
  public event Action<int> StepChanged;

  public BottomSheet() {
   Visibility = Visibility.Collapsed;

   scrim = new Border();
   Ui.Ref(scrim, Border.BackgroundProperty, Keys.Scrim);
   scrim.Opacity = 0;
   scrim.MouseLeftButtonUp += delegate { if (CloseOnScrim) Close(); };
   Children.Add(scrim);

   host = new Grid { ClipToBounds = true, Height = 0 };

   var grabber = new Border {
    Width = 46,
    Height = 4,
    CornerRadius = new CornerRadius(2),
    HorizontalAlignment = HorizontalAlignment.Center,
    Margin = new Thickness(0, 0, 0, 14)
   };
   Ui.Ref(grabber, Border.BackgroundProperty, Keys.StrokeStrong);

   var stack = new StackPanel();
   stack.Children.Add(grabber);
   stack.Children.Add(host);

   shell = new Border {
    Width = SheetWidth,
    CornerRadius = new CornerRadius(20),
    BorderThickness = new Thickness(1),
    Padding = new Thickness(24, 16, 24, 22),
    HorizontalAlignment = HorizontalAlignment.Center,
    VerticalAlignment = VerticalAlignment.Bottom,
    Margin = new Thickness(0, 0, 0, 26),
    Child = stack,
    RenderTransform = outTransform,
    Effect = Ui.Shadow(40, 16)
   };
   Ui.Ref(shell, Border.BackgroundProperty, Keys.Sheet);
   Ui.Ref(shell, Border.BorderBrushProperty, Keys.StrokeStrong);
   Children.Add(shell);
  }

  public string DebugInfo { get { return string.Format("host={0:0.0} childActual={1:0.0} childDesired={2:0.0} shellH={3:0.0}", host.ActualHeight, current == null ? -1 : current.ActualHeight, current == null ? -1 : current.DesiredSize.Height, shell.ActualHeight); } }

  public bool CloseOnScrim { get; set; }
  public bool IsOpen { get { return Visibility == Visibility.Visible; } }
  public int Index { get { return index; } }

  public void Open(int step) {
   Visibility = Visibility.Visible;
   index = -1;
   host.Children.Clear();
   host.Height = double.NaN;
   current = null;

   scrim.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)));
   shell.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)));
   outTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(56, 0, TimeSpan.FromMilliseconds(360)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
   GoTo(step, 1);
  }

  public void GoTo(int step, int direction) {
   if (step == index && current != null) { Reload(step); return; }
   var next = Factory(step);
   next.Width = ContentWidth;
   next.RenderTransform = new TranslateTransform(direction * ContentWidth, 0);
   next.Opacity = 0;
   host.Children.Add(next);
   // 先入树再测量：脱离可视树的元素拿不到窗口字体，高度会算小。
   next.InvalidateMeasure();
   next.Measure(new Size(ContentWidth, double.PositiveInfinity));
   var target = Math.Ceiling(next.DesiredSize.Height);

   var from = host.ActualHeight > 1 ? host.ActualHeight : 0;

   var old = current;
   current = next;
   index = step;

   if (old != null) {
    var slide = old.RenderTransform as TranslateTransform;
    if (slide == null) { slide = new TranslateTransform(); old.RenderTransform = slide; }
    slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, -direction * ContentWidth, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
    old.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(190)));
    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
    timer.Tick += delegate { timer.Stop(); host.Children.Remove(old); };
    timer.Start();
   }

   AnimateHeight(target, 340);
   next.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)));
   ((TranslateTransform)next.RenderTransform).BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(direction * ContentWidth, 0, TimeSpan.FromMilliseconds(360)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

   if (StepChanged != null) StepChanged(step);
  }

  /// <summary>同一步内容刷新（不滑动），高度重新贴合内容。</summary>
  public void Reload(int step) {
   if (Factory == null) return;
   var next = Factory(step);
   next.Width = ContentWidth;
   if (current != null) host.Children.Remove(current);
   current = next;
   index = step;
   host.Children.Add(next);
   next.InvalidateMeasure();
   next.Measure(new Size(ContentWidth, double.PositiveInfinity));
   var target = Math.Ceiling(next.DesiredSize.Height);
   var from = host.ActualHeight > 1 ? host.ActualHeight : target;
   AnimateHeight(target, 300);
   next.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
  }

  /// <summary>高度动画只用于过渡：结束后回落到 Auto，避免测量误差把内容裁掉。</summary>
  void AnimateHeight(double to, int milliseconds) {
   var from = host.ActualHeight;
   var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds)) {
    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
    FillBehavior = FillBehavior.Stop
   };
   host.BeginAnimation(HeightProperty, animation);
  }

  /// <summary>内容高度变化（如提示文字出现/收起）后，平滑贴合新高度。</summary>
  public void FitHeight() {
   if (current == null) return;
   current.InvalidateMeasure();
   current.Measure(new Size(ContentWidth, double.PositiveInfinity));
   var target = Math.Ceiling(current.DesiredSize.Height);
   if (Math.Abs(host.ActualHeight - target) < 1) return;
   AnimateHeight(target, 260);
  }

  public void Close() {
   if (!IsOpen) return;
   scrim.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(180)));
   shell.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(180)));
   outTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(56, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
   var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(240) };
   timer.Tick += delegate { timer.Stop(); Visibility = Visibility.Collapsed; host.Children.Clear(); current = null; index = -1; };
   timer.Start();
  }
 }

 /// <summary>扫描计时：页面顶部小条 + 悬浮胶囊（离开页面时横向撑开显示剩余时间，点击展开操作卡片，闲置自动收回）。</summary>
 public sealed class ScanBar {
  public readonly Border PageHost;
  public readonly Border FloatHost;

  public event Action StopRequested;
  public event Action BackRequested;

  TextBlock pageLabel;
  TextBlock pageElapsed;
  TextBlock pageRemain;
  ScaleTransform pageScale = new ScaleTransform(0, 1);
  Button pageStop;

  Grid compactLayer;
  Grid cardLayer;
  TextBlock compactText;
  TextBlock cardTitle;
  TextBlock cardElapsed;
  TextBlock cardRemain;
  ScaleTransform cardScale = new ScaleTransform(0, 1);
  Button cardStop;
  readonly DispatcherTimer idle = new DispatcherTimer();

  bool expanded;
  bool running = true;
  bool cancelled;
  bool completed;

  public ScanBar() {
   PageHost = BuildPage();
   FloatHost = BuildFloat();

   idle.Interval = TimeSpan.FromMilliseconds(4200);
   idle.Tick += delegate { idle.Stop(); SetExpanded(false); };
  }

  public bool Expanded { get { return expanded; } }

  public void SetCancelled(bool value) { cancelled = value; }

  static string Format(TimeSpan value) {
   if (value.TotalHours >= 1) return string.Format("{0}:{1:00}:{2:00}", (int)value.TotalHours, value.Minutes, value.Seconds);
   return string.Format("{0:00}:{1:00}", (int)value.TotalMinutes, value.Seconds);
  }

  Border BuildPage() {
   var grid = new Grid { Height = 40 };
   grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
   grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3) });

   var dot = new Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
   Ui.Ref(dot, Shape.FillProperty, Keys.Accent);
   pageLabel = Ui.Text("正在扫描启动器", 12, Keys.Text, FontWeights.SemiBold);
   pageElapsed = Ui.Text("00:00", 11.5, Keys.TextDim);
   pageRemain = Ui.Text("", 11.5, Keys.TextDim);
   pageStop = Ui.Ghost("停止", delegate { if (StopRequested != null) StopRequested(); });
   pageStop.Padding = new Thickness(10, 4, 10, 4);
   pageStop.FontSize = 11.5;

   var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
   left.Children.Add(dot);
   left.Children.Add(pageLabel);

   var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
   right.Children.Add(pageStop);
   var gap = new Border { Width = 12 };
   right.Children.Add(gap);
   right.Children.Add(pageRemain);
   var gap2 = new Border { Width = 14 };
   right.Children.Add(gap2);
   right.Children.Add(pageElapsed);

   var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
   row.Children.Add(left);
   row.Children.Add(right);
   Grid.SetRow(row, 0);
   grid.Children.Add(row);

   var track = new Border { Height = 3, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center };
   Ui.Ref(track, Border.BackgroundProperty, Keys.Track);
   var fill = new Border { Height = 3, CornerRadius = new CornerRadius(2), RenderTransformOrigin = new Point(0, 0.5), RenderTransform = pageScale };
   Ui.Ref(fill, Border.BackgroundProperty, Keys.Accent);
   var line = new Grid { ClipToBounds = true };
   line.Children.Add(track);
   line.Children.Add(fill);
   Grid.SetRow(line, 1);
   grid.Children.Add(line);

   var host = new Border {
    CornerRadius = new CornerRadius(12),
    BorderThickness = new Thickness(1),
    Padding = new Thickness(14, 6, 10, 8),
    Child = grid,
    Visibility = Visibility.Collapsed,
    Margin = new Thickness(0, 0, 0, 12)
   };
   Ui.Ref(host, Border.BackgroundProperty, Keys.GlassWeak);
   Ui.Ref(host, Border.BorderBrushProperty, Keys.Stroke);
   return host;
  }

  const double CompactWidth = 168;
  const double CompactHeight = 38;
  const double CardWidth = 320;
  const double CardHeight = 116;

  Border BuildFloat() {
   compactText = Ui.Text("", 12, Keys.Text, FontWeights.SemiBold);
   var compactDot = new Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
   Ui.Ref(compactDot, Shape.FillProperty, Keys.Accent);
   var chevron = new Path {
    Data = Geometry.Parse("M 0 0 L 4.5 4.5 L 9 0"),
    StrokeThickness = 1.5,
    StrokeStartLineCap = PenLineCap.Round,
    StrokeEndLineCap = PenLineCap.Round,
    VerticalAlignment = VerticalAlignment.Center,
    Margin = new Thickness(10, 2, 0, 0)
   };
   Ui.Ref(chevron, Shape.StrokeProperty, Keys.TextDim);

   var compactRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
   compactRow.Children.Add(compactDot);
   compactRow.Children.Add(compactText);
   compactRow.Children.Add(chevron);

   compactLayer = new Grid { VerticalAlignment = VerticalAlignment.Center };
   compactLayer.Children.Add(compactRow);

   cardTitle = Ui.Text("正在扫描", 13, Keys.Text, FontWeights.SemiBold);
   cardElapsed = Ui.Text("已用 00:00", 11, Keys.TextDim);
   cardRemain = Ui.Text("", 11, Keys.TextDim);
   cardStop = Ui.Ghost("停止", delegate { if (StopRequested != null) StopRequested(); });
   cardStop.Padding = new Thickness(11, 4, 11, 4);
   cardStop.FontSize = 11.5;
   var back = Ui.Ghost("返回页面", delegate { if (BackRequested != null) BackRequested(); });
   back.Padding = new Thickness(11, 4, 11, 4);
   back.FontSize = 11.5;
   back.Margin = new Thickness(6, 0, 0, 0);

   var titleRow = new Grid();
   titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   titleRow.Children.Add(cardTitle);
   cardRemain.VerticalAlignment = VerticalAlignment.Center;
   Grid.SetColumn(cardRemain, 1);
   titleRow.Children.Add(cardRemain);

   var track = new Border { Height = 3, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center };
   Ui.Ref(track, Border.BackgroundProperty, Keys.Track);
   var fill = new Border { Height = 3, CornerRadius = new CornerRadius(2), RenderTransformOrigin = new Point(0, 0.5), RenderTransform = cardScale };
   Ui.Ref(fill, Border.BackgroundProperty, Keys.Accent);
   var line = new Grid { ClipToBounds = true, Height = 3, Margin = new Thickness(0, 9, 0, 0) };
   line.Children.Add(track);
   line.Children.Add(fill);

   var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
   buttons.Children.Add(cardStop);
   buttons.Children.Add(back);

   var bottomRow = new Grid { Margin = new Thickness(0, 9, 0, 0) };
   bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   cardElapsed.VerticalAlignment = VerticalAlignment.Center;
   bottomRow.Children.Add(cardElapsed);
   Grid.SetColumn(buttons, 1);
   bottomRow.Children.Add(buttons);

   cardLayer = new Grid {
    Width = CardWidth - 40,
    Height = CardHeight - 28,
    Opacity = 0,
    Margin = new Thickness(14, 14, 0, 14),
    HorizontalAlignment = HorizontalAlignment.Left,
    VerticalAlignment = VerticalAlignment.Top,
    ClipToBounds = true
   };
   var stack = new StackPanel();
   stack.Children.Add(titleRow);
   stack.Children.Add(line);
   stack.Children.Add(bottomRow);
   cardLayer.Children.Add(stack);

   var host = new Border {
    Width = CompactWidth,
    Height = CompactHeight,
    HorizontalAlignment = HorizontalAlignment.Right,
    VerticalAlignment = VerticalAlignment.Top,
    CornerRadius = new CornerRadius(18),
    BorderThickness = new Thickness(1),
    ClipToBounds = true,
    Visibility = Visibility.Collapsed,
    Cursor = Cursors.Hand,
    Effect = Ui.Shadow(26, 8)
   };
   Ui.Ref(host, Border.BackgroundProperty, Keys.Sheet);
   Ui.Ref(host, Border.BorderBrushProperty, Keys.StrokeStrong);

   compactLayer.Margin = new Thickness(12, 0, 12, 0);

   var layers = new Grid();
   layers.Children.Add(compactLayer);
   layers.Children.Add(cardLayer);
   host.Child = layers;

   host.MouseLeftButtonUp += delegate {
    if (!expanded) SetExpanded(true);
    else if (BackRequested != null) BackRequested();
   };
   host.MouseMove += delegate { if (!expanded) return; idle.Stop(); idle.Start(); };
   host.MouseLeave += delegate { if (!expanded) return; idle.Stop(); idle.Start(); };

   return host;
  }

  public void ShowPage(bool visible) {
   if (visible) {
    PageHost.Visibility = Visibility.Visible;
    Ui.Fade(PageHost, 1, 220);
   } else if (PageHost.Visibility == Visibility.Visible) {
    Ui.Fade(PageHost, 0, 180);
    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
    timer.Tick += delegate { timer.Stop(); PageHost.Visibility = Visibility.Collapsed; };
    timer.Start();
   }
  }

  public void ShowFloat(bool visible) {
   if (visible) {
    FloatHost.Visibility = Visibility.Visible;
    if (!expanded) {
     // 离开页面时横向撑开：宽度从胶囊圆点展开到完整条，露出剩余时间。
     FloatHost.Width = 46;
     compactLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 0, TimeSpan.Zero));
     FloatHost.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(46, CompactWidth, TimeSpan.FromMilliseconds(420)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
     compactLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300)) { BeginTime = TimeSpan.FromMilliseconds(150) });
    }
    Ui.Fade(FloatHost, 1, 220);
   } else if (FloatHost.Visibility == Visibility.Visible) {
    Ui.Fade(FloatHost, 0, 180);
    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
    timer.Tick += delegate { timer.Stop(); FloatHost.Visibility = Visibility.Collapsed; SetExpanded(false); };
    timer.Start();
   }
  }

  public void SetExpanded(bool value) {
   if (expanded == value) return;
   expanded = value;
   var width = value ? CardWidth : CompactWidth;
   var height = value ? CardHeight : CompactHeight;
   FloatHost.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(width, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
   FloatHost.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(height, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
   FloatHost.BeginAnimation(Border.CornerRadiusProperty, null);
   FloatHost.CornerRadius = new CornerRadius(value ? 16 : 18);

   if (value) {
    cardLayer.Visibility = Visibility.Visible;
    cardLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)) { BeginTime = TimeSpan.FromMilliseconds(90) });
    compactLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(120)));
    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
    timer.Tick += delegate { timer.Stop(); if (expanded) compactLayer.Visibility = Visibility.Collapsed; };
    timer.Start();
    idle.Stop();
    idle.Start();
   } else {
    idle.Stop();
    compactLayer.Visibility = Visibility.Visible;
    compactLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)) { BeginTime = TimeSpan.FromMilliseconds(80) });
    cardLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(120)));
    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
    timer.Tick += delegate { timer.Stop(); if (!expanded) cardLayer.Visibility = Visibility.Collapsed; };
    timer.Start();
   }
  }

  public void Update(TimeSpan elapsed, double fraction, int found, bool isRunning, TimeSpan remaining, bool hasRemaining) {
   running = isRunning;
   completed = !isRunning;
   var percent = Math.Max(0, Math.Min(1, fraction));

   pageElapsed.Text = "已用 " + Format(elapsed);
   pageRemain.Text = !isRunning ? (cancelled ? "已停止 · " + found + " 个" : "完成 · " + found + " 个") : (hasRemaining ? "预计剩余 " + Format(remaining) : "预计剩余 --:--");
   pageLabel.Text = isRunning ? "正在扫描启动器" : (cancelled ? "已停止扫描" : "扫描完成");
   pageStop.Visibility = isRunning ? Visibility.Visible : Visibility.Collapsed;
   Ui.Fade(pageStop, isRunning ? 1 : 0, 160);

   pageScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(percent, TimeSpan.FromMilliseconds(240)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
   cardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(percent, TimeSpan.FromMilliseconds(240)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

   compactText.Text = !isRunning ? (cancelled ? "已停止 · " + found + " 个" : "已完成 · " + found + " 个") : (hasRemaining ? "剩余 " + Format(remaining) : "扫描中");
   cardTitle.Text = isRunning ? "正在扫描启动器" : (cancelled ? "扫描已停止" : "扫描完成");
   cardElapsed.Text = "已用 " + Format(elapsed) + " · 已找到 " + found + " 个";
   cardRemain.Text = !isRunning ? "" : (hasRemaining ? "剩余 " + Format(remaining) : "");
   cardStop.Visibility = isRunning ? Visibility.Visible : Visibility.Collapsed;
  }
 }
}
