using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using IOPath = System.IO.Path;
using ShapePath = System.Windows.Shapes.Path;

namespace NexRestore {
 /// <summary>
 /// 主窗口。布局沿用 PCL：渐变标题栏内嵌标签页 + 左栏列表 + 右侧卡片区。
 /// </summary>
 public sealed class MainWindow : Window {
  readonly ObservableCollection<LauncherEntry> entries = new ObservableCollection<LauncherEntry>();
  readonly Dictionary<string, LauncherEntry> byPath = new Dictionary<string, LauncherEntry>(StringComparer.OrdinalIgnoreCase);
  readonly Grid contentHost = new Grid();
  readonly Grid overlayLayer = new Grid();

  readonly ScanBar scanBar = new ScanBar();
  readonly BottomSheet sheet = new BottomSheet();
  readonly OnceTimer autoHide = new OnceTimer();
  readonly OnceTimer hideScanPage = new OnceTimer();
  readonly OnceTimer clearHint = new OnceTimer();

  ThemeToggle themeToggle;
  RadioButton navRestore;
  RadioButton navAbout;
  Grid restorePage;
  Grid aboutPage;
  Dropdown mainDropdown;
  ListBox list;
  TextBlock countText;
  TextBlock emptyHint;
  TextBlock statusText;
  Button btnSelectAll;
  Button btnEnable;
  Button btnRestore;
  Button btnInspect;
  Button btnLaunch;
  Button btnAdd;
  Button btnQuick;
  Button btnFolder;
  Button btnStop;

  CancellationTokenSource scanCancellation;
  Stopwatch scanClock;
  DispatcherTimer scanTimer;
  bool scanning;
  bool busy;
  bool refreshPending;
  int visited;
  int scanTotal;

  // 弹窗步骤状态
  Dropdown sheetDropdown;
  TextBlock sheetHint;
  TextBlock runStatus;
  ScaleTransform runScale;
  Button runClose;
  string sheetTargetPath;
  LauncherOperation sheetOperation = LauncherOperation.Enable;

  bool aspectLock;
  int lastRegionWidth;
  int lastRegionHeight;
  int lastAnimatedCount = -1;

  public MainWindow(string selected) : this(selected, LauncherDiscovery.AutomaticRoots()) { }

  public MainWindow(string selected, IEnumerable<string> startupRoots) {
   Title = "NexRestore " + AppVersion.Name;
   // 默认收小到贴近 PCL 的窗口尺度，仍保持 16:9 锁定。
   Width = 960;
   Height = 540;
   MinWidth = 800;
   MinHeight = 450;
   WindowStartupLocation = WindowStartupLocation.CenterScreen;
   WindowStyle = WindowStyle.None;
   Background = Brushes.Black;
   FontFamily = new FontFamily(Ui.FontName);
   FontSize = Tokens.Type.Body;
   SetResourceReference(ForegroundProperty, Keys.Text);
   UseLayoutRounding = true;
   TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
   TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

   var chrome = new System.Windows.Shell.WindowChrome {
    CaptionHeight = 0,
    ResizeBorderThickness = new Thickness(6),
    GlassFrameThickness = new Thickness(0),
    CornerRadius = new CornerRadius(0),
    UseAeroCaptionButtons = false
   };
   System.Windows.Shell.WindowChrome.SetWindowChrome(this, chrome);

   Icon = Branding.Image("Logo.png");
   BuildUi();

   SizeChanged += delegate { EnforceAspect(); };
   Loaded += async delegate {
    EnforceAspect();
    await Scan(startupRoots, true);
   };
   Closed += delegate { if (scanCancellation != null) scanCancellation.Cancel(); };

   AllowDrop = true;
   PreviewDragOver += delegate(object s, DragEventArgs e) {
    e.Effects = !busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
    e.Handled = true;
   };
   Drop += async delegate(object s, DragEventArgs e) {
    if (busy) return;
    var files = e.Data.GetData(DataFormats.FileDrop) as string[];
    if (files == null) return;
    AddFiles(files.Where(File.Exists));
    var folders = files.Where(Directory.Exists).ToArray();
    if (folders.Length > 0) await Scan(folders, false);
   };

   if (!string.IsNullOrWhiteSpace(selected) && File.Exists(selected)) AddFiles(new[] { selected });
  }

  [DllImport("gdi32.dll")]
  static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);

