$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$DistDir = Join-Path $Root 'dist'
$AssetsDir = Join-Path $Root 'assets'
$IconPath = Join-Path $AssetsDir 'app.ico'
$OutExe = Join-Path $DistDir 'CampusAutoLogin-Debug.exe'
$ManifestPath = Join-Path $Root 'app.manifest'

if (-not (Test-Path $DistDir)) { New-Item -ItemType Directory -Path $DistDir | Out-Null }
if (-not (Test-Path $IconPath)) {
    & powershell -ExecutionPolicy Bypass -File (Join-Path $Root 'build.ps1') | Out-Null
}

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
    '/define:DEBUG_DIAG',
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
    throw "调试版编译失败，退出码: $LASTEXITCODE"
}

$info = Get-Item $OutExe
Write-Host ("调试版编译成功: {0} ({1:N1} KB)" -f $info.FullName, ($info.Length / 1KB))
