using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace NexRestore {
 public sealed class MainWindow : Window {
  readonly ObservableCollection<LauncherEntry> entries = new ObservableCollection<LauncherEntry>();
  readonly Dictionary<string, LauncherEntry> byPath = new Dictionary<string, LauncherEntry>(StringComparer.OrdinalIgnoreCase);
  readonly Grid contentHost = new Grid();
  readonly Grid overlayLayer = new Grid();
  readonly Grid root = new Grid();

  readonly ScanBar scanBar = new ScanBar();
  readonly BottomSheet sheet = new BottomSheet();
  ThemeToggle themeToggle;
  Image backdrop;
  BitmapSource darkBackground;
  BitmapSource lightBackground;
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
  int visited;
  int scanExpected = 900;

  // 弹窗步骤状态
  Dropdown sheetDropdown;
  TextBlock sheetHint;
  TextBlock runStatus;
  ScaleTransform runScale;
  Button runClose;
  string sheetTargetPath;
  LauncherOperation sheetOperation = LauncherOperation.Enable;

  bool aspectLock;

  public MainWindow(string selected) : this(selected, LauncherDiscovery.AutomaticRoots()) { }

  public MainWindow(string selected, IEnumerable<string> startupRoots) {
   Title = "NexRestore " + AppVersion.Name;
   Width = 1120;
   Height = 630;
   MinWidth = 960;
   MinHeight = 540;
   WindowStartupLocation = WindowStartupLocation.CenterScreen;
   WindowStyle = WindowStyle.None;
   Background = Brushes.Black;
   FontFamily = new FontFamily(Ui.FontName);
   FontSize = 13;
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
   if (WindowState == WindowState.Maximized) { SetWindowRgn(handle, IntPtr.Zero, true); return; }
   var dpi = VisualTreeHelper.GetDpi(this);
   var width = (int)Math.Round(ActualWidth * dpi.DpiScaleX);
   var height = (int)Math.Round(ActualHeight * dpi.DpiScaleY);
   if (width <= 0 || height <= 0) return;
   var radius = (int)Math.Round(14 * dpi.DpiScaleX);
   var region = CreateRoundRectRgn(0, 0, width + 1, height + 1, radius * 2, radius * 2);
   SetWindowRgn(handle, region, true);
  }

  protected override void OnSourceInitialized(EventArgs e) {
   base.OnSourceInitialized(e);
   UpdateWindowRegion();
  }

  DispatcherTimer regionTimer;

  /// <summary>缩放时区域重算比较贵，节流一下。</summary>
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
    if (Math.Abs(ActualHeight - target) > 2) Height = target;
   } finally { aspectLock = false; }
   UpdateWindowRegion();
  }

  // ───────────────────────────── 界面骨架 ─────────────────────────────

  void BuildUi() {
   Content = contentHost;
   contentHost.Children.Add(BuildBackground());

   var layout = new Grid();
   layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
   layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
   layout.Children.Add(BuildTitleBar());

   var body = new Grid { Margin = new Thickness(18, 0, 18, 16) };
   body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(198) });
   body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   var sidebar = BuildSidebar();
   body.Children.Add(sidebar);

   var pages = new Grid();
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
   scanBar.FloatHost.Margin = new Thickness(0, 62, 24, 0);
   scanBar.StopRequested += delegate { if (scanCancellation != null) scanCancellation.Cancel(); };
   scanBar.BackRequested += delegate { if (navRestore != null) navRestore.IsChecked = true; };
   sheet.Factory = BuildStep;
   sheet.CloseOnScrim = true;
   overlayLayer.Children.Add(sheet);
   contentHost.Children.Add(overlayLayer);

   ThemeManager.ThemeChanged += delegate {
    if (backdrop != null) backdrop.Source = ThemeManager.Current == AppTheme.Dark ? darkBackground : lightBackground;
   };
  }

  FrameworkElement BuildBackground() {
   var layer = new Grid();
   darkBackground = Soften(Branding.Image("Background.png"), 0.12);
   lightBackground = Soften(Branding.Image("LightBackground.png"), 0.12);
   backdrop = new Image {
    Source = ThemeManager.Current == AppTheme.Dark ? darkBackground : lightBackground,
    Stretch = Stretch.UniformToFill
   };
   RenderOptions.SetBitmapScalingMode(backdrop, BitmapScalingMode.HighQuality);
   layer.Children.Add(backdrop);

   var wash = new Border();
   Ui.Ref(wash, Border.BackgroundProperty, Keys.Backdrop);
   layer.Children.Add(wash);
   return layer;
  }

  /// <summary>先降采样再放大，等效于大半径模糊，比逐帧跑 BlurEffect 便宜得多。</summary>
  static BitmapSource Soften(BitmapSource source, double scale) {
   var transformed = new TransformedBitmap(source, new ScaleTransform(scale, scale));
   transformed.Freeze();
   return transformed;
  }

  FrameworkElement BuildTitleBar() {
   var bar = new Grid { Margin = new Thickness(22, 0, 12, 0) };
   bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

   var wordmark = Ui.Text("NexRestore", 16, Keys.Text, FontWeights.SemiBold);
   var badge = new Border {
    CornerRadius = new CornerRadius(6),
    Padding = new Thickness(7, 2, 7, 3),
    Margin = new Thickness(10, 1, 0, 0),
    VerticalAlignment = VerticalAlignment.Center
   };
   Ui.Ref(badge, Border.BackgroundProperty, Keys.GlassStrong);
   badge.Child = Ui.Text(AppVersion.Name, 10.5, Keys.TextDim);

   var brand = new StackPanel {
    Orientation = Orientation.Horizontal,
    VerticalAlignment = VerticalAlignment.Center
   };
   brand.Children.Add(wordmark);
   brand.Children.Add(badge);
   bar.Children.Add(brand);

   var drag = new Border { Background = Brushes.Transparent };
   drag.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) {
    if (e.ButtonState != MouseButtonState.Pressed) return;
    try { DragMove(); } catch (InvalidOperationException) { }
   };
   Grid.SetColumn(drag, 1);
   bar.Children.Add(drag);

   themeToggle = new ThemeToggle();
   themeToggle.Click += delegate { ToggleTheme(); };
   themeToggle.Sync(false);

   var minimize = IconButton("M 4 7 L 14 7");
   minimize.ToolTip = "最小化";
   minimize.Click += delegate { WindowState = WindowState.Minimized; };
   var close = IconButton("M 4 4 L 14 14 M 14 4 L 4 14");
   close.ToolTip = "关闭";
   close.Click += delegate { Close(); };

   var actions = new StackPanel {
    Orientation = Orientation.Horizontal,
    VerticalAlignment = VerticalAlignment.Center
   };
   var github = GitHubButton();
   actions.Children.Add(github);
   var gap0 = new Border { Width = 4 };
   actions.Children.Add(gap0);
   actions.Children.Add(themeToggle);
   var gap1 = new Border { Width = 6 };
   actions.Children.Add(gap1);
   actions.Children.Add(minimize);
   var gap2 = new Border { Width = 2 };
   actions.Children.Add(gap2);
   actions.Children.Add(close);
   Grid.SetColumn(actions, 2);
   bar.Children.Add(actions);

   return bar;
  }

  Button GitHubButton() {
   var button = new Button { Style = Ui.Style(Ui.BtnIcon), Width = 34, Height = 34, ToolTip = "GitHub · Nexservermc/NexRestore" };
   var mark = new System.Windows.Shapes.Path {
    Data = Geometry.Parse("M12 .297c-6.63 0-12 5.373-12 12 0 5.303 3.438 9.8 8.205 11.385.6.113.82-.258.82-.577 0-.285-.01-1.04-.015-2.04-3.338.724-4.042-1.61-4.042-1.61C4.422 18.07 3.633 17.7 3.633 17.7c-1.087-.744.084-.729.084-.729 1.205.084 1.838 1.236 1.838 1.236 1.07 1.835 2.809 1.305 3.495.998.108-.776.417-1.305.76-1.605-2.665-.3-5.466-1.332-5.466-5.93 0-1.31.465-2.38 1.235-3.22-.135-.303-.54-1.523.105-3.176 0 0 1.005-.322 3.3 1.23.96-.267 1.98-.399 3-.405 1.02.006 2.04.138 3 .405 2.28-1.552 3.285-1.23 3.285-1.23.645 1.653.24 2.873.12 3.176.765.84 1.23 1.91 1.23 3.22 0 4.61-2.805 5.625-5.475 5.92.42.36.81 1.096.81 2.22 0 1.606-.015 2.896-.015 3.286 0 .315.21.69.825.57C20.565 22.092 24 17.592 24 12.297c0-6.627-5.373-12-12-12"),
    Width = 18,
    Height = 18,
    Stretch = Stretch.Uniform,
    HorizontalAlignment = HorizontalAlignment.Center,
    VerticalAlignment = VerticalAlignment.Center
   };
   Ui.Ref(mark, Shape.FillProperty, Keys.Text);
   button.Content = mark;
   button.Click += delegate { OpenUrl(AppVersion.RepoUrl); };
   return button;
  }

  static void OpenUrl(string url) {
   try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
  }

  Button IconButton(string path) {
   var button = new Button { Style = Ui.Style(Ui.BtnIcon), Width = 34, Height = 34 };
   var shape = new System.Windows.Shapes.Path {
    Data = Geometry.Parse(path),
    StrokeThickness = 1.5,
    StrokeStartLineCap = PenLineCap.Round,
    StrokeEndLineCap = PenLineCap.Round,
    HorizontalAlignment = HorizontalAlignment.Center,
    VerticalAlignment = VerticalAlignment.Center
   };
   Ui.Ref(shape, Shape.StrokeProperty, Keys.TextDim);
   button.Content = shape;
   return button;
  }

  FrameworkElement BuildSidebar() {
   var grid = new Grid { Margin = new Thickness(0, 4, 12, 4) };
   grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
   grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

   var nav = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };
   navRestore = NavItem("启动器");
   navAbout = NavItem("关于");
   navRestore.IsChecked = true;
   navRestore.Checked += delegate { ShowPage(false); };
   navAbout.Checked += delegate { ShowPage(true); };
   nav.Children.Add(navRestore);
   nav.Children.Add(navAbout);
   grid.Children.Add(nav);

   var foot = new StackPanel { Margin = new Thickness(14, 0, 0, 6) };
   foot.Children.Add(Ui.Text("Nexservermc", 11, Keys.TextDim));
   var version = Ui.Text("版本 " + AppVersion.Name, 10.5, Keys.TextFaint);
   version.Margin = new Thickness(0, 3, 0, 0);
   foot.Children.Add(version);
   Grid.SetRow(foot, 1);
   grid.Children.Add(foot);
   return grid;
  }

  RadioButton NavItem(string text) {
   return new RadioButton { Content = text, Style = Ui.Style(Ui.Nav), GroupName = "nav" };
  }

  void ShowPage(bool about) {
   if (restorePage == null || aboutPage == null) return;
   var target = about ? aboutPage : restorePage;
   var other = about ? restorePage : aboutPage;
   if (target.Visibility == Visibility.Visible) return;
   target.Visibility = Visibility.Visible;
   other.Visibility = Visibility.Collapsed;
   Ui.Fade(target, 0, 0);
   target.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));

   if (scanning) {
    scanBar.ShowPage(!about);
    scanBar.ShowFloat(about);
    if (about) scanBar.SetExpanded(false);
   }
  }

  // ───────────────────────────── 启动器页 ─────────────────────────────

  Grid BuildRestorePage() {
   var page = new Grid { Margin = new Thickness(16, 4, 6, 0) };
   page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
   page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
   page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
   page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
   page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
   page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
   page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

   var header = new StackPanel { Margin = new Thickness(2, 0, 0, 10) };
   header.Children.Add(Ui.Text("启动器管理", 20, Keys.Text, FontWeights.SemiBold));
   var subtitle = Ui.Text("扫描并恢复 PCL / PCL CE / HMCL 的下载功能，修改前会自动备份原文件", 12, Keys.TextDim);
   subtitle.Margin = new Thickness(0, 4, 0, 0);
   header.Children.Add(subtitle);
   page.Children.Add(header);

   Grid.SetRow(scanBar.PageHost, 1);
   page.Children.Add(scanBar.PageHost);

   var targetCard = Ui.Glass(16, new Thickness(14, 13, 14, 13));
   var targetStack = new StackPanel();
   targetStack.Children.Add(Ui.Text("目标启动器", 12, Keys.TextDim));
   var targetRow = new Grid { Margin = new Thickness(0, 8, 0, 0) };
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
   btnAdd = Ui.Button("添加程序", Ui.BtnGlass, delegate { Browse(); });
   btnAdd.Height = 50;
   btnAdd.Margin = new Thickness(10, 0, 0, 0);
   btnAdd.Padding = new Thickness(18, 0, 18, 0);
   Grid.SetColumn(btnAdd, 1);
   targetRow.Children.Add(btnAdd);
   targetStack.Children.Add(targetRow);
   targetCard.Child = targetStack;
   Grid.SetRow(targetCard, 2);
   page.Children.Add(targetCard);

   var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
   btnQuick = Ui.Button("快速扫描", Ui.BtnAccent, async delegate { await Scan(LauncherDiscovery.AutomaticRoots(), true); });
   btnFolder = Ui.Button("扫描目录", Ui.BtnGlass, async delegate { await PickFolder(); });
   btnStop = Ui.Button("停止扫描", Ui.BtnGhost, delegate { if (scanCancellation != null) scanCancellation.Cancel(); });
   btnStop.IsEnabled = false;
   btnQuick.Margin = new Thickness(0, 0, 8, 0);
   btnFolder.Margin = new Thickness(0, 0, 8, 0);
   tools.Children.Add(btnQuick);
   tools.Children.Add(btnFolder);
   tools.Children.Add(btnStop);
   Grid.SetRow(tools, 3);
   page.Children.Add(tools);

   var listCard = Ui.Glass(16, new Thickness(14, 12, 10, 8));
   var listGrid = new Grid();
   listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
   listGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

   var listHead = new Grid { Margin = new Thickness(2, 0, 6, 8) };
   listHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   listHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   countText = Ui.Text("已发现 0 个启动器", 12, Keys.TextDim);
   countText.VerticalAlignment = VerticalAlignment.Center;
   listHead.Children.Add(countText);
   btnSelectAll = Ui.Ghost("全选", delegate { ToggleSelectAll(); });
   Grid.SetColumn(btnSelectAll, 1);
   listHead.Children.Add(btnSelectAll);
   listGrid.Children.Add(listHead);

   list = new ListBox {
    Background = Brushes.Transparent,
    BorderThickness = new Thickness(0),
    ItemContainerStyle = Ui.Style(Ui.RowKey),
    ItemsSource = entries,
    Padding = new Thickness(0)
   };
   ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
   list.ItemTemplate = (DataTemplate)XamlReader.Parse(ItemTemplate);
   list.SelectionChanged += delegate {
    var item = list.SelectedItem as LauncherEntry;
    if (item != null && mainDropdown != null) mainDropdown.SelectTag(item.FullPath, false);
   };
   Grid.SetRow(list, 1);
   listGrid.Children.Add(list);

   emptyHint = Ui.Text("还没有找到启动器\n点击「快速扫描」或「添加程序」开始", 12, Keys.TextFaint);
   emptyHint.TextAlignment = TextAlignment.Center;
   emptyHint.HorizontalAlignment = HorizontalAlignment.Center;
   emptyHint.VerticalAlignment = VerticalAlignment.Center;
   emptyHint.LineHeight = 22;
   Grid.SetRow(emptyHint, 1);
   listGrid.Children.Add(emptyHint);
   listCard.Child = listGrid;
   Grid.SetRow(listCard, 4);
   listCard.Margin = new Thickness(0, 10, 0, 0);
   page.Children.Add(listCard);

   var actions = new Grid { Margin = new Thickness(0, 10, 0, 0) };
   actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   btnEnable = Ui.Button("恢复所选", Ui.BtnAccent, delegate { OpenSheetFor(LauncherOperation.Enable); });
   btnRestore = Ui.Button("还原所选", Ui.BtnGlass, delegate { OpenSheetFor(LauncherOperation.Restore); });
   btnInspect = Ui.Button("检查所选", Ui.BtnGlass, delegate { OpenSheetFor(LauncherOperation.Inspect); });
   btnLaunch = Ui.Button("启动所选", Ui.BtnGlass, delegate { OpenSheetFor(LauncherOperation.Launch); });
   var row = new StackPanel { Orientation = Orientation.Horizontal };
   btnEnable.Margin = new Thickness(0, 0, 8, 0);
   btnRestore.Margin = new Thickness(0, 0, 8, 0);
   btnInspect.Margin = new Thickness(0, 0, 8, 0);
   row.Children.Add(btnEnable);
   row.Children.Add(btnRestore);
   row.Children.Add(btnInspect);
   row.Children.Add(btnLaunch);
   actions.Children.Add(row);
   Grid.SetRow(actions, 5);
   page.Children.Add(actions);

   statusText = Ui.Text("自动查找常用目录，也可以添加程序或把启动器拖进窗口。", 11, Keys.TextFaint);
   statusText.TextWrapping = TextWrapping.Wrap;
   statusText.Margin = new Thickness(2, 8, 0, 0);
   Grid.SetRow(statusText, 6);
   page.Children.Add(statusText);

   return page;
  }

  const string ItemTemplate = @"<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
 <Grid>
  <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
  <CheckBox Style='{StaticResource NxCheck}' IsChecked='{Binding Selected, Mode=TwoWay}' VerticalAlignment='Center' Margin='2,0,14,0'/>
  <StackPanel Grid.Column='1'>
   <StackPanel Orientation='Horizontal'>
    <Border CornerRadius='6' Background='{DynamicResource AccentSoft}' Padding='7,2,8,3' VerticalAlignment='Center' Margin='0,0,8,0'>
     <TextBlock Text='{Binding KindLabel}' FontSize='10.5' Foreground='{DynamicResource Accent}' FontWeight='SemiBold'/>
    </Border>
    <TextBlock Text='{Binding Name}' FontSize='13' FontWeight='SemiBold' Foreground='{DynamicResource Text}' VerticalAlignment='Center' TextTrimming='CharacterEllipsis'/>
   </StackPanel>
   <TextBlock Text='{Binding FullPath}' FontSize='10.5' Foreground='{DynamicResource TextFaint}' Margin='0,4,0,0' TextTrimming='CharacterEllipsis'/>
   <TextBlock Text='{Binding Status}' FontSize='10.5' Foreground='{DynamicResource TextDim}' Margin='0,3,0,0' TextTrimming='CharacterEllipsis'/>
  </StackPanel>
 </Grid>
