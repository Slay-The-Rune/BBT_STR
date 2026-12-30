#requires -Version 7
# Small synthetic installation. No Steam, game, network or user profiles required.
$ErrorActionPreference = 'Stop'
$stage = Join-Path $PSScriptRoot 'Stage-Game.ps1'
$parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$name = 'bbt-stage-' + [guid]::NewGuid().ToString('N')
$root = New-Item -ItemType Directory -Path (Join-Path $parent $name)
$install = Join-Path $root.FullName 'source'

function Assert-Failure([scriptblock] $Action, [string] $Expected) {
    try { & $Action } catch {
        if ($_.Exception.Message -like $Expected) { return }
        throw
    }
    throw "Expected error: $Expected"
}

try {
    $null = [IO.Directory]::CreateDirectory("$install/mods/private")
    $null = [IO.Directory]::CreateDirectory("$install/data")
    [IO.File]::WriteAllText("$install/mods/private/user.dll", 'private')
    [IO.File]::WriteAllText("$install/data/game.dll", 'code')
    [IO.File]::WriteAllText("$install/game.pck", 'pack')
    [IO.File]::WriteAllText("$install/config.json", '{}')
    [IO.File]::WriteAllText("$install/guest-room.ready", 'old')

    $first = & $stage $install "$root/run 1"
    $second = & $stage $install "$root/run 2"
    if ($first.CacheAddedBytes -ne 8 -or $second.CacheAddedBytes -ne 0 -or
        $second.LinkedFiles -ne 2 -or $second.CopiedBytes -ne 2) { throw 'Unexpected cache usage' }
    $game = "$root/run 2/game"
    if ((Test-Path -LiteralPath "$game/mods") -or (Test-Path -LiteralPath "$game/guest-room.ready")) {
        throw 'Installed mods or stale handshake copied'
    }
    if ((Get-Item -LiteralPath "$game/game.pck").LinkType -ne 'HardLink' -or
        (Get-Item -LiteralPath "$install/game.pck").LinkType -or
        (Get-Item -LiteralPath "$game/config.json").LinkType) { throw 'Isolation failure' }
    Assert-Failure { & $stage $install "$root/run 1" } 'Work directory already exists*'
    Assert-Failure { & $stage $install "$install/invalid" } 'Choose a new work directory*'

    # A same-size update must create a new blob without modifying earlier runs.
    $stamp = [IO.File]::GetLastWriteTimeUtc("$install/game.pck")
    [IO.File]::WriteAllText("$install/game.pck", 'next')
    [IO.File]::SetLastWriteTimeUtc("$install/game.pck", $stamp)
    $updated = & $stage $install "$root/run 3"
    if ($updated.CacheAddedBytes -ne 4 -or [IO.File]::ReadAllText("$game/game.pck") -ne 'pack' -or
        [IO.File]::ReadAllText("$root/run 3/game/game.pck") -ne 'next') { throw 'Stale or modified runtime' }

    $hash = (Get-FileHash -LiteralPath "$install/game.pck").Hash
    $null = [IO.Directory]::CreateDirectory("$root/other/.bbt-live-cache")
    [IO.File]::WriteAllText("$root/other/.bbt-live-cache/$hash", 'fake')
    Assert-Failure { & $stage $install "$root/other/invalid" } 'Invalid Live cache entry*'
    $private = & $stage $install "$root/other/full" -FullCopy
    if ($private.LinkedFiles -or $private.CopiedBytes -ne 10 -or
        (Get-Item -LiteralPath "$root/other/full/game/game.pck").LinkType) { throw 'Full copy failure' }
    'PASS Live staging: reuse, isolation, same-size update, corrupt cache, full copy'
} finally {
    if ($root.Name -eq $name -and $root.Parent.FullName -eq [IO.DirectoryInfo]::new($parent).FullName.TrimEnd('\','/') -and
        !($root.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $root.FullName -Recurse -Force
    }
}
