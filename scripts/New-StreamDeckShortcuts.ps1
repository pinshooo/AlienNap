param(
    [string]$ExePath = (Join-Path $PSScriptRoot 'AlienNap.exe'),
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'Stream Deck Shortcuts'),
    [ValidateRange(0, 100)][int[]]$Brightness = @(0, 25, 50, 75, 100)
)

$ErrorActionPreference = 'Stop'
$exe = Get-Item -LiteralPath $ExePath
if ($exe.PSIsContainer -or $exe.Extension -ne '.exe') {
    throw 'ExePath must point to AlienNap.exe.'
}
if ([version]$exe.VersionInfo.FileVersion -lt [version]'1.3.0.0') {
    throw 'Use AlienNap 1.3.0 or later with CLI support.'
}

$actions = [ordered]@{
    'AlienNap - Sleep' = 'sleep'
    'AlienNap - Wake' = 'wake'
    'AlienNap - Refresh' = 'refresh'
    'AlienNap - PowerNap On' = 'powernap on'
    'AlienNap - PowerNap Off' = 'powernap off'
    'AlienNap - PowerNap Toggle' = 'powernap toggle'
    'AlienNap - 3D Text Screensaver' = 'screensaver'
}
foreach ($level in ($Brightness | Sort-Object -Unique)) {
    $actions["AlienNap - Brightness $level"] = "brightness $level"
}

$target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
foreach ($label in $actions.Keys) {
    if (Test-Path -LiteralPath (Join-Path $target "$label.lnk")) {
        throw "Shortcut already exists: $label.lnk. Choose another output directory."
    }
}
[IO.Directory]::CreateDirectory($target) | Out-Null
$shell = New-Object -ComObject WScript.Shell
foreach ($label in $actions.Keys) {
    $link = $shell.CreateShortcut((Join-Path $target "$label.lnk"))
    $link.TargetPath = $exe.FullName
    $link.Arguments = '--control ' + $actions[$label]
    $link.WorkingDirectory = $exe.DirectoryName
    $link.IconLocation = $exe.FullName + ',0'
    $link.Description = 'AlienNap Stream Deck action'
    $link.Save()
    $link.FullName
}
