#requires -Version 7
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Install,
    [Parameter(Mandatory)][string] $WorkDirectory,
    [switch] $FullCopy
)

$ErrorActionPreference = 'Stop'
$source = Get-Item -LiteralPath $Install -Force
$work = [IO.Path]::GetFullPath($WorkDirectory, $PWD.ProviderPath)
$relative = [IO.Path]::GetRelativePath($source.FullName, $work)
if (!$source.PSIsContainer -or ($work -split '[\\/]') -contains '.bbt-live-cache' -or
    (![IO.Path]::IsPathRooted($relative) -and $relative -notmatch '^\.\.([\\/]|$)')) {
    throw 'Choose a new work directory outside the installation and cache.'
}
if (Test-Path -LiteralPath $work) { throw "Work directory already exists: $work" }
foreach ($start in $source, [IO.Directory]::GetParent($work)) {
    for ($dir = $start; $dir; $dir = $dir.Parent) {
        if ($dir.Exists -and ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Refusing redirected Live path: $dir"
        }
    }
}

# Keep the cache on the output volume. Never link to the installed game.
$work = (New-Item -Path $work -ItemType Directory).FullName
$game = (New-Item -Path (Join-Path $work 'game') -ItemType Directory).FullName
$stats = [ordered]@{
    Mode = if ($FullCopy) { 'FullCopy' } else { 'HardLink' }
    LinkedFiles = 0
    LinkedBytes = 0L
    CacheAddedBytes = 0L
    CopiedBytes = 0L
}
if (!$FullCopy) {
    $cache = Join-Path (Split-Path -Parent $work) '.bbt-live-cache'
    $store = [IO.Directory]::CreateDirectory($cache)
    if ($store.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Refusing redirected Live cache: $cache"
    }
}

function New-LiveRuntimeLink([IO.FileInfo] $File, [string] $Destination) {
    $hash = (Get-FileHash -LiteralPath $File.FullName -Algorithm SHA256).Hash
    $blob = Join-Path $cache $hash
    $published = $false
    if (![IO.File]::Exists($blob)) {
        # Publish only a complete private copy. Concurrent runs can race to seed it.
        $pending = Join-Path $work ([IO.Path]::GetRandomFileName())
        try {
            [IO.File]::Copy($File.FullName, $pending)
            if ((Get-FileHash -LiteralPath $pending).Hash -ne $hash) { throw "Game changed during staging: $File" }
            try {
                [IO.File]::Move($pending, $blob)
                $stats.CacheAddedBytes += $File.Length
                $published = $true
            } catch [IO.IOException] {
                if (![IO.File]::Exists($blob)) { throw }
            }
        } finally {
            if ([IO.File]::Exists($pending)) { Remove-Item -LiteralPath $pending }
        }
    }
    $entry = Get-Item -LiteralPath $blob -Force
    if (($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $entry.Length -ne $File.Length -or (!$published -and (Get-FileHash -LiteralPath $blob).Hash -ne $hash)) {
        throw "Invalid Live cache entry: $blob. Use -FullCopy for a private run."
    }
    try {
        $null = New-Item -ItemType HardLink -Path $Destination -Target $blob
    } catch {
        throw "Cannot link $Destination. Use -FullCopy on a volume without hard links. $_"
    }
    $stats.LinkedFiles++
    $stats.LinkedBytes += $File.Length
}

function Copy-LiveDirectory([IO.DirectoryInfo] $From, [string] $To) {
    foreach ($entry in $From.EnumerateFileSystemInfos()) {
        if ($From.FullName -eq $source.FullName -and
            ($entry.Name -in 'mods','.bbt-live-cache' -or $entry.Name -match '(\.ready|-ready)$')) { continue }
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Refusing redirected game content: $entry"
        }
        $target = Join-Path $To $entry.Name
        if ($entry -is [IO.DirectoryInfo]) {
            $null = [IO.Directory]::CreateDirectory($target)
            Copy-LiveDirectory $entry $target
        } elseif (!$FullCopy -and $entry.Extension -in '.exe','.dll','.pck','.xml') {
            New-LiveRuntimeLink $entry $target
        } else {
            [IO.File]::Copy($entry.FullName, $target)
            $stats.CopiedBytes += $entry.Length
        }
    }
}

Copy-LiveDirectory $source $game
[pscustomobject]$stats
