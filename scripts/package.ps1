param(
    [string]$RepositoryRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$BinaryDirectory = (Join-Path $RepositoryRoot 'artifacts/bin'),
    [string]$OutputDirectory = (Join-Path $RepositoryRoot 'artifacts/release')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = (Resolve-Path -LiteralPath $RepositoryRoot).Path
$binary = (Resolve-Path -LiteralPath $BinaryDirectory).Path
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
[IO.Directory]::CreateDirectory($destination) | Out-Null
$exe = Get-Item -LiteralPath (Join-Path $binary 'AlienNap.exe')
$version = $exe.VersionInfo.ProductVersion
if ($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+-beta\.[0-9]+$') { throw "Unexpected beta version: $version" }
$bundle = Join-Path $destination "AlienNap-$version-Windows11-x64.zip"
foreach ($path in $bundle,($bundle+'.sha256')) {
    if (Test-Path -LiteralPath $path) { throw "Output already exists: $path" }
}

$items = [ordered]@{
    'AlienNap.exe' = $exe.FullName
    'AlienNap.exe.config' = Join-Path $binary 'AlienNap.exe.config'
    'New-StreamDeckShortcuts.ps1' = Join-Path $root 'scripts/New-StreamDeckShortcuts.ps1'
}
$allowed = @(
    'README.md','README.ja.md','LICENSE','CHANGELOG.md','SECURITY.md','.gitignore',
    'assets/AlienNap.ico','assets/AlienNap.png','assets/README.md',
    'src/App.cs','src/AssemblyInfo.cs','src/Control.cs','src/Core.cs','src/ExternalSignals.cs',
    'src/History.cs','src/Language.cs','src/Native.cs','src/ProcessBoundary.cs','src/Recovery.cs',
    'src/ProofProfiles.cs','src/ProofProfilesWindow.cs',
    'src/Tests.cs','src/UiPreview.cs','src/app.manifest','src/AlienNap.exe.config',
    'scripts/build.ps1','scripts/package.ps1','scripts/New-StreamDeckShortcuts.ps1',
    'docs/en/operation.md','docs/en/stream-deck.md','docs/en/troubleshooting.md','docs/en/upgrade-rollback.md',
    'docs/en/release-checklist.md',
    'docs/ja/operation.md','docs/ja/stream-deck.md','docs/ja/troubleshooting.md','docs/ja/upgrade-rollback.md','docs/ja/git-identity.md',
    'docs/images/panel-en-410.png','docs/images/panel-ja-410.png'
)
foreach ($name in $allowed) { $items[$name] = Join-Path $root $name }
$hashes = foreach ($name in $items.Keys) {
    $item = Get-Item -LiteralPath $items[$name]
    if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected a regular file: $name"
    }
    '{0}  {1}' -f (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash,$name
}
$zip = [IO.Compression.ZipFile]::Open($bundle,[IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($name in $items.Keys) {
        $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$items[$name],$name,[IO.Compression.CompressionLevel]::Optimal)
    }
    $entry = $zip.CreateEntry('SHA256SUMS.txt')
    $writer = New-Object IO.StreamWriter($entry.Open(),(New-Object Text.UTF8Encoding($false)))
    try { foreach ($line in $hashes) { $writer.WriteLine($line) } }
    finally { $writer.Dispose() }
} finally { $zip.Dispose() }

$line = '{0}  {1}' -f (Get-FileHash -LiteralPath $bundle -Algorithm SHA256).Hash,(Split-Path -Leaf $bundle)
Set-Content -LiteralPath ($bundle+'.sha256') -Value $line -Encoding ASCII
Get-Item -LiteralPath $bundle,($bundle+'.sha256')
