using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NexRestore {
 /// <summary>
 /// Layer 3 · Component tokens。
 /// 视觉语言取自 PCL：3px 圆角描边按钮、5px 圆角卡片（标题 13px 加粗、内缩 15px）、
 /// 列表行扁平高亮。所有颜色只引用 Theme.cs 的语义键。
 /// </summary>
 public static class Ui {
  public const string FontName = Tokens.Font;
  public const string BtnOutline = "NxOutline";
  public const string BtnPrimary = "NxPrimary";
  public const string BtnGhost = "NxGhost";
  public const string BtnIcon = "NxIcon";
  public const string BtnIconClose = "NxIconClose";
  public const string Tab = "NxTab";
  public const string Opt = "NxOption";
  public const string Chk = "NxCheck";
  public const string RowKey = "NxRow";

  // 兼容旧键名
  public const string Flat = BtnOutline;
  public const string BtnGlass = BtnOutline;
  public const string BtnAccent = BtnPrimary;
  public const string Nav = Tab;

  static ResourceDictionary styles;

  // 全应用共享两个冻结特效实例：卡片一层、浮层一层，不随控件反复创建。
  static readonly DropShadowEffect cardShadow = CreateShadow(14, 3, 0.30);
  static readonly DropShadowEffect floatingShadow = CreateShadow(24, 6, 0.42);

  static DropShadowEffect CreateShadow(double blur, double depth, double opacity) {
   var effect = new DropShadowEffect {
    BlurRadius = blur,
    ShadowDepth = depth,
    Direction = 270,
    Color = Colors.Black,
    Opacity = opacity,
    RenderingBias = RenderingBias.Performance
   };
   effect.Freeze();
   return effect;
  }

  /// <summary>卡片投影：很浅，只为把卡片从背景上「抬」起来。</summary>
  public static Effect CardShadow { get { return cardShadow; } }

  /// <summary>仅浮层（弹窗 / 下拉 / 悬浮卡片）使用。</summary>
  public static Effect Floating { get { return floatingShadow; } }

  /// <summary>兼容旧调用。</summary>
  public static Effect Shadow(double blur, double depth) { return floatingShadow; }

  public static void LoadStyles(ResourceDictionary target) {
   if (styles == null) {
    // PCL 把样式写在 Application.xaml；这里同样用独立的 XAML 资源字典，
    // 只是构建器是 csc，所以把文件作为嵌入资源在运行时载入。
    var assembly = typeof(Ui).Assembly;
    using (var stream = assembly.GetManifestResourceStream("NexRestore.Pcl.xaml")) {
     if (stream == null) throw new InvalidOperationException("缺少嵌入资源 NexRestore.Pcl.xaml");
     using (var reader = new System.IO.StreamReader(stream, System.Text.Encoding.UTF8)) {
      var source = reader.ReadToEnd().Replace("__ASSEMBLY__", assembly.GetName().Name);
      styles = (ResourceDictionary)XamlReader.Parse(source);
     }
    }
   }
   target.MergedDictionaries.Add(styles);
  }

  public static Style Style(string key) { return (Style)styles[key]; }

  public static T Ref<T>(T element, DependencyProperty property, string key) where T : FrameworkElement {
   element.SetResourceReference(property, key);
   return element;
  }

  public static SolidColorBrush Brush(string key) {
   var app = Application.Current;
   var found = app != null ? app.TryFindResource(key) as SolidColorBrush : null;
   return found ?? new SolidColorBrush(Colors.White);
  }

  public static Color Color(string key) { return Brush(key).Color; }

  /// <summary>文本赋值去重：相同文本不再触发一次完整 Measure / Arrange。</summary>
  public static void SetText(TextBlock block, string value) {
   if (block == null) return;
   if (!string.Equals(block.Text, value, StringComparison.Ordinal)) block.Text = value;
  }

  public static TextBlock Text(string value, double size, string colorKey) {
   var block = new TextBlock {
    Text = value,
    FontSize = size,
    TextWrapping = TextWrapping.NoWrap,
    TextTrimming = TextTrimming.CharacterEllipsis
   };
   Ref(block, TextBlock.ForegroundProperty, colorKey);
   return block;
  }

  public static TextBlock Text(string value, double size, string colorKey, FontWeight weight) {
   var block = Text(value, size, colorKey);
   block.FontWeight = weight;
   return block;
  }

  /// <summary>分区标签：不启用 TextTrimming，避免小字号半粗中文在透明表面上被裁切出横线伪影。</summary>
  public static TextBlock Label(string value) {
   var block = new TextBlock { Text = value, FontSize = Tokens.Type.Caption, FontWeight = FontWeights.SemiBold };
   Ref(block, TextBlock.ForegroundProperty, Keys.TextMuted);
   return block;
  }

  /// <summary>把任意半径收敛到令牌阶梯，避免界面出现 11/12/13/16 这类混杂圆角。</summary>
  public static double SnapRadius(double value) {
   if (value >= 7) return Tokens.Radius.Xl;
   if (value >= 5) return Tokens.Radius.Lg;
   if (value >= 4) return Tokens.Radius.Md;
   return Tokens.Radius.Sm;
  }

  // ───────────────────────────── 卡片 ─────────────────────────────

  /// <summary>PCL 卡片：5px 圆角 + 1px 描边 + 很浅的投影，标题在左上角内缩 15px。</summary>
  public static Border Card(string title, UIElement content) { return Card(title, content, true); }

  public static Border Card(string title, UIElement content, bool fill) {
   return new MyCard(title, content, fill);
  }

  /// <summary>无标题卡片（用于列表容器等）。</summary>
  public static Border Panel(UIElement content) {
   var border = new Border {
    CornerRadius = Tokens.R(Tokens.Radius.Lg),
    BorderThickness = new Thickness(1),
    Padding = new Thickness(6),
    Child = content,
    Effect = cardShadow,
    SnapsToDevicePixels = true
   };
   Ref(border, Border.BackgroundProperty, Keys.Surface);
   Ref(border, Border.BorderBrushProperty, Keys.Border);
   return border;
  }

  public static Border Chip(string text, string backgroundKey, string foregroundKey) {
   var border = new Border {
    CornerRadius = Tokens.R(5),
    Padding = Tokens.T(5, 1),
    VerticalAlignment = VerticalAlignment.Center
   };
   Ref(border, Border.BackgroundProperty, backgroundKey);
   border.Child = Text(text, Tokens.Type.Micro - 0.5, foregroundKey, FontWeights.SemiBold);
   return border;
  }

  public static Border Divider(double top, double bottom) {
   var border = new Border { Height = 1, Margin = new Thickness(0, top, 0, bottom) };
   Ref(border, Border.BackgroundProperty, Keys.Border);
   return border;
  }

  public static Path Icon(string data, double size) {
   return Icon(data, size, Keys.TextMuted);
  }

  public static Path Icon(string data, double size, string colorKey) {
   var path = new Path {
    Data = Geometry.Parse(data),
    Width = size,
    Height = size,
    Stretch = Stretch.Uniform,
    StrokeThickness = 1.6,
    StrokeStartLineCap = PenLineCap.Round,
    StrokeEndLineCap = PenLineCap.Round,
    StrokeLineJoin = PenLineJoin.Round,
    HorizontalAlignment = HorizontalAlignment.Center,
    VerticalAlignment = VerticalAlignment.Center
   };
   Ref(path, Shape.StrokeProperty, colorKey);
   return path;
  }

  /// <summary>图标跟随祖先控件的前景色（标签页选中态改色时图标一起变）。</summary>
  public static Path IconFollow(string data, double size, DependencyObject ancestor) {
   var path = Icon(data, size, Keys.Text);
   path.SetBinding(Shape.StrokeProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, ancestor.GetType(), 1) });
   return path;
  }

  // ───────────────────────────── 交互 ─────────────────────────────

  /// <summary>列表 / 选项行入场：轻微上浮 + 淡入，逐行错开 26ms，最多铺开 8 行避免长列表拖沓。</summary>
  public static void EnterRow(FrameworkElement element, int index) {
   if (element == null) return;
   var delay = Math.Min(index, 7) * 26;
   Anim.Enter(element, delay, Tokens.Motion.Normal + 90, 8);
  }

  /// <summary>统一的按压反馈：只在真正按动时弹，悬停/移出只做平滑复位。</summary>
  public static void AttachPress(FrameworkElement element) {
   if (element == null) return;
   var scale = new ScaleTransform(1, 1);
   element.RenderTransform = scale;
   element.RenderTransformOrigin = new Point(0.5, 0.5);
   element.PreviewMouseLeftButtonDown += delegate { Anim.Spring(scale, 0.95, 1, 320); };
   element.PreviewMouseLeftButtonUp += delegate { Anim.Spring(scale, 1.03, 1, 420); };
   element.MouseLeave += delegate { Anim.ScaleTo(scale, 1, Tokens.Motion.Normal); };
   element.IsEnabledChanged += delegate { if (!element.IsEnabled) Anim.ScaleTo(scale, 1, 0); };
  }

  /// <summary>勾选弹跳：直接驱动模板里已声明的 ScaleTransform，不走 XAML 触发器，避免解析期崩溃。</summary>
  public static void AttachBounce(ToggleButton control, string transformName, double from) {
   if (control == null) return;
   control.Checked += delegate {
    if (Anim.Reduced) return;
    var scale = control.Template != null ? control.Template.FindName(transformName, control) as ScaleTransform : null;
    if (scale == null) return;
    BounceScale(scale, from);
   };
  }

  static void BounceScale(ScaleTransform scale, double from) {
   scale.ScaleX = from;
   scale.ScaleY = from;
   var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 1.4 };
   var duration = TimeSpan.FromMilliseconds(Tokens.Motion.Normal + 60);
   scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(from, 1, duration) { EasingFunction = ease });
   scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(from, 1, duration) { EasingFunction = ease });
  }

  // ───────────────────────────── 控件工厂 ─────────────────────────────

  public static Button Button(string text, string styleKey, RoutedEventHandler click) {
   // PCL 的按钮是自定义控件：按压反馈由 MyButton 驱动模板里的 ForeScale，
   // 不再在控件外层套一个额外的 RenderTransform。
   var button = new MyButton { Content = text, Style = Style(styleKey) };
   if (click != null) button.Click += click;
   return button;
  }

  /// <summary>真实进度条：样式来自 XAML 模板，Value 直接由扫描完成数驱动。</summary>
  public static ProgressBar Progress() {
   return new ProgressBar { Style = Style("NxProgress"), Minimum = 0, Maximum = 1, Value = 0 };
  }

  /// <summary>进度值按真实计数写入，但用短促的缓入缓出补间，避免每 60ms 生硬跳一格。</summary>
  public static void SetProgress(ProgressBar bar, double value) {
   if (bar == null) return;
   value = Math.Max(0, Math.Min(1, value));
   if (Anim.Reduced) {
    bar.BeginAnimation(RangeBase.ValueProperty, null);
    bar.Value = value;
    return;
   }
   if (Math.Abs(bar.Value - value) < 0.0005) return;
   bar.BeginAnimation(RangeBase.ValueProperty,
    new DoubleAnimation(value, TimeSpan.FromMilliseconds(260)) { EasingFunction = Anim.EaseInOut() });
  }

  public static Button Primary(string text, RoutedEventHandler click) {
   return Button(text, BtnPrimary, click);
  }

  public static Button Outline(string text, RoutedEventHandler click) {
   return Button(text, BtnOutline, click);
  }

  public static Button Ghost(string text, RoutedEventHandler click) {
   var button = Button(text, BtnGhost, click);
   button.Padding = Tokens.T(Tokens.Space.Md, Tokens.Space.Xs);
   button.FontSize = Tokens.Type.Caption + 0.5;
   return button;
  }

  public static StackPanel V(params UIElement[] children) {
   var panel = new StackPanel { Orientation = Orientation.Vertical };
   foreach (var child in children) panel.Children.Add(child);
   return panel;
  }

  public static StackPanel Row(params UIElement[] children) {
   var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
   foreach (var child in children) panel.Children.Add(child);
   return panel;
  }

  public static void Fade(FrameworkElement element, double to, int ms) {
   if (element == null) return;
   if (ms <= 0 || Anim.Reduced) {
    element.BeginAnimation(UIElement.OpacityProperty, null);
    element.Opacity = to;
    return;
   }
   var animation = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Anim.EaseOut() };
   animation.Completed += delegate {
    element.BeginAnimation(UIElement.OpacityProperty, null);
    element.Opacity = to;
   };
   element.BeginAnimation(UIElement.OpacityProperty, animation);
  }

  // 样式骨架已迁移到 src/ui/Pcl.xaml（嵌入资源 NexRestore.Pcl.xaml），由 LoadStyles 加载。
 }

 /// <summary>下拉选择框。行只在数据变化时重建；选中只更新现有行，避免反复生成可视树。</summary>
 public sealed class Dropdown : Grid {
  public const double RowHeight = 36;
  const double RowPitch = RowHeight + 2;
  const double Pad = 5;
  const double MaxList = 252;
  /// <summary>阴影余量：Popup 会在窗口边界裁掉特效，所以壳体外留一圈透明边距。</summary>
  const double ShadowInset = 10;
  const double Gap = 6;

  public event EventHandler SelectionChanged;

  readonly Border shell;
  readonly Border errorRing;
  readonly SolidColorBrush errorBrush = new SolidColorBrush(Colors.Transparent);
  readonly TextBlock title;
  readonly TextBlock sub;
  readonly RotateTransform chevronRotate = new RotateTransform(0);
  readonly TranslateTransform shake = new TranslateTransform();
  readonly Popup popup;
  readonly Border popupShell;
  readonly Border panel;
  readonly ScrollViewer scroll;
  readonly StackPanel rows;
  readonly List<Border> rowViews = new List<Border>();

  List<DropdownItem> items = new List<DropdownItem>();
  int selectedIndex = -1;
  bool invalid;
  bool rowsDirty;

  public Dropdown(string placeholder) {
   Placeholder = placeholder;
   Height = Tokens.Size.Control;
   RenderTransform = shake;
   RenderTransformOrigin = new Point(0.5, 0.5);

   shell = new Border {
    CornerRadius = Tokens.R(Tokens.Radius.Sm),
    BorderThickness = new Thickness(1),
    Padding = new Thickness(Tokens.Space.Md, 0, Tokens.Space.Sm + 2, 0)
   };
   Ui.Ref(shell, Border.BackgroundProperty, Keys.SurfaceInput);
   Ui.Ref(shell, Border.BorderBrushProperty, Keys.BorderStrong);

   errorRing = new Border {
    CornerRadius = Tokens.R(Tokens.Radius.Sm),
    BorderThickness = new Thickness(1.4),
    BorderBrush = errorBrush,
    IsHitTestVisible = false
   };

   title = Ui.Text(placeholder, Tokens.Type.Body, Keys.TextFaint);
   sub = Ui.Text("", Tokens.Type.Micro, Keys.TextFaint);

   var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
   lines.Children.Add(title);
   lines.Children.Add(sub);

   var chevron = new Path {
    Data = Geometry.Parse("M 0 0 L 5 5.5 L 10 0"),
    StrokeThickness = 1.6,
    StrokeStartLineCap = PenLineCap.Round,
    StrokeEndLineCap = PenLineCap.Round,
    StrokeLineJoin = PenLineJoin.Round,
    HorizontalAlignment = HorizontalAlignment.Center,
    VerticalAlignment = VerticalAlignment.Center,
    Margin = new Thickness(Tokens.Space.Sm, 3, 0, 0),
    RenderTransform = chevronRotate,
    RenderTransformOrigin = new Point(0.5, 0.5)
   };
   Ui.Ref(chevron, Shape.StrokeProperty, Keys.TextMuted);

   var inner = new Grid();
   inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   inner.Children.Add(lines);
   inner.Children.Add(chevron);
   Grid.SetColumn(chevron, 1);

   shell.Child = inner;
   Children.Add(shell);
   Children.Add(errorRing);

   rows = new StackPanel();
   scroll = new ScrollViewer {
    Content = rows,
    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
    MaxHeight = MaxList,
    CanContentScroll = false
   };
   panel = new Border {
    CornerRadius = Tokens.R(Tokens.Radius.Md),
    Padding = Tokens.T(Pad),
    BorderThickness = new Thickness(1),
    Background = Brushes.Transparent,
    Opacity = 0,
    Child = scroll,
    Effect = Ui.Floating
   };
   Ui.Ref(panel, Border.BackgroundProperty, Keys.Sheet);
   Ui.Ref(panel, Border.BorderBrushProperty, Keys.Border);

   popupShell = new Border {
    Margin = new Thickness(ShadowInset),
    Padding = new Thickness(0),
    Child = panel
   };

   popup = new Popup {
    Child = popupShell,
    StaysOpen = false,
    AllowsTransparency = true,
    Placement = PlacementMode.Relative,
    PlacementTarget = this
   };
   popup.Closed += delegate { OnClosed(); };

   MouseLeftButtonUp += delegate { if (!popup.IsOpen) Open(); };
  }

  public FrameworkElement PopupVisual { get { return panel; } }
  public string Placement { get { return "v=" + popup.VerticalOffset.ToString("0.0") + " h=" + popup.HorizontalOffset.ToString("0.0") + " panelW=" + panel.Width.ToString("0.0") + " boxW=" + ActualWidth.ToString("0.0") + " boxH=" + ActualHeight.ToString("0.0") + " panelH=" + panel.ActualHeight.ToString("0.0"); } }

  public string Placeholder { get; private set; }
  public DropdownItem Selected { get { return selectedIndex >= 0 && selectedIndex < items.Count ? items[selectedIndex] : null; } }
  public bool HasSelection { get { return Selected != null; } }
  public int Count { get { return items.Count; } }

  public void SetItems(IList<DropdownItem> list, object keepTag) {
   items = new List<DropdownItem>(list);
   selectedIndex = -1;
   for (var i = 0; i < items.Count; i++) {
    if (keepTag != null && Equals(items[i].Tag, keepTag)) { selectedIndex = i; break; }
   }
   RefreshLabel();
   rowsDirty = true;
   if (popup.IsOpen) RebuildRows();
  }

  public void SelectTag(object tag, bool notify) {
   for (var i = 0; i < items.Count; i++) {
    if (Equals(items[i].Tag, tag)) { SelectIndex(i, notify); return; }
   }
  }

  public void SelectIndex(int index, bool notify) {
   if (index < 0 || index >= items.Count) return;
   if (index == selectedIndex && !rowsDirty) return;
   selectedIndex = index;
   RefreshLabel();
   UpdateRowSelection();
   if (notify && SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
  }

  void RefreshLabel() {
   var item = Selected;
   if (item == null) {
    Ui.SetText(title, Placeholder);
    Ui.Ref(title, TextBlock.ForegroundProperty, Keys.TextFaint);
    Ui.SetText(sub, "");
   } else {
    Ui.SetText(title, item.Label);
    Ui.Ref(title, TextBlock.ForegroundProperty, Keys.Text);
    Ui.SetText(sub, item.Sub ?? "");
   }
  }

  void RebuildRows() {
   rows.Children.Clear();
   rowViews.Clear();
   if (items.Count == 0) {
    var emptyText = Ui.Text("暂无可选项", Tokens.Type.Small, Keys.TextFaint);
    emptyText.HorizontalAlignment = HorizontalAlignment.Center;
    emptyText.VerticalAlignment = VerticalAlignment.Center;
    var empty = new Border { Height = 42, Child = emptyText, HorizontalAlignment = HorizontalAlignment.Stretch };
    rows.Children.Add(empty);
    rowsDirty = false;
    return;
   }
   for (var i = 0; i < items.Count; i++) {
    var index = i;
    var caption = new TextBlock { Text = items[i].Label, FontSize = Tokens.Type.Body, VerticalAlignment = VerticalAlignment.Center };
    Ui.Ref(caption, TextBlock.ForegroundProperty, index == selectedIndex ? Keys.Text : Keys.TextMuted);
    var hint = new TextBlock {
     Text = items[i].Sub ?? "",
     FontSize = Tokens.Type.Micro,
     Margin = new Thickness(Tokens.Space.Sm, 1, 0, 0),
     VerticalAlignment = VerticalAlignment.Center,
     TextTrimming = TextTrimming.CharacterEllipsis,
     MaxWidth = 210
    };
    Ui.Ref(hint, TextBlock.ForegroundProperty, Keys.TextFaint);
    var line = Ui.Row(caption, hint);

    var row = new Border {
     Height = RowHeight,
     CornerRadius = Tokens.R(Tokens.Radius.Sm),
     Padding = Tokens.T(Tokens.Space.Md - 2, 0),
     Child = line,
     Cursor = Cursors.Hand,
     Margin = new Thickness(0, 1, 0, 1),
     Background = Brushes.Transparent
    };
    if (index == selectedIndex) Ui.Ref(row, Border.BackgroundProperty, Keys.AccentSubtle);
    row.MouseEnter += delegate { if (index != selectedIndex) Ui.Ref(row, Border.BackgroundProperty, Keys.Hover); };
    row.MouseLeave += delegate { if (index != selectedIndex) row.Background = Brushes.Transparent; };
    row.MouseLeftButtonUp += delegate { SelectIndex(index, true); Close(); };
    rows.Children.Add(row);
    rowViews.Add(row);
   }
   rowsDirty = false;
  }

  void UpdateRowSelection() {
   for (var i = 0; i < rowViews.Count; i++) {
    var row = rowViews[i];
    if (i == selectedIndex) Ui.Ref(row, Border.BackgroundProperty, Keys.AccentSubtle);
    else { row.ClearValue(Border.BackgroundProperty); row.Background = Brushes.Transparent; }
   }
  }

  public void Open() {
   if (popup.IsOpen) return;
   if (rowsDirty || rowViews.Count != items.Count) RebuildRows();
   var hasSelection = selectedIndex >= 0;
   var contentHeight = items.Count == 0 ? 42 : Math.Min(items.Count * RowPitch, MaxList);
   var listHeight = contentHeight + Pad * 2;
   var width = ActualWidth > 1 ? ActualWidth : 260;
   panel.Width = width;

   var window = Window.GetWindow(this);
   if (window != null) {
    try {
     var topLeft = TranslatePoint(new Point(0, 0), window);
     var bodyLeft = topLeft.X + ShadowInset;
     var bodyTop = topLeft.Y + ShadowInset;

     double bodyY;
     if (hasSelection) {
      var itemCenter = Pad + selectedIndex * RowPitch + RowHeight / 2;
      bodyY = topLeft.Y + ActualHeight / 2 - itemCenter;
     } else {
      bodyY = topLeft.Y + ActualHeight + Gap;
     }

     var maxBodyY = window.ActualHeight - listHeight - 12;
     var minBodyY = 12;
     if (bodyY > maxBodyY) {
      bodyY = Math.Max(minBodyY, topLeft.Y - listHeight - Gap);
     }
     if (bodyY < minBodyY) bodyY = minBodyY;

     popup.VerticalOffset = bodyY - ShadowInset - topLeft.Y;
     popup.HorizontalOffset = -ShadowInset;
    } catch (InvalidOperationException) { }
   }

   popup.IsOpen = true;
   SetChevron(true);
   AnimateOpen();
  }

  void AnimateOpen() {
   Ui.Fade(panel, 1, Tokens.Motion.Fast);
   var slide = new TranslateTransform(0, 0);
   panel.RenderTransform = slide;
   slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6, 0, TimeSpan.FromMilliseconds(Tokens.Motion.Normal)) { EasingFunction = Anim.EaseOut() });
   for (var i = 0; i < rowViews.Count && i < 10; i++) {
    Ui.EnterRow(rowViews[i], i);
   }
   if (selectedIndex >= 0) {
    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
     var target = selectedIndex * RowPitch + RowHeight / 2;
     scroll.ScrollToVerticalOffset(Math.Max(0, target - scroll.ViewportHeight / 2));
    }));
   }
  }

  /// <summary>箭头状态只由开合事件驱动，杜绝「箭头朝上但列表没展开」的错位观感。</summary>
  void SetChevron(bool open) {
   var target = open ? 180 : 0;
   chevronRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(Tokens.Motion.Normal)) { EasingFunction = Anim.EaseOut() });
  }

  public void Close() { if (popup.IsOpen) popup.IsOpen = false; }

  void OnClosed() {
   SetChevron(false);
   panel.Opacity = 0;
  }

  public void Shake() {
   var anim = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(460) };
   var frames = new double[] { 0, -8, 8, -5, 5, -2, 0 };
   var times = new int[] { 0, 60, 130, 200, 280, 350, 440 };
   for (var i = 0; i < frames.Length; i++) {
    anim.KeyFrames.Add(new LinearDoubleKeyFrame(frames[i], KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(times[i]))));
   }
   shake.BeginAnimation(TranslateTransform.XProperty, anim);
  }

  public void SetInvalid(bool value) {
   if (invalid == value) return;
   invalid = value;
   var target = value ? Ui.Color(Keys.Danger) : Colors.Transparent;
   errorBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(target, TimeSpan.FromMilliseconds(Tokens.Motion.Slow)));
  }
 }

 public sealed class DropdownItem {
  public string Label;
  public string Sub;
  public object Tag;
  public DropdownItem(string label, string sub, object tag) { Label = label; Sub = sub; Tag = tag; }
  public override string ToString() { return Label; }
 }

 /// <summary>主题开关：深色显示太阳（点击去浅色），浅色显示月亮。放在标题栏里，图标为浅色。</summary>
 public sealed class ThemeToggle : Button {
  readonly Canvas icon = new Canvas { Width = 18, Height = 18 };
  readonly Path sun;
  readonly Path moon;

  public ThemeToggle() {
   Style = Ui.Style(Ui.BtnIcon);
   Width = 28;
   Height = 28;
   ToolTip = "切换深色 / 浅色模式";

   var group = new GeometryGroup();
   group.Children.Add(new EllipseGeometry(new Point(10, 10), 3.6, 3.6));
   for (var i = 0; i < 8; i++) {
    var angle = i * Math.PI / 4;
    group.Children.Add(new LineGeometry(
     new Point(10 + Math.Cos(angle) * 6.2, 10 + Math.Sin(angle) * 6.2),
     new Point(10 + Math.Cos(angle) * 8.4, 10 + Math.Sin(angle) * 8.4)));
   }
   sun = new Path { Data = group, StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Stretch = Stretch.None };
   Ui.Ref(sun, Shape.StrokeProperty, Keys.TitleBarText);

   moon = new Path {
    Data = new CombinedGeometry(GeometryCombineMode.Exclude,
     new EllipseGeometry(new Point(10, 10), 5.9, 5.9),
     new EllipseGeometry(new Point(14.2, 7.6), 5.2, 5.2)),
    Stretch = Stretch.None
   };
   Ui.Ref(moon, Shape.FillProperty, Keys.TitleBarText);

   icon.Children.Add(sun);
   icon.Children.Add(moon);
   Content = icon;
  }

  public void Sync(bool animate) {
   var dark = ThemeManager.Current == AppTheme.Dark;
   sun.Visibility = dark ? Visibility.Visible : Visibility.Collapsed;
   moon.Visibility = dark ? Visibility.Collapsed : Visibility.Visible;
   sun.Opacity = dark ? 1 : 0;
   moon.Opacity = dark ? 0 : 1;
   if (!animate) return;
   var outgoing = dark ? moon : sun;
   var incoming = dark ? sun : moon;
   outgoing.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(Tokens.Motion.Fast)));
   incoming.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Tokens.Motion.Slow)) { BeginTime = TimeSpan.FromMilliseconds(90) });
  }
 }

 /// <summary>带弹跳反馈的单选：选中时圆点从 0.4 弹到 1，并带统一的按压缩放。</summary>
 public sealed class NxOption : RadioButton {
  public NxOption() {
   Style = Ui.Style(Ui.Opt);
   Ui.AttachPress(this);
   Ui.AttachBounce(this, "DotScale", 0.4);
  }
 }

 /// <summary>带弹跳反馈的复选：选中时勾勾整体从 0.6 弹到 1，并带统一的按压缩放。</summary>
 public sealed class NxCheck : CheckBox {
  public NxCheck() {
   Style = Ui.Style(Ui.Chk);
   Ui.AttachPress(this);
   Ui.AttachBounce(this, "CheckScale", 0.6);
  }
 }
}