</DataTemplate>";

  Grid BuildAboutPage() {
   var page = new Grid { Margin = new Thickness(16, 4, 6, 0) };
   var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
   var stack = new StackPanel { Margin = new Thickness(2, 0, 12, 24) };

   stack.Children.Add(Ui.Text("关于", 21, Keys.Text, FontWeights.SemiBold));

   var card = Ui.Glass(18, new Thickness(24, 22, 24, 24));
   card.Margin = new Thickness(0, 16, 0, 0);
   var inner = new StackPanel();

   var head = new StackPanel { Orientation = Orientation.Horizontal };
   var logoBrush = new ImageBrush(Branding.Image("Logo.png")) { Stretch = Stretch.UniformToFill };
   var logo = new Border {
    Width = 60,
    Height = 60,
    CornerRadius = new CornerRadius(16),
    Background = logoBrush,
    BorderThickness = new Thickness(1),
    VerticalAlignment = VerticalAlignment.Center
   };
   Ui.Ref(logo, Border.BorderBrushProperty, Keys.StrokeStrong);
   head.Children.Add(logo);

   var titles = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
   titles.Children.Add(Ui.Text("NexRestore", 22, Keys.Text, FontWeights.SemiBold));
   var line = Ui.Text("版本 " + AppVersion.Name + " · 作者 Nexservermc", 11.5, Keys.TextDim);
   line.Margin = new Thickness(0, 5, 0, 0);
   titles.Children.Add(line);
   head.Children.Add(titles);
   inner.Children.Add(head);

   inner.Children.Add(Divider());

   inner.Children.Add(Paragraph("为 PCL、PCL CE 与 HMCL 提供下载功能恢复的小工具。单文件运行，无需安装。"));
   inner.Children.Add(Paragraph("PCL：改写下载限制并自动备份原程序，备份文件与校验记录保存在启动器所在目录；还原时按哈希核对，文件被其他程序改动过就不会覆盖。PCL CE：改写判断区域受限的方法，不再被中国大陆区域限制拦截。HMCL 通过启动参数处理，不修改程序本体。"));

   var notes = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
   notes.Children.Add(Bullet("版权归 Nexservermc 所有。"));
   notes.Children.Add(Bullet("本工具与 Mojang Studios、Microsoft 及其关联公司无任何关系，也未获其授权或认可。"));
   notes.Children.Add(Bullet("PCL、PCL CE、HMCL 均为各自作者的作品，本工具不分发它们的程序本体。"));
   notes.Children.Add(Bullet("本项目以 Apache License 2.0 开源。"));
   notes.Children.Add(Bullet("代码来源与第三方许可署名见仓库的 NOTICE 文件。"));
   notes.Children.Add(Bullet("使用本工具修改程序文件前请自行确认风险，建议保留备份。"));
   inner.Children.Add(notes);

   card.Child = inner;
   stack.Children.Add(card);

   var compliance = Ui.Glass(18, new Thickness(22, 18, 22, 20));
   compliance.Margin = new Thickness(0, 14, 0, 0);
   var compliant = new StackPanel();
   compliant.Children.Add(Ui.Text("合规提示", 14, Keys.Danger, FontWeights.SemiBold));
   var divider = new Border { Height = 1, Margin = new Thickness(0, 12, 0, 12) };
   Ui.Ref(divider, Border.BackgroundProperty, Keys.Stroke);
   compliant.Children.Add(divider);
   compliant.Children.Add(Bullet("PCL CE 的区域限制是上游出于面向中国大陆的合规与授权考虑加入的（上游 issue #3673 / #3676），本工具仅在本机改写这一个判断。"));
   compliant.Children.Add(Bullet("请仅在你拥有或获授权的启动器与游戏环境中使用；对外分发「绕过版」可能违反 Minecraft 在中国的区域授权条款或相关法律。"));
   compliant.Children.Add(Bullet("本工具不提供、不托管任何游戏本体、启动器程序或下载源，使用后果由使用者自行承担。"));
   compliant.Children.Add(Bullet("修改程序文件前请先退出启动器并保留备份，任何操作都存在风险。"));
   compliance.Child = compliant;
   stack.Children.Add(compliance);

   var repo = Ui.Button("GitHub · Nexservermc/NexRestore", Ui.BtnGhost, delegate { OpenUrl(AppVersion.RepoUrl); });
   repo.HorizontalAlignment = HorizontalAlignment.Left;
   repo.Margin = new Thickness(0, 10, 0, 0);
   stack.Children.Add(repo);

   var copyright = Ui.Text("© " + DateTime.Now.Year + " Nexservermc. 保留所有权利。", 11, Keys.TextFaint);
   copyright.Margin = new Thickness(2, 16, 0, 0);
   stack.Children.Add(copyright);

   scroll.Content = stack;
   page.Children.Add(scroll);
   return page;
  }

  FrameworkElement Divider() {
   var border = new Border { Height = 1, Margin = new Thickness(0, 18, 0, 16) };
   Ui.Ref(border, Border.BackgroundProperty, Keys.Stroke);
   return border;
  }

  TextBlock Paragraph(string text) {
   var block = Ui.Text(text, 12.5, Keys.TextDim);
   block.TextWrapping = TextWrapping.Wrap;
   block.LineHeight = 23;
   block.Margin = new Thickness(0, 0, 0, 10);
   return block;
  }

  FrameworkElement Bullet(string text) {
   var grid = new Grid { Margin = new Thickness(0, 0, 0, 7) };
   grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   var dot = new Ellipse { Width = 5, Height = 5, Margin = new Thickness(2, 8, 10, 0), VerticalAlignment = VerticalAlignment.Top };
   Ui.Ref(dot, Shape.FillProperty, Keys.Accent);
   grid.Children.Add(dot);
   var block = Ui.Text(text, 12, Keys.TextDim);
   block.TextWrapping = TextWrapping.Wrap;
   block.LineHeight = 21;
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
   var row = new Grid { Margin = new Thickness(0, 0, 0, 16) };
   row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
   row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
   row.Children.Add(Ui.Text(title, 17, Keys.Text, FontWeights.SemiBold));
   var badge = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 3, 9, 4), VerticalAlignment = VerticalAlignment.Center };
   Ui.Ref(badge, Border.BackgroundProperty, Keys.GlassWeak);
   badge.Child = Ui.Text((step + 1) + " / 3", 10.5, Keys.TextDim);
   Grid.SetColumn(badge, 1);
   row.Children.Add(badge);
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

   sheetHint = Ui.Text("", 11.5, Keys.Danger);
   sheetHint.TextWrapping = TextWrapping.Wrap;
   sheetHint.Margin = new Thickness(2, 8, 0, 0);
   sheetHint.Visibility = Visibility.Collapsed;
   sheetHint.RenderTransform = new TranslateTransform(0, 10);
   root.Children.Add(sheetHint);

   var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
   var cancel = Ui.Button("取消", Ui.BtnGhost, delegate { sheet.Close(); });
   cancel.Padding = new Thickness(16, 9, 16, 9);
   cancel.Margin = new Thickness(0, 0, 10, 0);
   var next = Ui.Button("下一步", Ui.BtnAccent, delegate { AdvanceFromTarget(); });
   buttons.Children.Add(cancel);
   buttons.Children.Add(next);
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
   sheetHint.Text = text;
   sheetHint.Visibility = Visibility.Visible;
   sheetHint.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
   var slide = sheetHint.RenderTransform as TranslateTransform ?? new TranslateTransform();
   sheetHint.RenderTransform = slide;
   slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
   sheet.FitHeight();
  }

  void ClearInvalid() {
   if (sheetDropdown != null) sheetDropdown.SetInvalid(false);
   if (sheetHint == null || sheetHint.Visibility != Visibility.Visible) return;
   sheetHint.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180)));
   var slide = sheetHint.RenderTransform as TranslateTransform;
   if (slide != null) slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 8, TimeSpan.FromMilliseconds(200)));
   var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(210) };
   timer.Tick += delegate {
    timer.Stop();
    if (sheetHint != null) sheetHint.Visibility = Visibility.Collapsed;
    sheet.FitHeight();
   };
   timer.Start();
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
    var warn = Ui.Text("仅限自有或获授权环境使用，详见「关于 · 合规提示」。", 10.5, Keys.TextFaint);
    warn.TextWrapping = TextWrapping.Wrap;
    warn.Margin = new Thickness(2, 2, 0, 0);
    root.Children.Add(warn);
   }

   var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
   var back = Ui.Button("上一步", Ui.BtnGhost, delegate { sheet.GoTo(0, -1); });
   back.Padding = new Thickness(16, 9, 16, 9);
   back.Margin = new Thickness(0, 0, 10, 0);
   var go = Ui.Button("开始执行", Ui.BtnAccent, delegate {
    sheet.GoTo(2, 1);
    RunOperation();
   });
   buttons.Children.Add(back);
   buttons.Children.Add(go);
   root.Children.Add(buttons);
   return root;
  }

  FrameworkElement Option(LauncherOperation operation, string title, string description) {
   var stack = new StackPanel();
   stack.Children.Add(Ui.Text(title, 13, Keys.Text, FontWeights.SemiBold));
   var sub = Ui.Text(description, 11, Keys.TextDim);
   sub.TextWrapping = TextWrapping.Wrap;
   sub.Margin = new Thickness(0, 4, 0, 0);
   stack.Children.Add(sub);
   var radio = new RadioButton {
    Content = stack,
    Style = Ui.Style(Ui.Opt),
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

   runStatus = Ui.Text("准备中……", 12.5, Keys.TextDim);
   runStatus.TextWrapping = TextWrapping.Wrap;
   runStatus.LineHeight = 22;
   runStatus.MinHeight = 44;
   root.Children.Add(runStatus);

   var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 16, 0, 0) };
   Ui.Ref(track, Border.BackgroundProperty, Keys.Track);
   runScale = new ScaleTransform(0.04, 1);
   var fill = new Border { Height = 4, CornerRadius = new CornerRadius(2), RenderTransformOrigin = new Point(0, 0.5), RenderTransform = runScale };
   Ui.Ref(fill, Border.BackgroundProperty, Keys.Accent);
   var line = new Grid { ClipToBounds = true };
   line.Children.Add(track);
   line.Children.Add(fill);
   root.Children.Add(line);

   var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
   runClose = Ui.Button("完成", Ui.BtnAccent, delegate { sheet.Close(); });
   runClose.IsEnabled = false;
   buttons.Children.Add(runClose);
   root.Children.Add(buttons);
   return root;
  }

  void ResetRunProgress() {
   if (runScale == null) return;
   runScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.04, 0.55, TimeSpan.FromMilliseconds(1200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
  }

  async void RunOperation() {
   var entry = FindEntry(sheetTargetPath);
   var operation = sheetOperation;
   if (entry == null) {
    if (runStatus != null) runStatus.Text = "目标启动器已不可用，请返回上一步重新选择。";
    if (runClose != null) runClose.IsEnabled = true;
    return;
   }
   if (runClose != null) runClose.IsEnabled = false;
   ResetRunProgress();
   if (runStatus != null) runStatus.Text = "正在处理 " + entry.KindLabel + " · " + entry.Name + " ……";
   SetBusy(true);
   string result;
   try {
    result = await Task.Run(() => LauncherActions.Run(entry, operation));
    entry.Status = FirstLine(result);
   } catch (Exception ex) {
    result = "失败：" + ex.Message;
    entry.Status = "失败：" + ex.Message;
   }
   SetBusy(false);
   if (runScale != null) runScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(320)));
   if (runStatus != null) runStatus.Text = result;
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
   var items = new List<DropdownItem>();
   foreach (var entry in entries) items.Add(new DropdownItem(entry.Name, entry.KindLabel + " · " + entry.FullPath, entry.FullPath));
   return items;
  }

  void RefreshDropdowns() {
   var keep = mainDropdown.Selected != null ? mainDropdown.Selected.Tag : null;
   mainDropdown.SetItems(DropdownItems(), keep);
   if (sheetDropdown != null) {
    var keepSheet = sheetDropdown.Selected != null ? sheetDropdown.Selected.Tag : sheetTargetPath;
    sheetDropdown.SetItems(DropdownItems(), keepSheet);
   }
   countText.Text = "已发现 " + entries.Count + " 个启动器";
   if (emptyHint != null) emptyHint.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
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
   btnSelectAll.Content = entries.Count > 0 && entries.All(item => item.Selected) ? "全不选" : "全选";
  }

  void RegisterEntry(LauncherEntry entry) {
   entries.Add(entry);
   byPath[entry.FullPath] = entry;
   entry.PropertyChanged += delegate(object s, System.ComponentModel.PropertyChangedEventArgs e) {
    if (e.PropertyName == "Selected") UpdateSelectionState();
   };
   UpdateSelectionState();
   RefreshDropdowns();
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
   foreach (var file in files) {
    try {
     var entry = AddFile(file);
     if (entry == null) problems.Add("未识别：" + IOPath.GetFileName(file));
     else { count++; list.SelectedItem = entry; }
    } catch (Exception ex) { problems.Add(ex.Message); }
   }
   SetStatus("已添加 " + count + " 个程序。" + (problems.Count > 0 ? "\r\n" + string.Join("\r\n", problems) : ""));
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
   if (statusText != null) statusText.Text = text;
  }

  void SetBusy(bool value) {
   busy = value;
   foreach (var button in new[] { btnQuick, btnFolder, btnEnable, btnRestore, btnInspect, btnLaunch, btnAdd }) {
    if (button != null) button.IsEnabled = !value;
   }
   btnStop.IsEnabled = scanning;
  }

  async Task Scan(IEnumerable<string> roots, bool quick) {
   if (scanning) return;
   scanning = true;
   visited = 0;
   scanExpected = quick ? 900 : 6000;
   scanClock = Stopwatch.StartNew();
   scanCancellation = new CancellationTokenSource();

   scanTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
   scanTimer.Tick += delegate { UpdateScanUi(true); };
   scanTimer.Start();

   scanBar.ShowPage(true);
   scanBar.Update(TimeSpan.Zero, 0, entries.Count, true, TimeSpan.Zero, false);
   SetBusy(true);
   btnStop.IsEnabled = true;
   SetStatus("正在查找启动器，可随时停止。");

   try {
    var found = new Progress<LauncherEntry>(item => {
     if (!byPath.ContainsKey(item.FullPath)) RegisterEntry(item);
    });
    var counter = new Progress<int>(value => { visited = value; });
    await Task.Run(() => LauncherDiscovery.Scan(
     roots,
     quick ? LauncherDiscovery.QuickOptions() : new DiscoveryOptions(),
     scanCancellation.Token,
     item => ((IProgress<LauncherEntry>)found).Report(item),
     count => ((IProgress<int>)counter).Report(count),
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
    btnStop.IsEnabled = false;
    UpdateScanUi(false);
    RefreshDropdowns();
    AutoHideFloat();
    if (restorePage != null && restorePage.Visibility == Visibility.Visible) {
     var hide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.4) };
     hide.Tick += delegate { hide.Stop(); if (!scanning) scanBar.ShowPage(false); };
     hide.Start();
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
    fraction = Math.Min(0.97, (double)visited / Math.Max(1, scanExpected));
    if (fraction > 0.04) {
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
    var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.4) };
    timer.Tick += delegate { timer.Stop(); scanBar.ShowFloat(false); };
    timer.Start();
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
   list.SelectedItem = a;
   mainDropdown.SelectTag(a.FullPath, false);
   countText.Text = "已发现 " + entries.Count + " 个启动器";
   SetStatus("查找完成，共 " + entries.Count + " 个启动器。选择后即可执行操作。");
  }

  public void ShotTheme(AppTheme theme) {
   ThemeManager.Switch(theme);
   themeToggle.Sync(false);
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

  public void ShotSheetStep(int step) {
   sheet.GoTo(step, 1);
  }

  public void ShotCloseSheet() {
   sheet.Close();
  }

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
   var first = entries[0];
   list.SelectedItem = first;
   mainDropdown.SelectTag(first.FullPath, false);
  }

  public void ShotToggle() {
   ToggleTheme();
  }
 }
}
