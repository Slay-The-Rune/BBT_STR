using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using Score = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore;
using Move = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Move;

namespace BBT_STR.Combat.Patterns;

internal static partial class DanmakuExoskeletonPattern
{
    internal const string HazardId = "exoskeleton_hazard";
    private const string RoachesSfx = "event:/sfx/enemy/enemy_attacks/roaches/roaches_attack";
    private static readonly Vector2 HitSize = new(34f, 24f);

    internal readonly record struct Attack(MonsterModel Monster, int Pattern, int Damage);

    internal static DanmakuArenaOpenConfig Opening => DanmakuArenaOpenConfig.Default with
    {
        SoulColor = DanmakuSoulColor.Purple,
        PurpleMode = DanmakuPurpleSoulMode.Rails,
    };

    // The shared layout must be independent of which enemy entered the async group first.
    internal static int Seed(ICombatState combat)
    {
        var seed = combat.RunState.Rng.Seed;
        return unchecked((int)(seed ^ (seed >> 32) ^ (uint)combat.RunState.TotalFloor * 7919u
            ^ (uint)combat.RoundNumber * 104729u));
    }

    internal static Task PreviewAsync(MonsterModel enemy, int damage, int pattern, int difficulty)
    {
        // A console preview needs enough actors to show the prop even against a lone dummy.
        var score = Score.Create(pattern, difficulty, 3, 1, Seed(enemy.CombatState), pattern == Score.MandiblesId);
        return PlayAsync(score, difficulty, [new(enemy, pattern, damage)]);
    }

    internal static async Task PlayAsync(Score score, int difficulty, Attack[] attacks, MonsterModel[]? actors = null)
    {
        if (DanmakuArenaHost.Arena is not { } arena)
            return;

        var field = arena.BulletField;
        var emissions = attacks.Select(a => DanmakuBulletNetworkState.PatternEmission
            ?? (DanmakuBulletResolveAction.UsesActionQueue
                ? DanmakuBulletNetworkState.BeginEmission(a.Monster, score.Scene, difficulty) : null)).ToArray();
        var hitPlayers = attacks.Select(_ => new HashSet<ulong>()).ToArray();
        var hazards = new DanmakuBullet?[score.Beats.Length];
        var stage = new Node2D { Name = "ExoskeletonRails" };
        var layout = new Layout(arena.PlayableBounds, arena.CurrentFrameColor, arena.CurrentFrameThickness);
        var rigs = new Rig?[score.ActorCount];
        float frame = -Score.Arrival;
        var previous = frame;
        void Draw() => Paint(stage, layout, score, frame);

        field.ConfigureBounds(arena.BulletCoordinateBounds);
        field.BeginSimulation(attacks[0].Monster, arena.LocalSoul);
        var generation = field.SimulationGeneration;
        try
        {
            arena.Interior.AddChild(stage);
            stage.Draw += Draw;
            DanmakuPurpleSoulSurface.AttachRailOverlay(stage);
            for (var i = 0; i < rigs.Length; i++)
                rigs[i] = Rig.Bind(stage, actors?[i]);
            while (frame < score.Duration + Score.Retreat)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!DanmakuPhase.CanAccessArena || !field.IsSimulationLive(generation) || !GodotObject.IsInstanceValid(stage))
                    return;

                for (var i = 0; i < score.Beats.Length; i++)
                {
                    var beat = score.Beats[i];
                    if (frame < beat.Fire) continue;
                    if (frame >= beat.End)
                    {
                        if (hazards[i] is { } finished)
                        {
                            field.RemoveBulletsWhere(b => ReferenceEquals(b, finished));
                            hazards[i] = null;
                        }
                        continue;
                    }

                    var position = layout.Map(beat.At(frame - beat.Fire)) - HitSize / 2f;
                    if (hazards[i] == null)
                    {
                        var attack = attacks[beat.Owner];
                        var bullet = new DanmakuBullet
                        {
                            TypeId = HazardId, Position = position, Velocity = Vector2.Zero,
                            VisualSize = HitSize, HitboxSize = HitSize, Damage = attack.Damage,
                            GrazePoints = attack.Pattern == Score.MandiblesId || difficulty > 0 ? 3f : 2f,
                            Indestructible = true, CullMargin = 256f, TexturePath = "",
                            SharedHitPlayers = hitPlayers[beat.Owner]
                        };
                        await DanmakuBulletNetworkState.RunWithEmissionAsync(emissions[beat.Owner], () =>
                        {
                            hazards[i] = field.SpawnAt(bullet, attack.Monster, "exoskeleton.rails", (uint)i);
                            return Task.CompletedTask;
                        });
                        if (hazards[i] != null)
                            SfxCmd.Play(beat.Action == Move.Sling ? RoachesSfx + "_heavy" : RoachesSfx);
                    }
                    else if (hazards[i] is { } live)
                        live.Position = position;
                }

                PlaceActors(stage, layout, rigs, score, frame);
                PlayCues(score, previous, frame);
                previous = frame;
                stage.QueueRedraw();
                var delta = await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!DanmakuDeathPresentationGate.IsBlocking)
                    frame += delta * Score.FramesPerSecond;
            }
        }
        finally
        {
            foreach (var rig in rigs) rig?.Dispose();
            DanmakuPurpleSoulSurface.DetachRailOverlay(stage);
            if (GodotObject.IsInstanceValid(stage))
            {
                stage.Draw -= Draw;
                stage.Hide();
                stage.QueueFree();
            }
            if (DanmakuPhase.CanAccessArena && field.SimulationGeneration == generation)
            {
                field.RemoveByTypeId(HazardId);
                field.EndSimulation();
            }
        }
    }

    // Crossings, rather than equality, also work below 30 Hz and after a freeze.
    private static void PlayCues(Score score, float previous, float now)
    {
        bool Crossed(float mark) => previous < mark && mark <= now;
        if (score.CarryFrames == Score.FullCarry && Crossed(Score.Pluck))
            DanmakuCombatSounds.PlaySilkPluck(1.55f);
        foreach (var beat in score.Beats)
        {
            if (beat.Action == Move.Snag && Crossed(beat.Fire + beat.Shift + Score.Beat.Escape))
                DanmakuCombatSounds.PlaySilkPluck(1.35f);
            if (beat.Action != Move.Sling) continue;
            for (var hit = Score.FirstBounce; hit <= Score.LastBounce; hit += Score.BounceInterval)
                if (Crossed(beat.Fire + hit))
                    DanmakuCombatSounds.PlaySilkPluck(hit % 48 == 12 ? .94f : 1.24f);
        }
    }

    private sealed class Layout(Rect2 bounds, Color frameColor, float frameThickness)
    {
        private readonly Vector2 _top = DanmakuPurpleSoulGameplay.PointInBounds(bounds, DanmakuPurpleSoulMode.Rails, 0, 0);
        private readonly Vector2 _bottom = DanmakuPurpleSoulGameplay.PointInBounds(bounds, DanmakuPurpleSoulMode.Rails, 0, 2);
        internal readonly Vector2[] Strand = new Vector2[57];
        internal readonly Color Border = frameColor;
        internal readonly float Thickness = frameThickness;
        internal Prop? Launcher;

        internal Vector2 Map(Score.Point p) =>
            new(bounds.Position.X + p.X * bounds.Size.X, _top.Y + p.Y * (_bottom.Y - _top.Y) * .5f);
    }
}
