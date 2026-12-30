#requires -Version 7
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Sts2Path,
    [Parameter(Mandatory)][string] $ModPck,
    [string] $RitsuLibPath,
    [Parameter(Mandatory)][string] $WorkDirectory,
    [ValidateSet('Combat', 'Beast', 'Hive', 'Hopper', 'Kin', 'Pause', 'Bagel', 'Prophecy', 'Touch', 'Solo', 'Migration', 'Reconnect', 'Cyan', 'CyanSolo', 'Byrdonis', 'Sculpture', 'Conch', 'ConchSolo')][string] $Scenario = 'Combat',
    [Alias('DelayMs')][ValidateRange(0, 500)][int] $KinDelayMs = 0,
    [Alias('JitterMs')][ValidateRange(0, 200)][int] $KinJitterMs = 0,
    [switch] $CyanDrop,
    [switch] $ByrdonisDrop,
    [switch] $KinReturn,
    [ValidateRange(30, 900)][int] $TimeoutSeconds = 360,
    [ValidateSet('eng', 'zhs', 'zht', 'jpn')][string] $SoloLanguage = 'zhs',
    [switch] $Windowed,
    [switch] $FullCopy
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = Split-Path -Parent $PSScriptRoot
$install = (Resolve-Path -LiteralPath $Sts2Path).Path
$pck = (Resolve-Path -LiteralPath $ModPck).Path
$ritsu = if ($RitsuLibPath) { (Resolve-Path -LiteralPath $RitsuLibPath).Path }
if ($ritsu) {
    $library = Get-Content -Raw -LiteralPath (Join-Path $ritsu 'mod_manifest.json') | ConvertFrom-Json
    if ($library.id -cne 'STS2-RitsuLib') { throw 'Expected a RitsuLib mod directory for the coexistence test.' }
}
$release = Get-Content -LiteralPath (Join-Path $install 'release_info.json') -Raw | ConvertFrom-Json
$version = $release.version.TrimStart('v')

# Only immutable base game files are shared. Mods, profiles and markers are private.
$runtime = & "$PSScriptRoot/Live/Stage-Game.ps1" -Install $install -WorkDirectory $WorkDirectory -FullCopy:$FullCopy
$work = (Resolve-Path -LiteralPath $WorkDirectory).Path
$game = Join-Path $work 'game'
Write-Host ("Runtime {0}: linked {1:N1} MiB, new cache {2:N1} MiB, copied {3:N1} MiB" -f
    $runtime.Mode, ($runtime.LinkedBytes / 1MB), ($runtime.CacheAddedBytes / 1MB), ($runtime.CopiedBytes / 1MB))
$mod = (New-Item -Path (Join-Path $game 'mods/BBT_STR') -ItemType Directory).FullName
$probe = (New-Item -Path (Join-Path $game 'mods/BBT_LiveCombatProbe') -ItemType Directory).FullName
if ($ritsu) {
    Copy-Item -LiteralPath $ritsu -Destination (Join-Path $game 'mods/STS2-RitsuLib') -Recurse
}
Copy-Item -LiteralPath $pck -Destination (Join-Path $mod 'BBT_STR.pck')
Copy-Item -LiteralPath (Join-Path $repo 'mod_manifest.json') -Destination $mod
Copy-Item -LiteralPath (Join-Path $repo 'BBT_STR/audios') -Destination $mod -Recurse

$build = Join-Path $work 'build'
$buildFlags = @('-c', 'Release', '-o', $build, "-p:Sts2Path=$install", '-p:NuGetAudit=false')
dotnet build (Join-Path $repo 'BBT_STR.csproj') @buildFlags "-p:Sts2ExpectedVersion=$version" -p:DeployModOnBuild=false
dotnet build (Join-Path $PSScriptRoot 'Live/Live.csproj') @buildFlags
Copy-Item -LiteralPath (Join-Path $build 'BBT_STR.dll') -Destination $mod
Copy-Item -LiteralPath (Join-Path $build 'BBT_LiveCombatProbe.dll') -Destination $probe
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Live/mod_manifest.json') -Destination $probe

$artifacts = @('mods/BBT_STR/BBT_STR.dll', 'mods/BBT_STR/BBT_STR.pck', 'mods/BBT_STR/mod_manifest.json',
    'mods/BBT_LiveCombatProbe/BBT_LiveCombatProbe.dll', 'data_sts2_windows_x86_64/sts2.dll')
