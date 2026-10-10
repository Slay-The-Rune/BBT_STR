using Godot;

namespace BBT_STR.Combat;

internal static class DanmakuCelesteAssets
{
    internal const string Root = "res://BBT_STR/images/danmaku/celeste";

    internal const string Egg = $"{Root}/c_egg.png";

    /// <summary>蔚蓝 <c>collectables/strawberry</c> 的 <c>flap</c>：<c>wings</c> 0–8。</summary>
    internal static string WingedEgg(int frame) =>
        $"{Root}/c_egg_winged_{Mathf.Clamp(frame, 0, 8)}.png";

    internal const string Spinner = $"{Root}/spinner.png";

    internal const string Key = $"{Root}/key_0.png";

    internal const string EmbeddedMapName = "BBT_STR/maps/A.bin";

    internal const string ResMapPath = "res://BBT_STR/maps/A.bin";

    internal static string Crumble(int frame) =>
        $"{Root}/crumble_{Mathf.Clamp(frame, 0, 3)}.png";

    internal static string KeyDoor(int frame) =>
        $"{Root}/keydoor_{Mathf.Clamp(frame, 0, 13)}.png";

    internal static string RedBubble(int frame) =>
        $"{Root}/red_bubble_{Mathf.Clamp(frame, 0, 5)}.png";

    internal static string Spring(int frame) =>
        $"{Root}/spring_{Mathf.Clamp(frame, 0, 4)}.png";

    internal static string Spike(DanmakuCelesteSpikeDir dir) =>
        dir switch
        {
            DanmakuCelesteSpikeDir.Up => $"{Root}/spike_up.png",
            DanmakuCelesteSpikeDir.Down => $"{Root}/spike_down.png",
            DanmakuCelesteSpikeDir.Left => $"{Root}/spike_left.png",
            DanmakuCelesteSpikeDir.Right => $"{Root}/spike_right.png",
            _ => $"{Root}/spike_down.png",
        };

    internal static Texture2D? Load(string path) =>
        ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;

    private static bool _preloaded;

    /// <summary>进战斗就读完贴图和地图，避免回合开始时框先空着再补内容。</summary>
    internal static void Preload()
    {
        if (_preloaded)
            return;

        DanmakuCelesteSession.EnsureTestMap();
        Load(Egg);
        Load(Spinner);
        Load(Key);
        for (var i = 0; i <= 8; i++)
            Load(WingedEgg(i));
        for (var i = 0; i <= 3; i++)
            Load(Crumble(i));
        for (var i = 0; i <= 13; i++)
            Load(KeyDoor(i));
        for (var i = 0; i <= 5; i++)
            Load(RedBubble(i));
        for (var i = 0; i <= 4; i++)
            Load(Spring(i));
        Load(Spike(DanmakuCelesteSpikeDir.Up));
        Load(Spike(DanmakuCelesteSpikeDir.Down));
        Load(Spike(DanmakuCelesteSpikeDir.Left));
        Load(Spike(DanmakuCelesteSpikeDir.Right));

        using var dir = DirAccess.Open(Root);
        if (dir != null)
        {
            dir.ListDirBegin();
            while (true)
            {
                var name = dir.GetNext();
                if (string.IsNullOrEmpty(name))
                    break;

                if (!dir.CurrentIsDir() && name.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    Load($"{Root}/{name}");
            }

            dir.ListDirEnd();
        }

        DanmakuCelesteSeeker.PreloadVisuals();
        _preloaded = true;
    }
}
