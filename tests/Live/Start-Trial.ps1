#requires -Version 7.3
[CmdletBinding()]
param(
    [Parameter(Mandatory)][hashtable] $Launch,
    [Parameter(Mandatory)][string] $CacheDirectory,
    [string] $FallbackGame,
    [string] $TrialPool,
    [switch] $AdoptMatchingFiles,
    [switch] $Check,
    [ValidateRange(1, 900000)][int] $CheckTimeoutMs = 180000
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$game = Get-Item -LiteralPath $Launch.WorkingDirectory -Force
$trial = $game.Parent.FullName
$exe = Join-Path $game.FullName 'SlayTheSpire2.exe'
if ($game.Name -ne 'game' -or $game.LinkType -or $game.Parent.LinkType -or $Launch.FilePath -ne $exe) {
    throw 'Expected a private trial game directory'
}
$runtime = Join-Path $PSScriptRoot 'trial_runtime.py'
if ($TrialPool) {
    $pool = Get-Item -LiteralPath $TrialPool -Force
    if ($pool.LinkType -or !$trial.StartsWith($pool.FullName + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Expected a trial inside its own pool'
    }
}
$params = @($trial, '--cache', $CacheDirectory)
if ($FallbackGame) { $params += @('--source', $FallbackGame) }
$lock = [IO.File]::Open((Join-Path $trial '.runtime.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
$player = $null
$attached = $false
try {
    if (Get-Process -Name SlayTheSpire2 -ErrorAction SilentlyContinue | Where-Object Path -EQ $exe) {
        throw 'This trial is already running'
    }
    $attached = $true
    $mode = if ($AdoptMatchingFiles) { 'adopt' } else { 'attach' }
    & python -I -B $runtime $mode @params | Write-Verbose
    $Launch.PassThru = $true
    if ($Check) { $Launch.WindowStyle = 'Hidden' }
    $player = Start-Process @Launch
    if (!$Check) {
        $player.WaitForExit()
    } elseif (!$player.WaitForExit($CheckTimeoutMs)) {
        $player.Kill()
        $player.WaitForExit()
        throw "Trial check exceeded $CheckTimeoutMs ms"
    }
    $player
} finally {
    try {
        if ($attached -and (!$player -or $player.HasExited)) {
            & python -I -B $runtime detach @params | Write-Verbose
        }
    } finally {
        $lock.Dispose()
    }
}

# On Windows another trial may still have the same executable mapped.
# Retry only previously deferred links, under that trial's exclusive lock.
if ($TrialPool) {
    $running = @(Get-Process -Name SlayTheSpire2 -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Path)
    foreach ($group in $pool.GetDirectories()) {
        if ($group.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
        foreach ($dir in @($group) + $group.GetDirectories()) {
            if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
            if (!(Test-Path -LiteralPath "$dir/.runtime.pending" -PathType Leaf)) { continue }
            if ((Join-Path $dir.FullName 'game/SlayTheSpire2.exe') -in $running) { continue }
            try {
                $guard = [IO.File]::Open("$dir/.runtime.lock", 'Open', 'ReadWrite', 'None')
            } catch [IO.IOException] { continue }
            try {
                & python -I -B $runtime detach $dir.FullName --cache $CacheDirectory | Write-Verbose
            } catch {
                Write-Warning "Deferred cleanup for $dir failed: $_"
            } finally { $guard.Dispose() }
        }
    }
}