if ($ritsu) {
    $artifacts += Get-ChildItem -LiteralPath (Join-Path $game 'mods/STS2-RitsuLib') -File -Recurse |
        Where-Object { $_.Name -eq 'mod_manifest.json' -or $_.Extension -in @('.dll', '.pck') } |
        ForEach-Object { [IO.Path]::GetRelativePath($game, $_.FullName).Replace('\', '/') }
}
$metadata = [ordered]@{
    Source = git -C $repo rev-parse HEAD
    TrackedChanges = [bool](git -C $repo status --porcelain --untracked-files=no)
    Game = $release
    Runtime = $runtime
    Scenario = $Scenario
    RitsuLib = if ($ritsu) { $library.version } else { $null }
    KinDelayMs = $KinDelayMs
    KinJitterMs = $KinJitterMs
    KinReturn = [bool]$KinReturn
    CyanDrop = [bool]$CyanDrop
    ByrdonisDrop = [bool]$ByrdonisDrop
    Windowed = [bool]$Windowed
    FileHashes = [ordered]@{}
}
foreach ($file in $artifacts) {
    $metadata.FileHashes[$file] = (Get-FileHash -LiteralPath (Join-Path $game $file)).Hash
}
$metadata | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $work 'build.json')

function Start-Player([string] $role, [string] $fastMode, [int] $fps, [string] $saveMode = '') {
    $app = New-Item -Path (Join-Path $work "$role-appdata") -ItemType Directory
    $local = New-Item -Path (Join-Path $work "$role-localappdata") -ItemType Directory
    $profile = New-Item -Path (Join-Path $app.FullName 'SlayTheSpire2/default/1') -ItemType Directory
    if ($role -in @('resume', 'native', 'reload-host', 'return-host')) {
        $saves = New-Item -Path (Join-Path $profile.FullName 'modded/profile1/saves') -ItemType Directory
        $file = if ($role -in @('reload-host','return-host')) { 'current_run_mp.save' } else { 'current_run.save' }
        $source = if ($role -eq 'native') { 'resume' } elseif ($role -eq 'return-host') { 'reload-host' } else { 'host' }
        Copy-Item -LiteralPath "$work/$source-appdata/SlayTheSpire2/default/1/modded/profile1/saves/$file" -Destination $saves.FullName
    }
    $settings = @{
        schema_version = 8
        seen_ea_disclaimer = $true
        skip_intro_logo = $true
        mod_settings = @{ mods_enabled = $true }
        volume_master = 0.0
        fullscreen = $false
        fps_limit = $fps
        limit_fps_in_background = $false
    }
    if ($Scenario -in @('Touch', 'Cyan', 'CyanSolo', 'Byrdonis', 'Sculpture', 'Conch', 'ConchSolo')) {
        $settings.language = if ($role -eq 'host') { 'zhs' } else { 'jpn' }
    }
    if ($Scenario -in @('Touch', 'Cyan', 'CyanSolo', 'Byrdonis', 'Hopper', 'Sculpture', 'Conch', 'ConchSolo')) {
        $settings.window_size = if ($role -eq 'host') { @{ X = 1280; Y = 720 } } else { @{ X = 960; Y = 540 } }
    }
    if ($Scenario -eq 'Solo') {
        $settings.language = $SoloLanguage
        $settings.window_size = @{ X = 1280; Y = 720 }
        $legacy = Join-Path $profile.FullName 'mod_data/BBT_STR'
        $null = New-Item -ItemType Directory -Path "$legacy/modded/profile1" -Force
        '{"MoveUp":["R","Up"],"MultiplayerSoulOpacity":7}' | Set-Content "$legacy/danmaku_settings.json"
        '{"Version":1,"UnlockedUnix":{"Undyning":42}}' | Set-Content "$legacy/str_achievements.json"
        '{"Version":3,"ClearedByrdonisEntry":true}' | Set-Content "$legacy/modded/profile1/danmaku_tutorial"
        '{"Enabled":true}' | Set-Content "$legacy/soul_equipment_debug.json"
    }
    $settings | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $profile.FullName 'settings.save')

    $argsList = @('--force-steam=off', '--max-fps', $fps, '--log-file',
        ('"{0}"' -f (Join-Path $work "$role.log")))
    if ($saveMode) { $argsList += "--bbt-save-mode=$saveMode" }
    if ($Scenario -eq 'Solo') {
        $argsList += '--bbt-solo'
        if ($Windowed) { $argsList += @('--windowed', '--bbt-settings-shots') }
    }
    elseif ($Scenario -eq 'CyanSolo') { $argsList += '--bbt-cyan-solo' }
    elseif ($Scenario -eq 'ConchSolo') { $argsList += '--bbt-conch-solo' }
    elseif ($fastMode) { $argsList += "--fastmp=$fastMode" }
    if ($Scenario -eq 'Conch') {
        $argsList += @('--bbt-conch', "--bbt-kin-delay=$KinDelayMs", "--bbt-kin-jitter=$KinJitterMs")
    }
    if ($Windowed -and $Scenario -in @('Conch','ConchSolo')) { $argsList += @('--windowed', '--bbt-conch-shots') }
    if ($Scenario -eq 'Cyan') {
        $argsList += @('--bbt-cyan', "--bbt-kin-delay=$KinDelayMs", "--bbt-kin-jitter=$KinJitterMs")
        if ($CyanDrop) { $argsList += '--bbt-cyan-drop' }
    }
    if ($Windowed -and $Scenario -in @('Cyan','CyanSolo')) { $argsList += @('--windowed', '--bbt-cyan-shots') }
    if (!$Windowed) { $argsList += '--headless' }
    if ($Scenario -eq 'Touch') {
        $argsList += '--bbt-touch'
        if ($Windowed) { $argsList += @('--windowed', '--bbt-touch-shots') }
    }
    if ($Scenario -eq 'Beast') { $argsList += '--bbt-beast' }
    if ($Scenario -eq 'Hive') { $argsList += '--bbt-hive' }
    if ($Scenario -eq 'Hopper') {
        $argsList += '--bbt-hopper'
        if ($Windowed) { $argsList += @('--windowed', '--bbt-hopper-shots') }
    }
    if ($Scenario -eq 'Sculpture') {
        $argsList += @('--bbt-sculpture', "--bbt-kin-delay=$KinDelayMs", "--bbt-kin-jitter=$KinJitterMs")
    }
    if ($Scenario -eq 'Byrdonis') {
        $argsList += @('--bbt-byrdonis', "--bbt-kin-delay=$KinDelayMs", "--bbt-kin-jitter=$KinJitterMs")
        if ($ByrdonisDrop) { $argsList += '--bbt-byrdonis-drop' }
        if ($Windowed) { $argsList += @('--windowed', '--bbt-byrdonis-shots') }
    }
    if ($Scenario -eq 'Kin') {
        $argsList += @('--bbt-kin', "--bbt-kin-delay=$KinDelayMs", "--bbt-kin-jitter=$KinJitterMs")
        if ($KinReturn) { $argsList += '--bbt-kin-return' }
    }
    if ($Scenario -eq 'Pause') { $argsList += '--bbt-pause' }
    if ($Scenario -eq 'Bagel') { $argsList += '--bbt-gold' }
    if ($Scenario -eq 'Prophecy') { $argsList += '--bbt-prophecy' }

    $oldApp = $env:APPDATA
    $oldLocal = $env:LOCALAPPDATA
    try {
        $env:APPDATA = $app.FullName
        $env:LOCALAPPDATA = $local.FullName
        $startOptions = @{
            FilePath = Join-Path $game 'SlayTheSpire2.exe'
            WorkingDirectory = $game
            PassThru = $true
            ArgumentList = $argsList
        }
        if (!$Windowed -or $Scenario -in @('Hopper', 'Touch', 'Solo', 'Migration', 'Reconnect', 'Cyan', 'CyanSolo', 'Byrdonis', 'Sculpture', 'Conch', 'ConchSolo')) { $startOptions.WindowStyle = 'Hidden' }
        Start-Process @startOptions
    }
    finally {
        $env:APPDATA = $oldApp
        $env:LOCALAPPDATA = $oldLocal
    }
}

