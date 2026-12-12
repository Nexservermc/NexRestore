using System;
using System.Diagnostics;
using System.IO;

namespace NexRestore {
 public enum LauncherOperation { Enable, Restore, Inspect, Launch }

 public static class LauncherActions {
  /// <summary>执行操作；progress 接收 0..1 的真实进度（按文件处理阶段回报）。</summary>
  public static string Run(LauncherEntry entry, LauncherOperation operation, Action<double> progress = null) {
   if (entry.Kind == LauncherKind.PclCe) {
    switch (operation) {
     case LauncherOperation.Enable: return CePatcher.Enable(entry.FullPath, progress);
     case LauncherOperation.Restore: return CePatcher.Restore(entry.FullPath, progress);
     case LauncherOperation.Inspect: return CePatcher.Inspect(entry.FullPath, progress);
     case LauncherOperation.Launch:
      if (progress != null) progress(0.9);
      using (var process = Process.Start(new ProcessStartInfo(entry.FullPath) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(entry.FullPath) })) { }
      if (progress != null) progress(1);
      return "已启动 PCL CE。";
    }
   }
   if (entry.Kind == LauncherKind.Hmcl) {
    if (operation == LauncherOperation.Restore) return "无需文件还原；直接打开原程序即可按默认方式启动。";
    if (operation == LauncherOperation.Inspect) return "使用本次启动参数，程序文件保持原样。";
    if (progress != null) progress(0.9);
    using (var process = HmclLauncher.Start(entry.FullPath)) { }
    if (progress != null) progress(1);
    return "已附带参数启动 HMCL。";
   }
   switch (operation) {
    case LauncherOperation.Enable: return Patcher.Enable(entry.FullPath, progress);
    case LauncherOperation.Restore: return Patcher.Restore(entry.FullPath, progress);
    case LauncherOperation.Inspect: return Patcher.Inspect(entry.FullPath, progress);
    case LauncherOperation.Launch:
     if (progress != null) progress(0.9);
     using (var process = Process.Start(new ProcessStartInfo(entry.FullPath) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(entry.FullPath) })) { }
     if (progress != null) progress(1);
     return "已启动 PCL。";
    default: throw new ArgumentOutOfRangeException("operation");
   }
  }
 }
}
