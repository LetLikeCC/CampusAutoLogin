$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$DistDir = Join-Path $Root 'dist'
$AssetsDir = Join-Path $Root 'assets'
$IconPath = Join-Path $AssetsDir 'app.ico'
$OutExe = Join-Path $DistDir 'CampusAutoLogin.exe'
$ManifestPath = Join-Path $Root 'app.manifest'

if (-not (Test-Path $DistDir)) { New-Item -ItemType Directory -Path $DistDir | Out-Null }
if (-not (Test-Path $AssetsDir)) { New-Item -ItemType Directory -Path $AssetsDir | Out-Null }

# 1. 生成简洁的 PNG-in-ICO 应用图标（64x64，蓝底白 Wi-Fi 弧线）
Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap(64, 64)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)

$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$r = 14; $d = $r * 2
$path.AddArc(2, 2, $d, $d, 180, 90)
$path.AddArc(62 - $d, 2, $d, $d, 270, 90)
$path.AddArc(62 - $d, 62 - $d, $d, $d, 0, 90)
$path.AddArc(2, 62 - $d, $d, $d, 90, 90)
$path.CloseFigure()

$bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(37, 99, 235))
$g.FillPath($bgBrush, $path)

$pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, 5.2)
$pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$g.DrawArc($pen, 12, 16, 40, 40, 225, 90)
$g.DrawArc($pen, 21, 25, 22, 22, 225, 90)

$dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
$g.FillEllipse($dotBrush, 28, 41, 8, 8)

$pngStream = New-Object System.IO.MemoryStream
$bmp.Save($pngStream, [System.Drawing.Imaging.ImageFormat]::Png)
$pngBytes = $pngStream.ToArray()

$icoStream = New-Object System.IO.FileStream($IconPath, [System.IO.FileMode]::Create)
$bw = New-Object System.IO.BinaryWriter($icoStream)
$bw.Write([UInt16]0)   # reserved
$bw.Write([UInt16]1)   # type = icon
$bw.Write([UInt16]1)   # count = 1
$bw.Write([Byte]64)    # width
$bw.Write([Byte]64)    # height
$bw.Write([Byte]0)     # color count
$bw.Write([Byte]0)     # reserved
$bw.Write([UInt16]1)   # planes
$bw.Write([UInt16]32)  # bpp
$bw.Write([UInt32]$pngBytes.Length)
$bw.Write([UInt32]22)  # header (6) + entry (16)
$bw.Write($pngBytes)
$bw.Close()
$icoStream.Close()
$pngStream.Dispose()
$dotBrush.Dispose()
$pen.Dispose()
$bgBrush.Dispose()
$path.Dispose()
$g.Dispose()
$bmp.Dispose()

# 2. 使用 Windows 内置 .NET Framework 4.x csc.exe 编译为单文件 EXE
$Csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $Csc)) {
    throw "未找到 C# 编译器: $Csc"
}

$Sources = @(
    (Join-Path $Root 'src\AssemblyInfo.cs'),
    (Join-Path $Root 'src\AppConfig.cs'),
    (Join-Path $Root 'src\DebugDiagnostics.cs'),
    (Join-Path $Root 'src\DrComClient.cs'),
    (Join-Path $Root 'src\UpdateChecker.cs'),
    (Join-Path $Root 'src\ModernControls.cs'),
    (Join-Path $Root 'src\MainForm.cs'),
    (Join-Path $Root 'src\Program.cs')
)

$Args = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/utf8output',
    '/platform:anycpu',
    "/out:$OutExe",
    "/win32icon:$IconPath",
    "/win32manifest:$ManifestPath",
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Net.Http.dll',
    '/reference:System.Security.dll',
    '/reference:System.Xml.dll'
) + $Sources

& $Csc @Args
if ($LASTEXITCODE -ne 0) {
    throw "编译失败，退出码: $LASTEXITCODE"
}

$info = Get-Item $OutExe
Write-Host ("编译成功: {0} ({1:N1} KB)" -f $info.FullName, ($info.Length / 1KB))