function Has-Line([string] $log, [string] $pattern) {
    (Test-Path -LiteralPath $log) -and (Select-String -LiteralPath $log -Pattern $pattern -Quiet)
}

function Measure-KinIntervals([string[]] $files, [int] $contacts) {
    # Only the active client sets the pace. Compare successive wall-clock
    # contacts with their 30 Hz timeline, excluding pauses between rounds.
    $owners = @{}
    $offsets = [System.Collections.Generic.List[double]]::new()
    foreach ($file in $files) {
        $previous = -1
        $pattern = '^BBT_SMOKE Kin time (\d+) (\d+) (\d+) controls=True$'
        foreach ($row in Select-String -LiteralPath $file -Pattern $pattern) {
            $fields = $row.Matches[0].Groups
            $turn = [int]$fields[1].Value
            $frame = [int]$fields[2].Value
            $timeMs = [long]$fields[3].Value
            if ($owners.ContainsKey($turn) -and $owners[$turn] -ne $file) {
                throw "Both players controlled the Kin shield on turn $turn"
            }
            $owners[$turn] = $file
            if ($turn -eq $previous) {
                $ideal = ($frame - $lastFrame) * (1000.0 / 30)
                $offsets.Add([Math]::Abs($timeMs - $lastTimeMs - $ideal))
            }
            $previous = $turn
            $lastFrame = $frame
            $lastTimeMs = $timeMs
        }
    }
    if ($owners.Count -ne 10 -or $offsets.Count -ne ($contacts - 10)) {
        throw "Incomplete Kin seat timing for $contacts contacts"
    }
    $offsets.Sort()
    $p50 = $offsets[[int][Math]::Floor($offsets.Count * 0.5)]
    $p95 = $offsets[[int][Math]::Floor($offsets.Count * 0.95)]
    Write-Output ('Kin owner intervals {0} absolute error in ms. Median {1:F1}  P95 {2:F1}  Max {3:F1}' -f
        $offsets.Count, $p50, $p95, $offsets[-1])
}

