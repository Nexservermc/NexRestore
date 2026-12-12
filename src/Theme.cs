using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace NexRestore {
 public enum AppTheme { Dark, Light }

 // ────────────────────────────────────────────────────────────────────────────
 // Layer 1 · Primitive tokens
 // 尺寸尺度对齐 PCL：按钮 / 输入框 3px 圆角，卡片 5px 圆角，正文 13px，
 // 卡片标题 13px 加粗并内缩 15px。控件代码只引用这一层或语义层。
 // ────────────────────────────────────────────────────────────────────────────
 public static class Tokens {
  public static class Space {
   public const double Xs = 4;
   public const double Sm = 8;
   public const double Md = 12;
   public const double Lg = 16;
   public const double Xl = 20;
   public const double Xxl = 24;
   public const double Huge = 32;
  }

  public static class Radius {
   public const double Sm = 3;   // 按钮 / 输入框 / 标签
   public const double Md = 4;   // 列表行 / 标签页
   public const double Lg = 5;   // 卡片
   public const double Xl = 8;   // 弹窗
   public const double Pill = 999;
  }

  public static class Type {
   public const double Micro = 10;
   public const double Caption = 11;
   public const double Small = 12;
   public const double Body = 13;
   public const double Lead = 14;
   public const double Title = 15;
   public const double H2 = 20;
   public const double H1 = 24;
  }

  public static class Motion {
   public const int Instant = 0;
   public const int Fast = 130;
   public const int Normal = 200;
   public const int Slow = 300;
   public const int Reveal = 640;
  }

  /// <summary>PCL 的固定尺寸：标题栏 48，左栏最小宽度，卡片标题区 34。</summary>
  public static class Size {
   public const double TitleBar = 48;
   public const double CardHead = 34;
   public const double Row = 56;
   public const double Control = 40;
  }

  public const string Font = "Microsoft YaHei UI";

  public static readonly Thickness PadSm = new Thickness(Space.Sm);
  public static readonly Thickness PadMd = new Thickness(Space.Md);
  public static readonly Thickness PadLg = new Thickness(Space.Lg);

  public static CornerRadius R(double value) { return new CornerRadius(value); }
  public static Thickness T(double h, double v) { return new Thickness(h, v, h, v); }
  public static Thickness T(double all) { return new Thickness(all); }
 }

 /// <summary>
 /// 动画执行层。统一读取系统「窗口内的控件和元素动画」开关：
 /// 用户关掉动画时全部走瞬时值，既是无障碍要求，也省掉无谓的渲染。
 /// </summary>
 public static class Anim {
  public static bool Reduced {
   get {
    try { return !SystemParameters.ClientAreaAnimation; }
    catch (Exception) { return false; }
   }
  }

  public static int Ms(int value) { return Reduced ? 0 : value; }
  public static TimeSpan Span(int milliseconds) { return TimeSpan.FromMilliseconds(Ms(milliseconds)); }

  public static CubicEase EaseOut() { return new CubicEase { EasingMode = EasingMode.EaseOut }; }
  public static CubicEase EaseIn() { return new CubicEase { EasingMode = EasingMode.EaseIn }; }
  public static CubicEase EaseInOut() { return new CubicEase { EasingMode = EasingMode.EaseInOut }; }

  /// <summary>入场：淡入 + 轻微上移。结束后清除动画锁，避免 HoldEnd 把 Opacity 卡住。</summary>
  public static void Enter(FrameworkElement element, int delay, int milliseconds, double fromY) {
   if (element == null) return;
   if (Reduced) { element.Opacity = 1; return; }
   element.Opacity = 0;
   var transform = new TranslateTransform(0, fromY);
   element.RenderTransform = transform;
   var start = TimeSpan.FromMilliseconds(delay);
   var fade = new DoubleAnimation(0, 1, Span(milliseconds)) { BeginTime = start, EasingFunction = EaseOut() };
   fade.Completed += delegate {
    element.BeginAnimation(UIElement.OpacityProperty, null);
    element.Opacity = 1;
   };
   element.BeginAnimation(UIElement.OpacityProperty, fade);
   var slide = new DoubleAnimation(fromY, 0, Span(milliseconds)) { BeginTime = start, EasingFunction = EaseOut() };
   slide.Completed += delegate {
    transform.BeginAnimation(TranslateTransform.YProperty, null);
    transform.Y = 0;
   };
   transform.BeginAnimation(TranslateTransform.YProperty, slide);
  }

  /// <summary>按压缩放：统一在按钮工厂里挂，不影响布局。</summary>
  public static void ScaleTo(ScaleTransform transform, double value, int milliseconds) {
   if (transform == null) return;
   if (Reduced || milliseconds <= 0) {
    transform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
    transform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
    transform.ScaleX = value;
    transform.ScaleY = value;
    return;
   }
   transform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(value, Span(milliseconds)) { EasingFunction = EaseOut() });
   transform.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(value, Span(milliseconds)) { EasingFunction = EaseOut() });
  }

  static DoubleAnimationUsingKeyFrames SpringAnimation(double from, double peak, double settle, int milliseconds) {
   var animation = new DoubleAnimationUsingKeyFrames();
   animation.KeyFrames.Add(new EasingDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
   animation.KeyFrames.Add(new EasingDoubleKeyFrame(peak, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(milliseconds * 0.45))) {
    EasingFunction = new BackEase { Amplitude = 0.7, EasingMode = EasingMode.EaseOut }
   });
   animation.KeyFrames.Add(new EasingDoubleKeyFrame(settle, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(milliseconds))) {
    EasingFunction = new ElasticEase { Oscillations = 1, Springiness = 7, EasingMode = EasingMode.EaseOut }
   });
   return animation;
  }

  /// <summary>弹性反馈：先冲到 peak（BackEase 过冲），再用 ElasticEase 落回 settle。</summary>
  public static void Spring(ScaleTransform transform, double peak, double settle, int milliseconds) {
   if (transform == null) return;
   if (Reduced || milliseconds <= 0) {
    transform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
    transform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
    transform.ScaleX = settle;
    transform.ScaleY = settle;
    return;
   }
   var from = transform.ScaleX;
   transform.BeginAnimation(ScaleTransform.ScaleXProperty, SpringAnimation(from, peak, settle, milliseconds));
   transform.BeginAnimation(ScaleTransform.ScaleYProperty, SpringAnimation(from, peak, settle, milliseconds));
  }
 }

 // ────────────────────────────────────────────────────────────────────────────
 // Layer 2 · Semantic tokens（资源键）
 // 深色（默认，黑灰）/ 浅色各一张表；旧键保留为别名，避免视觉层出现断链。
 // ────────────────────────────────────────────────────────────────────────────
 public static class Keys {
  public const string Backdrop = "Backdrop";
  public const string Sidebar = "Sidebar";

  public const string Surface = "Surface";
  public const string SurfaceRaised = "SurfaceRaised";
  public const string SurfaceInput = "SurfaceInput";
  public const string Border = "Border";
  public const string BorderStrong = "BorderStrong";

  public const string Text = "Text";
  public const string TextMuted = "TextMuted";
  public const string TextFaint = "TextFaint";

  /// <summary>主题色：中性石墨灰。用于勾选、进度、选中描边等强调细节。</summary>
  public const string Accent = "Accent";
  public const string AccentHover = "AccentHover";
  public const string AccentPressed = "AccentPressed";
  public const string AccentSubtle = "AccentSubtle";
  public const string AccentInk = "AccentInk";

  /// <summary>主按钮：黑灰主题里由对比度最高的「近黑 / 近白」承担，一眼看到主操作。</summary>
  public const string Primary = "Primary";
  public const string PrimaryHover = "PrimaryHover";
  public const string PrimaryPressed = "PrimaryPressed";
  public const string PrimaryInk = "PrimaryInk";

  public const string Danger = "Danger";
  public const string DangerSubtle = "DangerSubtle";
  public const string Success = "Success";

  public const string Hover = "Hover";
  public const string Pressed = "Pressed";
  public const string Track = "Track";
  /// <summary>进度条填充：主题内定义的渐变笔刷，深色/浅色各一套。</summary>
  public const string ProgressFill = "ProgressFill";
  public const string Scrim = "Scrim";
  public const string Sheet = "Sheet";

  public const string TitleBar = "TitleBar";
  public const string TitleBarText = "TitleBarText";
  public const string TitleBarTextDim = "TitleBarTextDim";
  public const string TitleBarHover = "TitleBarHover";

  // 兼容别名：旧代码里的键名仍然可用，值指向新的语义键。
  public const string Glass = Surface;
  public const string GlassStrong = SurfaceRaised;
  public const string GlassWeak = Surface;
  public const string Stroke = Border;
  public const string StrokeStrong = BorderStrong;
  public const string TextDim = TextMuted;
  public const string Input = SurfaceInput;
  public const string AccentSoft = AccentSubtle;
 }

 public sealed class Palette {
  public readonly Dictionary<string, Brush> Map = new Dictionary<string, Brush>();
  public double WashOpacity = 1.0;

  public Palette Add(string key, Brush brush) { Map[key] = brush; return this; }
  public Palette Add(string key, string color) { Map[key] = Paint.Solid(color); return this; }
 }

 public static class Paint {
  public static Color Hex(string value) {
   return (Color)ColorConverter.ConvertFromString(value);
  }

  public static SolidColorBrush Solid(string value) {
   var brush = new SolidColorBrush(Hex(value));
   brush.Freeze();
   return brush;
  }

  public static LinearGradientBrush Vertical(params string[] stops) {
   return Gradient(new Point(0.5, 0), new Point(0.5, 1), stops);
  }

  public static LinearGradientBrush Horizontal(params string[] stops) {
   return Gradient(new Point(0, 0.5), new Point(1, 0.5), stops);
  }

  static LinearGradientBrush Gradient(Point start, Point end, string[] stops) {
   var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
   for (var i = 0; i < stops.Length; i++) {
    var offset = stops.Length == 1 ? 0 : (double)i / (stops.Length - 1);
    brush.GradientStops.Add(new GradientStop(Hex(stops[i]), offset));
   }
   brush.Freeze();
   return brush;
  }
 }

 public static class ThemeManager {
  public static AppTheme Current = AppTheme.Dark;
  static ResourceDictionary host;

  // 深色（默认）：黑灰。分层用明度差而不是毛玻璃，文字对比度均 ≥ 4.5:1。
  public static readonly Palette Dark = new Palette()
   .Add(Keys.Backdrop, Paint.Vertical("#1B1E23", "#171A1E", "#131518"))
   .Add(Keys.Sidebar, "#191C20")
   .Add(Keys.Surface, "#1F2227")
   .Add(Keys.SurfaceRaised, "#262A30")
   .Add(Keys.SurfaceInput, "#1A1D21")
   .Add(Keys.Border, "#2C3037")
   .Add(Keys.BorderStrong, "#3E444C")
   .Add(Keys.Text, "#EDEFF3")
   .Add(Keys.TextMuted, "#9DA4AE")
   .Add(Keys.TextFaint, "#787F89")
   .Add(Keys.Accent, "#8A929E")
   .Add(Keys.AccentHover, "#A5ADB9")
   .Add(Keys.AccentPressed, "#737B87")
   .Add(Keys.AccentSubtle, "#268A929E")
   .Add(Keys.AccentInk, "#FFFFFF")
   .Add(Keys.Primary, "#E8EBEF")
   .Add(Keys.PrimaryHover, "#FFFFFF")
   .Add(Keys.PrimaryPressed, "#C9CFD6")
   .Add(Keys.PrimaryInk, "#16181C")
   .Add(Keys.Danger, "#E07A7A")
   .Add(Keys.DangerSubtle, "#26E07A7A")
   .Add(Keys.Success, "#6BC08C")
   .Add(Keys.Hover, "#14FFFFFF")
   .Add(Keys.Pressed, "#22FFFFFF")
   .Add(Keys.Track, "#2A2E34")
   .Add(Keys.ProgressFill, Paint.Horizontal("#5F6876", "#8A929E", "#D6DCE4"))
   .Add(Keys.Scrim, "#B3000000")
   .Add(Keys.Sheet, "#212429")
   .Add(Keys.TitleBar, Paint.Horizontal("#3A4048", "#2A2E34", "#23272C"))
   .Add(Keys.TitleBarText, "#F5F7F9")
   .Add(Keys.TitleBarTextDim, "#C3C9D1")
   .Add(Keys.TitleBarHover, "#1FFFFFFF");

  // 浅色：白卡 + 石墨主题色。主按钮转为近黑，保持「黑灰」的观感。
  public static readonly Palette Light = new Palette()
   .Add(Keys.Backdrop, Paint.Vertical("#F3F4F6", "#EDEFF2", "#E7EAEE"))
   .Add(Keys.Sidebar, "#F7F8FA")
   .Add(Keys.Surface, "#FFFFFF")
   .Add(Keys.SurfaceRaised, "#F6F7F9")
   .Add(Keys.SurfaceInput, "#F3F4F6")
   .Add(Keys.Border, "#E2E5E9")
   .Add(Keys.BorderStrong, "#C6CBD2")
   .Add(Keys.Text, "#1B1E23")
   .Add(Keys.TextMuted, "#5B636D")
   .Add(Keys.TextFaint, "#858D97")
   .Add(Keys.Accent, "#4A515B")
   .Add(Keys.AccentHover, "#5D646F")
   .Add(Keys.AccentPressed, "#383E47")
   .Add(Keys.AccentSubtle, "#1F4A515B")
   .Add(Keys.AccentInk, "#FFFFFF")
   .Add(Keys.Primary, "#1F2329")
   .Add(Keys.PrimaryHover, "#2E343B")
   .Add(Keys.PrimaryPressed, "#14171B")
   .Add(Keys.PrimaryInk, "#FFFFFF")
   .Add(Keys.Danger, "#C0392B")
   .Add(Keys.DangerSubtle, "#1AC0392B")
   .Add(Keys.Success, "#2E7D4F")
   .Add(Keys.Hover, "#0F000000")
   .Add(Keys.Pressed, "#1A000000")
   .Add(Keys.Track, "#E3E6EA")
   .Add(Keys.ProgressFill, Paint.Horizontal("#2A2F36", "#4A515B", "#7E8792"))
   .Add(Keys.Scrim, "#66000000")
   .Add(Keys.Sheet, "#FFFFFF")
   .Add(Keys.TitleBar, Paint.Horizontal("#4A515B", "#3B414A", "#33383F"))
   .Add(Keys.TitleBarText, "#F7F8FA")
   .Add(Keys.TitleBarTextDim, "#CDD2D8")
   .Add(Keys.TitleBarHover, "#24FFFFFF");

  public static Palette Active { get { return Current == AppTheme.Dark ? Dark : Light; } }

  public static void Bind(ResourceDictionary resources) {
   host = resources;
   foreach (var pair in Active.Map) resources[pair.Key] = pair.Value;
  }

  public static void Switch(AppTheme theme) {
   Current = theme;
   if (host == null) return;
   foreach (var pair in Active.Map) host[pair.Key] = pair.Value;
   if (ThemeChanged != null) ThemeChanged();
  }

  public static event Action ThemeChanged;
 }

 /// <summary>主题圆形扩散切换。快照按 1:1 DIP 渲染，避免高 DPI 下分配整屏位图。</summary>
 public static class Reveal {
  public static bool Busy { get; private set; }

  public static void Play(FrameworkElement snapshotHost, Panel overlayLayer, FrameworkElement origin, bool reverse, Action applyTheme) {
   if (Busy || snapshotHost == null || overlayLayer == null) { if (applyTheme != null) applyTheme(); return; }
   var width = (int)Math.Ceiling(snapshotHost.ActualWidth);
   var height = (int)Math.Ceiling(snapshotHost.ActualHeight);
   if (width <= 0 || height <= 0) { if (applyTheme != null) applyTheme(); return; }

   BitmapSource shot;
   try {
    var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
    bitmap.Render(snapshotHost);
    bitmap.Freeze();
    shot = bitmap;
   } catch (Exception) {
    if (applyTheme != null) applyTheme();
    return;
   }

   Busy = true;
   var center = new Point(width / 2.0, height / 2.0);
   if (origin != null) {
    try { center = origin.TranslatePoint(new Point(origin.ActualWidth / 2, origin.ActualHeight / 2), snapshotHost); }
    catch (InvalidOperationException) { }
   }
   var radius = Math.Sqrt(Math.Pow(Math.Max(center.X, width - center.X), 2) + Math.Pow(Math.Max(center.Y, height - center.Y), 2)) + 4;

   if (applyTheme != null) applyTheme();

   var image = new Image {
    Source = shot,
    Width = width,
    Height = height,
    Stretch = Stretch.Fill,
    IsHitTestVisible = false,
    SnapsToDevicePixels = true
   };
   RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.LowQuality);

   var hole = new EllipseGeometry(center, reverse ? radius : 0.4, reverse ? radius : 0.4);
   if (reverse) {
    image.Clip = hole;
   } else {
    var outer = new RectangleGeometry(new Rect(0, 0, width, height));
    image.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, outer, hole);
   }

   overlayLayer.Children.Add(image);
   overlayLayer.Visibility = Visibility.Visible;

   var animate = new DoubleAnimation {
    From = reverse ? radius : 0.4,
    To = reverse ? 0.4 : radius,
    Duration = TimeSpan.FromMilliseconds(reverse ? Tokens.Motion.Slow * 2 : Tokens.Motion.Reveal),
    EasingFunction = new CircleEase { EasingMode = EasingMode.EaseInOut }
   };
   animate.Completed += delegate {
    overlayLayer.Children.Remove(image);
    if (overlayLayer.Children.Count == 0) overlayLayer.Visibility = Visibility.Collapsed;
    Busy = false;
   };
   hole.BeginAnimation(EllipseGeometry.RadiusXProperty, animate);
   hole.BeginAnimation(EllipseGeometry.RadiusYProperty, animate.Clone());
  }
 }
}
