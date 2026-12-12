using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Combat;

namespace BBT_STR.Combat.Patterns;

/// <summary>虱虫之祖蛛网斑。按战斗缓存，关框后还在，战斗结束清空。铺稳后只减速，不再伤人。</summary>
internal static class DanmakuLouseWebGround
{
    internal const float Radius = 50f;
    internal const float SlowFactor = 0.45f;
    internal const int MaxPatches = 4;
    internal const float SettleSeconds = 0.18f;

    private static readonly ConditionalWeakTable<ICombatState, List<Web>> Webs = new();
    private static readonly ConditionalWeakTable<Control, Surface> Surfaces = new();

    internal static void OnArenaShowing(DanmakuArena arena)
    {
        if (CombatManager.Instance?.DebugOnlyGetState() is not { } combat
            || !Webs.TryGetValue(combat, out var webs) || webs.Count == 0)
            return;

        Attach(arena, webs).Refresh();
    }

    internal static void ClearCombat(ICombatState? combat)
    {
        if (combat != null && Webs.TryGetValue(combat, out var webs))
        {
            webs.Clear();
            Webs.Remove(combat);
        }

        DanmakuLouseWebHit.Clear(combat);
    }

    internal static void Land(DanmakuArena arena, ICombatState combat, Vector2 center)
    {
        var bounds = arena.BulletCoordinateBounds;
        if (bounds.Size.X < 1f || bounds.Size.Y < 1f || !bounds.HasPoint(center))
            return;

        var webs = Webs.GetOrCreateValue(combat);
        while (webs.Count(web => !web.Dying) >= MaxPatches)
        {
            var oldest = webs.FindIndex(web => !web.Dying);
            if (oldest < 0)
                break;
            webs.RemoveAt(oldest);
        }

        webs.Add(new Web((center - bounds.Position) / bounds.Size));
        Attach(arena, webs).Refresh();
    }

    /// <summary>落点圆与网斑圆相交时拆掉最近的一块。返回是否拆掉了网。</summary>
    internal static bool TrySmash(DanmakuArena arena, ICombatState combat, Vector2 center, float reach)
    {
        if (!Webs.TryGetValue(combat, out var webs))
            return false;

        var bounds = arena.BulletCoordinateBounds;
        Web? closest = null;
        var closestDistance = float.MaxValue;
        foreach (var web in webs)
        {
            if (web.Dying || web.Age < SettleSeconds)
                continue;

            var distance = CenterOf(bounds, web).DistanceTo(center);
            if (distance > Radius + reach || distance >= closestDistance)
                continue;

            closest = web;
            closestDistance = distance;
        }

        if (closest == null)
            return false;

        closest.Strike = center - CenterOf(bounds, closest);
        closest.Dying = true;
        closest.Fade = 0f;
        if (Surfaces.TryGetValue(arena.Interior, out var surface))
            surface.Refresh();
        return true;
    }

    internal static void SettleAll(ICombatState combat)
    {
        if (!Webs.TryGetValue(combat, out var webs))
            return;

        foreach (var web in webs)
        {
            if (!web.Dying && web.Age < SettleSeconds)
                web.Age = SettleSeconds;
        }
    }

    internal static float MovementFactor(DanmakuSoul soul) =>
        soul.Node.GetParent() is Control interior && Surfaces.TryGetValue(interior, out var surface)
        && surface.Slows(soul.GetPlayableClampCenter()) ? SlowFactor : 1f;

    private static Vector2 CenterOf(Rect2 bounds, Web web) => bounds.Position + web.Relative * bounds.Size;

    private static Surface Attach(DanmakuArena arena, List<Web> webs)
    {
        var interior = arena.Interior;
        if (Surfaces.TryGetValue(interior, out var existing))
            return existing;

        var surface = new Surface(arena, webs);
        Surfaces.Add(interior, surface);
        return surface;
    }

    private sealed class Web(Vector2 relative)
    {
        internal Vector2 Relative { get; } = relative;
        internal float Age { get; set; }
        internal bool Dying { get; set; }
        internal float Fade { get; set; }
        internal Vector2 Strike { get; set; }
    }