function Test-BeastPlow([string] $log) {
    $trace = Get-Content -LiteralPath $log -Raw
    $rounds = [regex]::Matches($trace, '(?s)\[BBT plow\] plow start charges=(\d+) cry=False.*?\[BBT plow\] plow done[^\r\n]*')
    $expected = @(
        'real real real',
        'real phantomA real phantomA',
        'real phantomA real real phantomA',
        'real phantomA real phantomA'
    )
    if ($rounds.Count -ne $expected.Count) {
        throw "Expected four completed enhanced plow rounds in $log"
    }

    for ($index = 0; $index -lt $rounds.Count; $index++) {
        $round = $rounds[$index].Value
        $bodies = $expected[$index].Split(' ')
        $beats = [regex]::Matches($round, '\[BBT plow\] plow (flash|charge) (\d+)/(\d+) body=(\w+)')
        if ($beats.Count -ne 2 * $bodies.Count) {
            throw "Expected one flash and one charge per beat in $log, plow round $($index + 1)"
        }

        for ($beat = 0; $beat -lt $bodies.Count; $beat++) {
            $suffix = "$($beat + 1)/$($bodies.Count) body=$($bodies[$beat])"
            if (!$beats[2 * $beat].Value.EndsWith("flash $suffix") -or
                !$beats[2 * $beat + 1].Value.EndsWith("charge $suffix")) {
                throw "Unexpected plow flash and charge ordering in $log"
            }
        }

        $bursts = [regex]::Matches($round, '\[BBT plow\] plow heart stars beat=\d+ count=\d+')
        $expectedBursts = if ($index -eq 2) { 'beat=2 count=8', 'beat=5 count=8' } else { @() }
        if (($bursts.Value -join '|') -cne (($expectedBursts | ForEach-Object { "[BBT plow] plow heart stars $_" }) -join '|')) {
            throw "Unexpected heart-star emissions in $log"
        }
    }
}

function Wait-ForLine([string] $log, [string] $pattern, [System.Diagnostics.Process] $player) {
    while ([DateTime]::UtcNow -lt $deadline) {
        if (Has-Line $log 'BBT_SMOKE failed|state divergence (detected|message received)|checksum mismatch|Failed to save run|Could not attach the Slay the Rune save extension|Exception starting multiplayer run') {
            throw "Regression failure in $log"
        }
        if (Has-Line $log $pattern) {
            $loaded = @(Select-String -LiteralPath $log -Pattern 'BBT_STR: Slay the Rune danmaku combat loaded\.')
            $coexist = Test-Path -LiteralPath (Join-Path $game 'mods/STS2-RitsuLib/mod_manifest.json')
            if ($loaded.Count -ne 1 -or (Has-Line $log 'RitsuLib Version:') -ne $coexist) {
                throw "Unexpected mod load in $log"
            }
            return
        }
        if ($player.HasExited) { throw "Player exited before '$pattern' in $log" }
        Start-Sleep -Milliseconds 250
    }
    throw "Timed out waiting for '$pattern' in $log"
}

function Close-ProbeProcess([System.Diagnostics.Process] $player) {
    if ($null -eq $player) { return }
    if (!$player.HasExited) {
        $player.Kill()
        $player.WaitForExit()
    }
    $player.Dispose()
}

