param(
 [string]$Click,
 [int]$Wait = 800,
 [string]$Shot,
 [switch]$Start
)
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;using System.Runtime.InteropServices;using System.Threading;
public class NxUi{
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,IntPtr e);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int c);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x,int y,int w,int z,uint f);
 [StructLayout(LayoutKind.Sequential)] public struct RECT{public int Left,Top,Right,Bottom;}
 public static void Activate(IntPtr h){ ShowWindow(h,9); SetWindowPos(h,(IntPtr)(-1),0,0,0,0,0x0003); SetForegroundWindow(h); Thread.Sleep(260); }
 public static void Click(int x,int y){ SetCursorPos(x,y); Thread.Sleep(80); mouse_event(0x0002,0,0,0,IntPtr.Zero); Thread.Sleep(50); mouse_event(0x0004,0,0,0,IntPtr.Zero); }
}
'@
$errorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$versionSource = Get-Content -Raw (Join-Path $root 'src\AppVersion.cs')
if ($versionSource -notmatch 'public const string Name = "([^"]+)"') { throw '版本号定义缺失' }
$exeName = "NexRestore-$($Matches[1])"
$exePath = Join-Path $root "release\$exeName.exe"
if ($Start) {
 Get-Process -Name $exeName -ErrorAction SilentlyContinue | Stop-Process -Force
 Start-Sleep -Milliseconds 500
 Start-Process -FilePath $exePath | Out-Null
 Start-Sleep -Seconds 4
}
$proc = Get-Process -Name $exeName
for($i=0;$i -lt 40;$i++){ $proc.Refresh(); if($proc.MainWindowHandle -ne 0){break}; Start-Sleep -Milliseconds 200 }
[NxUi]::Activate($proc.MainWindowHandle)
$r = New-Object NxUi+RECT
[NxUi]::GetWindowRect($proc.MainWindowHandle,[ref]$r) | Out-Null
$w = $r.Right - $r.Left
$h = $r.Bottom - $r.Top
if ($Click) {
 $parts = $Click.Split(',')
 [NxUi]::Click($r.Left + [int]$parts[0], $r.Top + [int]$parts[1])
 Start-Sleep -Milliseconds $Wait
}
if ($Shot) {
 $bmp = New-Object System.Drawing.Bitmap($w,$h)
 $g = [System.Drawing.Graphics]::FromImage($bmp)
 $g.CopyFromScreen($r.Left,$r.Top,0,0,(New-Object System.Drawing.Size($w,$h)))
 $bmp.Save($Shot,[System.Drawing.Imaging.ImageFormat]::Png)
 $g.Dispose(); $bmp.Dispose()
 "shot $Shot ($w x $h)"
}