    private sealed class Surface
    {
        private static readonly Color Silk = new(0.66f, 0.86f, 1f);
        private readonly DanmakuArena _arena;
        private readonly List<Web> _webs;
        private readonly Node2D _visual = new()
        {
            Name = "LouseWebGround",
            ZIndex = 0,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };

        internal Surface(DanmakuArena arena, List<Web> webs)
        {
            _arena = arena;
            _webs = webs;
            _visual.Draw += Draw;
            var interior = arena.Interior;
            interior.AddChild(_visual);
            interior.MoveChild(_visual, 0);
            var tree = interior.GetTree();
            tree.ProcessFrame += Process;
            _visual.TreeExiting += () => tree.ProcessFrame -= Process;
        }

        private void Process()
        {
            if (!GodotObject.IsInstanceValid(_visual) || !_visual.IsVisibleInTree())
                return;

            if (DanmakuTimeStopController.IsActive || DanmakuBlueSoulGameplay.IsDashFreezeActive)
                return;
            var delta = Mathf.Min(DanmakuTimingLock.ToUnscaledDelta((float)_visual.GetProcessDeltaTime()),
                DanmakuFrameWait.MaxDeltaSeconds);
            var changed = false;
            for (var i = _webs.Count - 1; i >= 0; i--)
            {
                var web = _webs[i];
                if (web.Dying)
                {
                    web.Fade = Mathf.Min(1f, web.Fade + delta / 0.40f);
                    changed = true;
                    if (web.Fade >= 1f)
                        _webs.RemoveAt(i);
                    continue;
                }

                if (web.Age < SettleSeconds)
                {
                    web.Age = Mathf.Min(SettleSeconds, web.Age + delta);
                    changed = true;
                }
            }

            if (changed)
                _visual.QueueRedraw();
        }

        internal void Refresh()
        {
            if (GodotObject.IsInstanceValid(_visual))
                _visual.QueueRedraw();
        }

        internal bool Slows(Vector2 point)
        {
            var bounds = _arena.BulletCoordinateBounds;
            foreach (var web in _webs)
            {
                if (!web.Dying && web.Age >= SettleSeconds && CenterOf(bounds, web).DistanceTo(point) <= Radius)
                    return true;
            }

            return false;
        }

        private void Draw()
        {
            var bounds = _arena.BulletCoordinateBounds;
            var texture = DanmakuLouseArt.Web;
            foreach (var web in _webs)
            {
                var center = CenterOf(bounds, web);
                if (web.Dying)
                {
                    DrawTear(web, center, texture);
                    continue;
                }

                var t = Mathf.Clamp(web.Age / SettleSeconds, 0f, 1f);
                var spread = 1f - Mathf.Pow(1f - t, 4f) + 0.09f * Mathf.Sin(Mathf.Pi * t);
                var size = Vector2.One * (2f * Radius * spread);
                // 判定全程为 50px。蛛网还在铺开的前几帧也把真实危险范围画足。
                if (t < 1f)
                {
                    var red = new Color(1f, 0.28f, 0.2f);
                    _visual.DrawCircle(center, Radius, new Color(red, 0.27f));
                    _visual.DrawArc(center, Radius, 0f, Mathf.Tau, 48, red, 3f, true);
                    for (var i = 0; i < 8; i++)
                    {
                        var dir = Vector2.FromAngle(i * Mathf.Tau / 8f + 0.16f);
                        var point = center + dir * (Radius + t * 19f);
                        _visual.DrawLine(point, point + dir * (1f - t) * 15f,
                            new Color(1f, 0.94f, 0.78f, 1f - t), 2.5f, true);
                    }
                }

                _visual.DrawCircle(center, Radius * spread, new Color(Silk, 0.10f));
                var tint = Colors.White.Lerp(new Color(Silk, 0.67f), t);
                if (texture != null && size.X > 0f)
                {
                    var angle = (web.Relative.X + 1.73f * web.Relative.Y) * Mathf.Tau;
                    _visual.DrawSetTransform(center, angle);
                    _visual.DrawTextureRect(texture, new Rect2(-size * 0.5f, size), false, tint);
                    _visual.DrawSetTransform(Vector2.Zero);
                }
                _visual.DrawArc(center, Radius, 0f, Mathf.Tau, 48, new Color(Silk, 0.3f), 1.25f, true);
            }
        }