function Test-RunMigration {
    $expected = ''
    foreach ($role in 'host', 'resume', 'native') {
        $log = Join-Path $work "$role.log"
        $mode = if ($role -eq 'host') { 'write' } else { 'resume' }
        $player = Start-Player $role '' 60 $mode
        try {
            Wait-ForLine $log "Preloading 'Common' Complete" $player
            $marker = Join-Path $game "$mode-ready"
            if (!(Test-Path -LiteralPath $marker)) { New-Item -Path $marker -ItemType File | Out-Null }
            Wait-ForLine $log '^BBT_SMOKE complete$' $player
            $line = (Select-String -LiteralPath $log -Pattern "^BBT_SMOKE save $mode (.+)$").Matches
            if (!$line) { throw "Missing save fingerprint in $log" }
            $actual = $line[0].Groups[1].Value
            if ($expected -and $actual -cne $expected) { throw "Different save progress in $log" }
            $expected = $actual
            if ($role -ne 'host' -and !(Has-Line $log '^BBT_SMOKE run packet and replay passed$')) {
                throw "Save protocol check failed in $log"
            }
        } finally { Close-ProbeProcess $player }
        Remove-Item -LiteralPath $marker

        $path = "$work/$role-appdata/SlayTheSpire2/default/1/modded/profile1/saves/current_run.save"
        $doc = [System.Text.Json.Nodes.JsonNode]::Parse([IO.File]::ReadAllText($path))
        if ($null -eq $doc['_bbt_str']) { throw "Missing extension in $path" }
        if ($role -eq 'host') {
            # Recreate the version-one slot layout inside the disposable fixture only.
            $old = [System.Text.Json.Nodes.JsonNode]::Parse('{"version":1,"run_saved_data":{"BBT_STR":{}}}')
            foreach ($key in 'moss_room', 'soul_equipment') {
                $slot = [System.Text.Json.Nodes.JsonNode]::Parse('{"schema":1,"kind":"run"}')
                $slot['data'] = [System.Text.Json.Nodes.JsonNode]::Parse($doc['_bbt_str'][$key].ToJsonString())
                $old['run_saved_data']['BBT_STR'][$key] = $slot
            }
            $old['run_saved_data']['BBT_STR']['moss_room']['data']['PrivateProbe'] = [System.Text.Json.Nodes.JsonNode]::Parse('42')
            $old['run_saved_data']['OtherMod'] = [System.Text.Json.Nodes.JsonNode]::Parse('{"slot":{"schema":1,"kind":"run","data":{"Extra":123}}}')
            $doc['_ritsulib'] = $old
            $null = $doc.AsObject().Remove('_bbt_str')
            [IO.File]::WriteAllText($path, $doc.ToJsonString())
        }
        else {
            $slots = $doc['_ritsulib']['run_saved_data']
            if ($slots['OtherMod']['slot']['data']['Extra'].ToString() -cne '123' -or
                $doc['_bbt_str']['moss_room']['PrivateProbe'].ToString() -cne '42') {
                throw "Lost private or unrelated metadata in $path"
            }
            if (!$ritsu -and $null -ne $slots['BBT_STR']) { throw "Did not migrate both old slots in $path" }
        }
        "Verified $role $actual"
    }
    "PASS Migration on $version. Logs and build hashes are in $work"
}

function Test-RunReconnect {
    $hostProc = $guestProc = $newGuest = $null
    $hostReadLog = Join-Path $work 'reload-host.log'
    $guestReadLog = Join-Path $work 'reload-guest.log'
    $newGuestLog = Join-Path $work 'rejoin.log'
    try {
        $hostProc = Start-Player 'host' 'host_standard' 60 'seed'
        Wait-ForLine $hostLog 'main menu loaded \(complete\)' $hostProc
        $guestProc = Start-Player 'guest' 'join' 100 'seed'
        Wait-ForLine $hostLog '^BBT_SMOKE multiplayer saved ' $hostProc
        Wait-ForLine $guestLog '^BBT_SMOKE initial guest connected$' $guestProc
        $original = (Select-String -LiteralPath $hostLog -Pattern '^BBT_SMOKE multiplayer saved (.+)$').Matches[0].Groups[1].Value
        Close-ProbeProcess $guestProc
        $guestProc = $null
        Close-ProbeProcess $hostProc
        $hostProc = $null

        $hostProc = Start-Player 'reload-host' 'load' 60 'reload'
        Wait-ForLine $hostReadLog 'main menu loaded \(complete\)' $hostProc
        $guestProc = Start-Player 'reload-guest' 'join' 100 'reload'
        Wait-ForLine $hostReadLog '^BBT_SMOKE resumed combat ' $hostProc
        Wait-ForLine $guestReadLog '^BBT_SMOKE resumed combat ' $guestProc
        foreach ($log in $hostReadLog, $guestReadLog) {
            foreach ($stage in 'loaded lobby', 'loaded run', 'resumed combat') {
                if (!(Has-Line $log ("^BBT_SMOKE $stage " + [regex]::Escape($original) + '$'))) {
                    throw "$stage did not restore the saved progression in $log"
                }
            }
        }
        Close-ProbeProcess $guestProc
        $guestProc = $null
        Wait-ForLine $hostReadLog '^BBT_SMOKE host ready for rejoin ' $hostProc
        $newGuest = Start-Player 'rejoin' 'join' 100 'receive'
        Wait-ForLine $newGuestLog '^BBT_SMOKE rejoin response ' $newGuest
        $expected = $original.Replace('/17/', '/29/')
        if (!(Has-Line $newGuestLog ('^BBT_SMOKE rejoin response ' + [regex]::Escape($expected) + '$'))) {
            throw 'Rejoin response was stale'
        }
        "Lobby and resumed combat matched $original"
        "Live rejoin response matched $expected"

        # The current game declines direct entry into a running session. Recreate
        # its saved lobby, then verify both players can actually take a turn.
        Close-ProbeProcess $newGuest
        $newGuest = $null
        Close-ProbeProcess $hostProc
        $hostProc = $null
        $hostLog2 = Join-Path $work 'return-host.log'
        $guestLog2 = Join-Path $work 'return-guest.log'
        $hostProc = Start-Player 'return-host' 'load' 60 'recover'
        Wait-ForLine $hostLog2 'main menu loaded \(complete\)' $hostProc
        $guestProc = Start-Player 'return-guest' 'join' 100 'recover'
        Wait-ForLine $hostLog2 '^BBT_SMOKE complete$' $hostProc
        Wait-ForLine $guestLog2 '^BBT_SMOKE complete$' $guestProc
        foreach ($log in $hostLog2,$guestLog2) {
            if (!(Has-Line $log ('^BBT_SMOKE recovered turn ' + [regex]::Escape($original) + '$'))) {
                throw "Failed to recover the checkpoint in $log"
            }
        }
        foreach ($log in $hostReadLog, $guestReadLog, $hostLog2, $guestLog2) {
            if (Has-Line $log 'LobbyPlayerSetReadyMessage, but no message handlers') {
                throw "A peer missed the ready message in $log"
            }
        }
        $a = @(Select-String -LiteralPath $hostLog2 -Pattern '^BBT_SMOKE checksum ' | ForEach-Object Line)
        $b = @(Select-String -LiteralPath $guestLog2 -Pattern '^BBT_SMOKE checksum ' | ForEach-Object Line)
        if (!$a.Count -or ($a -join '|') -cne ($b -join '|')) { throw 'Post-reconnect checksums differ' }
        "Recovered both players from the saved lobby and matched $($a.Count) checksums"
        "PASS Reconnect on $version. Logs and build hashes are in $work"
    } finally {
        foreach ($player in $newGuest, $guestProc, $hostProc) { Close-ProbeProcess $player }
    }
}