  [DllImport("user32.dll")]
  static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);

  void UpdateWindowRegion() {
   var handle = new WindowInteropHelper(this).Handle;
   if (handle == IntPtr.Zero) return;
   if (WindowState == WindowState.Maximized) {
    SetWindowRgn(handle, IntPtr.Zero, true);
    lastRegionWidth = 0;
    lastRegionHeight = 0;
    return;
   }
   var dpi = VisualTreeHelper.GetDpi(this);
   var width = (int)Math.Round(ActualWidth * dpi.DpiScaleX);
   var height = (int)Math.Round(ActualHeight * dpi.DpiScaleY);
   if (width <= 0 || height <= 0) return;
   // 同一尺寸不重复建 HRGN：拖动窗口时 SizeChanged 会高频触发。
   if (width == lastRegionWidth && height == lastRegionHeight) return;
   lastRegionWidth = width;
   lastRegionHeight = height;
   var radius = (int)Math.Round(Tokens.Radius.Xl * dpi.DpiScaleX);
   var region = CreateRoundRectRgn(0, 0, width + 1, height + 1, radius * 2, radius * 2);
   SetWindowRgn(handle, region, true);
  }

  protected override void OnSourceInitialized(EventArgs e) {
   base.OnSourceInitialized(e);
   UpdateWindowRegion();
  }

  /// <summary>最小化/还原/最大化切换后，圆角 HRGN 会随窗口被系统隐藏而丢失；
  /// 让缓存失效并重新套用，确保还原后页面边框依旧是圆角。</summary>
  protected override void OnStateChanged(EventArgs e) {
   base.OnStateChanged(e);
   lastRegionWidth = -1;
   lastRegionHeight = -1;
   if (WindowState != WindowState.Minimized) UpdateWindowRegion();
  }

  DispatcherTimer regionTimer;

  /// <summary>缩放时区域重算比较贵，节流到 90ms 一次。</summary>
  void ScheduleWindowRegion() {
   if (regionTimer == null) {
    regionTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
    regionTimer.Tick += delegate { regionTimer.Stop(); UpdateWindowRegion(); };
   }
   regionTimer.Stop();
   regionTimer.Start();
  }

  void EnforceAspect() {
   if (aspectLock || WindowState != WindowState.Normal) return;
   aspectLock = true;
   try {
    var target = ActualWidth * 9.0 / 16.0;
    if (Math.Abs(ActualHeight - target) > 1) Height = target;
   } finally { aspectLock = false; }
   ScheduleWindowRegion();
  }

  // ───────────────────────────── 界面骨架 ─────────────────────────────

  void BuildUi() {
   Content = contentHost;
   contentHost.Children.Add(BuildBackground());

   var layout = new Grid();
   layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Tokens.Size.TitleBar) });
   layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
   layout.Children.Add(BuildTitleBar());

   var body = new Grid();
   body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(304) });
   body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   body.Children.Add(BuildSidebar());

   var pages = new Grid { Margin = new Thickness(Tokens.Space.Lg, Tokens.Space.Lg, Tokens.Space.Lg, Tokens.Space.Md) };
   restorePage = BuildRestorePage();
   aboutPage = BuildAboutPage();
   aboutPage.Visibility = Visibility.Collapsed;
   pages.Children.Add(restorePage);
   pages.Children.Add(aboutPage);
   Grid.SetColumn(pages, 1);
   body.Children.Add(pages);

   Grid.SetRow(body, 1);
   layout.Children.Add(body);
   contentHost.Children.Add(layout);

   overlayLayer.Children.Add(scanBar.FloatHost);
   scanBar.FloatHost.Margin = new Thickness(0, 56, Tokens.Space.Xxl, 0);
   scanBar.StopRequested += delegate { if (scanCancellation != null) scanCancellation.Cancel(); };
   scanBar.BackRequested += delegate { if (navRestore != null) navRestore.IsChecked = true; };
   sheet.Factory = BuildStep;
   sheet.CloseOnScrim = true;
   overlayLayer.Children.Add(sheet);
   contentHost.Children.Add(overlayLayer);
  }

  FrameworkElement BuildBackground() {
   // PCL 的底色是干净的平面：黑灰主题用一条极缓的竖向渐变，不用背景图。
   var wash = new Border();
   Ui.Ref(wash, Border.BackgroundProperty, Keys.Backdrop);
   return wash;
  }

  FrameworkElement BuildTitleBar() {
   var bar = new Grid { Margin = new Thickness(0) };
   Ui.Ref(bar, Panel.BackgroundProperty, Keys.TitleBar);
   bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

   // 品牌区
   var logoBrush = new ImageBrush(Branding.Image("Logo.png")) { Stretch = Stretch.UniformToFill };
   logoBrush.Freeze();
   var logo = new Border {
    Width = 22,
    Height = 22,
    CornerRadius = Tokens.R(Tokens.Radius.Sm),
    Background = logoBrush,
    VerticalAlignment = VerticalAlignment.Center
   };

   var wordmark = new TextBlock {
    Text = "NexRestore",
    FontSize = Tokens.Type.Lead + 1,
    FontWeight = FontWeights.SemiBold,
    VerticalAlignment = VerticalAlignment.Center,
    Margin = new Thickness(Tokens.Space.Sm + 1, 0, 0, 0)
   };
   Ui.Ref(wordmark, TextBlock.ForegroundProperty, Keys.TitleBarText);

   var versionChip = new Border {
    CornerRadius = Tokens.R(Tokens.Radius.Sm),
    Padding = new Thickness(5, 1, 5, 2),
    Background = new SolidColorBrush(Color.FromArgb(0x28, 255, 255, 255)),
    VerticalAlignment = VerticalAlignment.Center,
    Margin = new Thickness(Tokens.Space.Sm, 1, 0, 0)
   };
   versionChip.Child = Ui.Text("v" + AppVersion.Name, Tokens.Type.Micro - 0.5, Keys.TitleBarText, FontWeights.SemiBold);

   var brand = Ui.Row(logo, wordmark, versionChip);
   brand.Margin = new Thickness(Tokens.Space.Lg + 2, 0, 0, 0);
   Grid.SetColumn(brand, 0);
   bar.Children.Add(brand);

   // 标签页
   navRestore = TabItem("启动器", "M 3 4 L 15 4 L 15 15 L 3 15 Z M 3 8 L 15 8 M 7 8 L 7 15");
   navAbout = TabItem("关于", "M 9 1 L 17 1 L 17 16 L 9 16 Z M 11 4 L 15 4 M 11 7 L 15 7 M 11 10 L 14 10");
   navRestore.IsChecked = true;
   navRestore.Checked += delegate { ShowPage(false); };
   navAbout.Checked += delegate { ShowPage(true); };
   var tabs = Ui.Row(navRestore, navAbout);
   tabs.Margin = new Thickness(Tokens.Space.Xl, 0, 0, 0);
   Grid.SetColumn(tabs, 1);
   bar.Children.Add(tabs);

   // 拖动区
   var drag = new Border { Background = Brushes.Transparent };
   drag.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) {
    if (e.ButtonState != MouseButtonState.Pressed) return;
    try { DragMove(); } catch (InvalidOperationException) { }
   };
   Grid.SetColumn(drag, 2);
   bar.Children.Add(drag);

   // 窗口按钮
   themeToggle = new ThemeToggle();
   themeToggle.Click += delegate { ToggleTheme(); };
   themeToggle.Sync(false);

   var minimize = TitleIconButton("M 4 7 L 14 7", "最小化");
   minimize.Click += delegate { WindowState = WindowState.Minimized; };
   var close = TitleIconButton("M 5 5 L 15 15 M 15 5 L 5 15", "关闭");
   close.Style = Ui.Style(Ui.BtnIconClose);
   close.Click += delegate { Close(); };

   var actions = Ui.Row(GitHubButton(), new Border { Width = Tokens.Space.Xs + 2 },
    themeToggle, new Border { Width = Tokens.Space.Xs + 4 },
    minimize, new Border { Width = 2 }, close);
   actions.Margin = new Thickness(0, 0, Tokens.Space.Sm, 0);
   Grid.SetColumn(actions, 3);
   bar.Children.Add(actions);
   return bar;
  }

  RadioButton TabItem(string text, string iconData) {
   var icon = Ui.Icon(iconData, 13);
   icon.SetBinding(Shape.StrokeProperty, new Binding("Foreground") {
    RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(RadioButton), 1)
   });
   var label = new TextBlock { Text = text, FontSize = Tokens.Type.Body, VerticalAlignment = VerticalAlignment.Center };
   var content = Ui.Row(icon, new Border { Width = 6 }, label);
   return new RadioButton { Content = content, Style = Ui.Style(Ui.Tab), GroupName = "nav" };
  }

  Button GitHubButton() {
   var button = new Button { Style = Ui.Style(Ui.BtnIcon), Width = 28, Height = 28, ToolTip = "GitHub · Nexservermc/NexRestore" };
   var mark = new ShapePath {
    Data = Geometry.Parse("M12 .297c-6.63 0-12 5.373-12 12 0 5.303 3.438 9.8 8.205 11.385.6.113.82-.258.82-.577 0-.285-.01-1.04-.015-2.04-3.338.724-4.042-1.61-4.042-1.61C4.422 18.07 3.633 17.7 3.633 17.7c-1.087-.744.084-.729.084-.729 1.205.084 1.838 1.236 1.838 1.236 1.07 1.835 2.809 1.305 3.495.998.108-.776.417-1.305.76-1.605-2.665-.3-5.466-1.332-5.466-5.93 0-1.31.465-2.38 1.235-3.22-.135-.303-.54-1.523.105-3.176 0 0 1.005-.322 3.3 1.23.96-.267 1.98-.399 3-.405 1.02.006 2.04.138 3 .405 2.28-1.552 3.285-1.23 3.285-1.23.645 1.653.24 2.873.12 3.176.765.84 1.23 1.91 1.23 3.22 0 4.61-2.805 5.625-5.475 5.92.42.36.81 1.096.81 2.22 0 1.606-.015 2.896-.015 3.286 0 .315.21.69.825.57C20.565 22.092 24 17.592 24 12.297c0-6.627-5.373-12-12-12"),
    Width = 15,
    Height = 15,
    Stretch = Stretch.Uniform,
    HorizontalAlignment = HorizontalAlignment.Center,
    VerticalAlignment = VerticalAlignment.Center
   };
   Ui.Ref(mark, Shape.FillProperty, Keys.TitleBarText);
   button.Content = mark;
   button.Click += delegate { OpenUrl(AppVersion.RepoUrl); };
   return button;
  }

  static void OpenUrl(string url) {
   try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
  }

  Button TitleIconButton(string path, string tip) {
   var button = new Button { Style = Ui.Style(Ui.BtnIcon), Width = 28, Height = 28, ToolTip = tip };
   var shape = new ShapePath {
    Data = Geometry.Parse(path),
    StrokeThickness = 1.3,
    StrokeStartLineCap = PenLineCap.Round,
    StrokeEndLineCap = PenLineCap.Round,
    HorizontalAlignment = HorizontalAlignment.Center,
    VerticalAlignment = VerticalAlignment.Center
   };
   Ui.Ref(shape, Shape.StrokeProperty, Keys.TitleBarText);
   button.Content = shape;
   return button;
  }

  // ───────────────────────────── 左栏：启动器列表 ─────────────────────────────

  FrameworkElement BuildSidebar() {
   var root = new Grid { Margin = new Thickness(Tokens.Space.Md, Tokens.Space.Lg - 2, Tokens.Space.Md, Tokens.Space.Md) };
   root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
   root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
   root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
   root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

   var head = new Grid { Margin = new Thickness(2, 0, 2, Tokens.Space.Sm) };
   head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

   var headTitle = Ui.Text("启动器列表", Tokens.Type.Body, Keys.Text, FontWeights.Bold);
   countText = Ui.Text("已发现 0 个", Tokens.Type.Caption, Keys.TextFaint);
   countText.Margin = new Thickness(Tokens.Space.Sm, 1, 0, 0);
   countText.VerticalAlignment = VerticalAlignment.Center;
   var headLeft = Ui.Row(headTitle, countText);
   head.Children.Add(headLeft);

   btnSelectAll = Ui.Ghost("全选", delegate { ToggleSelectAll(); });
   btnSelectAll.Margin = new Thickness(0, 0, -4, 0);
   Grid.SetColumn(btnSelectAll, 1);
   head.Children.Add(btnSelectAll);
   root.Children.Add(head);

   var listHost = new Grid();
   list = new ListBox {
    Background = Brushes.Transparent,
    BorderThickness = new Thickness(0),
    ItemContainerStyle = Ui.Style(Ui.RowKey),
    ItemsSource = entries,
    Padding = new Thickness(0)
   };
   VirtualizingPanel.SetIsVirtualizing(list, true);
   VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
   ScrollViewer.SetCanContentScroll(list, true);
   ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
   list.ItemTemplate = BuildItemTemplate();
   list.SelectionChanged += delegate {
    var item = list.SelectedItem as LauncherEntry;
    if (item != null && mainDropdown != null) mainDropdown.SelectTag(item.FullPath, false);
   };
   listHost.Children.Add(list);

   emptyHint = Ui.Text("还没有找到启动器\n点击「快速扫描」或「添加程序」开始", Tokens.Type.Small, Keys.TextFaint);
   emptyHint.TextWrapping = TextWrapping.Wrap;
   emptyHint.TextAlignment = TextAlignment.Center;
   emptyHint.HorizontalAlignment = HorizontalAlignment.Center;
   emptyHint.VerticalAlignment = VerticalAlignment.Center;
   emptyHint.LineHeight = 20;
   listHost.Children.Add(emptyHint);

   Grid.SetRow(listHost, 1);
   root.Children.Add(listHost);

   // 扫描动作
   var scanRow = new Grid { Margin = new Thickness(0, Tokens.Space.Md, 0, 0) };
   scanRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   scanRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
   scanRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   btnQuick = Ui.Outline("快速扫描", async delegate { await Scan(LauncherDiscovery.AutomaticRoots(), true); });
   btnQuick.Height = 34;
   btnQuick.Padding = Tokens.T(Tokens.Space.Sm, 0);
   scanRow.Children.Add(btnQuick);
   btnFolder = Ui.Outline("扫描目录", async delegate { await PickFolder(); });
   btnFolder.Height = 34;
   btnFolder.Padding = Tokens.T(Tokens.Space.Sm, 0);
   Grid.SetColumn(btnFolder, 2);
   scanRow.Children.Add(btnFolder);
   Grid.SetRow(scanRow, 2);
   root.Children.Add(scanRow);

   // 停止：仅在扫描时出现
   btnStop = Ui.Ghost("停止扫描", delegate { if (scanCancellation != null) scanCancellation.Cancel(); });
   btnStop.IsEnabled = false;
   btnStop.Visibility = Visibility.Collapsed;
   btnStop.HorizontalAlignment = HorizontalAlignment.Center;
   btnStop.Margin = new Thickness(0, Tokens.Space.Xs, 0, 0);

   // 主操作
   btnEnable = Ui.Primary("恢复所选", delegate { OpenSheetFor(LauncherOperation.Enable); });
   btnEnable.Height = 40;
   btnEnable.FontSize = Tokens.Type.Lead;
   btnEnable.Margin = new Thickness(0, Tokens.Space.Sm, 0, 0);

   var bottom = new StackPanel();
   bottom.Children.Add(btnStop);
   bottom.Children.Add(btnEnable);
   Grid.SetRow(bottom, 3);
   root.Children.Add(bottom);

   var side = new Border { BorderThickness = new Thickness(0, 0, 1, 0), Child = root };
   Ui.Ref(side, Border.BackgroundProperty, Keys.Sidebar);
   Ui.Ref(side, Border.BorderBrushProperty, Keys.Border);
   return side;
  }

  /// <summary>行模板用 XamlReader 解析，clr-namespace 必须带上当前程序集名，
  /// 否则离屏自检 / 单文件运行时解析器找不到本地类型。</summary>
  static DataTemplate BuildItemTemplate() {
   var source = ItemTemplateSource.Replace("__ASSEMBLY__", typeof(MainWindow).Assembly.GetName().Name);
   return (DataTemplate)XamlReader.Parse(source);
  }

  const string ItemTemplateSource = @"<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' xmlns:local='clr-namespace:NexRestore;assembly=__ASSEMBLY__'>
 <Grid MinHeight='34' ToolTip='{Binding FullPath}'>
  <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
  <local:NxCheck IsChecked='{Binding Selected, Mode=TwoWay}' VerticalAlignment='Center' Margin='0,0,9,0'/>
  <StackPanel Grid.Column='1' VerticalAlignment='Center'>
   <Grid>
    <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
    <Border Grid.Column='0' CornerRadius='3' Background='{DynamicResource AccentSubtle}' Padding='5,1,5,2' VerticalAlignment='Center' Margin='0,0,6,0'>
     <TextBlock Text='{Binding KindLabel}' FontSize='9.5' FontWeight='SemiBold' Foreground='{DynamicResource Accent}'/>
    </Border>
    <TextBlock Grid.Column='1' Text='{Binding Name}' FontSize='13' FontWeight='SemiBold' Foreground='{DynamicResource Text}' VerticalAlignment='Center' TextTrimming='CharacterEllipsis'/>
   </Grid>
   <TextBlock Text='{Binding Status}' FontSize='10.5' Foreground='{DynamicResource TextFaint}' Margin='0,3,0,0' TextTrimming='CharacterEllipsis'/>
  </StackPanel>
 </Grid>
