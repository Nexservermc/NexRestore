param([switch]$Console, [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$cecil = Join-Path $root 'tools\cecil\lib\net40\Mono.Cecil.dll'

if (-not (Test-Path $cecil)) {
 New-Item -ItemType Directory -Force (Join-Path $root 'tools') | Out-Null
 $package = Join-Path $root 'tools\mono.cecil.nupkg'
 Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/mono.cecil/0.11.6/mono.cecil.0.11.6.nupkg' -OutFile $package
 Add-Type -AssemblyName System.IO.Compression.FileSystem
 [IO.Compression.ZipFile]::ExtractToDirectory($package, (Join-Path $root 'tools\cecil'))
}

$icon = Join-Path $root 'assets\app.ico'
if (-not (Test-Path $icon)) { & (Join-Path $PSScriptRoot 'make-icon.ps1') | Out-Null }

New-Item -ItemType Directory -Force (Join-Path $root 'release') | Out-Null
$kind = if ($Console) { 'exe' } else { 'winexe' }
$versionSource = Get-Content -Raw (Join-Path $root 'src\AppVersion.cs')
if ($versionSource -notmatch 'public const string Name = "([^"]+)"') { throw '版本号定义缺失' }
$versionName = $Matches[1]
$out = if ($Console) { 'NexRestore-CLI.exe' } else { "NexRestore-$versionName.exe" }
$outputDir = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } elseif ($Console) { Join-Path $root '.test-data' } else { Join-Path $root 'release' }
New-Item -ItemType Directory -Force $outputDir | Out-Null

$refs = @('System.dll', 'System.Core.dll', 'System.Windows.Forms.dll', 'System.Xaml.dll', 'System.Web.Extensions.dll', 'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll') |
 ForEach-Object { '/reference:' + (Join-Path $framework $_) }

$assets = @(
 "/win32icon:$icon",
 "/resource:$icon,App.ico",
 "/resource:$(Join-Path $root 'assets\logo.png'),Logo.png",
 "/resource:$(Join-Path $root 'assets\nex-bg.png'),Background.png",
 "/resource:$(Join-Path $root 'assets\nexwt-bg.png'),LightBackground.png",
 "/resource:$cecil,Mono.Cecil.dll"
)

$sources = @('AppVersion.cs', 'Branding.cs', 'Theme.cs', 'UiKit.cs', 'Widgets.cs', 'Patcher.cs', 'CePatcher.cs', 'HmclLauncher.cs', 'LauncherDiscovery.cs', 'LauncherActions.cs', 'MainWindow.cs', 'Program.cs') |
 ForEach-Object { Join-Path $root "src\$_" }

& $compiler /nologo /optimize+ /platform:anycpu "/target:$kind" "/out:$outputDir\$out" "/reference:$cecil" @assets @refs @sources
if ($LASTEXITCODE -ne 0) { throw '编译失败' }
Get-Item (Join-Path $outputDir $out) | Select-Object FullName, Length
