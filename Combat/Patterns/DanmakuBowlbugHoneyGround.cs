using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Combat;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuBowlbugHoneyFlight(
    DanmakuArena arena, ICombatState combat, Vector2 target, float duration)
{
    private float _elapsed;

    internal void DrawDrop(Control canvas, DanmakuBullet bullet, Vector2 center, Vector2 tail, float length)
    {
        // The splash marks stay on the locked point as the blob follows its arc.
        var t = Mathf.Clamp(_elapsed / duration, 0f, 1f);
        var spot = target - bullet.Position;
        var gold = new Color("ffd069");
        var radius = Mathf.Lerp(44f, 25f, t);
        for (var i = 0; i < 4; i++)
        {
            var a = i * Mathf.Pi * 0.5f;
            canvas.DrawArc(spot, radius, a - 0.34f, a + 0.34f, 8, new Color(gold, 0.37f + 0.52f * t), 2.6f, true);
        }
        canvas.DrawCircle(center + tail * (length + 32f), 5f, gold, antialiased: true);
        canvas.DrawCircle(center + tail * (length + 48f), 2.8f, new Color(gold, 0.65f), antialiased: true);
        var pulse = 0.04f * Mathf.Sin(t * 3f * Mathf.Tau);
        canvas.DrawSetTransform(center, Mathf.Pi * 0.5f + 0.14f * Mathf.Sin(t * Mathf.Tau), new Vector2(1f + pulse, 1f - pulse));
        var size = new Vector2(bullet.VisualSize.Y, bullet.VisualSize.X);
        if (bullet.TextureOverride is { } drop)
            canvas.DrawTextureRect(drop, new Rect2(-size * 0.5f, size), false);
    }

    internal bool Tick(DanmakuBullet bullet, float delta)
    {
        _elapsed += delta;
        if (_elapsed < duration)
            return false;

        DanmakuBowlbugHoneyGround.Land(arena, combat, target, bullet.NetworkKey);
        return true;
    }
}

internal static class DanmakuBowlbugHoneyGround
{
    private const float SpreadSeconds = 0.21f;
    private const float HoneySpeed = 0.60f;
    private static readonly Vector2 Radii = new(46f, 34f);
    private static Shader? _honeyShader;

    // UV is relative to the splash, including when an egg has bitten through it.
    // Sample the original goop/items art, then shade the lip and trapped air in place.
    private const string HoneyShader = """
        shader_type canvas_item;
        render_mode unshaded;
        varying vec3 pool;

        void vertex() {
            pool = COLOR.rga;
        }

        float bubble(vec2 p) {
            float ring = 1.0 - smoothstep(0.1, 0.33, abs(length(p) - 0.86));
            float light = 1.0 - smoothstep(0.04, 0.57, length(p + vec2(0.44,0.46)));
            return 0.36 * ring + 0.64 * light;
        }

        void fragment() {
            float phase = pool.r * TAU;
            float settling = 1.0 - pool.g;
            vec2 p = UV;
            float angle = atan(p.y, p.x + 0.0001);
            float r = length(p) / (1.0 + 0.10 * sin(angle * 3.0 + phase) + 0.07 * cos(angle * 5.0 - phase));
            float surge = sin(TIME * 1.9 + phase) * 0.013;
            vec2 art = vec2(746.0, 85.0) + vec2(p.y, -p.x) * vec2(44.0, 49.0) / max(1.0, length(p));
            vec3 amber = texture(TEXTURE, art * TEXTURE_PIXEL_SIZE).rgb;
            vec3 honey = amber * vec3(0.94, 0.81, 0.55);
            float glint = smoothstep(0.55, 0.94, -sin(angle + 0.66 + surge));
            float rim = smoothstep(0.66, 0.90, r) * (1.0 - smoothstep(0.90, 1.0, r));
            honey = mix(honey, vec3(1.0, 0.72, 0.18), rim * (0.55 - glint * 0.3));
            float lip = abs(r - 0.81 - surge - 0.03 * sin(9.0 * angle + phase));
            float sheen = glint * (1.0 - smoothstep(0.015, 0.075, lip));
            sheen *= smoothstep(-0.91, 0.15, cos(8.0 * angle + phase));
            vec2 b = vec2(0.38 * cos(phase), 0.32 * sin(phase) + surge);
            sheen += 0.67 * bubble((p - b) * vec2(10.0, 8.0));
            sheen += 0.62 * bubble((p - b - vec2(0.14, -0.12)) * vec2(19.0, 16.0));
            float wave = 1.0 - smoothstep(0.0, 0.12, abs(r - 0.90 + settling * 0.79));
            honey = mix(honey, vec3(1.0, 0.87, 0.53), min(1.0, sheen + wave * settling));
            float alpha = 0.75 + 0.15 * rim + 0.22 * sheen + 0.14 * settling;
            COLOR = vec4(honey, pool.b * min(alpha, 1.0) * (1.0 - smoothstep(0.95, 1.01, r)));
        }
        """;

    private static readonly ConditionalWeakTable<ICombatState, List<Puddle>> Puddles = new();
    private static readonly ConditionalWeakTable<Control, Surface> Surfaces = new();

    internal static void OnArenaShowing(DanmakuArena arena)
    {
        if (CombatManager.Instance?.DebugOnlyGetState() is { } combat
            && Puddles.TryGetValue(combat, out var puddles) && puddles.Count > 0)
            Attach(arena, combat, puddles).Refresh(0f);
    }

    internal static void ClearCombat(ICombatState? combat)
    {
        if (combat != null && Puddles.TryGetValue(combat, out var puddles))
        {
            puddles.Clear();
            Puddles.Remove(combat);
        }
    }