</DataTemplate>";

  void ShowPage(bool about) {
   if (restorePage == null || aboutPage == null) return;
   var target = about ? aboutPage : restorePage;
   var other = about ? restorePage : aboutPage;
   if (target.Visibility == Visibility.Visible) return;
   target.Visibility = Visibility.Visible;
   other.Visibility = Visibility.Collapsed;
   // 页面切换：淡入 + 12px 上浮，比单纯的透明度变化更有方向感。
   Anim.Enter(target, 0, Tokens.Motion.Normal + 60, 12);

   if (scanning) {
    scanBar.ShowPage(!about);
    scanBar.ShowFloat(about);
    if (about) scanBar.SetExpanded(false);
   }
  }

  // ───────────────────────────── 启动器页 ─────────────────────────────

  Grid BuildRestorePage() {
   var page = new Grid();
   page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
   page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
   page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
   page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

   // 目标启动器
   var targetRow = new Grid();
   targetRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   targetRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   mainDropdown = new Dropdown("尚未选择启动器");
   mainDropdown.SelectionChanged += delegate {
    var item = mainDropdown.Selected;
    if (item == null) return;
    var entry = item.Tag as LauncherEntry;
    if (entry != null) {
     entry.Selected = true;
     list.SelectedItem = entry;
     UpdateSelectionState();
    }
   };
   targetRow.Children.Add(mainDropdown);
   btnAdd = Ui.Outline("添加程序", delegate { Browse(); });
   btnAdd.Height = Tokens.Size.Control;
   btnAdd.Margin = new Thickness(Tokens.Space.Sm, 0, 0, 0);
   btnAdd.Padding = Tokens.T(Tokens.Space.Xl, 0);
   Grid.SetColumn(btnAdd, 1);
   targetRow.Children.Add(btnAdd);

   var targetCard = Ui.Card("目标启动器", targetRow, false);
   page.Children.Add(targetCard);

   // 执行操作
   var ops = new Grid();
   for (var i = 0; i < 5; i++) ops.ColumnDefinitions.Add(new ColumnDefinition { Width = i % 2 == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(Tokens.Space.Sm) });
   btnRestore = Ui.Outline("还原所选", delegate { OpenSheetFor(LauncherOperation.Restore); });
   btnInspect = Ui.Outline("检查所选", delegate { OpenSheetFor(LauncherOperation.Inspect); });
   btnLaunch = Ui.Outline("启动所选", delegate { OpenSheetFor(LauncherOperation.Launch); });
   foreach (var button in new[] { btnRestore, btnInspect, btnLaunch }) {
    button.Height = 36;
    button.Padding = Tokens.T(Tokens.Space.Sm, 0);
   }
   ops.Children.Add(btnRestore);
   Grid.SetColumn(btnInspect, 2);
   ops.Children.Add(btnInspect);
   Grid.SetColumn(btnLaunch, 4);
   ops.Children.Add(btnLaunch);

   var opsHint = Ui.Text("恢复与还原会改写启动器文件，执行前请先退出启动器。", Tokens.Type.Caption, Keys.TextFaint);
   opsHint.TextWrapping = TextWrapping.Wrap;
   opsHint.Margin = new Thickness(0, Tokens.Space.Md, 0, 0);

   var actionCard = Ui.Card("执行操作", Ui.V(ops, opsHint), false);
   actionCard.Margin = new Thickness(0, Tokens.Space.Md, 0, 0);
   Grid.SetRow(actionCard, 1);
   page.Children.Add(actionCard);

   // 运行状态
   var statusStack = new StackPanel();
   statusStack.Children.Add(scanBar.PageHost);
   statusText = Ui.Text("自动查找常用目录，也可以添加程序或把启动器拖进窗口。", Tokens.Type.Small + 0.5, Keys.TextMuted);
   statusText.TextWrapping = TextWrapping.Wrap;
   statusText.LineHeight = 20;
   statusText.MinHeight = 40;
   statusStack.Children.Add(statusText);
   statusStack.Children.Add(Ui.Divider(Tokens.Space.Md, Tokens.Space.Md));
   statusStack.Children.Add(Tip("恢复所选", "改写 PCL 的下载限制，改动前自动备份原文件。"));
   statusStack.Children.Add(Tip("还原所选", "按 SHA256 双向核对备份，文件被别人改过就不覆盖。"));
   statusStack.Children.Add(Tip("检查所选", "只读取文件信息与版本，不做任何修改。"));
   statusStack.Children.Add(Tip("启动所选", "直接运行选中的启动器程序，不做任何改写。"));
   statusStack.Children.Add(Tip("PCL CE", "改写区域受限判断，自更新后需要重新执行一次。"));

   // 结果可能是多行文本，放进滚动区避免撑出卡片。
   var statusScroll = new ScrollViewer {
    Content = statusStack,
    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
   };
   var statusCard = Ui.Card("运行状态", statusScroll, true);
   statusCard.Margin = new Thickness(0, Tokens.Space.Md, 0, 0);
   Grid.SetRow(statusCard, 2);
   page.Children.Add(statusCard);

   var foot = Ui.Text("支持 PCL 2.99 / PCL CE / HMCL · 单文件运行，无需安装", Tokens.Type.Caption, Keys.TextFaint);
   foot.Margin = new Thickness(2, Tokens.Space.Md, 0, 0);
   Grid.SetRow(foot, 3);
   page.Children.Add(foot);

   return page;
  }

  /// <summary>说明行：左侧固定宽度的小标题 + 右侧说明，行高对齐 21px。</summary>
  FrameworkElement Tip(string label, string text) {
   var grid = new Grid { Margin = new Thickness(0, 0, 0, 7) };
   grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
   grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   var head = Ui.Text(label, Tokens.Type.Caption, Keys.Text, FontWeights.SemiBold);
   head.VerticalAlignment = VerticalAlignment.Top;
   grid.Children.Add(head);
   var body = Ui.Text(text, Tokens.Type.Caption, Keys.TextFaint);
   body.TextWrapping = TextWrapping.Wrap;
   body.LineHeight = 17;
   Grid.SetColumn(body, 1);
   grid.Children.Add(body);
   return grid;
  }

  Grid BuildAboutPage() {
   var page = new Grid();
   var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
   var stack = new StackPanel { Margin = new Thickness(0, 0, Tokens.Space.Md, Tokens.Space.Lg) };

   // 关于
   var inner = new StackPanel();
   var logoBrush = new ImageBrush(Branding.Image("Logo.png")) { Stretch = Stretch.UniformToFill };
   logoBrush.Freeze();
   var logo = new Border {
    Width = 48,
    Height = 48,
    CornerRadius = Tokens.R(Tokens.Radius.Lg),
    Background = logoBrush,
    BorderThickness = new Thickness(1),
    VerticalAlignment = VerticalAlignment.Center
   };
   Ui.Ref(logo, Border.BorderBrushProperty, Keys.Border);

   var titles = new StackPanel { Margin = new Thickness(Tokens.Space.Lg, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
   titles.Children.Add(Ui.Text("NexRestore", Tokens.Type.H2 - 2, Keys.Text, FontWeights.Bold));
   var line = Ui.Text("版本 " + AppVersion.Name + " · 作者 Nexservermc", Tokens.Type.Small, Keys.TextMuted);
   line.Margin = new Thickness(0, 3, 0, 0);
   titles.Children.Add(line);
   inner.Children.Add(Ui.Row(logo, titles));

   inner.Children.Add(Ui.Divider(Tokens.Space.Xl - 2, Tokens.Space.Md));
   inner.Children.Add(Paragraph("为 PCL、PCL CE 与 HMCL 提供下载功能恢复的小工具。单文件运行，无需安装。"));
   inner.Children.Add(Paragraph("PCL：改写下载限制并自动备份原程序，备份文件与校验记录保存在启动器所在目录；还原时按哈希核对，文件被其他程序改动过就不会覆盖。PCL CE：改写判断区域受限的方法，不再被中国大陆区域限制拦截。HMCL 通过启动参数处理，不修改程序本体。"));

   var notes = new StackPanel { Margin = new Thickness(0, Tokens.Space.Sm - 4, 0, 0) };
   notes.Children.Add(Bullet("版权归 Nexservermc 所有。"));
   notes.Children.Add(Bullet("本工具与 Mojang Studios、Microsoft 及其关联公司无任何关系，也未获其授权或认可。"));
   notes.Children.Add(Bullet("PCL、PCL CE、HMCL 均为各自作者的作品，本工具不分发它们的程序本体。"));
   notes.Children.Add(Bullet("本项目以 Apache License 2.0 开源，第三方署名见仓库的 NOTICE 文件。"));
   inner.Children.Add(notes);

   var aboutCard = Ui.Card("关于", inner, false);
   stack.Children.Add(aboutCard);

   // 合规
   var compliant = new StackPanel();
   compliant.Children.Add(Bullet("PCL CE 的区域限制是上游出于面向中国大陆的合规与授权考虑加入的（上游 issue #3673 / #3676），本工具仅在本机改写这一个判断。"));
   compliant.Children.Add(Bullet("请仅在你拥有或获授权的启动器与游戏环境中使用；对外分发「绕过版」可能违反 Minecraft 在中国的区域授权条款或相关法律。"));
   compliant.Children.Add(Bullet("本工具不提供、不托管任何游戏本体、启动器程序或下载源，使用后果由使用者自行承担。"));
   compliant.Children.Add(Bullet("修改程序文件前请先退出启动器并保留备份，任何操作都存在风险。"));

   var complianceCard = Ui.Card("使用须知", compliant, false);
   complianceCard.Margin = new Thickness(0, Tokens.Space.Md, 0, 0);
   stack.Children.Add(complianceCard);

   var repo = Ui.Outline("GitHub · Nexservermc/NexRestore", delegate { OpenUrl(AppVersion.RepoUrl); });
   repo.HorizontalAlignment = HorizontalAlignment.Left;
   repo.Margin = new Thickness(0, Tokens.Space.Md, 0, 0);
   stack.Children.Add(repo);

   var copyright = Ui.Text("© " + DateTime.Now.Year + " Nexservermc. 保留所有权利。", Tokens.Type.Caption, Keys.TextFaint);
   copyright.Margin = new Thickness(2, Tokens.Space.Lg, 0, 0);
   stack.Children.Add(copyright);

   scroll.Content = stack;
   page.Children.Add(scroll);
   return page;
  }

  TextBlock Paragraph(string text) {
   var block = Ui.Text(text, Tokens.Type.Small + 0.5, Keys.TextMuted);
   block.TextWrapping = TextWrapping.Wrap;
   block.LineHeight = 21;
   block.Margin = new Thickness(0, 0, 0, Tokens.Space.Md - 3);
   return block;
  }

  FrameworkElement Bullet(string text) {
   var grid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
   grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   var dot = new Ellipse { Width = 4, Height = 4, Margin = new Thickness(2, 8, Tokens.Space.Sm + 2, 0), VerticalAlignment = VerticalAlignment.Top };
   Ui.Ref(dot, Shape.FillProperty, Keys.TextFaint);
   grid.Children.Add(dot);
   var block = Ui.Text(text, Tokens.Type.Caption + 0.5, Keys.TextMuted);
   block.TextWrapping = TextWrapping.Wrap;
   block.LineHeight = 19;
   Grid.SetColumn(block, 1);
   grid.Children.Add(block);
   return grid;
  }

  // ───────────────────────────── 弹窗步骤 ─────────────────────────────

  FrameworkElement BuildStep(int step) {
   switch (step) {
    case 0: return StepTarget();
    case 1: return StepAction();
    default: return StepRun();
   }
  }

  FrameworkElement StepHeader(string title, int step) {
   var row = new Grid { Margin = new Thickness(0, 0, 0, Tokens.Space.Lg) };
   row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   var head = Ui.Text(title, Tokens.Type.Title, Keys.Text, FontWeights.Bold);
   head.VerticalAlignment = VerticalAlignment.Center;
   row.Children.Add(head);

   var segments = Ui.Row();
   for (var i = 0; i < 3; i++) {
    var segment = new Border {
     Width = 22,
     Height = 3,
     CornerRadius = Tokens.R(1.5),
     Margin = new Thickness(2, 0, 2, 0)
    };
    Ui.Ref(segment, Border.BackgroundProperty, i <= step ? Keys.Accent : Keys.Track);
    segments.Children.Add(segment);
   }
   segments.VerticalAlignment = VerticalAlignment.Center;
   Grid.SetColumn(segments, 1);
   row.Children.Add(segments);
   return row;
  }

  FrameworkElement StepTarget() {
   var root = new StackPanel();
   root.Children.Add(StepHeader("选择目标启动器", 0));

   sheetDropdown = new Dropdown(entries.Count == 0 ? "还没有找到启动器" : "选择要处理的启动器");
   sheetDropdown.SetItems(DropdownItems(), sheetTargetPath);
   sheetDropdown.SelectionChanged += delegate {
    var item = sheetDropdown.Selected;
    if (item != null) {
     sheetTargetPath = item.Tag as string;
     ClearInvalid();
    }
   };
   root.Children.Add(sheetDropdown);

   sheetHint = Ui.Text("", Tokens.Type.Caption, Keys.Danger);
   sheetHint.TextWrapping = TextWrapping.Wrap;
   sheetHint.Margin = new Thickness(2, Tokens.Space.Md, 0, 0);
   sheetHint.Visibility = Visibility.Collapsed;
   sheetHint.RenderTransform = new TranslateTransform(0, 10);
   root.Children.Add(sheetHint);

   var buttons = Ui.Row(
    Ui.Ghost("取消", delegate { sheet.Close(); }),
    new Border { Width = Tokens.Space.Sm },
    Ui.Primary("下一步", delegate { AdvanceFromTarget(); }));
   buttons.HorizontalAlignment = HorizontalAlignment.Right;
   buttons.Margin = new Thickness(0, Tokens.Space.Lg + 4, 0, 0);
   root.Children.Add(buttons);
   return root;
  }

  void AdvanceFromTarget() {
   if (sheetDropdown == null) return;
   if (!sheetDropdown.HasSelection) {
    sheetDropdown.SetInvalid(true);
    sheetDropdown.Shake();
    ShowHint(entries.Count == 0 ? "还没有可选的启动器，先返回页面扫描或添加程序。" : "请先选择一个启动器。");
    return;
   }
   sheetTargetPath = sheetDropdown.Selected.Tag as string;
   sheet.GoTo(1, 1);
  }

  void ShowHint(string text) {
   if (sheetHint == null) return;
   Ui.SetText(sheetHint, text);
   sheetHint.Visibility = Visibility.Visible;
   Ui.Fade(sheetHint, 1, Tokens.Motion.Normal + 40);
   var slide = sheetHint.RenderTransform as TranslateTransform;
   if (slide == null) { slide = new TranslateTransform(); sheetHint.RenderTransform = slide; }
   slide.Y = 10;
   slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(Tokens.Motion.Slow)) { EasingFunction = Anim.EaseOut() });
   sheet.FitHeight();
  }

  void ClearInvalid() {
   if (sheetDropdown != null) sheetDropdown.SetInvalid(false);
   if (sheetHint == null || sheetHint.Visibility != Visibility.Visible) return;
   clearHint.Cancel();
   Ui.Fade(sheetHint, 0, Tokens.Motion.Normal);
   var slide = sheetHint.RenderTransform as TranslateTransform;
   if (slide != null) slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 8, TimeSpan.FromMilliseconds(Tokens.Motion.Normal)));
   clearHint.Run(Tokens.Motion.Normal + 30, delegate {
    if (sheetHint != null) sheetHint.Visibility = Visibility.Collapsed;
    sheet.FitHeight();
   });
  }

  FrameworkElement StepAction() {
   var root = new StackPanel();
   root.Children.Add(StepHeader("选择操作", 1));

   var target = FindEntry(sheetTargetPath);
   var kind = target != null ? target.Kind : LauncherKind.Pcl;
   var options = new StackPanel();
   if (kind == LauncherKind.PclCe) {
    options.Children.Add(Option(LauncherOperation.Enable, "绕过区域限制", "把 PCL CE 中判断区域受限的方法改成恒为否，中国大陆限制不再拦截下载与安装。"));
   } else {
    options.Children.Add(Option(LauncherOperation.Enable, "恢复下载功能", "改写 PCL 中的下载限制并保留原文件备份。"));
   }
   options.Children.Add(Option(LauncherOperation.Restore, "还原为原版", "根据备份与哈希校验，把启动器还原为修改前的状态。"));
   options.Children.Add(Option(LauncherOperation.Inspect, "检查状态", "只读取文件信息与版本，不做任何修改。"));
   options.Children.Add(Option(LauncherOperation.Launch, "启动启动器", "直接运行选中的启动器程序。"));
   root.Children.Add(options);

   if (kind == LauncherKind.PclCe) {
    var warn = Ui.Text("仅限自有或获授权环境使用，详见「关于 · 合规提示」。", Tokens.Type.Caption, Keys.TextFaint);
    warn.TextWrapping = TextWrapping.Wrap;
    warn.Margin = new Thickness(2, Tokens.Space.Xs, 0, 0);
    root.Children.Add(warn);
   }

   var buttons = Ui.Row(
    Ui.Ghost("上一步", delegate { sheet.GoTo(0, -1); }),
    new Border { Width = Tokens.Space.Sm },
    Ui.Primary("开始执行", delegate { sheet.GoTo(2, 1); RunOperation(); }));
   buttons.HorizontalAlignment = HorizontalAlignment.Right;
   buttons.Margin = new Thickness(0, Tokens.Space.Lg + 6, 0, 0);
   root.Children.Add(buttons);
   return root;
  }

  FrameworkElement Option(LauncherOperation operation, string title, string description) {
   var stack = new StackPanel();
   stack.Children.Add(Ui.Text(title, Tokens.Type.Body, Keys.Text, FontWeights.SemiBold));
   var sub = Ui.Text(description, Tokens.Type.Caption, Keys.TextMuted);
   sub.TextWrapping = TextWrapping.Wrap;
   sub.Margin = new Thickness(0, Tokens.Space.Xs - 1, 0, 0);
   stack.Children.Add(sub);
   var radio = new NxOption {
    Content = stack,
    GroupName = "sheetOp",
    IsChecked = operation == sheetOperation,
    Tag = operation
   };
   radio.Checked += delegate { sheetOperation = operation; };
   return radio;
  }

  FrameworkElement StepRun() {
   var root = new StackPanel();
   root.Children.Add(StepHeader("执行", 2));

   runStatus = Ui.Text("准备中……", Tokens.Type.Small + 0.5, Keys.TextMuted);
   runStatus.TextWrapping = TextWrapping.Wrap;
   runStatus.LineHeight = 21;
   runStatus.MinHeight = 44;
   root.Children.Add(runStatus);

   var track = new Border { Height = 4, CornerRadius = Tokens.R(2), Margin = new Thickness(0, Tokens.Space.Lg + 4, 0, 0) };
   Ui.Ref(track, Border.BackgroundProperty, Keys.Track);
   runScale = new ScaleTransform(0.04, 1);
   var fill = new Border { Height = 4, CornerRadius = Tokens.R(2), RenderTransformOrigin = new Point(0, 0.5), RenderTransform = runScale };
   var accent = Application.Current.TryFindResource(Keys.Accent) as SolidColorBrush;
   var accentHover = Application.Current.TryFindResource(Keys.AccentHover) as SolidColorBrush;
   var cHead = accent != null ? accent.Color : Color.FromRgb(138, 146, 158);
   var cTail = accentHover != null ? accentHover.Color : Color.FromRgb(165, 173, 185);
   fill.Background = new LinearGradientBrush(cHead, cTail, new Point(0, 0), new Point(1, 0));
   var line = new Grid { ClipToBounds = true };
   line.Children.Add(track);
   line.Children.Add(fill);
   root.Children.Add(line);

   runClose = Ui.Primary("完成", delegate { sheet.Close(); });
   runClose.IsEnabled = false;
   var buttons = Ui.Row(runClose);
   buttons.HorizontalAlignment = HorizontalAlignment.Right;
   buttons.Margin = new Thickness(0, Tokens.Space.Lg + 10, 0, 0);
   root.Children.Add(buttons);
   return root;
  }

  async void RunOperation() {
   var entry = FindEntry(sheetTargetPath);
   var operation = sheetOperation;
   if (entry == null) {
    if (runStatus != null) Ui.SetText(runStatus, "目标启动器已不可用，请返回上一步重新选择。");
    if (runClose != null) runClose.IsEnabled = true;
    return;
   }
   if (runClose != null) runClose.IsEnabled = false;
   // 真实进度：后台任务分阶段回报 0..1，UI 线程平滑插值到目标值。
   if (runScale != null) runScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.04, TimeSpan.FromMilliseconds(280)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
   if (runStatus != null) Ui.SetText(runStatus, "正在处理 " + entry.KindLabel + " · " + entry.Name + " ……");
   SetBusy(true);
   string result;
   try {
    Action<double> onProgress = delegate(double value) {
     var v = Math.Max(0.03, Math.Min(1, value));
     Dispatcher.BeginInvoke(new Action(delegate {
      if (runScale != null) runScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(v, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
     }));
    };
    result = await Task.Run(() => LauncherActions.Run(entry, operation, onProgress));
    entry.Status = FirstLine(result);
   } catch (Exception ex) {
    result = "失败：" + ex.Message;
    entry.Status = "失败：" + ex.Message;
   }
   SetBusy(false);
   if (runScale != null) runScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(Tokens.Motion.Slow + 40)));
   if (runStatus != null) Ui.SetText(runStatus, result);
   if (runClose != null) runClose.IsEnabled = true;
   SetStatus(result);
  }

  static string FirstLine(string value) {
   var parts = value.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
   return parts.Length > 0 ? parts[0] : value;
  }

  void OpenSheetFor(LauncherOperation operation) {
   if (busy) return;
   sheetOperation = operation;
   var target = SelectedEntry();
   sheetTargetPath = target != null ? target.FullPath : null;
   sheet.Open(0);
   if (target == null) {
    var missing = entries.Count == 0;
    if (sheetDropdown != null) {
     sheetDropdown.SetInvalid(true);
     sheetDropdown.Shake();
    }
    ShowHint(missing ? "还没有找到启动器，先返回页面扫描或添加程序。" : "请先选择一个启动器。");
   }
  }

  // ───────────────────────────── 扫描与列表 ─────────────────────────────

  List<DropdownItem> DropdownItems() {
   var items = new List<DropdownItem>(entries.Count);
   foreach (var entry in entries) items.Add(new DropdownItem(entry.Name, entry.KindLabel + " · " + entry.FullPath, entry.FullPath));
   return items;
  }

  /// <summary>扫描期每找到一个启动器都刷新下拉会形成 O(n²) 的可视树重建，合并到一帧一次。</summary>
  void ScheduleRefresh() {
   if (refreshPending) return;
   refreshPending = true;
   Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
    refreshPending = false;
    RefreshDropdowns();
   }));
  }

  void RefreshDropdowns() {
   if (mainDropdown == null) return;
   var keep = mainDropdown.Selected != null ? mainDropdown.Selected.Tag : null;
   var items = DropdownItems();
   mainDropdown.SetItems(items, keep);
   if (sheetDropdown != null) {
    var keepSheet = sheetDropdown.Selected != null ? sheetDropdown.Selected.Tag : sheetTargetPath;
    sheetDropdown.SetItems(items, keepSheet);
   }
   Ui.SetText(countText, "已发现 " + entries.Count + " 个");
   if (emptyHint != null) {
    var visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    if (emptyHint.Visibility != visibility) emptyHint.Visibility = visibility;
   }
   AnimateListRows();
  }

  /// <summary>新行进入列表时逐行淡入上浮；只在条目数变化后跑一次，滚动复用容器不重复触发。</summary>
  void AnimateListRows() {
   if (list == null) return;
   if (list.Items.Count == lastAnimatedCount) return;
   lastAnimatedCount = list.Items.Count;
   // 容器生成器是异步的，等布局这一帧跑完再取可视行。
   Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
    var index = 0;
    for (var i = 0; i < list.Items.Count && index < 10; i++) {
     var item = list.ItemContainerGenerator.ContainerFromIndex(i) as ListBoxItem;
     if (item == null || !item.IsVisible) continue;
     Ui.EnterRow(item, index);
     index++;
    }
   }));
  }

  LauncherEntry SelectedEntry() {
   var picked = list.SelectedItem as LauncherEntry;
   if (picked != null) return picked;
   if (mainDropdown != null && mainDropdown.Selected != null) return FindEntry(mainDropdown.Selected.Tag as string);
   return entries.FirstOrDefault(item => item.Selected);
  }

  LauncherEntry FindEntry(string path) {
   if (string.IsNullOrEmpty(path)) return null;
   LauncherEntry entry;
   return byPath.TryGetValue(path, out entry) ? entry : null;
  }

  void ToggleSelectAll() {
   var select = !entries.All(item => item.Selected);
   foreach (var item in entries) item.Selected = select;
   UpdateSelectionState();
  }

  void UpdateSelectionState() {
   if (btnSelectAll == null) return;
   var text = entries.Count > 0 && entries.All(item => item.Selected) ? "全不选" : "全选";
   if (!Equals(btnSelectAll.Content, text)) btnSelectAll.Content = text;
  }

  void RegisterEntry(LauncherEntry entry) {
   entries.Add(entry);
   byPath[entry.FullPath] = entry;
   entry.PropertyChanged += delegate(object s, System.ComponentModel.PropertyChangedEventArgs e) {
    if (e.PropertyName == "Selected") UpdateSelectionState();
   };
   UpdateSelectionState();
   ScheduleRefresh();
  }

  LauncherEntry AddFile(string file) {
   var full = IOPath.GetFullPath(file.Trim().Trim('"'));
   LauncherEntry known;
   if (byPath.TryGetValue(full, out known)) return known;
   var entry = LauncherDiscovery.Identify(full);
   if (entry == null) return null;
   RegisterEntry(entry);
   return entry;
  }

  void AddFiles(IEnumerable<string> files) {
   var problems = new List<string>();
   var count = 0;
   LauncherEntry last = null;
   foreach (var file in files) {
    try {
     var entry = AddFile(file);
     if (entry == null) problems.Add("未识别：" + IOPath.GetFileName(file));
     else { count++; last = entry; }
    } catch (Exception ex) { problems.Add(ex.Message); }
   }
   // 批量添加只更新一次选中项，避免每个文件都触发一次下拉重建。
   if (last != null) {
    RefreshDropdowns();
    list.SelectedItem = last;
   }
   Ui.SetText(statusText, "已添加 " + count + " 个程序。" + (problems.Count > 0 ? "\r\n" + string.Join("\r\n", problems) : ""));
  }

  void Browse() {
   var dialog = new OpenFileDialog { Filter = "启动器程序|*.exe", Title = "添加启动器", Multiselect = true };
   if (dialog.ShowDialog(this) == true) AddFiles(dialog.FileNames);
  }

  async Task PickFolder() {
   using (var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "选择要查找启动器的目录", ShowNewFolderButton = false }) {
    if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) await Scan(new[] { dialog.SelectedPath }, false);
   }
  }

  void SetStatus(string text) {
   if (statusText == null) return;
   if (string.Equals(statusText.Text, text, StringComparison.Ordinal)) return;
   Ui.SetText(statusText, text);
   // 状态变化时一次短促的淡入，让"发生了什么"有可感知的反馈。
   Ui.Fade(statusText, 1, Tokens.Motion.Normal);
  }

  void SetBusy(bool value) {
   busy = value;
   foreach (var button in new[] { btnQuick, btnFolder, btnEnable, btnRestore, btnInspect, btnLaunch, btnAdd }) {
    if (button != null && button.IsEnabled != !value) button.IsEnabled = !value;
   }
   if (btnStop != null) {
    var visible = scanning ? Visibility.Visible : Visibility.Collapsed;
    if (btnStop.Visibility != visible) btnStop.Visibility = visible;
    if (btnStop.IsEnabled != scanning) btnStop.IsEnabled = scanning;
   }
  }

  async Task Scan(IEnumerable<string> roots, bool quick) {
   if (scanning) return;
   scanning = true;
   visited = 0;
   scanTotal = 0;
   scanClock = Stopwatch.StartNew();
   scanCancellation = new CancellationTokenSource();

   scanTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
   scanTimer.Tick += delegate { UpdateScanUi(true); };
   scanTimer.Start();

   scanBar.ShowPage(true);
   scanBar.Update(TimeSpan.Zero, 0, 0, true, TimeSpan.Zero, false);
   SetBusy(true);
   SetStatus("正在查找启动器，可随时停止。");

   try {
    var found = new Progress<LauncherEntry>(item => {
     if (!byPath.ContainsKey(item.FullPath)) RegisterEntry(item);
    });
    var counter = new Progress<LauncherDiscovery.ScanCounts>(value => {
     visited = value.Done;
     scanTotal = value.Total;
    });
    await Task.Run(() => LauncherDiscovery.Scan(
     roots,
     quick ? LauncherDiscovery.QuickOptions() : new DiscoveryOptions(),
     scanCancellation.Token,
     item => ((IProgress<LauncherEntry>)found).Report(item),
     count => ((IProgress<LauncherDiscovery.ScanCounts>)counter).Report(count),
     null));
    SetStatus(entries.Count == 0
     ? "未找到启动器。可以点击「添加程序」，或把启动器 exe 拖进窗口。"
     : "查找完成，共 " + entries.Count + " 个启动器。选择后即可执行操作。");
   } catch (OperationCanceledException) {
    SetStatus("已停止查找，保留已找到的 " + entries.Count + " 个启动器。");
   } catch (Exception ex) {
    SetStatus(ex.Message);
   } finally {
    scanning = false;
    if (scanTimer != null) scanTimer.Stop();
    if (scanCancellation != null) { scanCancellation.Dispose(); scanCancellation = null; }
    SetBusy(false);
    UpdateScanUi(false);
    RefreshDropdowns();
    AutoHideFloat();
    if (restorePage != null && restorePage.Visibility == Visibility.Visible) {
     hideScanPage.Run(2400, delegate { if (!scanning) scanBar.ShowPage(false); });
    }
   }
  }

  void UpdateScanUi(bool running) {
   if (scanClock == null) return;
   var elapsed = scanClock.Elapsed;
   double fraction;
   var hasRemaining = false;
   var remaining = TimeSpan.Zero;
   if (running) {
    // 进度值直接来自「已遍历目录 / 计划目录总数」，不再用经验值或插值伪造。
    fraction = scanTotal > 0 ? (double)visited / scanTotal : 0;
    if (fraction > 1) fraction = 1;
    if (fraction < 0) fraction = 0;
    if (fraction > 0.04 && fraction < 1) {
     var seconds = elapsed.TotalSeconds * (1 - fraction) / fraction;
     if (seconds > 0 && seconds < 1800) {
      remaining = TimeSpan.FromSeconds(seconds);
      hasRemaining = true;
     }
    }
   } else {
    fraction = 1;
   }
   scanBar.Update(elapsed, fraction, entries.Count, running, remaining, hasRemaining);
  }

  void AutoHideFloat() {
   if (aboutPage != null && aboutPage.Visibility == Visibility.Visible) {
    scanBar.ShowFloat(true);
    scanBar.SetExpanded(false);
    autoHide.Run(3400, delegate { scanBar.ShowFloat(false); });
   } else {
    scanBar.ShowFloat(false);
   }
   scanBar.ShowPage(restorePage.Visibility == Visibility.Visible);
  }

  // ───────────────────────────── 主题切换 ─────────────────────────────

  void ToggleTheme() {
   if (Reveal.Busy) return;
   var target = ThemeManager.Current == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
   var reverse = target == AppTheme.Dark;
   Reveal.Play(contentHost, overlayLayer, themeToggle, reverse, delegate {
    ThemeManager.Switch(target);
    themeToggle.Sync(true);
   });
  }

  // ───────────────────────────── 离屏自检（--shots） ─────────────────────────────

  public FrameworkElement ShotHost { get { return contentHost; } }

  bool shotSeeded;

  public void ShotSeed() {
   if (navRestore != null) navRestore.IsChecked = true;
   scanBar.ShowPage(false);
   if (shotSeeded) return;
   shotSeeded = true;
   var a = new LauncherEntry(@"D:\Game\Plain Craft Launcher 2.exe", LauncherKind.Pcl);
   a.Status = "下载功能受限，可以检查并恢复";
   RegisterEntry(a);
   var ce = new LauncherEntry(@"D:\Game\PCL CE.exe", LauncherKind.PclCe);
   ce.Status = "已绕过区域限制";
   ce.Selected = false;
   RegisterEntry(ce);
   shotCePath = ce.FullPath;
   var b = new LauncherEntry(@"D:\Game\HMCL-3.5.9.exe", LauncherKind.Hmcl);
   b.Status = "使用启动参数，不修改程序文件";
   b.Selected = false;
   RegisterEntry(b);
   RefreshDropdowns();
   list.SelectedItem = a;
   mainDropdown.SelectTag(a.FullPath, false);
   Ui.SetText(countText, "已发现 " + entries.Count + " 个");
   SetStatus("查找完成，共 " + entries.Count + " 个启动器。选择后即可执行操作。");
  }

  public void ShotTheme(AppTheme theme) {
   ThemeManager.Switch(theme);
   themeToggle.Sync(false);
  }

  /// <summary>自检用：拍干净的浅色主界面时把扫描条与悬浮卡片收起。</summary>
  public void ShotHideScan() {
   scanBar.ShowPage(false);
   scanBar.ShowFloat(false);
  }

  public void ShotScanBar(bool running) {
   scanBar.ShowPage(true);
   scanBar.Update(TimeSpan.FromSeconds(12), running ? 0.42 : 1, entries.Count, running, TimeSpan.FromSeconds(18), true);
  }

  public void ShotFloat(bool expanded) {
   scanBar.ShowPage(false);
   scanBar.ShowFloat(true);
   scanBar.Update(TimeSpan.FromSeconds(12), 0.42, entries.Count, true, TimeSpan.FromSeconds(18), true);
   if (expanded) scanBar.SetExpanded(true);
  }

  public void ShotSheet(int step, bool invalid) {
   sheet.CloseOnScrim = false;
   sheetOperation = LauncherOperation.Enable;
   sheet.Open(step);
   if (invalid) OpenSheetValidation();
  }

  void OpenSheetValidation() {
   if (sheetDropdown == null) return;
   sheetDropdown.SetInvalid(true);
   sheetDropdown.Shake();
   ShowHint("请先选择一个启动器。");
  }

  public void ShotSheetStep(int step) { sheet.GoTo(step, 1); }
  public void ShotCloseSheet() { sheet.Close(); }
  public string ShotSheetDebug { get { return sheet.DebugInfo; } }
  public void ShotAbout() { navAbout.IsChecked = true; }

  string shotCePath;

  public void ShotSheetCe(int step) {
   sheetOperation = LauncherOperation.Enable;
   sheetTargetPath = shotCePath;
   sheet.Open(step);
  }

  public string ShotDropdownEmpty() {
   mainDropdown.SetItems(new List<DropdownItem>(), null);
   mainDropdown.Open();
   return mainDropdown.Placement;
  }

  public FrameworkElement ShotDropdownPopup { get { return mainDropdown.PopupVisual; } }

  public void ShotReselect() {
   if (entries.Count == 0) return;
   mainDropdown.Close();
   RefreshDropdowns();
   var first = entries[0];
   list.SelectedItem = first;
   mainDropdown.SelectTag(first.FullPath, false);
  }

  public void ShotToggle() { ToggleTheme(); }
 }
}
