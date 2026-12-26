param(
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/bin')
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'BuildInputs.ps1')
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path (Split-Path -Parent $PSScriptRoot) 'src'
$icon = Join-Path (Split-Path -Parent $PSScriptRoot) 'assets/AlienNap.ico'
$framework = Join-Path ([IO.Directory]::GetParent([Environment]::SystemDirectory).FullName) 'Microsoft.NET/Framework64/v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The x64 .NET Framework compiler is required (Windows 11 with .NET Framework 4.8 or later).'
}
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
[IO.Directory]::CreateDirectory($destination) | Out-Null
foreach ($name in 'AlienNap.exe','AlienNap.exe.config','BUILD-INPUTS.sha256') {
    if (Test-Path -LiteralPath (Join-Path $destination $name)) { throw 'Use a fresh build directory.' }
}
$names = @(Get-AlienNapSources $root)
if (!$names.Count) { throw 'No C# sources.' }
$before = @(Get-AlienNapBuildInputs $root $names)
$sources = $names | ForEach-Object { Join-Path $root $_ }
$wpf = Join-Path $framework 'WPF'
& $compiler /nologo /utf8output /target:winexe /platform:x64 /optimize+ /debug- "/out:$destination\AlienNap.exe" "/win32manifest:$src\app.manifest" "/win32icon:$icon" "/resource:$icon,AlienNap.ico" /r:System.Xml.Linq.dll /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "/r:$wpf\PresentationFramework.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\WindowsBase.dll" @sources
if ($LASTEXITCODE -ne 0) { throw 'AlienNap build failed.' }
Copy-Item -LiteralPath (Join-Path $src 'AlienNap.exe.config') -Destination $destination
$after = @(Get-AlienNapBuildInputs $root @(Get-AlienNapSources $root))
if (($before -join "`n") -cne ($after -join "`n") -or
    (Get-AlienNapDigest (Join-Path $destination 'AlienNap.exe.config')) -ne (Get-AlienNapDigest (Join-Path $src 'AlienNap.exe.config'))) {
    throw 'Build inputs changed during compilation. Discard the output.'
}
Get-AlienNapBuildRecord $before $destination |
    Set-Content -LiteralPath (Join-Path $destination 'BUILD-INPUTS.sha256') -Encoding UTF8
Get-Item -LiteralPath (Join-Path $destination 'AlienNap.exe')
