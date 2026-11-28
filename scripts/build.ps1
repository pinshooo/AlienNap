param(
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/bin')
)

$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path -Parent $PSScriptRoot) 'src'
$icon = Join-Path (Split-Path -Parent $PSScriptRoot) 'assets/AlienNap.ico'
$framework = Join-Path ([IO.Directory]::GetParent([Environment]::SystemDirectory).FullName) 'Microsoft.NET/Framework64/v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The x64 .NET Framework compiler is required (Windows 11 with .NET Framework 4.8 or later).'
}
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
[IO.Directory]::CreateDirectory($destination) | Out-Null
$sources = Get-ChildItem -LiteralPath $src -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName
$wpf = Join-Path $framework 'WPF'
& $compiler /nologo /utf8output /target:winexe /platform:x64 /optimize+ /debug- "/out:$destination\AlienNap.exe" "/win32manifest:$src\app.manifest" "/win32icon:$icon" "/resource:$icon,AlienNap.ico" /r:System.Xml.Linq.dll /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "/r:$wpf\PresentationFramework.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\WindowsBase.dll" @sources
if ($LASTEXITCODE -ne 0) { throw 'AlienNap build failed.' }
Copy-Item -LiteralPath (Join-Path $src 'AlienNap.exe.config') -Destination $destination
Get-Item -LiteralPath (Join-Path $destination 'AlienNap.exe')
