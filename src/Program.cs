using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
[assembly: AssemblyTitle("NexRestore")]
[assembly: AssemblyDescription("启动器下载功能恢复工具")]
[assembly: AssemblyCompany("Nexservermc")]
[assembly: AssemblyProduct("NexRestore")]
[assembly: AssemblyCopyright("Copyright © Nexservermc")]

namespace NexRestore {
 public static class Program {
  [STAThread]
  public static int Main(string[] args) {
   AppDomain.CurrentDomain.AssemblyResolve += (s, e) => {
    if (new AssemblyName(e.Name).Name != "Mono.Cecil") return null;
    using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Mono.Cecil.dll")) {
     if (stream == null) return null;
     var bytes = new byte[stream.Length];
     stream.Read(bytes, 0, bytes.Length);
     return Assembly.Load(bytes);
    }
   };
   return Run(args);
  }

  [MethodImpl(MethodImplOptions.NoInlining)]
  static int Run(string[] args) {
   if (args.Length >= 2 && args[0] == "--shots") return Shots(args[1]);
   if (args.Length >= 5 && args[0] == "--il") {
    Console.WriteLine(Patcher.Dump(args[1], args[2], args[3], int.Parse(args[4])));
    return 0;
   }
   if (args.Length >= 2 && args[0].StartsWith("--") && args[0] != "--ui") {
    var result = "";
    var exit = 0;
    try {
     switch (args[0]) {
      case "--inspect": result = Patcher.Inspect(args[1]); break;
      case "--scan": {
       var roots = args.Length >= 3 ? new[] { args[2] } : LauncherDiscovery.CommonRoots();
       var done = 0; var total = 0;
       LauncherDiscovery.Scan(roots, LauncherDiscovery.QuickOptions(), CancellationToken.None, null,
        counts => { done = counts.Done; total = counts.Total; }, null);
       result = "扫描完成：" + done + "/" + total + " 个目录";
       break;
      }
      case "--enable": result = Patcher.Enable(args[1]); break;
      case "--restore": result = Patcher.Restore(args[1]); break;
      case "--ce-inspect": result = CePatcher.Inspect(args[1]); break;
      case "--ce-probe": result = CePatcher.Probe(args[1]); break;
      case "--ce-enable": result = CePatcher.Enable(args[1]); break;
      case "--ce-restore": result = CePatcher.Restore(args[1]); break;
      default: throw new ArgumentException("未知命令");
     }
    } catch (Exception ex) { result = ex.ToString(); exit = 1; }
    Console.WriteLine(result);
    var index = Array.IndexOf(args, "--report");
    if (index >= 0 && index + 1 < args.Length) File.WriteAllText(args[index + 1], result);
    return exit;
   }
   var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
   Ui.LoadStyles(app.Resources);
   ThemeManager.Bind(app.Resources);
   var window = new MainWindow(args.Length > 0 ? args[args.Length - 1] : null);
   app.Run(window);
   return 0;
  }

  /// <summary>离屏离屏自检：渲染界面各个状态为 PNG，便于对比效果。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  static int Shots(string directory) {
   Directory.CreateDirectory(directory);
   var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
   Ui.LoadStyles(app.Resources);
   ThemeManager.Bind(app.Resources);

   var window = new MainWindow(null, new string[0]);
   window.WindowStartupLocation = WindowStartupLocation.Manual;
   window.Left = -4000;
   window.Top = 0;
   window.ShowInTaskbar = false;
   window.Show();
   Pump(600);

   window.ShotAbout();
   Pump(500);
   Save(window.ShotHost, Combine(directory, "00-about.png"));
   window.ShotSeed();
   Pump(3400);
   Save(window.ShotHost, Combine(directory, "01-dark-main.png"));

   window.ShotSheet(0, false);
   Pump(700);
   Save(window.ShotHost, Combine(directory, "05b-sheet-dark.png"));
   window.ShotCloseSheet();
   Pump(300);

   Console.WriteLine("dropdown(empty): " + window.ShotDropdownEmpty());
   Pump(400);
   Save(window.ShotDropdownPopup, Combine(directory, "01b-dropdown-empty.png"));
   window.ShotSeed();
   window.ShotReselect();
   Pump(200);

   window.ShotScanBar(true);
   Pump(320);
   Save(window.ShotHost, Combine(directory, "02-scan-bar.png"));

   window.ShotToggle();
   Pump(200);
   Save(window.ShotHost, Combine(directory, "03-reveal-mid.png"));
   Pump(900);
   window.ShotHideScan();
   Pump(320);
   Save(window.ShotHost, Combine(directory, "04-light-main.png"));

   window.ShotSheet(0, true);
   Pump(700);
   Save(window.ShotHost, Combine(directory, "05-sheet-target.png"));
   Console.WriteLine("sheet: " + window.ShotSheetDebug);

   window.ShotCloseSheet();
   Pump(300);
   window.ShotSheetCe(1);
   Pump(700);
   Save(window.ShotHost, Combine(directory, "06b-sheet-ce.png"));
   window.ShotCloseSheet();
   Pump(300);
   window.ShotSheet(0, true);
   Pump(500);
   window.ShotSheetStep(1);
   Pump(700);
   Save(window.ShotHost, Combine(directory, "06-sheet-action.png"));

   window.ShotSheetStep(2);
   Pump(700);
   Save(window.ShotHost, Combine(directory, "07-sheet-run.png"));

   window.ShotCloseSheet();
   Pump(500);
   window.ShotFloat(false);
   Pump(500);
   Save(window.ShotHost, Combine(directory, "08-float-pill.png"));

   window.ShotFloat(true);
   Pump(600);
   Save(window.ShotHost, Combine(directory, "09-float-card.png"));

   app.Shutdown();
   Console.WriteLine("shots written to " + directory);
   return 0;
  }

  static string Combine(string root, string name) { return Path.Combine(root, name); }

  static void Pump(int milliseconds) {
   var frame = new DispatcherFrame();
   var timer = new DispatcherTimer(DispatcherPriority.Background);
   timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
   timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
   timer.Start();
   Dispatcher.PushFrame(frame);
  }

  static void Save(FrameworkElement host, string path) {
   host.UpdateLayout();
   var dpi = VisualTreeHelper.GetDpi(host);
   var width = (int)Math.Round(host.ActualWidth * dpi.DpiScaleX);
   var height = (int)Math.Round(host.ActualHeight * dpi.DpiScaleY);
   if (width <= 0 || height <= 0) return;
   var bitmap = new RenderTargetBitmap(width, height, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
   bitmap.Render(host);
   var encoder = new PngBitmapEncoder();
   encoder.Frames.Add(BitmapFrame.Create(bitmap));
   using (var stream = File.Create(path)) encoder.Save(stream);
  }
 }
}