$hostPlayer = $guestPlayer = $null
$hostLog = Join-Path $work 'host.log'
$guestLog = Join-Path $work 'guest.log'
$deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
try {
    if ($Scenario -eq 'Migration') {
        Test-RunMigration
        return
    }
    if ($Scenario -eq 'Reconnect') {
        Test-RunReconnect
        return
    }
    $hostPlayer = Start-Player 'host' 'host_standard' 60
    Wait-ForLine $hostLog 'main menu loaded \(complete\)' $hostPlayer
    if ($Scenario -in @('Solo','CyanSolo','ConchSolo')) {
        Wait-ForLine $hostLog "Preloading 'Common' Complete" $hostPlayer
        New-Item -Path (Join-Path $game 'solo-ready') -ItemType File | Out-Null
        Wait-ForLine $hostLog '^BBT_SMOKE complete$' $hostPlayer
        if ($Scenario -eq 'ConchSolo') {
            if (!(Has-Line $hostLog '^BBT_SMOKE Conch solo passed$') -or
                (Has-Line $hostLog 'BBT_SMOKE failed|SHADER ERROR|ERROR: System\.|弹幕收尾超时|弹幕清场或命中结算超时')) {
                throw "Conch solo failed in $hostLog"
            }
            Select-String -LiteralPath $hostLog -Pattern '^BBT_SMOKE Conch result' | ForEach-Object Line
            "PASS ConchSolo on $version. Logs and build hashes are in $work"
            return
        }
        if ($Scenario -eq 'CyanSolo') {
            if (!(Has-Line $hostLog '^BBT_SMOKE Cyan solo passed$') -or
                @(Select-String -LiteralPath $hostLog -Pattern 'FuzzyWurm acid volley spawn=True').Count -ne 9 -or
                (Has-Line $hostLog 'BBT_SMOKE failed|时停提前结束|时停演出启动失败|SHADER ERROR')) {
                throw "Cyan solo failed in $hostLog"
            }
            Select-String -LiteralPath $hostLog -Pattern '^BBT_SMOKE ' | ForEach-Object Line
            "PASS CyanSolo on $version. Logs and build hashes are in $work"
            return
        }
        if (!(Has-Line $hostLog '^BBT_SMOKE native card return, tooltip and end-of-turn exhaustion passed$') -or
            !(Has-Line $hostLog '^BBT_SMOKE Cyan practice stopped, cut eight and reset in isolation$') -or
            !(Has-Line $hostLog '^BBT_SMOKE native shared events, egg and Flowery passed$') -or
            !(Has-Line $hostLog '^BBT_SMOKE native test enemy visuals passed$') -or
            !(Has-Line $hostLog '^BBT_SMOKE solo retry and give up passed$') -or
            !(Has-Line $hostLog '^BBT_SMOKE paused settings passed$') -or
            (Has-Line $hostLog 'StrAudio: failed to preload|BBT_SMOKE failed|OnEnded called twice|Failed to save run|ERROR: System\.|Encountered exception loading the creature visuals|Falling back to error scene')) {
            throw "Solo regression in $hostLog"
        }
        $legacy = Join-Path $work 'host-appdata/SlayTheSpire2/default/1/mod_data/BBT_STR'
        if ((Get-Content -Raw -LiteralPath "$legacy/danmaku_settings.json").Trim() -cne '{"MoveUp":["R","Up"],"MultiplayerSoulOpacity":7}' -or
            (Get-Content -Raw -LiteralPath "$legacy/str_achievements.json").Trim() -cne '{"Version":1,"UnlockedUnix":{"Undyning":42}}') {
            throw 'Legacy controls or achievements were modified'
        }
        $native = Get-ChildItem -LiteralPath (Split-Path $legacy) -Directory -Filter 'bbt_str-*' |
            Select-Object -First 1 -ExpandProperty FullName
        if (!$native) { $native = $legacy + '/standalone' } else { $native += '/data' }
        $keys = Get-Content -LiteralPath "$native/danmaku_settings.json" -Raw | ConvertFrom-Json
        $badges = Get-Content -LiteralPath "$native/str_achievements.json" -Raw | ConvertFrom-Json
        if (($keys.MoveUp -join ',') -cne 'Q,Up,K' -or $keys.TouchLayouts.Count -ne 8 -or
            $badges.UnlockedUnix.Undying -ne 42 -or !$badges.UnlockedUnix.ButItRefused -or $badges.RunFingerprint) {
            throw "Saved controls or achievements differ in $native"
        }
        Select-String -LiteralPath $hostLog -Pattern '^BBT_SMOKE ' | ForEach-Object Line
        Write-Output "PASS Solo on $version. Logs and build hashes are in $work"
        return
    }
    $guestPlayer = Start-Player 'guest' 'join' 100

    $logs = @($hostLog, $guestLog)
    if ($Scenario -eq 'Touch') {
        # Wait for both asset queues before starting the first fight.
        Wait-ForLine $hostLog "Preloading 'Common' Complete" $hostPlayer
        Wait-ForLine $guestLog "Preloading 'Common' Complete" $guestPlayer
        New-Item -Path (Join-Path $game 'touch-ready') -ItemType File | Out-Null
    }
    if ($Scenario -eq 'Prophecy') {
        Wait-ForLine $hostLog '^BBT_SMOKE prophecy map ready$' $hostPlayer
        Wait-ForLine $guestLog '^BBT_SMOKE prophecy map ready$' $guestPlayer
        New-Item -Path (Join-Path $game 'prophecy-ready') -ItemType File | Out-Null
    }
    if ($Scenario -eq 'Byrdonis' -and $ByrdonisDrop) {
        Wait-ForLine $guestLog '^BBT_SMOKE Byrdonis guest left A$' $guestPlayer
        Wait-ForLine $hostLog '^BBT_SMOKE Byrdonis host reached B after disconnect$' $hostPlayer
        Wait-ForLine $hostLog '^BBT_SMOKE complete$' $hostPlayer
    }
    elseif ($Scenario -eq 'Cyan' -and $CyanDrop) {
        Wait-ForLine $guestLog "^BBT_SMOKE $Scenario guest released mid-aim$" $guestPlayer
        Wait-ForLine $hostLog "^BBT_SMOKE $Scenario host cleared wave after disconnect$" $hostPlayer
        Wait-ForLine $hostLog '^BBT_SMOKE complete$' $hostPlayer
    }
    elseif ($Scenario -eq 'Pause') {
        Wait-ForLine $hostLog '^BBT_SMOKE pause save and quit reached main menu$' $hostPlayer
        Wait-ForLine $guestLog '^BBT_SMOKE pause guest reached main menu$' $guestPlayer
    }
    elseif ($Scenario -eq 'Bagel') {
        Wait-ForLine $hostLog '^BBT_SMOKE CD Bagel awarded 14 once$' $hostPlayer
        Wait-ForLine $guestLog '^BBT_SMOKE CD Bagel awarded 14 once$' $guestPlayer
    }
    else {
        Wait-ForLine $hostLog '^BBT_SMOKE complete$' $hostPlayer
        Wait-ForLine $guestLog '^BBT_SMOKE complete$' $guestPlayer
        $healthPattern = '^BBT_SMOKE \w+ play \d+ health '
        $checksumPattern = '^BBT_SMOKE checksum '
        if ($Scenario -eq 'Prophecy') {
            $healthPattern = '^BBT_SMOKE prophecy (mixed|read) '
        }
        if ($Scenario -eq 'Touch') {
            foreach ($file in $logs) {
                if (!(Has-Line $file '^BBT_SMOKE runtime services passed')) {
                    throw "Missing input, audio and localization probe in $file"
                }
            }
        }
        if ($Scenario -eq 'Beast' -and !(Has-Line $hostLog 'BBT_SMOKE checksum .* finished action execution BBT_STR\.Combat\.DanmakuBulletResolveGameAction$')) {
            throw "The beast scenario did not execute a queued collision. See $hostLog"
        }
        if ($Scenario -eq 'Beast') {
            Test-BeastPlow $hostLog
            Test-BeastPlow $guestLog
            Write-Output 'Matched plow rounds 3, 4, 5, 4 with a flash before every charge and two heart-star bursts on both peers.'
        }
        $patterns = @($healthPattern, $checksumPattern)
        if ($Scenario -eq 'Conch') {
            $patterns += @('^BBT_SMOKE Conch emitted ', '^BBT_SMOKE Conch result ', '^BBT_SMOKE Conch region ', '^BBT_SMOKE Conch rolled ')
            foreach ($file in $logs) {
                if (Has-Line $file '弹幕收尾超时|弹幕清场或命中结算超时|ERROR: System\.') { throw "Conch error in $file" }
            }
        }
        if ($Scenario -eq 'Hopper') { $patterns += '^BBT_SMOKE Hopper result ' }
        if ($Scenario -eq 'Byrdonis') { $patterns += '^BBT_SMOKE Byrdonis room ' }
        if ($Scenario -eq 'Sculpture') {
            $patterns += '^BBT_SMOKE Sculpture verdict '
            foreach ($file in $logs) {
                if (Has-Line $file '弹幕收尾超时|弹幕清场或命中结算超时') { throw "Sculpture cleanup timed out in $file" }
            }
        }
        if ($Scenario -eq 'Cyan') { $patterns += @('^BBT_SMOKE Cyan frozen ', '^BBT_SMOKE Cyan thawed ') }
        if ($Scenario -eq 'Kin') {
            $patterns += @('^BBT_SMOKE Kin shield ', '^BBT_SMOKE Kin contact ')
            $expectedContacts = if ($KinReturn) { 135 } else { 132 }
            Measure-KinIntervals $logs $expectedContacts
            $lastSide = if ($KinReturn) { 'Left' } else { 'Right' }
            foreach ($file in $logs) {
                if (!(Has-Line $file "^BBT_SMOKE Kin contact 8 164 $lastSide blocked=True")) {
                    throw "The seated player did not catch the last charge in $file"
                }
            }
            if (!(Has-Line $hostLog 'BBT_SMOKE checksum .* finished action execution BBT_STR\.Combat\.DanmakuBulletResolveGameAction$')) {
                throw "The Kin did not resolve any queued hits. See $hostLog"
            }
        }
        foreach ($pattern in $patterns) {
            $hostRows = @(Select-String -LiteralPath $hostLog -Pattern $pattern | ForEach-Object Line)
            $guestRows = @(Select-String -LiteralPath $guestLog -Pattern $pattern | ForEach-Object Line)
            $newline = [Environment]::NewLine
            if ($hostRows.Count -eq 0 -or ($hostRows -join $newline) -cne ($guestRows -join $newline)) {
                throw "Host and guest disagree for '$pattern'. Logs are in $work"
            }
            Write-Output "Matched $($hostRows.Count) records for '$pattern'"
        }
    }
    $errors = @(
        '时停提前结束|时停演出启动失败|SHADER ERROR'
        'BBT_SMOKE failed|state divergence (detected|message received)|checksum mismatch'
        'Exception starting multiplayer run|Attempted to send message .*MapDrawing(ModeChanged)?Message .*not connected'
        'Local player not found in combat|OnEnded called twice|ERROR: Node not found: "%(Visuals|Bounds|IntentPos|CenterPos)"'
        'StrAudio: failed to preload|Missing game table |Cannot set parameter ringing|DanmakuCombatSounds: (failed to preload|.*sfx not found)'
        'Prophecy: (cannot preview|portrait unavailable|stopped portrait)'
    )
    if ($Scenario -eq 'Prophecy') {
        $errors += 'RunLocationTargetedMessageBuffer.*messages for other locations'
    }
    $failure = Select-String -LiteralPath $logs -Pattern $errors | Select-Object -First 1
    if ($failure) { throw "Regression in $($failure.Path) line $($failure.LineNumber): $($failure.Line)" }
    Select-String -LiteralPath $logs -Pattern '^BBT_SMOKE (?!checksum )' | ForEach-Object { "$($_.Filename) $($_.Line)" }
    Write-Output "PASS $Scenario on $version. Logs and build hashes are in $work"
}
finally {
    foreach ($player in @($guestPlayer, $hostPlayer)) {
        if ($null -eq $player) { continue }
        if (!$player.HasExited) {
            $player.Kill()
            $player.WaitForExit()
        }
        $player.Dispose()
    }
}
