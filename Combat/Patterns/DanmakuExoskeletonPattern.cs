using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuExoskeletonPattern
{
    private const string AtlasPath = "res://animations/monsters/exoskeleton/exoskeleton.png";
    private const string RoachesSfx = "event:/sfx/enemy/enemy_attacks/roaches/roaches_attack";
    private const string HazardId = "exoskeleton_hazard";
    private static readonly Color WarningColor = new("ff5688");
    private static readonly Color ImpactColor = new("ff98b4");
    private static AtlasTexture? _body;
    private static AtlasTexture? _wing;
    private static AtlasTexture? _mandible;
    private static AtlasTexture? _blur;

    internal readonly record struct Attack(MonsterModel Monster, int Pattern, int Damage);

    internal static DanmakuArenaOpenConfig Opening(int difficulty) => DanmakuArenaOpenConfig.Default with
    {
        SoulColor = DanmakuSoulColor.Purple,
        PurpleMode = difficulty == 0 ? DanmakuPurpleSoulMode.Rails : DanmakuPurpleSoulMode.Grid,
    };

    internal static Task PreviewAsync(MonsterModel enemy, int damage, int pattern, int difficulty) =>
        PlayAsync(enemy.CombatState, difficulty, 1, [new(enemy, pattern, damage)]);

    internal static async Task PlayAsync(ICombatState combat, int difficulty, int survivors, Attack[] attacks)
    {
        if (DanmakuArenaHost.Arena is not { } arena)
            return;

        var mode = Opening(difficulty).PurpleMode!.Value;
        var seed = combat.RunState.Rng.Seed;
        var turnSeed = unchecked((int)(seed ^ (seed >> 32) ^ (uint)combat.RunState.TotalFloor * 7919u
            ^ (uint)combat.RoundNumber * 104729u));
        var score = DanmakuExoskeletonScore.Create(difficulty, survivors, turnSeed, attacks.Select(a => a.Pattern).ToArray());
        var emissions = attacks.Select(a => DanmakuBulletNetworkState.PatternEmission
            ?? (DanmakuBulletResolveAction.UsesActionQueue
                ? DanmakuBulletNetworkState.BeginEmission(a.Monster, a.Pattern, difficulty) : null)).ToArray();
        var field = arena.BulletField;
        field.ConfigureBounds(arena.BulletCoordinateBounds);
        field.BeginSimulation(attacks[0].Monster, arena.LocalSoul);
        var generation = field.SimulationGeneration;
        var stage = new Node2D { Name = "ExoskeletonScore", ZIndex = 1 };
        var clock = 0f;
        try
        {
            arena.Interior.AddChild(stage);
            foreach (var (beat, index) in score.Beats.Select((beat, index) => (beat, index)))
            {
                await WaitUntilAsync(beat.Start);
                await PlayBeatAsync(beat, index);
            }

            await WaitUntilAsync(score.Duration);
        }
        finally
        {
            if (GodotObject.IsInstanceValid(stage))
            {
                stage.Hide();
                stage.QueueFree();
            }
            if (DanmakuPhase.CanAccessArena && field.SimulationGeneration == generation)
            {
                field.RemoveByTypeId(HazardId);
                field.EndSimulation();
            }
        }

        async Task WaitUntilAsync(float time)
        {
            while (clock < time)
                await AdvanceAsync();
        }

        async Task AdvanceAsync()
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            var delta = await DanmakuFrameWait.NextClampedDeltaAsync();
            if (!DanmakuDeathPresentationGate.IsBlocking)
                clock += delta;
        }

        async Task PlayBeatAsync(DanmakuExoskeletonScore.Beat beat, int index)
        {
            var attack = attacks[beat.Attacker];
            var bounds = arena.PlayableBounds;
            var paths = beat.Paths.Select(p => p.Select(c => Map(bounds, mode, c)).ToArray()).ToArray();
            var biteZones = beat.Bite ? BiteZones(bounds, mode, beat.Danger) : [];
            var active = false;
            var progress = 0f;
            void Draw() => DrawBeat(stage, bounds, paths, biteZones, beat.Wing, active, progress);

            stage.Draw += Draw;
            try
            {
                // Use the actual first visible frame as the start of the telegraph.
                var fireAt = clock + beat.Warning;
                while (clock < fireAt)
                {
                    progress = 1f - (fireAt - clock) / beat.Warning;
                    stage.QueueRedraw();
                    await AdvanceAsync();
                }

                SfxCmd.Play(beat.Bite ? RoachesSfx + "_heavy" : RoachesSfx);
                active = true;
                var chargeSize = new Vector2(34f, 24f);
                var zones = beat.Bite ? biteZones : paths.Select(p => Centered(p[0], chargeSize)).ToArray();
                var bullets = new DanmakuBullet?[zones.Length];
                await DanmakuBulletNetworkState.RunWithEmissionAsync(emissions[beat.Attacker], () =>
                {
                    for (var i = 0; i < zones.Length; i++)
                    {
                        var zone = zones[i];
                        bullets[i] = field.SpawnAt(new DanmakuBullet
                        {
                            TypeId = HazardId,
                            Position = zone.Position,
                            Velocity = Vector2.Zero,
                            VisualSize = zone.Size,
                            HitboxSize = zone.Size,
                            Damage = attack.Damage,
                            GrazePoints = beat.Bite || difficulty > 0 ? 3f : 2f,
                            Indestructible = true,
                            CullMargin = 64f,
                            TexturePath = "",
                        }, attack.Monster, "exoskeleton.beat", (uint)(index * 4 + i));
                    }
                    return Task.CompletedTask;
                });

                var start = clock;
                var end = start + beat.Active;
                while (clock < end)
                {
                    progress = (clock - start) / beat.Active;
                    for (var i = 0; i < paths.Length; i++)
                    {
                        if (bullets[i] is { } bullet)
                            bullet.Position = PointAlong(paths[i], progress) - chargeSize / 2f;
                    }
                    stage.QueueRedraw();
                    await AdvanceAsync();
                }
            }
            finally
            {
                if (GodotObject.IsInstanceValid(stage))
                {
                    stage.Draw -= Draw;
                    stage.QueueRedraw();
                }
                if (DanmakuPhase.CanAccessArena && field.SimulationGeneration == generation)
                    field.RemoveByTypeId(HazardId);
            }
        }
    }

    private static Rect2[] BiteZones(Rect2 bounds, DanmakuPurpleSoulMode mode, int danger)
    {
        var rails = mode == DanmakuPurpleSoulMode.Rails;
        var zones = new List<Rect2>();
        for (var y = 0; y < (rails ? 3 : 4); y++)
            for (var x = 0; x < (rails ? 1 : 4); x++)
            {
                if ((danger & (rails ? 1 << y : DanmakuExoskeletonScore.GridCell(x, y))) == 0)
                    continue;

                var point = DanmakuPurpleSoulGameplay.PointInBounds(bounds, mode, x, y);
                zones.Add(rails
                    ? new Rect2(bounds.Position.X, point.Y - 12f, bounds.Size.X, 24f)
                    : Centered(point, new Vector2(28f, 28f)));
            }
        return zones.ToArray();
    }

    private static Vector2 Map(Rect2 bounds, DanmakuPurpleSoulMode mode, DanmakuExoskeletonScore.Cell cell)
    {
        var point = DanmakuPurpleSoulGameplay.PointInBounds(bounds, mode, cell.X, cell.Y);
        if (mode == DanmakuPurpleSoulMode.Rails && cell.X is 1 or 2)
            point.X = bounds.Position.X + bounds.Size.X * cell.X / 3f;
        if (cell.X is < 0 or > 3)
            point.X = cell.X < 0 ? bounds.Position.X - 23f : bounds.End.X + 23f;
        if (cell.Y is < 0 or > 3)
            point.Y = cell.Y < 0 ? bounds.Position.Y - 23f : bounds.End.Y + 23f;
        return point;
    }

    private static Vector2 PointAlong(Vector2[] path, float progress)
    {
        var length = 0f;
        for (var i = 1; i < path.Length; i++)
            length += path[i - 1].DistanceTo(path[i]);
        var travel = progress * length;
        for (var i = 1; i < path.Length; i++)
        {
            var segment = path[i - 1].DistanceTo(path[i]);
            if (travel <= segment)
                return path[i - 1].Lerp(path[i], travel / segment);
            travel -= segment;
        }
        return path[^1];
    }

    private static void DrawBeat(Node2D stage, Rect2 bounds, Vector2[][] paths, Rect2[] zones,
        bool wing, bool active, float progress)
    {
        var color = active ? ImpactColor : new Color(WarningColor, 0.48f + 0.46f * Mathf.Abs(Mathf.Sin(progress * Mathf.Tau * 2f)));
        foreach (var path in paths)
        {
            if (!active)
            {
                stage.DrawPolyline(path, new Color(WarningColor, 0.16f), 13f, true);
                stage.DrawPolyline(path, color, 2f, true);
                for (var k = 0; k < 5; k++)
                {
                    var at = (k + progress * 0.70f) / 5;
                    var p = PointAlong(path, at);
                    var v = (PointAlong(path, at + 0.02f) - p).Normalized();
                    stage.DrawPolyline([p - v.Rotated(0.63f) * 10, p, p - v.Rotated(-0.63f) * 10], color, 2.5f, true);
                }
                for (var i = 1; i < path.Length - 1; i++)
                {
                    var direction = (path[i + 1] - path[i]).Normalized();
                    var end = path[i] + direction * 12f;
                    stage.DrawLine(end, end - direction.Rotated(0.6f) * 9f, color, 2f, true);
                    stage.DrawLine(end, end - direction.Rotated(-0.6f) * 9f, color, 2f, true);
                }
            }

            var center = active ? PointAlong(path, progress) : path[0].Clamp(bounds.Position, bounds.End);
            var next = PointAlong(path, Math.Min(1f, progress + 0.025f));
            var directionAngle = active ? (next - center).Angle() : (path[1] - path[0]).Angle();
            if (active)
            {
                for (var i = 3; i > 0; i--)
                {
                    var from = PointAlong(path, Mathf.Max(0, progress - i * 0.05f));
                    var to = PointAlong(path, Mathf.Max(0, progress - (i - 1) * 0.05f));
                    stage.DrawLine(from, to, new Color(ImpactColor, 0.17f * (4 - i)), 3 * (4 - i), true);
                }
            }
            stage.DrawSetTransform(center, directionAngle);
            if (!wing)
            {
                for (var i = -1; i <= 1; i++)
                {
                    var stride = Mathf.Sin(progress * 42 + i * 2.1f) * 4;
                    for (var side = -1; side <= 1; side += 2)
                        stage.DrawPolyline([new(i * 8, 0), new(i * 10 + stride, side * 13), new(i * 10 + stride - 5, side * 16)],
                            active ? new Color("e4a575") : color, 2, true);
                }
            }
            var texture = wing ? _wing ??= Region(425, 19, 69, 25) : _body ??= Region(257, 55, 88, 148);
            stage.DrawSetTransform(center, wing ? progress * Mathf.Tau * 3f : directionAngle + Mathf.Pi / 2f);
            var size = wing ? new Vector2(40f, 18f) : new Vector2(28f, 40f);
            stage.DrawTextureRect(texture, Centered(Vector2.Zero, size), false, active ? new Color(1.45f, 1.26f, 1.12f) : new Color(1, 0.66f, 0.69f, 0.85f));
            if (wing)
                stage.DrawArc(Vector2.Zero, 19, 0, 3.6f, 18, active ? Colors.White : color, 2, true);
            else
            {
                stage.DrawSetTransform(center, directionAngle);
                for (var side = -1; side <= 1; side += 2)
                {
                    stage.DrawLine(new(13, side * 3), new(24, side * 10), new Color("d5a089"), 1.5f, true);
                    stage.DrawCircle(new(12, side * 5), 3, active ? new Color("fffbca") : color, antialiased: true);
                }
            }
            stage.DrawSetTransform(Vector2.Zero);
        }

        foreach (var zone in zones)
        {
            stage.DrawRect(zone, new Color(color, active ? 0.70f : 0.18f));
            stage.DrawRect(zone, color, false, active ? 3f : 2f);
            var jaw = _mandible ??= Region(598, 164, 71, 39);
            var rails = zone.Size.X > zone.Size.Y;
            var side = rails ? zone.Size.X / 2f * (active ? 1f - progress : 1f) : 0f;
            var size = new Vector2(40f, 24f);
            if (!rails)
            {
                var p = zone.GetCenter();
                stage.DrawCircle(p, 8, new Color("4d1232"), antialiased: true);
                stage.DrawCircle(p, 6, active ? Colors.White : new Color("ff495a"), antialiased: true);
                stage.DrawCircle(p + new Vector2(-2, -2), 2, new Color("fff1d7"), antialiased: true);
                stage.DrawArc(p, 12 + (active ? progress : 1 - progress) * 12, 0, Mathf.Tau, 20, color, 2, true);
                if (active)
                {
                    var blur = _blur ??= Region(2, 10, 253, 193);
                    stage.DrawTextureRect(blur, Centered(p, new Vector2(55, 48)), false, new Color(1, 0.84f, 0.81f, 1 - progress));
                }
                continue;
            }
            for (var i = -1; i <= 1; i += 2)
            {
                stage.DrawSetTransform(zone.GetCenter() + new Vector2(i * side, 0), i == -1 ? 0 : Mathf.Pi);
                stage.DrawTextureRect(jaw, Centered(Vector2.Zero, size), false, Colors.White);
                for (var tooth = 0; tooth < 3; tooth++)
                {
                    var y = tooth * 7 - 7;
                    stage.DrawColoredPolygon([new(13, y - 3), new(24, y), new(13, y + 3)], new Color("fff0cb"));
                }
            }
            stage.DrawSetTransform(Vector2.Zero);
            if (active)
            {
                for (var i = 8; i < zone.Size.X; i += 20)
                {
                    var p = zone.Position + new Vector2(i, 0);
                    stage.DrawColoredPolygon([p, p + new Vector2(12, 0), p + new Vector2(6, 8)], new Color("ffedd6"));
                    p += Vector2.Down * zone.Size.Y;
                    stage.DrawColoredPolygon([p, p + new Vector2(12, 0), p + new Vector2(6, -8)], new Color("ffedd6"));
                }
            }
        }
    }

    private static AtlasTexture Region(int x, int y, int w, int h) => new()
    {
        Atlas = GD.Load<Texture2D>(AtlasPath),
        Region = new Rect2(x, y, w, h),
        FilterClip = true,
    };

    private static Rect2 Centered(Vector2 center, Vector2 size) => new(center - size / 2f, size);
}
