# Slay the Rune

Slay the Rune (`BBT_STR`) brings DELTARUNE-style bullet dodging to Slay the Spire 2. Play cards as usual on your turn. When a supported enemy move starts, control your SOUL to dodge its bullet pattern.

[Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3773807190) · [Report an issue](https://github.com/Slay-The-Rune/BBT_STR/issues/new)

## Touch controls

Under **Slay the Rune → Touch Controls**, **Auto** shows the pad on mobile devices and recognized touchscreens. If a port misses detection, select **On** before the next pattern. **Off** hides it. The controls appear as the arena opens and disappear when it closes. Opening the pause menu or map releases all fingers.

Open **RitsuLib → BBT_STR → Danmaku Controls → Edit touch layout and macros**. Each SOUL and the split pair have separate layouts. Drag the stick or a button to move it. Drop one action button onto another to swap positions. Tap to change an action, resize or remove a button. **Test** shows your inputs without starting a fight. **Reset** restores only the selected layout. **Save** applies all layouts and **Cancel** discards the draft.

The blue SOUL has **Jump**, **Grab** and **Dash**. Other forms show their own actions, including **Fire** for yellow and **Freeze** for cyan. Touch buttons use the displayed action independently of physical keyboard bindings. You can slide between ordinary buttons. Moving and pressing buttons at the same time requires the port to forward multi-touch events.

Choose **+ Macro** on the blue layout to start with **SuperDash**. It presses Dash for 50 ms, then presses Jump 80 ms after the start of Dash and holds Jump for 150 ms. Edit the name directly or with **ABC**. Tap a number for precise timing. Delay is measured between press starts (0–2000 ms), with zero for simultaneous actions. Hold is independent (10–2000 ms). A repeated action needs a release frame. Actual input timing is limited by the game frame rate. The normal rules for jump and dash availability still apply.

Each layout fits up to 10 buttons plus the stick. A macro runs up to 8 steps once per tap, even after lifting your finger. Sliding onto a macro never starts it. Pausing, losing focus, changing SOUL or closing the arena clears pending actions. All inputs stay local to the SOUL.

On mobile, open **RitsuLib → BBT_STR → Danmaku Controls**. Tap **Add binding** or an existing key to open the in-game keyboard. Tap one key to record it, or choose **Cancel** to keep the current list. **Remove** affects only the selected binding. Dash also accepts Shift, Ctrl, Alt and Meta on their own.

## Prerequisites

The commands below use Windows and PowerShell 7.3 or newer.

- A local Slay the Spire 2 installation. The current minimum is 0.114.0. Use the game assemblies and `release_info.json` from the same installation. [Mod manifest](mod_manifest.json)
- .NET SDK 9.0.200 or newer. The examples were tested with the .NET 10 SDK. The project targets `net9.0`, and the regression programs need the .NET 9 runtime. [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) · [.NET 9 runtime](https://dotnet.microsoft.com/en-us/download/dotnet/9.0)
- Godot 4.5.1 **.NET** and its matching export templates for building `BBT_STR.pck`. [Godot 4.5.1 downloads](https://godotengine.org/download/archive/4.5.1-stable/)
- RitsuLib 0.6.19 or newer installed and enabled in the test game. The C# project restores its build-time package from NuGet. [RitsuLib 0.6.19 release](https://github.com/BAKAOLC/STS2-RitsuLib/releases/tag/v0.6.19)

## Build and run locally

Close the game, clone the repository, and set `$game` to your own installation directory.

```powershell
git clone https://github.com/Slay-The-Rune/BBT_STR.git
Set-Location BBT_STR

$game = 'C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2'
dotnet build .\BBT_STR.csproj -c Release "-p:Sts2Path=$game"
```

The build copies `BBT_STR.dll`, `mod_manifest.json`, and `audios/` into `mods/BBT_STR/` under the game directory. Add `-p:DeployModOnBuild=false` to compile without installing the output.

### Export the resource pack

Export the pack for the first local install and whenever scenes, textures, or localization JSON change. Set `Sts2Path` in [Directory.Build.props](Directory.Build.props) to your game directory so Godot's export build can find the same assemblies. Set `$godot` to your Godot .NET console executable.

```powershell
$godot = 'C:\Tools\Godot_v4.5.1-stable_mono_win64_console.exe'

if (-not (Test-Path .\BBT_STR.sln)) {
    dotnet new sln --name BBT_STR --format sln
    dotnet sln .\BBT_STR.sln add .\BBT_STR.csproj
}

New-Item -ItemType Directory -Force -Path .\export | Out-Null
$pack = Join-Path $PWD 'export\BBT_STR.pck'

& $godot --headless --path . --import
if ($LASTEXITCODE -ne 0) { throw 'Godot import failed.' }
& $godot --headless --path . --export-pack 'Windows Desktop' $pack
if ($LASTEXITCODE -ne 0) { throw 'PCK export failed.' }

Copy-Item -LiteralPath $pack -Destination (Join-Path $game 'mods\BBT_STR') -Force
```

Launch Slay the Spire 2 with mods enabled. Check that RitsuLib and Slay the Rune both load, then enter a supported fight. For C# changes, rebuild and restart the game using the existing pack. To stage a build for distribution, run [Prepare-Workshop.ps1](tools/Prepare-Workshop.ps1) to check pack resources and verify the copied files.

## Where to make changes

| Area | Entry points |
| --- | --- |
| Mod registration | [MainFile.cs](MainFile.cs) |
| Enemy move hooks and game version compatibility | [Patches/](Patches/) · [Compatibility/](Compatibility/) |
| Arena lifecycle and hit settlement | [DanmakuPhase.cs](Combat/DanmakuPhase.cs) · [DanmakuParallelEnemyTurn.cs](Combat/DanmakuParallelEnemyTurn.cs) |
| Bullet patterns and difficulty variants | [DanmakuPatternRegistry.cs](Combat/DanmakuPatternRegistry.cs) · [Combat/Patterns/](Combat/Patterns/) |
| Gameplay models | [Cards/](Cards/) · [Relics/](Relics/) · [Powers/](Powers/) · [Events/](Events/) |
| Hunter Killer | [Editable Lönn map](BBT_STR/maps/HunterKiller.bin) · [Pursuit](Combat/Patterns/HunterKillerChase.cs) · [Room and multiplayer state](Combat/HunterKillerArena.cs) |
| Prophecy event | [Choices](Events/Prophecy.cs) · [Forecast](Events/ProphecyReading.cs) · [Portrait animation](Events/ProphecyGlass.cs) |
| Godot assets and game text | [BBT_STR/](BBT_STR/) · [Localization tables](BBT_STR/localization/) |

For a new pattern, follow an existing runner and register its `(id, difficulty)` pair. Test it with the console override, then through the enemy move that should trigger it. For player-facing text, keep the keys and format placeholders in sync across `eng`, `zhs`, `zht`, and `jpn`.

## Debugging and tests

Open the in-game developer console with the backtick key on a US keyboard.

| Command | What it does |
| --- | --- |
| `dm <id> <difficulty>` | Overrides the next danmaku move. Try `dm 1010 0` for the orange SOUL test pattern. |
| `sc <color>` | Overrides the next danmaku SOUL color. Try `sc blue`. |
| `hb` | Toggles hitbox overlays. |
| `fight HUNTER_KILLER_NORMAL` | Open the six-room blue SOUL chase. End your turn to start the hunt. |
| `event BBT_STR_EVENT_PROPHECY` | Opens Prophecy in a test run. In multiplayer, issue it from the host on the map. |

Run `dm` and `sc` during your turn in a danmaku fight, while the arena is closed. In multiplayer, issue those commands from the host.

Hunter Killer pursues the party through six connected rooms. Jump with Z or Space, dash with Shift or C, and hold X or V to climb. A stomp bounces the SOUL and stuns the hunter. Each turn resumes at the previous positions, including the bridge's collapse timer. Defeat the monster in combat to win. The room map shows player numbers, a red corner for the hunter and an underline for its target.

For a direct test, use `dm 114 0` (goop), `dm 115 0` (bite) or `dm 116 0` (puncture). The hunter's map is embedded in the DLL. Rebuild after editing the binary in Lönn. Keep the six 320 × 192 rooms in their A–F grid and run the Hunt tests after changing terrain.

Prophecy can appear in either first act when every living player has at least 11 Max HP and at least one third of their own Max HP remaining. It takes a single snapshot after the player pays the cost. Changing the deck, opening effects or route can change the result. Encounters follow each room type's queue in the current act. The portrait uses the black `prophecy.png` background, generated masks, a canvas shader and the game's own card and relic lookups.

The portrait uses Vonwaon Bitmap 16px, with [GNU Unifont](https://unifoundry.com/unifont/index.html) for missing glyphs ([SIL OFL 1.1](BBT_STR/fonts/Unifont/OFL.txt)). The event text and controls retain the game's fonts. Use `Scenario = 'Prophecy'` in the two-client test below to compare independent choices and actual opening draws.

Run the regression suite from the repository root. Passing `-Sts2Path` also runs packet tests against the installed game's serializer.

```powershell
.\tests\run.ps1 -Sts2Path $game
```

Run the CD Bagel scenario for a quick two-client check against the exported pack. It uses a separate copy of the game with fresh profiles. Point `RitsuLibPath` to the folder containing your installed RitsuLib and use a new work directory.

```powershell
$probe = @{
    Sts2Path      = $game
    ModPck        = $pack
    RitsuLibPath  = 'C:\Path\To\RitsuLib'
    WorkDirectory = (Join-Path $env:TEMP ('bbt-live-' + [guid]::NewGuid().ToString('N')))
    Scenario      = 'Bagel'
}
.\tests\run-live.ps1 @probe
```

## Contributing

In a pull request, describe the affected encounter or system, how you tested it, and which game version you used. Keep machine-specific paths and local build outputs out of the change.

For a bug report, include the game and mod versions, reproduction steps, and relevant log lines. For multiplayer issues, note which client saw the problem and whether it was the host or a guest.
