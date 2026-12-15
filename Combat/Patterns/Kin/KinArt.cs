using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>Texture regions of the installed creature atlases, in their packed orientation.</summary>
internal static class KinArt
{
    private const string Follower = "res://animations/monsters/kin_follower/kin_follower.png";
    private const string Priest = "res://animations/monsters/kin_priest/kin_priest.png";
    private const string Fx = "res://images/vfx/monsters/";
    private static AtlasTexture Cut(string atlas, int x, int y, int w, int h) => new()
    {
        Atlas = GD.Load<Texture2D>(atlas), Region = new Rect2(x, y, w, h), FilterClip = true,
    };

    internal static readonly Texture2D Hay = GD.Load<Texture2D>(Fx + "kin_follower/hay_particle.png");
    internal static readonly Texture2D Beam = GD.Load<Texture2D>(Fx + "kin_priest/soul_beam.png");
    internal static readonly Texture2D Static = GD.Load<Texture2D>(Fx + "kin_priest/soul_beam_static.png");
    internal static readonly Texture2D Burst = GD.Load<Texture2D>(Fx + "kin_priest/kin_grenade_blast.png");
    internal static readonly Texture2D Hook = Cut(Follower, 184, 72, 47, 54);
    // The airborne attachment bakes in rotational blur. Resolve the same
    // follower's weapon_back when its spin is arrested in a hand or the rim.
    internal static readonly Texture2D StillHook = Cut(Follower, 188, 10, 58, 60);
    internal static readonly Texture2D Slash = Cut(Follower, 110, 72, 72, 55);
    internal static readonly Texture2D Fist = Cut(Follower, 248, 23, 22, 22);
    internal static readonly Texture2D Shadow = Cut(Follower, 2, 15, 116, 24);
    internal static readonly Texture2D Dirt = Cut(Follower, 101, 57, 17, 13);
    internal static readonly Texture2D Leaf = Cut(Priest, 900, 2, 95, 43);
    internal static readonly Texture2D Ball = Cut(Priest, 833, 279, 58, 58);
    internal static readonly Texture2D Flash = Cut(Priest, 900, 424, 137, 136);
    internal static readonly Texture2D Core = Cut(Priest, 833, 416, 65, 66);
    internal static readonly Texture2D Grasp = Cut(Priest, 875, 156, 94, 98);
    internal static readonly Texture2D Mask = Cut(Priest, 443, 471, 149, 237);
    internal static readonly Texture2D Sleeve = Cut(Priest, 656, 927, 101, 104);
    internal static readonly Texture2D Glow = GD.Load<Texture2D>("res://images/vfx/vfx_power_up/base_glow.png");
    internal static readonly Texture2D Alert =
        GD.Load<Texture2D>("res://BBT_STR/images/danmaku/exclamationpoint/exclamationpoint_0.png");

    // The cyan shield in gshield.png occupies only the outer 17 pixels of its
    // square. Crop it before using the same face as a movable canopy.
    internal static readonly Texture2D? Roof = DanmakuGreenSoulAssets.Shield is { } shield
        ? new AtlasTexture { Atlas = shield, Region = new Rect2(47, 0, 17, 64), FilterClip = true }
        : null;

    internal static readonly Color Straw = new("edc765");
    internal static readonly Color Flame = new("6fffd0");
    internal static readonly Color Warning = new("ff5353");
    internal static readonly Color Shield = new("58c9dc");
    internal static readonly Color Quiet = new("657477");
    internal static readonly Color LeafGold = new("cba857");

    internal static void Stamp(Node2D layer, Texture2D? texture, Vector2 center, Vector2 size, float angle,
        Color color)
    {
        if (texture == null || color.A <= 0 || size.X == 0 || size.Y == 0) return;
        layer.DrawSetTransform(center, angle, new Vector2(Mathf.Sign(size.X), Mathf.Sign(size.Y)));
        var extents = size.Abs();
        layer.DrawTextureRect(texture, new Rect2(-extents * 0.5f, extents), false, color);
        layer.DrawSetTransform(Vector2.Zero);
    }

    internal static void Ray(Node2D layer, Vector2 a, Vector2 b, float width, Color color)
    {
        var diff = b - a;
        Stamp(layer, Beam, (a + b) * 0.5f, new Vector2(diff.Length(), width), diff.Angle(), color);
    }
}
