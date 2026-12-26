param(
    [string]$RepositoryRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$BinaryDirectory = (Join-Path $RepositoryRoot 'artifacts/bin'),
    [string]$OutputDirectory = (Join-Path $RepositoryRoot 'artifacts/release'),
    [string]$VerifiedExeSha256
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
. (Join-Path $PSScriptRoot 'BuildInputs.ps1')
if ($VerifiedExeSha256 -notmatch '\A[0-9a-fA-F]{64}\z') { throw 'Supply -VerifiedExeSha256 from the independent test record.' }
$root = (Resolve-Path -LiteralPath $RepositoryRoot).Path
$binary = (Resolve-Path -LiteralPath $BinaryDirectory).Path
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
[IO.Directory]::CreateDirectory($destination) | Out-Null
$exe = Get-Item -LiteralPath (Join-Path $binary 'AlienNap.exe')
$version = $exe.VersionInfo.ProductVersion
if ($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+-beta\.[0-9]+$') { throw "Unexpected beta version: $version" }
$versionSource = Get-Content -LiteralPath (Join-Path $root 'src/AssemblyInfo.cs') -Encoding UTF8 -Raw
if ($versionSource -notmatch 'AssemblyInformationalVersion\("([^"]+)"\)' -or $Matches[1] -cne $version) {
    throw 'Binary and source versions differ.'
}
$bundle = Join-Path $destination "AlienNap-$version-Windows11-x64.zip"
foreach ($path in $bundle,($bundle+'.sha256')) {
    if (Test-Path -LiteralPath $path) { throw "Output already exists: $path" }
}

$items = [ordered]@{
    'AlienNap.exe' = $exe.FullName
    'BUILD-INPUTS.sha256' = Join-Path $binary 'BUILD-INPUTS.sha256'
    'AlienNap.exe.config' = Join-Path $binary 'AlienNap.exe.config'
    'New-StreamDeckShortcuts.ps1' = Join-Path $root 'scripts/New-StreamDeckShortcuts.ps1'
}
$allowed = @(
    'README.md','README.ja.md','LICENSE','CHANGELOG.md','SECURITY.md','.gitignore',
    'assets/AlienNap.ico','assets/AlienNap.png','assets/README.md',
    'src/App.cs','src/AssemblyInfo.cs','src/Control.cs','src/Core.cs','src/ExternalSignals.cs',
    'src/History.cs','src/Language.cs','src/Native.cs','src/ProcessBoundary.cs','src/Recovery.cs',
    'src/ProofProfiles.cs','src/ProofProfilesWindow.cs',
    'src/DisplayComparison.cs','src/DisplayDetails.cs','src/DisplayModes.cs','src/DisplaySampling.cs','src/DisplayTests.cs',
    'src/Tests.cs','src/UiPreview.cs','src/app.manifest','src/AlienNap.exe.config',
    'scripts/build.ps1','scripts/BuildInputs.ps1','scripts/package.ps1','scripts/New-StreamDeckShortcuts.ps1',
    'docs/en/operation.md','docs/en/stream-deck.md','docs/en/troubleshooting.md','docs/en/upgrade-rollback.md',
    'docs/en/release-checklist.md',
    'docs/ja/operation.md','docs/ja/stream-deck.md','docs/ja/troubleshooting.md','docs/ja/upgrade-rollback.md',
    'docs/images/panel-en-410.png','docs/images/panel-ja-410.png'
)
$sources = @(Get-AlienNapSources $root)
$listed = @($allowed | Where-Object { $_ -like '*.cs' })
if (!$sources.Count -or (Compare-Object $listed $sources -CaseSensitive)) {
    throw 'Compiler sources differ from the package allowlist.'
}
foreach ($name in $allowed) { $items.Add($name,(Join-Path $root $name)) }
$digests = @{}
$hashes = foreach ($name in $items.Keys) {
    $digests[$name] = Get-AlienNapDigest $items[$name]
    '{0}  {1}' -f $digests[$name],$name
}
if ($digests['AlienNap.exe'] -ne $VerifiedExeSha256) { throw 'EXE does not match the verified SHA-256.' }
if ($digests['AlienNap.exe.config'] -ne $digests['src/AlienNap.exe.config']) { throw 'Configuration mismatch.' }

function Assert-AlienNapInputs {
    $inputsNow = @(Get-AlienNapBuildInputs $root @(Get-AlienNapSources $root))
    $record = @(Get-AlienNapBuildRecord $inputsNow $binary)
    $saved = @(Get-Content -LiteralPath $items['BUILD-INPUTS.sha256'] -Encoding UTF8)
    if (($record -join "`n") -cne ($saved -join "`n")) {
        throw 'Build record does not match the current sources or binaries.'
    }
    foreach ($row in $record) {
        if ($digests[$row.Substring(66)] -cne $row.Substring(0,64)) { throw 'Inputs changed while packaging.' }
    }
}
Assert-AlienNapInputs
$temporary = $bundle + '.' + [guid]::NewGuid().ToString('N') + '.partial'
try {
    $zip = [IO.Compression.ZipFile]::Open($temporary,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $items.Keys) {
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$items[$name],$name,[IO.Compression.CompressionLevel]::Optimal)
        }
        $entry = $zip.CreateEntry('SHA256SUMS.txt')
        $writer = New-Object IO.StreamWriter($entry.Open(),(New-Object Text.UTF8Encoding($false)))
        try { foreach ($line in $hashes) { $writer.WriteLine($line) } }
        finally { $writer.Dispose() }
    } finally { $zip.Dispose() }

    $zip = [IO.Compression.ZipFile]::OpenRead($temporary)
    try {
        if ($zip.Entries.Count -ne $items.Count + 1) { throw 'Unexpected archive entry count.' }
        foreach ($name in $items.Keys) {
            $stream = $zip.GetEntry($name).Open()
            try {
                if ((Get-FileHash -InputStream $stream -Algorithm SHA256).Hash -ne $digests[$name]) {
                    throw "ZIP hash mismatch: $name"
                }
            } finally { $stream.Dispose() }
        }
    } finally { $zip.Dispose() }
    Assert-AlienNapInputs
    if ((Get-AlienNapDigest $items['BUILD-INPUTS.sha256']) -ne $digests['BUILD-INPUTS.sha256']) { throw 'Build record changed.' }
    $line = '{0}  {1}' -f (Get-AlienNapDigest $temporary),(Split-Path -Leaf $bundle)
    [IO.File]::Move($temporary,$bundle)
    $checksum = [IO.File]::Open($bundle+'.sha256',[IO.FileMode]::CreateNew)
    try {
        $bytes = [Text.Encoding]::ASCII.GetBytes($line + "`r`n")
        $checksum.Write($bytes,0,$bytes.Length)
    } finally { $checksum.Dispose() }
} finally {
    if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary }
}
Get-Item -LiteralPath $bundle,($bundle+'.sha256')
