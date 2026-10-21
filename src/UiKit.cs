using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NexRestore {
 /// <summary>基础绘制与样式工具：圆角统一走 Border + ControlTemplate，保留矢量抗锯齿（不设置 EdgeMode.Aliased）。</summary>
 public static class Ui {
  public const string FontName = "Microsoft YaHei UI";
  public const string Flat = "NxFlat";
  public const string BtnGlass = "NxGlass";
  public const string BtnAccent = "NxAccent";
  public const string BtnGhost = "NxGhost";
  public const string BtnIcon = "NxIcon";
  public const string Nav = "NxNav";
  public const string Opt = "NxOption";
  public const string Chk = "NxCheck";
  public const string RowKey = "NxRow";

  static ResourceDictionary styles;

  public static void LoadStyles(ResourceDictionary target) {
   if (styles == null) styles = (ResourceDictionary)XamlReader.Parse(Styles);
   target.MergedDictionaries.Add(styles);
  }

  public static Style Style(string key) {
   return (Style)styles[key];
  }

  public static T Ref<T>(T element, DependencyProperty property, string key) where T : FrameworkElement {
   element.SetResourceReference(property, key);
   return element;
  }

  public static SolidColorBrush Brush(string key) {
   var app = Application.Current;
   var found = app != null ? app.TryFindResource(key) as SolidColorBrush : null;
   return found ?? new SolidColorBrush(Colors.White);
  }

  public static Color Color(string key) {
   return Brush(key).Color;
  }

  public static TextBlock Text(string value, double size, string colorKey) {
   var block = new TextBlock { Text = value, FontSize = size, TextWrapping = TextWrapping.NoWrap };
   Ref(block, TextBlock.ForegroundProperty, colorKey);
   return block;
  }

  public static TextBlock Text(string value, double size, string colorKey, FontWeight weight) {
   var block = Text(value, size, colorKey);
   block.FontWeight = weight;
   return block;
  }

  public static DropShadowEffect Shadow(double blur, double depth) {
   var effect = new DropShadowEffect {
    BlurRadius = blur,
    ShadowDepth = depth,
    Direction = 270,
    Color = Colors.Black,
    RenderingBias = RenderingBias.Performance
   };
   return ThemeManager.RegisterShadow(effect);
  }

  /// <summary>毛玻璃面板：半透明填充 + 1px 半透明描边 + 柔和投影 + 圆角。</summary>
  public static Border Glass(double radius, Thickness padding, bool strong) {
   var border = new Border {
    CornerRadius = new CornerRadius(radius),
    Padding = padding,
    BorderThickness = new Thickness(1),
    SnapsToDevicePixels = false,
    Effect = Shadow(24, 8)
   };
   Ref(border, Border.BackgroundProperty, strong ? Keys.GlassStrong : Keys.Glass);
   Ref(border, Border.BorderBrushProperty, Keys.Stroke);
   return border;
  }

  public static Border Glass(double radius, Thickness padding) {
   return Glass(radius, padding, false);
  }

  public static Button Button(string text, string styleKey, RoutedEventHandler click) {
   var button = new Button { Content = text, Style = Style(styleKey) };
   if (click != null) button.Click += click;
   return button;
  }

  public static Button Ghost(string text, RoutedEventHandler click) {
   var button = Button(text, BtnGhost, click);
   button.Padding = new Thickness(12, 6, 12, 6);
   button.FontSize = 12;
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
   element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)));
  }

  public const string Styles = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
 <Style x:Key='NxFlat' TargetType='Button'>
  <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='FontFamily' Value='Microsoft YaHei UI'/>
  <Setter Property='FontSize' Value='13'/>
  <Setter Property='Padding' Value='16,9'/>
  <Setter Property='BorderThickness' Value='0'/>
  <Setter Property='SnapsToDevicePixels' Value='False'/>
  <Setter Property='Template'>
   <Setter.Value>
    <ControlTemplate TargetType='Button'>
     <Grid RenderOptions.EdgeMode='Unspecified'>
      <Border x:Name='Base' CornerRadius='10' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'/>
      <Border x:Name='Glow' CornerRadius='10' Background='{DynamicResource Hover}' Opacity='0'/>
      <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='True'/>
     </Grid>
     <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'>
       <Trigger.EnterActions>
        <BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='Glow' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:0.16'/></Storyboard></BeginStoryboard>
       </Trigger.EnterActions>
       <Trigger.ExitActions>
        <BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='Glow' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:0.24'/></Storyboard></BeginStoryboard>
       </Trigger.ExitActions>
      </Trigger>
      <Trigger Property='IsPressed' Value='True'>
       <Setter TargetName='Glow' Property='Opacity' Value='1'/>
       <Setter Property='Opacity' Value='0.85'/>
      </Trigger>
      <Trigger Property='IsEnabled' Value='False'>
       <Setter Property='Opacity' Value='0.38'/>
       <Setter Property='Cursor' Value='Arrow'/>
      </Trigger>
     </ControlTemplate.Triggers>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>

 <Style x:Key='NxGlass' TargetType='Button' BasedOn='{StaticResource NxFlat}'>
  <Setter Property='Background' Value='{DynamicResource Glass}'/>
  <Setter Property='Foreground' Value='{DynamicResource Text}'/>
  <Setter Property='BorderBrush' Value='{DynamicResource Stroke}'/>
  <Setter Property='BorderThickness' Value='1'/>
 </Style>

 <Style x:Key='NxAccent' TargetType='Button' BasedOn='{StaticResource NxFlat}'>
  <Setter Property='Background' Value='{DynamicResource Accent}'/>
  <Setter Property='Foreground' Value='{DynamicResource AccentInk}'/>
  <Setter Property='FontWeight' Value='SemiBold'/>
 </Style>

 <Style x:Key='NxGhost' TargetType='Button' BasedOn='{StaticResource NxFlat}'>
  <Setter Property='Background' Value='Transparent'/>
  <Setter Property='Foreground' Value='{DynamicResource TextDim}'/>
 </Style>

 <Style x:Key='NxIcon' TargetType='Button' BasedOn='{StaticResource NxFlat}'>
  <Setter Property='Width' Value='36'/>
  <Setter Property='Height' Value='36'/>
  <Setter Property='Padding' Value='0'/>
  <Setter Property='Background' Value='Transparent'/>
  <Setter Property='Foreground' Value='{DynamicResource Text}'/>
  <Setter Property='Template'>
   <Setter.Value>
    <ControlTemplate TargetType='Button'>
     <Grid>
      <Border x:Name='Base' CornerRadius='10' Background='{TemplateBinding Background}'/>
      <Border x:Name='Glow' CornerRadius='10' Background='{DynamicResource Hover}' Opacity='0'/>
      <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
     </Grid>
     <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'>
       <Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='Glow' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:0.15'/></Storyboard></BeginStoryboard></Trigger.EnterActions>
       <Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='Glow' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:0.22'/></Storyboard></BeginStoryboard></Trigger.ExitActions>
      </Trigger>
      <Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='0.75'/></Trigger>
     </ControlTemplate.Triggers>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>

 <Style x:Key='NxNav' TargetType='RadioButton'>
  <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Foreground' Value='{DynamicResource TextDim}'/>
  <Setter Property='FontSize' Value='13'/>
  <Setter Property='Height' Value='40'/>
  <Setter Property='Margin' Value='0,2,0,2'/>
  <Setter Property='Template'>
   <Setter.Value>
    <ControlTemplate TargetType='RadioButton'>
     <Grid>
      <Border x:Name='Base' CornerRadius='10' Background='Transparent'/>
      <Border x:Name='Bar' Width='3' Height='18' CornerRadius='2' HorizontalAlignment='Left' Background='{DynamicResource Accent}' Opacity='0'/>
      <ContentPresenter Margin='16,0,12,0' VerticalAlignment='Center'/>
     </Grid>
     <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'>
       <Setter TargetName='Base' Property='Background' Value='{DynamicResource Hover}'/>
       <Setter Property='Foreground' Value='{DynamicResource Text}'/>
      </Trigger>
      <Trigger Property='IsChecked' Value='True'>
       <Setter TargetName='Bar' Property='Opacity' Value='1'/>
       <Setter TargetName='Base' Property='Background' Value='{DynamicResource GlassStrong}'/>
       <Setter Property='Foreground' Value='{DynamicResource Text}'/>
       <Setter Property='FontWeight' Value='SemiBold'/>
      </Trigger>
     </ControlTemplate.Triggers>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>

 <Style x:Key='NxOption' TargetType='RadioButton'>
  <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Margin' Value='0,0,0,8'/>
  <Setter Property='Template'>
   <Setter.Value>
    <ControlTemplate TargetType='RadioButton'>
     <Border x:Name='Base' CornerRadius='12' Background='{DynamicResource GlassWeak}' BorderBrush='{DynamicResource Stroke}' BorderThickness='1' Padding='14,11'>
      <Grid>
       <ContentPresenter VerticalAlignment='Center' Margin='0,0,30,0'/>
       <Border x:Name='Dot' Width='16' Height='16' CornerRadius='8' HorizontalAlignment='Right' VerticalAlignment='Center' BorderThickness='1.5' BorderBrush='{DynamicResource StrokeStrong}'>
        <Border x:Name='DotFill' Width='8' Height='8' CornerRadius='4' Background='{DynamicResource Accent}' Opacity='0'/>
       </Border>
      </Grid>
     </Border>
     <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'>
       <Setter TargetName='Base' Property='Background' Value='{DynamicResource Hover}'/>
      </Trigger>
      <Trigger Property='IsChecked' Value='True'>
       <Setter TargetName='Base' Property='Background' Value='{DynamicResource AccentSoft}'/>
       <Setter TargetName='Base' Property='BorderBrush' Value='{DynamicResource Accent}'/>
       <Setter TargetName='DotFill' Property='Opacity' Value='1'/>
       <Setter TargetName='Dot' Property='BorderBrush' Value='{DynamicResource Accent}'/>
      </Trigger>
     </ControlTemplate.Triggers>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>

 <Style x:Key='NxCheck' TargetType='CheckBox'>
  <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='VerticalAlignment' Value='Center'/>
  <Setter Property='Template'>
   <Setter.Value>
    <ControlTemplate TargetType='CheckBox'>
     <Grid Width='20' Height='20'>
      <Border x:Name='Box' CornerRadius='6' Background='{DynamicResource Input}' BorderBrush='{DynamicResource StrokeStrong}' BorderThickness='1'/>
      <Border x:Name='Fill' CornerRadius='6' Background='{DynamicResource Accent}' Opacity='0'/>
      <Path x:Name='Tick' Data='M 4.5 10.2 L 8.2 14 L 15.5 5.6' Stroke='{DynamicResource AccentInk}' StrokeThickness='2' StrokeStartLineCap='Round' StrokeEndLineCap='Round' Opacity='0'/>
     </Grid>
     <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
      <Trigger Property='IsChecked' Value='True'>
       <Setter TargetName='Fill' Property='Opacity' Value='1'/>
       <Setter TargetName='Tick' Property='Opacity' Value='1'/>
       <Setter TargetName='Box' Property='BorderBrush' Value='{DynamicResource Accent}'/>
      </Trigger>
     </ControlTemplate.Triggers>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>

 <Style x:Key='NxRow' TargetType='ListBoxItem'>
  <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
  <Setter Property='Padding' Value='12,10'/>
  <Setter Property='Margin' Value='0,0,0,6'/>
  <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
  <Setter Property='Template'>
   <Setter.Value>
    <ControlTemplate TargetType='ListBoxItem'>
     <Border x:Name='Base' CornerRadius='12' Background='Transparent' BorderBrush='Transparent' BorderThickness='1' Padding='{TemplateBinding Padding}'>
      <ContentPresenter/>
     </Border>
     <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Base' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
      <Trigger Property='IsSelected' Value='True'>
       <Setter TargetName='Base' Property='Background' Value='{DynamicResource GlassStrong}'/>
       <Setter TargetName='Base' Property='BorderBrush' Value='{DynamicResource StrokeStrong}'/>
      </Trigger>
     </ControlTemplate.Triggers>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>

 <Style TargetType='ScrollBar'>
  <Setter Property='Width' Value='8'/>
  <Setter Property='Background' Value='Transparent'/>
  <Setter Property='Template'>
   <Setter.Value>
    <ControlTemplate TargetType='ScrollBar'>
     <Grid Background='Transparent' Width='8'>
      <Track x:Name='PART_Track' IsDirectionReversed='True'>
       <Track.DecreaseRepeatButton>
        <RepeatButton Command='ScrollBar.PageUpCommand' Focusable='False' Opacity='0'>
         <RepeatButton.Template>
          <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
         </RepeatButton.Template>
        </RepeatButton>
       </Track.DecreaseRepeatButton>
       <Track.Thumb>
        <Thumb>
         <Thumb.Template>
          <ControlTemplate TargetType='Thumb'>
           <Border x:Name='ThumbBorder' CornerRadius='4' Background='{DynamicResource StrokeStrong}' Opacity='0.6'/>
           <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='ThumbBorder' Property='Opacity' Value='1'/></Trigger>
           </ControlTemplate.Triggers>
          </ControlTemplate>
         </Thumb.Template>
        </Thumb>
       </Track.Thumb>
       <Track.IncreaseRepeatButton>
        <RepeatButton Command='ScrollBar.PageDownCommand' Focusable='False' Opacity='0'>
         <RepeatButton.Template>
          <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
         </RepeatButton.Template>
        </RepeatButton>
       </Track.IncreaseRepeatButton>
      </Track>
     </Grid>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>

 <Style TargetType='ToolTip'>
  <Setter Property='Template'>
   <Setter.Value>
    <ControlTemplate TargetType='ToolTip'>
     <Border CornerRadius='8' Background='{DynamicResource GlassStrong}' BorderBrush='{DynamicResource Stroke}' BorderThickness='1' Padding='10,6'>
      <ContentPresenter/>
     </Border>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>
