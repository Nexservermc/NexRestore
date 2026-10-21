param(
 [string]$SourcePath = (Join-Path (Split-Path $PSScriptRoot -Parent) 'assets\logo.png'),
 [string]$Target = (Join-Path (Split-Path $PSScriptRoot -Parent) 'assets\app.ico')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$srcImg = [System.Drawing.Image]::FromFile([IO.Path]::GetFullPath($SourcePath))

$images = @()
foreach ($size in $sizes) {
 $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
 $g = [System.Drawing.Graphics]::FromImage($bmp)
 $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
 $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
 $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
 $g.Clear([System.Drawing.Color]::Transparent)
 $g.DrawImage($srcImg, 0, 0, $size, $size)
 $g.Dispose()
 $images += , @($size, $bmp)
}
$srcImg.Dispose()

$stream = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter($stream)
$writer.Write([UInt16]0)              # reserved
$writer.Write([UInt16]1)              # type = icon
$writer.Write([UInt16]$images.Count)  # count

$blobs = @()
foreach ($pair in $images) {
 $size = $pair[0]; $bmp = $pair[1]
 $ms = New-Object System.IO.MemoryStream
 $bw = New-Object System.IO.BinaryWriter($ms)
 $bw.Write([UInt32]40)                # biSize
 $bw.Write([Int32]$size)              # biWidth
 $bw.Write([Int32]($size * 2))        # biHeight (xor + and)
 $bw.Write([UInt16]1)                 # biPlanes
 $bw.Write([UInt16]32)                # biBitCount
 $bw.Write([UInt32]0)                 # biCompression = BI_RGB
 $bw.Write([UInt32]($size * $size * 4))
 $bw.Write([Int32]0); $bw.Write([Int32]0)
 $bw.Write([UInt32]0); $bw.Write([UInt32]0)
 for ($y = $size - 1; $y -ge 0; $y--) {
  for ($x = 0; $x -lt $size; $x++) {
   $c = $bmp.GetPixel($x, $y)
   $bw.Write([byte]$c.B); $bw.Write([byte]$c.G); $bw.Write([byte]$c.R); $bw.Write([byte]$c.A)
  }
 }
 $maskRow = [Math]::Ceiling($size / 32.0) * 4
 for ($y = 0; $y -lt $size; $y++) { for ($i = 0; $i -lt $maskRow; $i++) { $bw.Write([byte]0) } }
 $bw.Flush()
 $blobs += , @($size, $ms.ToArray())
 $bw.Dispose(); $ms.Dispose(); $bmp.Dispose()
}

$offset = 6 + 16 * $blobs.Count
foreach ($blob in $blobs) {
 $size = $blob[0]; $data = $blob[1]
 $writer.Write([byte]($(if ($size -ge 256) { 0 } else { $size })))
 $writer.Write([byte]($(if ($size -ge 256) { 0 } else { $size })))
 $writer.Write([byte]0); $writer.Write([byte]0)
 $writer.Write([UInt16]1); $writer.Write([UInt16]32)
 $writer.Write([UInt32]$data.Length)
 $writer.Write([UInt32]$offset)
 $offset += $data.Length
}
foreach ($blob in $blobs) { $writer.Write([byte[]]$blob[1]) }
$writer.Flush()
[IO.File]::WriteAllBytes([IO.Path]::GetFullPath($Target), $stream.ToArray())
$writer.Dispose(); $stream.Dispose()
Get-Item $Target | Select-Object FullName, Length


