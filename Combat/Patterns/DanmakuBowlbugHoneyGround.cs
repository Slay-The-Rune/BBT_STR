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
    private static readonly Color Fill = new(0.83f, 0.39f, 0.07f, 0.55f);
    private static readonly Color Rim = new(1f, 0.67f, 0.21f, 0.77f);
    private static readonly Color Glint = new(1f, 0.87f, 0.49f, 0.76f);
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
        internal DanmakuBulletKey? Key { get; } = key;
        internal float Age { get; set; }
        internal Vector2[][] Pieces { get; set; } = [];
    }

    private sealed class Surface
    {
        private readonly DanmakuArena _arena;
        private readonly ICombatState _combat;
        private readonly List<Puddle> _puddles;
        private readonly Node2D _visual = new() { Name = "BowlbugHoneyGround" };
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
                var spread = Mathf.Lerp(0.84f, 1f, Mathf.SmoothStep(0f, SpreadSeconds, pool.Age));
                var center = pool.RelativeCenter * size;
                var outline = new Vector2[24];
                for (var point = 0; point < outline.Length; point++)
                {
                    var angle = point * Mathf.Tau / outline.Length;
                    var wobble = 1f + 0.10f * Mathf.Sin(angle * 3f) + 0.07f * Mathf.Cos(angle * 5f);
                    outline[point] = center + Vector2.FromAngle(angle) * new Vector2(46f, 34f) * (spread * wobble);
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
                var movement = pool.Age / SpreadSeconds;
                var glint = center + new Vector2(-9, -5) * movement;
                foreach (var piece in pool.Pieces)
                {
                    if (piece.Length < 3)
                        continue;
                    _visual.DrawColoredPolygon(piece, Fill);
                    _visual.DrawPolyline([.. piece, piece[0]], Rim, width: 1.8f, antialiased: true);
                    for (var i = 0; i < 3; i++)
                    {
                        var p = glint + new Vector2(-9 + i * 5, -5 + Mathf.Abs(i - 1)) * movement;
                        if (Geometry2D.IsPointInPolygon(p, piece))
                            _visual.DrawCircle(p, 2.4f, Glint, antialiased: true);
                    }
                    var bubble = center + new Vector2(18, 8) * movement;
                    if (Geometry2D.IsPointInPolygon(bubble, piece))
                        _visual.DrawArc(bubble, 3.5f, -0.3f, 2.5f, 10, Rim, 2f, true);
                    if (movement < 1 && Geometry2D.IsPointInPolygon(center, piece))
                        _visual.DrawArc(center, 16 * movement, 0, Mathf.Tau, 24, new Color(Glint, 1 - movement), 2f, true);
                }
            }
        }
    }
}
