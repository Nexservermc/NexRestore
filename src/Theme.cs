using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace NexRestore {
 public enum AppTheme { Dark, Light }

 /// <summary>主题资源键。界面统一用 SetResourceReference 引用，切换主题时实时生效。</summary>
 public static class Keys {
  public const string Backdrop = "Backdrop";
  public const string Glass = "Glass";
  public const string GlassStrong = "GlassStrong";
  public const string GlassWeak = "GlassWeak";
  public const string Stroke = "Stroke";
  public const string StrokeStrong = "StrokeStrong";
  public const string Text = "Text";
  public const string TextDim = "TextDim";
  public const string TextFaint = "TextFaint";
  public const string Accent = "Accent";
  public const string AccentSoft = "AccentSoft";
  public const string AccentInk = "AccentInk";
  public const string Input = "Input";
  public const string Hover = "Hover";
  public const string Danger = "Danger";
  public const string Track = "Track";
  public const string Scrim = "Scrim";
  public const string Sheet = "Sheet";
 }

 public sealed class Palette {
  public readonly Dictionary<string, Brush> Map = new Dictionary<string, Brush>();
  public Color ShadowColor = Colors.Black;
  public double ShadowOpacity = 0.45;
  public double BlurRadius = 18;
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
   var brush = new LinearGradientBrush {
    StartPoint = new Point(0.5, 0),
    EndPoint = new Point(0.5, 1)
   };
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
  static readonly List<ShadowHook> shadows = new List<ShadowHook>();

  sealed class ShadowHook { public DropShadowEffect Effect; public double Dark; public double Light; }

  public static readonly Palette Dark = new Palette()
   .Add(Keys.Backdrop, Paint.Vertical("#8C0A0D13", "#B60A0C11", "#D206080C"))
   .Add(Keys.Glass, "#1AFFFFFF")
   .Add(Keys.GlassStrong, "#26FFFFFF")
   .Add(Keys.GlassWeak, "#0DFFFFFF")
   .Add(Keys.Stroke, "#2EFFFFFF")
   .Add(Keys.StrokeStrong, "#52FFFFFF")
   .Add(Keys.Text, "#F5F7FB")
   .Add(Keys.TextDim, "#ADB6C4")
   .Add(Keys.TextFaint, "#7B8492")
   .Add(Keys.Accent, "#5B8DFF")
   .Add(Keys.AccentSoft, "#3D6FA8FF")
   .Add(Keys.AccentInk, "#FFFFFF")
   .Add(Keys.Input, "#14FFFFFF")
   .Add(Keys.Hover, "#1FFFFFFF")
   .Add(Keys.Danger, "#FF7B7B")
   .Add(Keys.Track, "#1FFFFFFF")
   .Add(Keys.Scrim, "#A6000000")
   .Add(Keys.Sheet, "#EC0D1016");

  public static readonly Palette Light = new Palette()
   .Add(Keys.Backdrop, Paint.Vertical("#4DFBFCFE", "#66F4F7FB", "#80EFF3F9"))
   .Add(Keys.Glass, "#8CFFFFFF")
   .Add(Keys.GlassStrong, "#B8FFFFFF")
   .Add(Keys.GlassWeak, "#5CFFFFFF")
   .Add(Keys.Stroke, "#CCFFFFFF")
   .Add(Keys.StrokeStrong, "#F2FFFFFF")
   .Add(Keys.Text, "#10141A")
   .Add(Keys.TextDim, "#4E5867")
   .Add(Keys.TextFaint, "#7C8798")
   .Add(Keys.Accent, "#2F6BFF")
   .Add(Keys.AccentSoft, "#292F6BFF")
   .Add(Keys.AccentInk, "#FFFFFF")
   .Add(Keys.Input, "#80FFFFFF")
   .Add(Keys.Hover, "#4DFFFFFF")
   .Add(Keys.Danger, "#D64545")
   .Add(Keys.Track, "#26000000")
   .Add(Keys.Scrim, "#66000000")
   .Add(Keys.Sheet, "#F7FCFCFF");

  static ThemeManager() {
   Dark.ShadowOpacity = 0.5;
   Dark.BlurRadius = 16;
   Light.ShadowOpacity = 0.14;
   Light.BlurRadius = 30;
  }

  public static Palette Active { get { return Current == AppTheme.Dark ? Dark : Light; } }

  public static void Bind(ResourceDictionary resources) {
   host = resources;
   foreach (var pair in Active.Map) resources[pair.Key] = pair.Value;
  }

  public static void Switch(AppTheme theme) {
   Current = theme;
   if (host == null) return;
   foreach (var pair in Active.Map) host[pair.Key] = pair.Value;
   foreach (var hook in shadows) hook.Effect.Opacity = theme == AppTheme.Dark ? hook.Dark : hook.Light;
   if (ThemeChanged != null) ThemeChanged();
  }

  public static event Action ThemeChanged;

  public static DropShadowEffect RegisterShadow(DropShadowEffect effect, double darkOpacity, double lightOpacity) {
   shadows.Add(new ShadowHook { Effect = effect, Dark = darkOpacity, Light = lightOpacity });
   effect.Opacity = Current == AppTheme.Dark ? darkOpacity : lightOpacity;
   return effect;
  }

  public static DropShadowEffect RegisterShadow(DropShadowEffect effect) {
   return RegisterShadow(effect, Active.ShadowOpacity, Current == AppTheme.Dark ? Light.ShadowOpacity : Dark.ShadowOpacity);
  }
 }

 /// <summary>主题圆形扩散切换：先快照旧界面，切换主题后用动画圆孔把旧快照裁掉。</summary>
 public static class Reveal {
  public static bool Busy { get; private set; }

  public static void Play(FrameworkElement snapshotHost, Panel overlayLayer, FrameworkElement origin, bool reverse, Action applyTheme) {
   if (Busy || snapshotHost == null || overlayLayer == null) { if (applyTheme != null) applyTheme(); return; }
   var width = (int)Math.Ceiling(snapshotHost.ActualWidth);
   var height = (int)Math.Ceiling(snapshotHost.ActualHeight);
   if (width <= 0 || height <= 0) { if (applyTheme != null) applyTheme(); return; }

   var dpi = VisualTreeHelper.GetDpi(snapshotHost);
   BitmapSource shot;
   try {
    var bitmap = new RenderTargetBitmap((int)Math.Round(width * dpi.DpiScaleX), (int)Math.Round(height * dpi.DpiScaleY),
     96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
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
    IsHitTestVisible = true,
    SnapsToDevicePixels = true
   };
   RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
   RenderOptions.SetEdgeMode(image, EdgeMode.Aliased);

   // 正向往外扩散：旧界面快照被“挖孔”，新主题从开关位置圆形铺满；
   // 反向原路收回：旧界面快照被裁成圆形并向开关收缩，新主题从四周露出。
   var hole = new EllipseGeometry(center, reverse ? radius : 0.4, reverse ? radius : 0.4);
   if (reverse) {
    image.Clip = hole;
   } else {
    var outer = new RectangleGeometry(new Rect(0, 0, width, height));
    image.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, outer, hole);
   }

   overlayLayer.Children.Add(image);
   overlayLayer.Visibility = Visibility.Visible;

   var ease = new CircleEase { EasingMode = EasingMode.EaseInOut };
   var animate = new DoubleAnimation {
    From = reverse ? radius : 0.4,
    To = reverse ? 0.4 : radius,
    Duration = TimeSpan.FromMilliseconds(reverse ? 560 : 660),
    EasingFunction = ease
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
