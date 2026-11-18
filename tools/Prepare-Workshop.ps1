#Requires -Version 7.3
[CmdletBinding(DefaultParameterSetName = 'Prepare')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Prepare')]
    [string] $BuildDirectory,
    [Parameter(Mandatory, ParameterSetName = 'Prepare')]
    [string] $PckPath,
    [Parameter(Mandatory, ParameterSetName = 'Prepare')]
    [string] $Godot,
    [Parameter(Mandatory, ParameterSetName = 'Verify')]
    [switch] $Verify,
    [Parameter(Mandatory)]
    [string[]] $Destination
)

$ErrorActionPreference = 'Stop'

function Get-FileInventory([string] $Directory) {
    Get-ChildItem -File -Recurse -LiteralPath $Directory -Force |
        Sort-Object FullName |
        ForEach-Object {
            [ordered] @{
                Path = [IO.Path]::GetRelativePath($Directory, $_.FullName).Replace('\', '/')
                Sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash
            }
        }
}

function Get-ProofPath([string] $Directory) {
    Join-Path (Split-Path -Parent $Directory) ('.bbt-workshop-' + (Split-Path -Leaf $Directory) + '.json')
}

$destinations = @($Destination | ForEach-Object {
    [IO.Path]::TrimEndingDirectorySeparator($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($_))
} | Select-Object -Unique)

if ($Verify) {
    foreach ($directory in $destinations) {
        $proof = Get-ProofPath $directory
        if (!(Test-Path -LiteralPath $proof -PathType Leaf)) {
            throw "No verified workshop package for '$directory'. Run Prepare-Workshop.ps1 first."
        }
        $actual = ConvertTo-Json -InputObject @(Get-FileInventory $directory) -Depth 3 -Compress
        if ($actual -cne (Get-Content -LiteralPath $proof -Raw).Trim()) {
            throw "Workshop package changed in '$directory'. Prepare and verify it again before uploading."
        }
        Write-Output "Workshop package verified: $directory"
    }
    return
}

$build = (Get-Item -LiteralPath $BuildDirectory).FullName
$pack = (Get-Item -LiteralPath $PckPath).FullName
$engine = (Get-Item -LiteralPath $Godot).FullName
$manifestPath = Join-Path $build 'mod_manifest.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if ($manifest.id -cne 'BBT_STR' -or $manifest.pck_name -cne 'BBT_STR' -or !$manifest.has_pck -or !$manifest.has_dll) {
    throw "Expected a BBT_STR build with a DLL and PCK in the manifest at '$manifestPath'."
}

$sources = [ordered] @{
    'BBT_STR.dll' = (Join-Path $build 'BBT_STR.dll')
    'BBT_STR.pck' = $pack
    'mod_manifest.json' = $manifestPath
}
$audio = Join-Path $build 'audios'
Get-ChildItem -File -Recurse -LiteralPath $audio | ForEach-Object {
    $sources['audios/' + [IO.Path]::GetRelativePath($audio, $_.FullName).Replace('\', '/')] = $_.FullName
}
$hashes = @{}
foreach ($file in $sources.Keys) {
    $hashes[$file] = (Get-FileHash -LiteralPath $sources[$file]).Hash
}
foreach ($directory in $destinations) {
    foreach ($file in $sources.Keys) {
        if ([IO.Path]::GetFullPath((Join-Path $directory $file)) -eq $sources[$file]) {
            throw "Choose a separate build and workshop directory. Both contain '$file' at the same path."
        }
    }
}

$repo = Split-Path -Parent $PSScriptRoot
$extensions = @('.png', '.jpg', '.jpeg', '.webp', '.svg', '.ttf', '.otf', '.tres', '.tscn', '.res', '.fontdata')
$resources = @(Get-ChildItem -File -Recurse -LiteralPath (Join-Path $repo 'BBT_STR') |
    Where-Object Extension -in $extensions |
    ForEach-Object { 'res://' + [IO.Path]::GetRelativePath($repo, $_.FullName).Replace('\', '/') })
$probe = [IO.Directory]::CreateTempSubdirectory('bbt-workshop-')
try {
    Set-Content -LiteralPath (Join-Path $probe.FullName 'project.godot') -Value 'config_version=5'
    $resourceList = Join-Path $probe.FullName 'paths.txt'
    Set-Content -LiteralPath $resourceList -Value $resources -Encoding utf8
    $probeScript = Join-Path $probe.FullName 'check_workshop_pack.gd'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'check_workshop_pack.gd') -Destination $probeScript
    & $engine --headless --path $probe.FullName --script $probeScript -- $pack $resourceList
    if ($LASTEXITCODE -ne 0) {
        throw "Godot could not verify '$pack'. Workshop directories were not updated."
    }
}
finally {
    $tempParent = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())
    if ($probe.Parent.FullName -eq $tempParent -and $probe.Name.StartsWith('bbt-workshop-')) {
        Remove-Item -LiteralPath $probe.FullName -Recurse -Force
    }
}

foreach ($directory in $destinations) {
    foreach ($file in $sources.Keys) {
        $target = Join-Path $directory $file
        [IO.Directory]::CreateDirectory((Split-Path -Parent $target)) | Out-Null
        Copy-Item -LiteralPath $sources[$file] -Destination $target -Force
    }
    $inventory = @(Get-FileInventory $directory)
    $verified = @{}
    foreach ($entry in $inventory) {
        $verified[$entry.Path] = $entry.Sha256
    }
    foreach ($file in $sources.Keys) {
        if ($verified[$file] -ne $hashes[$file]) {
            throw "Workshop file '$file' differs from the checked package in '$directory'."
        }
    }
    $proof = Get-ProofPath $directory
    $pendingProof = "$proof.new"
    Set-Content -LiteralPath $pendingProof -Value (ConvertTo-Json -InputObject $inventory -Depth 3 -Compress)
    [IO.File]::Move($pendingProof, $proof, $true)
    Write-Output "Workshop package prepared: $directory"
}
