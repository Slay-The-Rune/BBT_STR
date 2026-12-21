#requires -Version 7
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Sts2Path,
    [Parameter(Mandatory)][string] $ModPck,
    [Parameter(Mandatory)][string] $RitsuLibPath,
    [Parameter(Mandatory)][string] $WorkDirectory,
    [ValidateSet('Combat', 'Beast', 'Hive', 'Kin', 'Pause', 'Bagel', 'Prophecy', 'Touch', 'Solo')][string] $Scenario = 'Combat',
    [ValidateRange(0, 500)][int] $KinDelayMs = 0,
    [ValidateRange(0, 200)][int] $KinJitterMs = 0,
    [switch] $KinReturn,
    [ValidateRange(30, 900)][int] $TimeoutSeconds = 360,
    [ValidateSet('eng', 'zhs', 'zht', 'jpn')][string] $SoloLanguage = 'zhs',
    [switch] $Windowed
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = Split-Path -Parent $PSScriptRoot
$install = (Resolve-Path -LiteralPath $Sts2Path).Path
$pck = (Resolve-Path -LiteralPath $ModPck).Path
$ritsu = (Resolve-Path -LiteralPath $RitsuLibPath).Path
$release = Get-Content -LiteralPath (Join-Path $install 'release_info.json') -Raw | ConvertFrom-Json
$version = $release.version.TrimStart('v')

# Always use a fresh copy and fresh player profiles, never the installed mods or saves.
$work = (New-Item -Path $WorkDirectory -ItemType Directory).FullName
$game = (New-Item -Path (Join-Path $work 'game') -ItemType Directory).FullName
Get-ChildItem -LiteralPath $install -Force |
    Where-Object { $_.Name -ne 'mods' } |
    Copy-Item -Destination $game -Recurse -Force
$mod = (New-Item -Path (Join-Path $game 'mods/BBT_STR') -ItemType Directory).FullName
$probe = (New-Item -Path (Join-Path $game 'mods/BBT_LiveCombatProbe') -ItemType Directory).FullName
Copy-Item -LiteralPath $ritsu -Destination (Join-Path $game 'mods/STS2-RitsuLib') -Recurse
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
$artifacts += Get-ChildItem -LiteralPath (Join-Path $game 'mods/STS2-RitsuLib') -File -Recurse |
    Where-Object { $_.Name -eq 'mod_manifest.json' -or $_.Extension -in @('.dll', '.pck') } |
    ForEach-Object { [IO.Path]::GetRelativePath($game, $_.FullName).Replace('\', '/') }
$metadata = [ordered]@{
    Source = git -C $repo rev-parse HEAD
    TrackedChanges = [bool](git -C $repo status --porcelain --untracked-files=no)
    Game = $release
    Scenario = $Scenario
    KinDelayMs = $KinDelayMs
    KinJitterMs = $KinJitterMs
    KinReturn = [bool]$KinReturn
    Windowed = [bool]$Windowed
    FileHashes = [ordered]@{}
}
foreach ($file in $artifacts) {
    $metadata.FileHashes[$file] = (Get-FileHash -LiteralPath (Join-Path $game $file)).Hash
}
$metadata | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $work 'build.json')

function Start-Player([string] $role, [string] $fastMode, [int] $fps) {
    $app = New-Item -Path (Join-Path $work "$role-appdata") -ItemType Directory
    $local = New-Item -Path (Join-Path $work "$role-localappdata") -ItemType Directory
    $profile = New-Item -Path (Join-Path $app.FullName 'SlayTheSpire2/default/1') -ItemType Directory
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
    if ($Scenario -eq 'Touch') {
        $settings.language = if ($role -eq 'host') { 'zhs' } else { 'jpn' }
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
    if ($Scenario -eq 'Solo') {
        $argsList += '--bbt-solo'
        if ($Windowed) { $argsList += @('--windowed', '--bbt-settings-shots') }
    }
    else { $argsList += "--fastmp=$fastMode" }
    if (!$Windowed) { $argsList += '--headless' }
    if ($Scenario -eq 'Touch') {
        $argsList += '--bbt-touch'
        if ($Windowed) { $argsList += @('--windowed', '--bbt-touch-shots') }
    }
    if ($Scenario -eq 'Beast') { $argsList += '--bbt-beast' }
    if ($Scenario -eq 'Hive') { $argsList += '--bbt-hive' }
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
        if (!$Windowed -or $Scenario -in @('Touch', 'Solo')) { $startOptions.WindowStyle = 'Hidden' }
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
        if (Has-Line $log 'BBT_SMOKE failed|state divergence (detected|message received)|checksum mismatch') {
            throw "Regression failure in $log"
        }
        if (Has-Line $log $pattern) { return }
        if ($player.HasExited) { throw "Player exited before '$pattern' in $log" }
        Start-Sleep -Milliseconds 250
    }
    throw "Timed out waiting for '$pattern' in $log"
}

$hostPlayer = $guestPlayer = $null
$hostLog = Join-Path $work 'host.log'
$guestLog = Join-Path $work 'guest.log'
$deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
try {
    $hostPlayer = Start-Player 'host' 'host_standard' 60
    Wait-ForLine $hostLog 'main menu loaded \(complete\)' $hostPlayer
    if ($Scenario -eq 'Solo') {
        Wait-ForLine $hostLog "Preloading 'Common' Complete" $hostPlayer
        New-Item -Path (Join-Path $game 'solo-ready') -ItemType File | Out-Null
        Wait-ForLine $hostLog '^BBT_SMOKE complete$' $hostPlayer
        if (!(Has-Line $hostLog '^BBT_SMOKE native card return, tooltip and end-of-turn exhaustion passed$') -or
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
    if ($Scenario -eq 'Pause') {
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