</ResourceDictionary>";
 }

 /// <summary>下拉选择框：展开时列表以当前选中项为中心对齐，选中后收回。</summary>
 public sealed class Dropdown : Grid {
  public const double RowHeight = 44;
  const double RowPitch = RowHeight + 2;
  const double Pad = 6;
  const double MaxList = 264;
  const double PopupMargin = 12;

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
  readonly ScrollViewer scroll;
  readonly StackPanel rows;

  List<DropdownItem> items = new List<DropdownItem>();
  int selectedIndex = -1;
  bool invalid;

  public Dropdown(string placeholder) {
   Placeholder = placeholder;
   Height = 50;
   RenderTransform = shake;
   RenderTransformOrigin = new Point(0.5, 0.5);

   shell = new Border {
    CornerRadius = new CornerRadius(12),
    BorderThickness = new Thickness(1),
    Padding = new Thickness(14, 0, 12, 0)
   };
   Ui.Ref(shell, Border.BackgroundProperty, Keys.Input);
   Ui.Ref(shell, Border.BorderBrushProperty, Keys.Stroke);

   errorRing = new Border {
    CornerRadius = new CornerRadius(12),
    BorderThickness = new Thickness(1.5),
    BorderBrush = errorBrush,
    IsHitTestVisible = false
   };

   title = Ui.Text(placeholder, 13.5, Keys.TextFaint);
   sub = Ui.Text("", 10.5, Keys.TextFaint);
   title.TextTrimming = TextTrimming.CharacterEllipsis;
   sub.TextTrimming = TextTrimming.CharacterEllipsis;

   var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
   lines.Children.Add(title);
   lines.Children.Add(sub);

   var chevron = new Path {
    Data = Geometry.Parse("M 0 0 L 5.5 6 L 11 0"),
    StrokeThickness = 1.7,
    StrokeStartLineCap = PenLineCap.Round,
    StrokeEndLineCap = PenLineCap.Round,
    StrokeLineJoin = PenLineJoin.Round,
    HorizontalAlignment = HorizontalAlignment.Center,
    VerticalAlignment = VerticalAlignment.Center,
    Margin = new Thickness(8, 3, 2, 0),
    RenderTransform = chevronRotate,
    RenderTransformOrigin = new Point(0.5, 0.5)
   };
   Ui.Ref(chevron, Shape.StrokeProperty, Keys.TextDim);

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
   popupShell = new Border {
    CornerRadius = new CornerRadius(14),
    Padding = new Thickness(Pad),
    BorderThickness = new Thickness(1),
    Child = scroll,
    Effect = Ui.Shadow(28, 8)
   };
   Ui.Ref(popupShell, Border.BackgroundProperty, Keys.Sheet);
   Ui.Ref(popupShell, Border.BorderBrushProperty, Keys.Stroke);

   // Popup 是独立窗口，阴影会被窗口边界裁掉，所以外面留 12px 余量。
   var shadowHost = new Grid { Margin = new Thickness(12) };
   shadowHost.Children.Add(popupShell);

   popup = new Popup {
    Child = shadowHost,
    StaysOpen = false,
    AllowsTransparency = true,
    Placement = PlacementMode.Relative,
    PlacementTarget = this
   };
   popup.Closed += delegate { OnClosed(); };

   MouseLeftButtonUp += delegate { if (!popup.IsOpen) Open(); };
  }

  public FrameworkElement PopupVisual { get { return popupShell; } }
  public string Placement { get { return "v=" + popup.VerticalOffset.ToString("0.0") + " h=" + popup.HorizontalOffset.ToString("0.0") + " shellW=" + popupShell.Width.ToString("0.0") + " boxW=" + ActualWidth.ToString("0.0") + " boxH=" + ActualHeight.ToString("0.0") + " popupH=" + popupShell.ActualHeight.ToString("0.0"); } }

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
   RebuildRows();
  }

  public void SelectTag(object tag, bool notify) {
   for (var i = 0; i < items.Count; i++) {
    if (Equals(items[i].Tag, tag)) { SelectIndex(i, notify); return; }
   }
  }

  public void SelectIndex(int index, bool notify) {
   if (index < 0 || index >= items.Count) return;
   selectedIndex = index;
   RefreshLabel();
   RebuildRows();
   if (notify && SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
  }

  void RefreshLabel() {
   var item = Selected;
   if (item == null) {
    title.Text = Placeholder;
    Ui.Ref(title, TextBlock.ForegroundProperty, Keys.TextFaint);
    sub.Text = "";
   } else {
    title.Text = item.Label;
    Ui.Ref(title, TextBlock.ForegroundProperty, Keys.Text);
    sub.Text = item.Sub ?? "";
   }
  }

  void RebuildRows() {
   rows.Children.Clear();
   if (items.Count == 0) {
    var emptyText = Ui.Text("暂无可选项", 12, Keys.TextFaint);
    emptyText.VerticalAlignment = VerticalAlignment.Center;
    var empty = new Border { Height = 46, Child = emptyText };
    rows.Children.Add(empty);
    return;
   }
   for (var i = 0; i < items.Count; i++) {
    var index = i;
    var caption = new TextBlock { Text = items[i].Label, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
    Ui.Ref(caption, TextBlock.ForegroundProperty, index == selectedIndex ? Keys.Text : Keys.TextDim);
    var hint = new TextBlock {
     Text = items[i].Sub ?? "",
     FontSize = 10.5,
     Margin = new Thickness(8, 2, 0, 0),
     VerticalAlignment = VerticalAlignment.Center,
     TextTrimming = TextTrimming.CharacterEllipsis,
     MaxWidth = 220
    };
    Ui.Ref(hint, TextBlock.ForegroundProperty, Keys.TextFaint);
    var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    line.Children.Add(caption);
    line.Children.Add(hint);

    var row = new Border {
     Height = RowHeight,
     CornerRadius = new CornerRadius(9),
     Padding = new Thickness(10, 0, 10, 0),
     Child = line,
     Cursor = Cursors.Hand,
     Margin = new Thickness(0, 1, 0, 1),
     Background = Brushes.Transparent
    };
    if (index == selectedIndex) Ui.Ref(row, Border.BackgroundProperty, Keys.AccentSoft);
    row.MouseEnter += delegate { if (index != selectedIndex) Ui.Ref(row, Border.BackgroundProperty, Keys.Hover); };
    row.MouseLeave += delegate { if (index != selectedIndex) row.Background = Brushes.Transparent; };
    row.MouseLeftButtonUp += delegate {
     SelectIndex(index, true);
     Close();
    };
    rows.Children.Add(row);
   }
  }

  /// <summary>展开：有选中项时让选中项中心对齐输入框中心；无选中项时贴在下方、不盖住输入框。</summary>
  public void Open() {
   if (popup.IsOpen) return;
   RebuildRows();
   var hasSelection = selectedIndex >= 0;
   var contentHeight = items.Count == 0 ? 46 : Math.Min(items.Count * RowPitch, MaxList);
   var listHeight = contentHeight + Pad * 2;
   var width = ActualWidth > 1 ? ActualWidth : 260;
   popupShell.Width = width;

   var window = Window.GetWindow(this);
   if (window != null) {
    try {
     var topLeft = TranslatePoint(new Point(0, 0), window);
     double top;
     if (hasSelection) {
      var itemCenter = Pad + selectedIndex * RowPitch + RowHeight / 2;
      top = topLeft.Y + ActualHeight / 2 - itemCenter;
     } else {
      top = topLeft.Y + ActualHeight + 6;
     }

     var maxTop = window.ActualHeight - listHeight - 10;
     if (top > maxTop) top = maxTop;
     if (!hasSelection && top < topLeft.Y + ActualHeight + 2) top = topLeft.Y - listHeight - 6;
     if (top < 10) top = 10;

     popup.VerticalOffset = top - topLeft.Y - PopupMargin;
     popup.HorizontalOffset = -PopupMargin;
    } catch (InvalidOperationException) { }
   }

   popup.IsOpen = true;
   chevronRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(180, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
   popupShell.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
   var slide = new TranslateTransform(0, 0);
   popupShell.RenderTransform = slide;
   slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

   if (selectedIndex >= 0) {
    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
     var target = selectedIndex * RowPitch + RowHeight / 2;
     scroll.ScrollToVerticalOffset(Math.Max(0, target - scroll.ViewportHeight / 2));
    }));
   }
  }

  public void Close() {
   if (popup.IsOpen) popup.IsOpen = false;
  }

  void OnClosed() {
   chevronRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
  }

  public void Shake() {
   var anim = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(460) };
   var frames = new double[] { 0, -9, 9, -6, 6, -3, 0 };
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
   var anim = new ColorAnimation(target, TimeSpan.FromMilliseconds(240));
   errorBrush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
  }
 }

 public sealed class DropdownItem {
  public string Label;
  public string Sub;
  public object Tag;
  public DropdownItem(string label, string sub, object tag) { Label = label; Sub = sub; Tag = tag; }
  public override string ToString() { return Label; }
 }

 /// <summary>主题开关：深色显示太阳（点击去浅色），浅色显示月亮。图标绕自身中心旋转。</summary>
 public sealed class ThemeToggle : Button {
  readonly Canvas icon = new Canvas { Width = 22, Height = 22 };
  readonly Path sun;
  readonly Path moon;

  public ThemeToggle() {
   Style = Ui.Style(Ui.BtnIcon);
   Width = 36;
   Height = 36;
   ToolTip = "切换深色 / 浅色模式";

   var group = new GeometryGroup();
   group.Children.Add(new EllipseGeometry(new Point(11, 11), 4.1, 4.1));
   for (var i = 0; i < 8; i++) {
    var angle = i * Math.PI / 4;
    group.Children.Add(new LineGeometry(
     new Point(11 + Math.Cos(angle) * 6.9, 11 + Math.Sin(angle) * 6.9),
     new Point(11 + Math.Cos(angle) * 9.4, 11 + Math.Sin(angle) * 9.4)));
   }
   sun = new Path {
    Data = group,
    StrokeThickness = 1.7,
    StrokeStartLineCap = PenLineCap.Round,
    StrokeEndLineCap = PenLineCap.Round,
    Stretch = Stretch.None
   };
   Ui.Ref(sun, Shape.StrokeProperty, Keys.Text);

   moon = new Path {
    Data = new CombinedGeometry(
     GeometryCombineMode.Exclude,
     new EllipseGeometry(new Point(11, 11), 6.5, 6.5),
     new EllipseGeometry(new Point(15.6, 8.2), 5.7, 5.7)),
    Stretch = Stretch.None
   };
   Ui.Ref(moon, Shape.FillProperty, Keys.Text);

   // Canvas 里几何按自身坐标摆放，图标才会在按钮里居中。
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
   outgoing.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(130)));
   incoming.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)) { BeginTime = TimeSpan.FromMilliseconds(90) });
  }
 }
}
