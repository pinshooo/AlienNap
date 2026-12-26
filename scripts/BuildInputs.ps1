# Shared by the compiler and the release gate. Never expand the ZIP allowlist here.
function Get-AlienNapSources([string]$Root) {
    Get-ChildItem -LiteralPath (Join-Path $Root 'src') -File -Force |
        Where-Object { $_.Extension -eq '.cs' } | Sort-Object Name |
        ForEach-Object { 'src/' + $_.Name }
}

function Get-AlienNapDigest([string]$Path) {
    $file = Get-Item -LiteralPath $Path -Force
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected a regular file: $Path"
    }
    (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
}

function Get-AlienNapBuildInputs([string]$Root, [string[]]$Sources) {
    $names = $Sources + @('src/app.manifest','src/AlienNap.exe.config','assets/AlienNap.ico',
        'scripts/build.ps1','scripts/BuildInputs.ps1')
    foreach ($name in $names) {
        '{0}  {1}' -f (Get-AlienNapDigest (Join-Path $Root $name)), $name
    }
}

function Get-AlienNapBuildRecord([string[]]$InputsList, [string]$Bin) {
    $InputsList
    foreach ($name in 'AlienNap.exe','AlienNap.exe.config') {
        '{0}  {1}' -f (Get-AlienNapDigest (Join-Path $Bin $name)), $name
    }
}
