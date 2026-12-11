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
                stage.DrawPolyline(path, color, 2f, true);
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
            var texture = wing ? _wing ??= Region(425, 19, 69, 25) : _body ??= Region(257, 55, 88, 148);
            stage.DrawSetTransform(center, wing ? progress * Mathf.Tau * 3f : directionAngle + Mathf.Pi / 2f);
            var size = wing ? new Vector2(40f, 18f) : new Vector2(28f, 40f);
            stage.DrawTextureRect(texture, Centered(Vector2.Zero, size), false, active ? Colors.White : color);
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
            stage.DrawTextureRect(jaw, Centered(zone.GetCenter() - new Vector2(side, 0f), size), false, color);
            if (rails)
                stage.DrawTextureRect(jaw, Centered(zone.GetCenter() + new Vector2(side, 0f), size), false, color);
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
