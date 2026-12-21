using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Saves;

public static partial class LiveCombatProbe
{
    // Runs before readying the two isolated Touch players, never in a user's profile.
    private static void CheckRuntimeServices()
    {
        var text = _mod.GetType("BBT_STR.StrLocalization", true)!;
        string Lookup(string table, string key, string language) =>
            (string)text.GetMethod("Lookup", Static)!.Invoke(null, [table, key, language, "missing"])!;
        var languages = new Dictionary<string, (string Title, string Jump, string Gallery)>
        {
            ["eng"] = ("Prophecy", "Hold to jump", "Gallery"),
            ["zhs"] = ("预言", "按住跳上台阶", "陈列"),
            ["zht"] = ("預言", "按住跳上臺階", "陳列"),
            ["jpn"] = ("予言", "長押しでジャンプ", "ギャラリー"),
        };
        foreach (var (language, values) in languages)
        {
            Check(Lookup("str_ui", "UI.byrdonis.jump", language) == values.Jump, language + " UI");
            Check(Lookup("str_achievements", "MENU.gallery", language) == values.Gallery, language + " gallery");
            Check(Lookup("events", "BBT_STR_EVENT_PROPHECY.pages.READ.options.NEXT.description", language) == "",
                language + " blank event description");
        }
        Check(Lookup("str_ui", "UI.byrdonis.jump", "fra") == languages["eng"].Jump, "English fallback");
        var locale = LocManager.Instance.Language;
        Check(new LocString("events", "BBT_STR_EVENT_PROPHECY.title").GetRawText() == languages[locale].Title,
            "native event table");
        Check((string)text.GetMethod("Ui", Static)!.Invoke(null, ["UI.byrdonis.jump", "missing"])!
            == languages[locale].Jump, "active locale");

        const string action = "bbt_test_action";
        var binding = ModType("DanmakuInput").GetMethod("IsBindingHeld", Static)!;
        bool Held() => (bool)binding.Invoke(null, ["action:" + action])!;
        InputMap.AddAction(action);
        try
        {
            Check(!Held(), "binding initially up");
            Input.ActionPress(action);
            Check(Held(), "game action pressed");
            Input.ActionRelease(action);
            Check(!Held(), "game action released");
        }
        finally
        {
            Input.ActionRelease(action);
            InputMap.EraseAction(action);
        }

        var audio = ModType("StrAudio");
        var directory = Path.Combine(Path.GetDirectoryName(_mod.Location)!, "audios");
        var preload = audio.GetMethod("Preload", Static)!;
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            if (Path.GetExtension(file) is ".wav" or ".ogg" or ".mp3")
                Check((bool)preload.Invoke(null, [file, false])!, "loose audio " + file);
        foreach (var cue in new[] { "kin_highfive.wav", "snd_bell_bounce_short.wav" })
        {
            var absent = Path.Combine(directory, "pack-only", "sounds", cue);
            Check((bool)preload.Invoke(null, [absent, false])!, "packed audio " + cue);
        }

        var host = _tree.Root.GetNode<Node>("SlayTheRuneAudio");
        var settings = SaveManager.Instance.SettingsSave;
        var manager = NAudioManager.Instance!;
        var players = new List<AudioStreamPlayer>();
        try
        {
            foreach (var name in new[] { "sounds/blue_jump.wav", "sounds/time-stop-jojo.mp3", "man.ogg" })
            {
                var path = Path.GetFullPath(Path.Combine(directory, name));
                var music = name.EndsWith(".ogg");
                var voice = audio.GetMethod("Play", Static)!.Invoke(null, [path, 0.5f, 0.8f, music, music]);
                Check(voice != null, "could not play " + name);
                var player = host.GetChild<AudioStreamPlayer>(host.GetChildCount() - 1);
                Check(player.Playing && player.Stream.GetLength() > 0 && Mathf.IsEqualApprox(player.PitchScale, 0.8f),
                    "audio playback " + name);
                players.Add(player);
            }
            Check(players[2].Stream is AudioStreamOggVorbis { Loop: true }, "music loop");
            if (DisplayServer.GetName() == "headless")
            {
                manager.SetMasterVol(0.5f);
                manager.SetSfxVol(0.5f);
                manager.SetBgmVol(1f);
                Check(Mathf.IsEqualApprox(players[0].VolumeLinear, 0.03125f)
                    && Mathf.IsEqualApprox(players[2].VolumeLinear, 0.125f), "live mixer gains");
            }

            var yellow = ModType("DanmakuYellowSoulSounds");
            yellow.GetMethod("BeginChargeBed", Static)!.Invoke(null, [1f]);
            var tick = yellow.GetMethod("TickChargeBed", Static)!;
            for (var i = 0; i < 95; i++)
                tick.Invoke(null, [1f / 30f, 1f]);
            Check(host.GetChildren().OfType<AudioStreamPlayer>().Count(p => p.Playing
                && p.Stream is AudioStreamWav { LoopMode: AudioStreamWav.LoopModeEnum.Forward }) == 1,
                "charge overlap left an orphan loop");
            yellow.GetMethod("StopChargeBed", Static)!.Invoke(null, null);
        }
        finally
        {
            audio.GetMethod("StopAll", Static)!.Invoke(null, null);
            if (DisplayServer.GetName() == "headless")
            {
                manager.SetMasterVol(settings.VolumeMaster);
                manager.SetSfxVol(settings.VolumeSfx);
                manager.SetBgmVol(settings.VolumeBgm);
            }
        }
        Check(host.GetChildren().OfType<AudioStreamPlayer>().All(p => !p.Playing), "audio cleanup");
        GD.Print($"BBT_SMOKE runtime services passed locale={locale}");
    }
}