        private void DrawTear(Web web, Vector2 center, Texture2D? texture)
        {
            // 前 0.16 秒弹床受力，随后蛛丝随虫体一起绷起、断裂、向外甩散。
            var press = Mathf.SmoothStep(0f, 0.40f, web.Fade);
            var recoil = Mathf.SmoothStep(0.40f, 1f, web.Fade);
            var fade = 1f - recoil;
            var pull = web.Strike.LimitLength(Radius) * (press * 0.7f);
            var knot = center + pull + Vector2.Up * (recoil * 90f);
            var size = new Vector2(1f + 0.24f * press, 1f - 0.47f * press + recoil)
                * (2f * Radius * fade);
            if (texture != null)
                _visual.DrawTextureRect(texture, new Rect2(knot - size * 0.5f, size), false, new Color(Colors.White, fade));

            for (var i = 0; i < 10; i++)
            {
                var axis = Vector2.FromAngle(i * Mathf.Tau / 10f);
                var rim = center + axis * (Radius + 30f * recoil);
                var snap = Mathf.SmoothStep(0.15f + 0.08f * (i % 3), 1f, recoil);
                var mid = knot.Lerp(rim, 0.56f) + axis.Orthogonal() * (13f * Mathf.Sin(snap * Mathf.Tau));
                var tip = knot.Lerp(mid, snap);
                var tail = rim.Lerp(mid, snap);
                _visual.DrawLine(tip, mid, new Color(Silk, fade), 2f, true);
                _visual.DrawLine(mid, tail, new Color(1f, 0.97f, 0.74f, fade), 2f, true);
                _visual.DrawCircle(rim, 2.5f * fade, Colors.White);
            }
        }
    }
}

internal static class DanmakuLouseArt
{
    private const string AtlasPath = "res://animations/monsters/louse_progenitor/louse_progenitor.png";

    private static Texture2D? _web;
    private static Texture2D? _shadow;
    private static bool _webLoaded;
    private static bool _shadowLoaded;

    internal static Texture2D? Web
    {
        get
        {
            if (_webLoaded)
                return _web;

            _webLoaded = true;
            var atlas = GD.Load<Texture2D>(AtlasPath);
            if (atlas == null)
                return null;
            using var image = atlas.GetImage();
            if (image == null || image.IsEmpty() || (image.IsCompressed() && image.Decompress() != Error.Ok))
                return null;

            // 原图的细丝只有 1~2 像素。先按落地尺寸重采样、提亮半透明丝线，再给飞行中的小网生成 mip。
            using var silk = image.GetRegion(new Rect2I(2, 166, 464, 506));
            silk.Resize(112, 112, Image.Interpolation.Lanczos);
            for (var y = 0; y < silk.GetHeight(); y++)
            for (var x = 0; x < silk.GetWidth(); x++)
            {
                var alpha = silk.GetPixel(x, y).A;
                silk.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Min(1f, Mathf.Sqrt(alpha) * 1.34f)));
            }
            silk.GenerateMipmaps();
            _web = ImageTexture.CreateFromImage(silk);
            return _web;
        }
    }

    internal static Texture2D? Shadow
    {
        get
        {
            if (_shadowLoaded)
                return _shadow;

            _shadowLoaded = true;
            _shadow = LoadShadow();
            return _shadow;
        }
    }

    private static Texture2D? LoadShadow()
    {
        try
        {
            var atlas = GD.Load<Texture2D>(AtlasPath);
            using var image = atlas?.GetImage();
            if (image == null || image.IsEmpty())
                return null;

            if (image.IsCompressed() && image.Decompress() != Error.Ok)
                return null;
            // 图集旋转了 90°，物理裁切宽高与 atlas 中的逻辑宽高相反。
            var packed = new Rect2I(468, 38, 66, 634);
            if (packed.End.X > image.GetWidth() || packed.End.Y > image.GetHeight())
                return null;

            using var region = image.GetRegion(packed);
            region.Rotate90(ClockDirection.Clockwise);
            return ImageTexture.CreateFromImage(region);
        }
        catch (Exception error)
        {
            MainFile.Logger.Warn($"虱虫之祖阴影贴图读取失败：{error.Message}");
            return null;
        }
    }
}