    internal static void Land(DanmakuArena arena, ICombatState combat, Vector2 target, DanmakuBulletKey? key)
    {
        var bounds = arena.BulletCoordinateBounds;
        var clip = GetPlayablePolygon(arena);
        if (!bounds.HasPoint(target) || clip != null && !Geometry2D.IsPointInPolygon(target, clip))
            return;
        if (key is { } id && DanmakuBulletNetworkState.For(combat).IsConsumed(id))
            return;

        var puddles = Puddles.GetOrCreateValue(combat);
        puddles.Add(new Puddle(target / bounds.Size, key));
        Attach(arena, combat, puddles).Refresh(0f, redraw: true);
    }

    internal static float MovementFactor(DanmakuSoul soul) =>
        soul.Node.GetParent() is Control interior && Surfaces.TryGetValue(interior, out var surface)
        && surface.Contains(soul.GetPlayableClampCenter()) ? HoneySpeed : 1f;

    internal static Vector2[]? GetPlayablePolygon(DanmakuArena arena)
    {
        foreach (var soul in arena.Souls)
            if (soul.PlayablePolygon is { } polygon)
                return polygon;
        return null;
    }

    private static Surface Attach(DanmakuArena arena, ICombatState combat, List<Puddle> puddles)
    {
        var interior = arena.Interior;
        if (Surfaces.TryGetValue(interior, out var existing))
            return existing;

        var surface = new Surface(arena, combat, puddles);
        Surfaces.Add(interior, surface);
        return surface;
    }

    private sealed class Puddle(Vector2 relativeCenter, DanmakuBulletKey? key)
    {
        internal Vector2 RelativeCenter { get; } = relativeCenter;
        internal float Phase { get; } = Mathf.PosMod(relativeCenter.X * 3.7f + relativeCenter.Y * 2.1f, 1f);
        internal Vector2 Extent => Radii * Mathf.Lerp(0.84f, 1f, Mathf.SmoothStep(0f, SpreadSeconds, Age));
        internal DanmakuBulletKey? Key { get; } = key;
        internal float Age { get; set; }
        internal Vector2[][] Pieces { get; set; } = [];
    }

    private sealed class Surface
    {
        private readonly DanmakuArena _arena;
        private readonly ICombatState _combat;
        private readonly List<Puddle> _puddles;
        private readonly Texture2D _atlas = GD.Load<Texture2D>("res://animations/monsters/bowlbug/bowlbug.png");
        private readonly Node2D _visual = new()
        {
            Name = "BowlbugHoneyGround",
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            Material = new ShaderMaterial { Shader = _honeyShader ??= new Shader { Code = HoneyShader } },
        };
        private Vector2[]? _bitePolygon;
        private Vector2 _size;

        internal Surface(DanmakuArena arena, ICombatState combat, List<Puddle> puddles)
        {
            _arena = arena;
            _combat = combat;
            _puddles = puddles;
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
            if (_visual.IsVisibleInTree() && _visual.CanProcess())
                Refresh((float)_visual.GetProcessDeltaTime());
        }

        internal void Refresh(float delta, bool redraw = false)
        {
            var network = DanmakuBulletNetworkState.For(_combat);
            // A teammate can consume a drop just before it lands locally. Remove the pool when that action arrives.
            var removed = _puddles.RemoveAll(pool => pool.Key is { } id && network.IsConsumed(id));
            var bitePolygon = GetPlayablePolygon(_arena);
            var size = _arena.Interior.Size;
            var clipChanged = !ReferenceEquals(_bitePolygon, bitePolygon) || _size != size;
            if (clipChanged)
            {
                _bitePolygon = bitePolygon;
                _size = size;
            }

            var clip = _bitePolygon ?? [Vector2.Zero, new Vector2(size.X, 0f), size, new Vector2(0f, size.Y)];
            foreach (var pool in _puddles)
            {
                var spreading = pool.Age < SpreadSeconds;
                if (!spreading && !clipChanged)
                    continue;

                pool.Age = Mathf.Min(SpreadSeconds, pool.Age + delta);
                var extent = pool.Extent;
                var phase = pool.Phase * Mathf.Tau;
                var center = pool.RelativeCenter * size;
                var outline = new Vector2[48];
                for (var point = 0; point < outline.Length; point++)
                {
                    var angle = point * Mathf.Tau / outline.Length;
                    var wobble = 1f + 0.10f * Mathf.Sin(angle * 3f + phase) + 0.07f * Mathf.Cos(angle * 5f - phase);
                    outline[point] = center + Vector2.FromAngle(angle) * extent * wobble;
                }
                pool.Pieces = Geometry2D.IntersectPolygons(outline, clip).ToArray();
                redraw = true;
            }

            if (redraw || removed > 0)
                _visual.QueueRedraw();
        }

        internal bool Contains(Vector2 point)
        {
            foreach (var pool in _puddles)
            {
                foreach (var piece in pool.Pieces)
                    if (Geometry2D.IsPointInPolygon(point, piece))
                        return true;
            }
            return false;
        }

        private void Draw()
        {
            foreach (var pool in _puddles)
            {
                var center = pool.RelativeCenter * _size;
                var extent = pool.Extent;
                var parameters = new Color(pool.Phase, pool.Age / SpreadSeconds, 1f);
                foreach (var piece in pool.Pieces)
                {
                    if (piece.Length < 3)
                        continue;
                    var uv = Array.ConvertAll(piece, point => (point - center) / extent);
                    _visual.DrawColoredPolygon(piece, parameters, uv, _atlas);
                }
            }
        }
    }
}
