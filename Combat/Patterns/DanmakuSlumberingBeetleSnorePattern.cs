using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>打鼾：从甲虫一侧扩到对壁的无伤呼吸波，接触时把灵魂向左轻推。</summary>
internal static class DanmakuSlumberingBeetleSnorePattern
{
    internal const int PatternId = 125;

    private const float OpenPushRate = 540f;
    private const float CrowdedPushRate = 190f;

    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena)
            return;

        var field = arena.BulletField;
        field.BeginSimulation(enemy, arena.LocalSoul);
        var generation = field.SimulationGeneration;
        var wave = new WaveNode();
        arena.Interior.AddChild(wave.Surface.Mask);
        // Keep the breath above the opaque interior but beneath damaging shots.
        arena.Interior.MoveChild(wave.Surface.Mask, field.Node.GetIndex());
        var graze = new DanmakuGrazeTarget
        {
            GrazePoints = DanmakuSlumberingBeetlePlan.WaveGraze,
            GetHitbox = () => wave.Band,
        };
        field.RegisterGrazeTarget(graze);
        var hazards = new List<Rect2>(8);
        var pushed = 0f;

        try
        {
            var fromRight = BeetleIsOnTheRight(arena, enemy);
            var bounds = arena.BulletCoordinateBounds;
            await Play(enemy, field, generation, DanmakuSlumberingBeetlePlan.WaveSeconds, (t, dt) =>
            {
                wave.Surface.Fit(DanmakuBowlbugBiteBox.TryGetActivePolygon(enemy.CombatState));
                wave.Set(bounds, fromRight, t);
                pushed = Push(arena, field, wave.Band, hazards, pushed, dt);
            });
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
        {
        }
        finally
        {
            field.UnregisterGrazeTarget(graze);
            wave.Dispose();
            if (field.SimulationGeneration == generation)
                field.EndSimulation();
        }
    }

    private static float Push(
        DanmakuArena arena, DanmakuBulletField field, Rect2 band, List<Rect2> hazards, float pushed, float dt)
    {
        var soul = arena.LocalSoul?.ActiveHalf;
        if (soul == null || soul.ScriptedMotion || !soul.ParticipatesInDanmaku
            || !GodotObject.IsInstanceValid(soul.Node) || soul.Node.GetParent() != arena.Interior)
            return pushed;

        var soulRect = soul.GetHitbox();
        if (!band.Intersects(soulRect, includeBorders: true))
            return pushed;

        hazards.Clear();
        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.Damage > 0)
                hazards.Add(Grow(bullet.GetHitbox(), 8f));
        });

        var crowded = hazards.Count > 0;
        var cap = crowded ? DanmakuSlumberingBeetlePlan.CrowdedPush : DanmakuSlumberingBeetlePlan.OpenPush;
        var rate = crowded ? CrowdedPushRate : OpenPushRate;
        var requested = Mathf.Min(cap - pushed, rate * dt);
        if (requested <= 0.05f)
            return pushed;

        var polygon = soul.PlayablePolygon is { Length: >= 3 } live ? live : null;
        var applied = DanmakuSlumberingBeetlePlan.PushLeft(
            soulRect, requested, hazards, polygon, arena.BulletCoordinateBounds);
        if (applied <= 0.05f)
            return pushed;

        soul.Node.Position += new Vector2(-applied, 0f);
        return pushed + applied;
    }

    private static Rect2 Grow(Rect2 rect, float padding) =>
        new(rect.Position - Vector2.One * padding, rect.Size + Vector2.One * padding * 2f);

    private static bool BeetleIsOnTheRight(DanmakuArena arena, MonsterModel enemy)
    {
        var body = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals.GetCurrentBody();
        if (body == null || !GodotObject.IsInstanceValid(body) || !GodotObject.IsInstanceValid(arena.Interior))
            return true;

        var beetle = body.GetGlobalTransformWithCanvas().Origin.X;
        var center = (arena.Interior.GetGlobalTransformWithCanvas() * (arena.Interior.Size * 0.5f)).X;
        return beetle >= center;
    }

    private static async Task<bool> Play(
        MonsterModel enemy, DanmakuBulletField field, int generation, float seconds, Action<float, float> frame)
    {
        var elapsed = 0f;
        var dt = 0f;
        while (enemy.Creature.IsAlive && field.SimulationGeneration == generation)
        {
            DanmakuPhase.ThrowIfWorkCancelled();
            var t = seconds <= 0.0001f ? 1f : Mathf.Min(elapsed / seconds, 1f);
            frame(t, dt);
            if (elapsed >= seconds)
                return true;

            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += dt;
        }

        return false;
    }

    private sealed class WaveNode : IDisposable
    {
        internal DanmakuSlumberingBeetleArt.Surface Surface { get; } = new();
        private Node2D Node => Surface.Paint;
        internal Rect2 Band { get; private set; } = new(new Vector2(-10000f, -10000f), Vector2.Zero);

        private Rect2 _box;
        private bool _fromRight;
        private float _t;
        private readonly Vector2[] _crest = new Vector2[37];
        private readonly Texture2D? _sleep = ResourceLoader.Exists(DanmakuBulletAssets.EffigyZSleep)
            ? GD.Load<Texture2D>(DanmakuBulletAssets.EffigyZSleep) : null;

        internal WaveNode()
        {
            Surface.Mask.Name = "SlumberBreath";
            Node.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
            Node.Draw += Draw;
        }

        public void Dispose()
        {
            if (!GodotObject.IsInstanceValid(Node))
                return;
            Node.Draw -= Draw;
            Surface.Mask.QueueFree();
        }

        internal void Set(Rect2 box, bool fromRight, float t)
        {
            _box = box;
            _fromRight = fromRight;
            _t = t;
            Band = DanmakuSlumberingBeetlePlan.WaveBand(box, fromRight, t);
            Node.QueueRedraw();
        }

        private void Draw()
        {
            var alpha = DanmakuSlumberingBeetlePlan.Smooth(_t * 10f)
                * (1f - DanmakuSlumberingBeetlePlan.WaveFade(_t));
            if (alpha <= 0.02f)
                return;

            var direction = _fromRight ? -1f : 1f;
            var phase = _t * Mathf.Tau;
            var center = Band.GetCenter().X;
            var wake = Mathf.Abs(center - (_fromRight ? _box.End.X : _box.Position.X));
            for (var layer = 0; layer < 4; layer++)
            {
                var lag = layer * (15f + 6f * _t);
                if (lag + 14f > wake)
                    break;
                for (var i = 0; i < _crest.Length; i++)
                {
                    var u = i / (float)(_crest.Length - 1);
                    var bow = 15f - 49f * (u - 0.5f) * (u - 0.5f);
                    var drift = 4f * Mathf.Sin(u * 14f - phase + layer * 1.2f);
                    var x = center + direction * (bow + drift - lag - 8f);
                    _crest[i] = new Vector2(x, _box.Position.Y + 4f + u * (_box.Size.Y - 8f));
                }

                var tint = new Color(0.53f + layer * 0.09f, 0.98f - layer * 0.11f, 1f, alpha / (layer + 1f));
                Node.DrawPolyline(_crest, new Color(tint, tint.A * 0.09f), 15f, true);
                Node.DrawPolyline(_crest, new Color(tint, tint.A * 0.82f), layer == 0 ? 3f : 1.5f, true);
            }

            // Small curls ride behind the active 40 px crest. Leave the SOUL visible through the wind.
            for (var i = 0; i < 6; i++)
            {
                var lag = 34f + 13f * (i % 3) + 29f * _t;
                if (lag + 27f > wake)
                    continue;
                var y = _box.Position.Y + (i + 0.5f) * _box.Size.Y / 6f + 6f * Mathf.Sin(phase + i);
                var p = new Vector2(center - direction * lag, y);
                if ((i == 1 || i == 4) && _sleep != null)
                {
                    var size = Vector2.One * (i == 1 ? 16f : 12f);
                    Node.DrawTextureRect(_sleep, new Rect2(p - size * 0.5f, size), false, new Color(0.8f, 0.76f, 1f, alpha * 0.76f));
                    continue;
                }

                var wind = new Color(0.62f, 0.9f, 1f, alpha * 0.47f);
                var start = _fromRight ? 0f : -Mathf.Pi * 0.5f;
                Node.DrawArc(p, 6f, start, start + Mathf.Pi * 1.5f, 16, wind, 1.6f, true);
                Node.DrawLine(p + new Vector2(0f, -6f), p + new Vector2(-direction * 25f, -6f), wind, 1.6f, true);
            }
        }
    }
}
