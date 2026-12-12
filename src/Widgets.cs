using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NexRestore {
 /// <summary>可复用的单次定时器：取代每次交互都 new 一个 DispatcherTimer 的做法。</summary>
 sealed class OnceTimer {
  readonly DispatcherTimer timer = new DispatcherTimer();
  Action pending;

  public OnceTimer() {
   timer.Tick += delegate {
    timer.Stop();
    var action = pending;
    pending = null;
    if (action != null) action();
   };
  }

  public void Run(int milliseconds, Action action) {
   timer.Stop();
   pending = action;
   timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
   timer.Start();
  }

  public void Cancel() { timer.Stop(); pending = null; }
 }

 /// <summary>分步弹窗：PCL 风格的居中卡片，内容横向滑动切换，高度随内容平滑过渡。</summary>
 public sealed class BottomSheet : Grid {
  const double SheetPadding = Tokens.Space.Xl;
  const double SheetBorder = 1;
  public const double SheetWidth = 560;
  /// <summary>卡片内可用宽度：必须扣掉左右内边距和 1px 描边，
  /// 否则内容比可用区域宽 2px，右侧那一条描边会被 stage 裁掉（下拉框右边框缺失）。</summary>
  public const double ContentWidth = SheetWidth - SheetPadding * 2 - SheetBorder * 2;

  readonly Border scrim;
  readonly Border shell;
  /// <summary>内容舞台：只放一个子元素，避免新旧内容同时撑高互相挤压。</summary>
  readonly Grid stage;
  readonly TranslateTransform outTransform = new TranslateTransform(0, 0);
  readonly OnceTimer removeOld = new OnceTimer();
  readonly OnceTimer hide = new OnceTimer();
  FrameworkElement current;
  int index = -1;
  /// <summary>当前锁定高度：过渡结束后仍保持这个值，不再回落到 Auto，杜绝回弹跳变。</summary>
  double lockedHeight;
  /// <summary>高度过渡的序号：只有最后一次过渡结束时才关闭裁剪，
  /// 用序号而不是计数器，避免动画被打断时计数泄漏导致舞台永久裁剪。</summary>
  int heightToken;

  public Func<int, FrameworkElement> Factory;
  public event Action<int> StepChanged;

  public BottomSheet() {
   Visibility = Visibility.Collapsed;

   scrim = new Border();
   Ui.Ref(scrim, Border.BackgroundProperty, Keys.Scrim);
   scrim.Opacity = 0;
   scrim.MouseLeftButtonUp += delegate { if (CloseOnScrim) Close(); };
   Children.Add(scrim);

   // 默认不裁剪：静止时子内容模块（如下拉选择列表）绝不被切；
   // 仅在步骤切换的滑入/滑出动画期间由 AnimateHeight 临时开启裁剪，动画结束即关闭。
   stage = new Grid { ClipToBounds = false };

   shell = new Border {
    Width = SheetWidth,
    CornerRadius = Tokens.R(Tokens.Radius.Xl),
    BorderThickness = new Thickness(SheetBorder),
    Padding = new Thickness(SheetPadding),
    HorizontalAlignment = HorizontalAlignment.Center,
    VerticalAlignment = VerticalAlignment.Center,
    Child = stage,
    RenderTransform = outTransform,
    Effect = Ui.Floating
   };
   Ui.Ref(shell, Border.BackgroundProperty, Keys.Sheet);
   Ui.Ref(shell, Border.BorderBrushProperty, Keys.BorderStrong);
   Children.Add(shell);
  }

  public string DebugInfo { get { return string.Format("stageH={0:0.0} locked={1:0.0} childActual={2:0.0} childDesired={3:0.0} shellH={4:0.0}", stage.ActualHeight, lockedHeight, current == null ? -1 : current.ActualHeight, current == null ? -1 : current.DesiredSize.Height, shell.ActualHeight); } }

  public bool CloseOnScrim { get; set; }
  public bool IsOpen { get { return Visibility == Visibility.Visible; } }
  public int Index { get { return index; } }

  public void Open(int step) {
   hide.Cancel();
   removeOld.Cancel();
   Visibility = Visibility.Visible;
   index = -1;
   stage.Children.Clear();
   current = null;
   lockedHeight = 0;

   Ui.Fade(scrim, 1, Tokens.Motion.Slow);
   Ui.Fade(shell, 1, Tokens.Motion.Slow);
   outTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(Tokens.Motion.Slow + 100)) { EasingFunction = Anim.EaseOut() });
   GoTo(step, 1);
  }

  public void GoTo(int step, int direction) {
   if (step == index && current != null) { Reload(step); return; }
   var next = Factory(step);
   next.Width = ContentWidth;

   var old = current;
   current = next;
   index = step;

   if (old != null) {
    // 旧内容先滑出舞台再移除，不与新内容同层叠加。
    var slide = old.RenderTransform as TranslateTransform;
    if (slide == null) { slide = new TranslateTransform(); old.RenderTransform = slide; }
    slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, -direction * ContentWidth, TimeSpan.FromMilliseconds(Tokens.Motion.Slow + 40)) { EasingFunction = Anim.EaseIn() });
    Ui.Fade(old, 0, Tokens.Motion.Normal);
    var stale = old;
    removeOld.Run(Tokens.Motion.Slow + 60, delegate { stage.Children.Remove(stale); });
   }

   // 先入树再测量：脱离可视树的元素拿不到窗口字体与主题，高度会算小。
   next.Opacity = 0;
   next.RenderTransform = new TranslateTransform(direction * ContentWidth, 0);
   stage.Children.Add(next);
   next.InvalidateMeasure();
   next.Measure(new Size(ContentWidth, double.PositiveInfinity));
   var target = Math.Ceiling(next.DesiredSize.Height);
   stage.Opacity = 1;

   AnimateHeight(target, Tokens.Motion.Slow + 80);

   Ui.Fade(next, 1, Tokens.Motion.Slow);
   var nextSlide = next.RenderTransform as TranslateTransform;
   nextSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(direction * ContentWidth, 0, TimeSpan.FromMilliseconds(Tokens.Motion.Slow + 100)) { EasingFunction = Anim.EaseOut() });

   if (StepChanged != null) StepChanged(step);
  }

  /// <summary>同一步内容刷新（不滑动），高度重新贴合内容。</summary>
  public void Reload(int step) {
   if (Factory == null) return;
   var next = Factory(step);
   next.Width = ContentWidth;
   var old = current;
   current = next;
   index = step;
   if (old != null) stage.Children.Remove(old);
   stage.Children.Add(next);
   next.InvalidateMeasure();
   next.Measure(new Size(ContentWidth, double.PositiveInfinity));
   var target = Math.Ceiling(next.DesiredSize.Height);

   AnimateHeight(target, Tokens.Motion.Slow + 40);
   Ui.Fade(next, 1, Tokens.Motion.Normal);
  }

  /// <summary>高度过渡：动画结束后锁定在目标值，不回落到 Auto，避免内容被裁或高度跳变。</summary>
  void AnimateHeight(double to, int milliseconds) {
   lockedHeight = to;
   var token = ++heightToken;
   // 滑动期间才裁剪舞台；最后一个过渡结束时关闭裁剪，静止态子内容永不被切。
   stage.ClipToBounds = true;
   var from = stage.ActualHeight;
   if (Math.Abs(from - to) < 0.5) {
    stage.BeginAnimation(HeightProperty, null);
    stage.Height = to;
    if (token == heightToken) stage.ClipToBounds = false;
    return;
   }
   var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds)) {
    EasingFunction = Anim.EaseInOut()
   };
   animation.Completed += delegate {
    // 被打断的过渡不再收尾：交给最新一次过渡处理，避免裁剪状态错乱。
    if (token != heightToken) return;
    // 清掉动画并显式写回锁定高度：FillBehavior.Stop 会把 Height 还原成旧值。
    stage.BeginAnimation(HeightProperty, null);
    stage.Height = lockedHeight;
    stage.ClipToBounds = false;
   };
   stage.BeginAnimation(HeightProperty, animation);
  }

  public void FitHeight() {
   if (current == null) return;
   current.InvalidateMeasure();
   current.Measure(new Size(ContentWidth, double.PositiveInfinity));
   var target = Math.Ceiling(current.DesiredSize.Height);
   if (Math.Abs(stage.ActualHeight - target) < 1) return;
   AnimateHeight(target, Tokens.Motion.Slow);
  }

  public void Close() {
   if (!IsOpen) return;
   Ui.Fade(scrim, 0, Tokens.Motion.Normal);
   Ui.Fade(shell, 0, Tokens.Motion.Normal);
   outTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(20, TimeSpan.FromMilliseconds(Tokens.Motion.Slow - 40)) { EasingFunction = Anim.EaseIn() });
   hide.Run(Tokens.Motion.Slow - 20, delegate {
    Visibility = Visibility.Collapsed;
    stage.Children.Clear();
    stage.BeginAnimation(HeightProperty, null);
    stage.Height = 0;
    current = null;
    index = -1;
    lockedHeight = 0;
   });
  }
 }

 /// <summary>扫描计时：卡片内嵌进度行 + 悬浮小卡片（点击展开操作，闲置自动收回）。</summary>
 public sealed class ScanBar {
  public readonly Border PageHost;
  public readonly Border FloatHost;

  public event Action StopRequested;
  public event Action BackRequested;

  TextBlock pageLabel;
  TextBlock pageElapsed;
  TextBlock pageRemain;
  ProgressBar pageProgress;
  Button pageStop;

  Grid compactLayer;
  Grid cardLayer;
  TextBlock compactText;
  TextBlock cardTitle;
  TextBlock cardElapsed;
  TextBlock cardRemain;
  Button cardStop;

  readonly OnceTimer idle = new OnceTimer();
  readonly OnceTimer hidePage = new OnceTimer();
  readonly OnceTimer hideFloat = new OnceTimer();
  readonly OnceTimer swapCompact = new OnceTimer();
  readonly OnceTimer swapCard = new OnceTimer();

  bool expanded;
  bool cancelled;
  bool stopVisible = true;
  ProgressBar cardProgress;

  public ScanBar() {
   PageHost = BuildPage();
   FloatHost = BuildFloat();
  }

  public bool Expanded { get { return expanded; } }
  public void SetCancelled(bool value) { cancelled = value; }

  static string Format(TimeSpan value) {
   if (value.TotalHours >= 1) return string.Format("{0}:{1:00}:{2:00}", (int)value.TotalHours, value.Minutes, value.Seconds);
   return string.Format("{0:00}:{1:00}", (int)value.TotalMinutes, value.Seconds);
  }

  /// <summary>真实进度：进度条 Value 直接等于「已遍历目录 / 目录总数」，不做插值伪造。</summary>
  void StepProgress(double target) {
   Ui.SetProgress(pageProgress, target);
   Ui.SetProgress(cardProgress, target);
  }

  void SetStopVisible(Button button, bool visible) {
   if (button == null || button.Visibility == (visible ? Visibility.Visible : Visibility.Collapsed)) return;
   button.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
  }

  Border BuildPage() {
   var grid = new Grid();
   grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
   grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });

   var dot = new Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
   Ui.Ref(dot, Shape.FillProperty, Keys.Accent);
   pageLabel = Ui.Text("正在扫描启动器", Tokens.Type.Small, Keys.Text, FontWeights.SemiBold);
   pageElapsed = Ui.Text("00:00", Tokens.Type.Caption, Keys.TextMuted);
   pageRemain = Ui.Text("", Tokens.Type.Caption, Keys.TextFaint);
   pageStop = Ui.Ghost("停止", delegate { if (StopRequested != null) StopRequested(); });
   pageStop.Padding = Tokens.T(Tokens.Space.Sm, 2);
   pageStop.FontSize = Tokens.Type.Caption;

   var left = Ui.Row(dot, pageLabel);
   var right = Ui.Row(pageStop, new Border { Width = Tokens.Space.Sm }, pageRemain, new Border { Width = Tokens.Space.Md }, pageElapsed);
   right.HorizontalAlignment = HorizontalAlignment.Right;

   var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
   row.Children.Add(left);
   row.Children.Add(right);
   Grid.SetRow(row, 0);
   grid.Children.Add(row);

   pageProgress = Ui.Progress();
   Grid.SetRow(pageProgress, 1);
   grid.Children.Add(pageProgress);

   var host = new Border {
    BorderThickness = new Thickness(0),
    Padding = new Thickness(0),
    Child = grid,
    Visibility = Visibility.Collapsed,
    Margin = new Thickness(0, 0, 0, Tokens.Space.Md)
   };
   return host;
  }

  const double CompactWidth = 158;
  const double CompactHeight = 34;
  const double CardWidth = 312;
  const double CardHeight = 112;

  Border BuildFloat() {
   compactText = Ui.Text("", Tokens.Type.Caption + 0.5, Keys.Text, FontWeights.SemiBold);
   var compactDot = new Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
   Ui.Ref(compactDot, Shape.FillProperty, Keys.Accent);
   var chevron = new Path {
    Data = Geometry.Parse("M 0 0 L 4 4 L 8 0"),
    StrokeThickness = 1.4,
    StrokeStartLineCap = PenLineCap.Round,
    StrokeEndLineCap = PenLineCap.Round,
    VerticalAlignment = VerticalAlignment.Center,
    Margin = new Thickness(Tokens.Space.Sm, 2, 0, 0)
   };
   Ui.Ref(chevron, Shape.StrokeProperty, Keys.TextMuted);

   var compactRow = Ui.Row(compactDot, compactText, chevron);
   compactRow.HorizontalAlignment = HorizontalAlignment.Center;
   compactLayer = new Grid { VerticalAlignment = VerticalAlignment.Center };
   compactLayer.Children.Add(compactRow);

   cardTitle = Ui.Text("正在扫描", Tokens.Type.Body, Keys.Text, FontWeights.Bold);
   cardElapsed = Ui.Text("已用 00:00", Tokens.Type.Caption, Keys.TextMuted);
   cardRemain = Ui.Text("", Tokens.Type.Caption, Keys.TextFaint);
   cardStop = Ui.Ghost("停止", delegate { if (StopRequested != null) StopRequested(); });
   cardStop.Padding = Tokens.T(Tokens.Space.Sm, 2);
   cardStop.FontSize = Tokens.Type.Caption;
   var back = Ui.Ghost("返回页面", delegate { if (BackRequested != null) BackRequested(); });
   back.Padding = Tokens.T(Tokens.Space.Sm, 2);
   back.FontSize = Tokens.Type.Caption;
   back.Margin = new Thickness(Tokens.Space.Xs, 0, 0, 0);

   var titleRow = new Grid();
   titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   titleRow.Children.Add(cardTitle);
   cardRemain.VerticalAlignment = VerticalAlignment.Center;
   Grid.SetColumn(cardRemain, 1);
   titleRow.Children.Add(cardRemain);

   cardProgress = Ui.Progress();
   var line = new Grid { ClipToBounds = true, Height = 8, Margin = new Thickness(0, Tokens.Space.Md - 4, 0, 0) };
   line.Children.Add(cardProgress);

   var buttons = Ui.Row(cardStop, back);
   buttons.HorizontalAlignment = HorizontalAlignment.Right;

   var bottomRow = new Grid { Margin = new Thickness(0, Tokens.Space.Md - 2, 0, 0) };
   bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   cardElapsed.VerticalAlignment = VerticalAlignment.Center;
   bottomRow.Children.Add(cardElapsed);
   Grid.SetColumn(buttons, 1);
   bottomRow.Children.Add(buttons);

   cardLayer = new Grid {
    Width = CardWidth - 36,
    Height = CardHeight - 26,
    Opacity = 0,
    Margin = new Thickness(Tokens.Space.Lg, Tokens.Space.Lg, 0, Tokens.Space.Lg),
    HorizontalAlignment = HorizontalAlignment.Left,
    VerticalAlignment = VerticalAlignment.Top,
    ClipToBounds = true
   };
   var stack = Ui.V(titleRow, line, bottomRow);
   cardLayer.Children.Add(stack);

   var host = new Border {
    Width = CompactWidth,
    Height = CompactHeight,
    HorizontalAlignment = HorizontalAlignment.Right,
    VerticalAlignment = VerticalAlignment.Top,
    CornerRadius = Tokens.R(Tokens.Radius.Md),
    BorderThickness = new Thickness(1),
    ClipToBounds = true,
    Visibility = Visibility.Collapsed,
    Cursor = Cursors.Hand,
    Effect = Ui.Floating
   };
   Ui.Ref(host, Border.BackgroundProperty, Keys.Sheet);
   Ui.Ref(host, Border.BorderBrushProperty, Keys.Border);

   compactLayer.Margin = Tokens.T(Tokens.Space.Md, 0);

   var layers = new Grid();
   layers.Children.Add(compactLayer);
   layers.Children.Add(cardLayer);
   host.Child = layers;

   host.MouseLeftButtonUp += delegate {
    if (!expanded) SetExpanded(true);
    else if (BackRequested != null) BackRequested();
   };
   host.MouseMove += delegate { if (expanded) idle.Run(4200, delegate { SetExpanded(false); }); };
   host.MouseLeave += delegate { if (expanded) idle.Run(4200, delegate { SetExpanded(false); }); };

   return host;
  }

  public void ShowPage(bool visible) {
   if (visible) {
    hidePage.Cancel();
    PageHost.Visibility = Visibility.Visible;
    Ui.Fade(PageHost, 1, Tokens.Motion.Normal + 40);
   } else if (PageHost.Visibility == Visibility.Visible) {
    Ui.Fade(PageHost, 0, Tokens.Motion.Normal);
    hidePage.Run(Tokens.Motion.Normal + 20, delegate { PageHost.Visibility = Visibility.Collapsed; });
   }
  }

  public void ShowFloat(bool visible) {
   if (visible) {
    hideFloat.Cancel();
    FloatHost.Visibility = Visibility.Visible;
    if (!expanded) {
     FloatHost.Width = 40;
     compactLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 0, TimeSpan.Zero));
     FloatHost.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(40, CompactWidth, TimeSpan.FromMilliseconds(420)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
     compactLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Tokens.Motion.Slow + 40)) { BeginTime = TimeSpan.FromMilliseconds(150) });
    }
    Ui.Fade(FloatHost, 1, Tokens.Motion.Normal + 40);
   } else if (FloatHost.Visibility == Visibility.Visible) {
    Ui.Fade(FloatHost, 0, Tokens.Motion.Normal);
    hideFloat.Run(Tokens.Motion.Normal + 20, delegate { FloatHost.Visibility = Visibility.Collapsed; SetExpanded(false); });
   }
  }

  public void SetExpanded(bool value) {
   if (expanded == value) return;
   expanded = value;
   FloatHost.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(value ? CardWidth : CompactWidth, TimeSpan.FromMilliseconds(Tokens.Motion.Slow + 40)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
   FloatHost.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(value ? CardHeight : CompactHeight, TimeSpan.FromMilliseconds(Tokens.Motion.Slow + 40)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
   FloatHost.CornerRadius = Tokens.R(value ? Tokens.Radius.Lg : Tokens.Radius.Md);

   if (value) {
    swapCompact.Cancel();
    cardLayer.Visibility = Visibility.Visible;
    cardLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Tokens.Motion.Slow)) { BeginTime = TimeSpan.FromMilliseconds(90) });
    compactLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(Tokens.Motion.Fast)));
    swapCompact.Run(Tokens.Motion.Fast + 10, delegate { if (expanded) compactLayer.Visibility = Visibility.Collapsed; });
    idle.Run(4200, delegate { SetExpanded(false); });
   } else {
    idle.Cancel();
    swapCard.Cancel();
    compactLayer.Visibility = Visibility.Visible;
    compactLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Tokens.Motion.Slow)) { BeginTime = TimeSpan.FromMilliseconds(80) });
    cardLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(Tokens.Motion.Fast)));
    swapCard.Run(Tokens.Motion.Fast + 20, delegate { if (!expanded) cardLayer.Visibility = Visibility.Collapsed; });
   }
  }

  public void Update(TimeSpan elapsed, double fraction, int found, bool isRunning, TimeSpan remaining, bool hasRemaining) {
   var percent = Math.Max(0, Math.Min(1, fraction));
   StepProgress(percent);

   Ui.SetText(pageElapsed, "已用 " + Format(elapsed));
   Ui.SetText(pageRemain, !isRunning
    ? (cancelled ? "已停止 · " + found + " 个" : "完成 · " + found + " 个")
    : (hasRemaining ? "预计剩余 " + Format(remaining) : "预计剩余 --:--"));
   Ui.SetText(pageLabel, isRunning ? "正在扫描启动器" : (cancelled ? "已停止扫描" : "扫描完成"));

   if (stopVisible != isRunning) {
    stopVisible = isRunning;
    SetStopVisible(pageStop, isRunning);
    SetStopVisible(cardStop, isRunning);
   }

   Ui.SetText(compactText, !isRunning
    ? (cancelled ? "已停止 · " + found + " 个" : "已完成 · " + found + " 个")
    : (hasRemaining ? "剩余 " + Format(remaining) : "扫描中"));
   Ui.SetText(cardTitle, isRunning ? "正在扫描启动器" : (cancelled ? "扫描已停止" : "扫描完成"));
   Ui.SetText(cardElapsed, "已用 " + Format(elapsed) + " · 已找到 " + found + " 个");
   Ui.SetText(cardRemain, !isRunning ? "" : (hasRemaining ? "剩余 " + Format(remaining) : ""));
  }
 }
}
