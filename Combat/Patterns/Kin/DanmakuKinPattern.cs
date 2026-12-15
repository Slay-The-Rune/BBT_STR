using BBT_STR.Achievements;
using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat.Patterns;

/// <summary>Shared choreography, with one local hit budget per original hit of the attack intent.</summary>
internal sealed class DanmakuKinPattern
{
    private readonly KinMemory _memory;
    private readonly Dictionary<KinRole, KinSource> _sources;
    private readonly Dictionary<KinRole, DanmakuBulletNetworkState.Emission?> _casts = [];
    private readonly HashSet<KinGroup> _spent = [];
    private readonly HashSet<KinGroup> _missed = [];
    private readonly Dictionary<KinGroup, DanmakuGrazeTarget> _grazes = [];
    private readonly Dictionary<KinGroup, Rect2> _edges = [];
    private readonly List<Task> _hits = [];
    private readonly DanmakuArena _arena;
    private readonly int _generation;
    private readonly Vector2 _baseOffset;
    private KinStage _stage = null!;
    private bool _shifting;
    private KinSide _command;
    private byte _index;

    private DanmakuKinPattern(DanmakuArena arena, KinMemory memory, Dictionary<KinRole, KinSource> sources)
    {
        _arena = arena;
        _baseOffset = arena.LayoutOffset;
        _generation = arena.BulletField.SimulationGeneration;
        _memory = memory;
        _sources = sources;
    }

    private bool Alive => DanmakuPhase.CanAccessArena && DanmakuArenaHost.Arena == _arena
        && GodotObject.IsInstanceValid(_arena.Node) && _arena.Node.IsInsideTree()
        && _arena.BulletField.IsSimulationLive(_generation)
        && (!_sources.TryGetValue(KinRole.Priest, out var priest) || priest.Monster.Creature.IsAlive)
        && _sources.Values.Any(actor => actor.Monster.Creature.IsAlive);

    internal static async Task PlayAsync(KinScore score, KinMemory memory, Dictionary<KinRole, KinSource> sources)
    {
        if (DanmakuArenaHost.Arena is not { } arena || sources.Count == 0) return;
        var field = arena.BulletField;
        field.ConfigureBounds(arena.BulletCoordinateBounds);
        field.BeginSimulation(sources.Values.First().Monster, arena.LocalSoul);
        var session = new DanmakuKinPattern(arena, memory, sources);
        try
        {
            using var stage = new KinStage(arena, sources, session._spent);
            memory.Stage = session._stage = stage;
            foreach (var (role, source) in sources)
                session._casts[role] = DanmakuBulletResolveAction.UsesActionQueue
                    ? DanmakuBulletNetworkState.BeginEmission(source.Monster,
                        role == KinRole.C ? (int)score.Cast.C : score.Id, score.Difficulty) : null;
            await session.PerformAsync(score);
        }
        finally
        {
            if (memory.Stage == session._stage) memory.Stage = null;
            session.Cleanup();
            if (session._hits.Count > 0) await Task.WhenAll(session._hits);
        }
    }

    private async Task PerformAsync(KinScore score)
    {
        DanmakuKinSync.EnsureNetHandlerRegistered();
        if (score.Paint)
        {
            await PaintAsync(score.WindUpInPaint);
            if (!Alive) return;
            _memory.Painted = true;
        }
        else if (!score.RedIn)
            DanmakuGreenSoulGameplay.SetGuideShape(DanmakuGreenSoulGuideShape.Square);
        else
            foreach (var soul in _arena.Souls)
                if (soul.BoundPlayerNetId is ulong id && _memory.RedLandings.TryGetValue(id, out var at))
                    Place(soul, at);

        if (score.ThirdFollower() is { } third)
            await PlaySceneAsync(third);

        if (!Alive || !score.HasDamage) return;
        if (score.RedIn && !score.ReturnsShield)
        {
            await FoldAsync(true);
            if (!Alive) return;
        }

        if (score.Slam >= 0 && _memory.Offer.HasValue)
            await OfferAsync();
        if (!Alive) return;
        await PlaySceneAsync(score);
        if (Alive && score.Slam >= 0)
            LeaveShield();
        else if (Alive && score.ReturnsShield)
            await FoldAsync(false);
        else if (Alive && score.Slam < 0 && _memory.Offer.HasValue)
            await OfferAsync();
    }

    private async Task PlaySceneAsync(KinScore score)
    {
        _stage.Begin(score);
        _command = score.Id == 84 ? KinSide.Right : KinSide.Left;
        var next = 0;
        var locked = false;
        var flying = false;
        var frame = (float)score.Start;
        var end = score.ReturnsShield ? score.End - 24 : score.End;
        while (Alive)
        {
            if (score.ChooseAt >= 0 && !locked && frame >= score.ChooseFrom)
            {
                var face = KinMotion.Nearest(DanmakuGreenSoulGameplay.IntendedFacing);
                if (score.Id == 66 || face is KinSide.Left or KinSide.Right) _command = face;
                if (frame >= score.ChooseAt)
                {
                    _command = (KinSide)await DanmakuKinSync.ReadAsync(_index++, (byte)_command,
                        (byte)(score.Id == 84 ? KinSide.Right : KinSide.Left));
                    if (!Alive) return;
                    score.Lock(_command);
                    locked = true;
                }
            }
            if (score.Id == 86)
            {
                _shifting = true;
                _arena.ApplyLayoutOffset(_baseOffset + _stage.CarryOffset(frame));
                if (frame > score.Beats[^1].At)
                {
                    var stretch = 27 * KinMotion.Pulse(frame, score.End - 15, 8);
                    _arena.SetOuterSize(DanmakuArena.ArenaSize + stretch, DanmakuArena.ArenaSize - stretch * 0.22f);
                }
            }

            while (next < score.Beats.Count && frame >= score.Beats[next].At)
            {
                var beat = score.Beats[next++];
                if (!Alive) return;
                var result = await ContactAsync(beat);
                if (!Alive) return;
                if (result == KinDefense.Withdrawn && score.WithdrawTail(next))
                {
                    end = score.End;
                    break;
                }
                if (score.Id == 84 && beat.Last)
                {
                    score.AnswerPalm(result is KinDefense.Block or KinDefense.Perfect);
                    end = score.End;
                }
                if (score.Id == 88 && beat is { Last: true, Group.Role: KinRole.A })
                {
                    // The hook can disappear on a previous thorns hit. Resolve this
                    // at the same instant as the catch, even for a delayed spectator.
                    var hook = _sources[KinRole.B].Monster.Creature.IsAlive;
                    hook = await DanmakuKinSync.ReadAsync(_index++, hook ? (byte)1 : (byte)0, maximum: 1) == 1;
                    if (!Alive) return;
                    score.Catch(result is KinDefense.Block or KinDefense.Perfect, hook);
                    end = score.End;
                }
                if (score.Slam == beat.At)
                {
                    _stage.Render(frame, _command);
                    Slam();
                    await DanmakuFrameWait.WaitSecondsAsync(0.085f);
                    if (!Alive) return;
                    ChangeColor(false);
                    flying = true;
                    _memory.Red = true;
                }
            }

            if (flying)
            {
                var t = Mathf.Clamp((frame - score.Slam) / 12f, 0, 1);
                var size = Vector2.One * DanmakuArena.ArenaSize;
                _arena.SetOuterSize(size.Lerp(KinMotion.RedSize, Mathf.SmoothStep(0, 1, t)));
                foreach (var soul in _arena.Souls)
                {
                    soul.ScriptedMotion = t < 1;
                    Place(soul, new Vector2(-120 * (1 - (1 - t) * (1 - t)), -20 * Mathf.Sin(t * Mathf.Pi)));
                }
                flying = t < 1;
            }

            if (!DanmakuGreenSoulGameplay.IsActive) RedCollision(score, frame);
            _stage.Render(frame, _command);
            if (frame >= end) break;
            frame = Mathf.Min(end, frame + await NextFrame());
        }
        _edges.Clear();
    }

    private async ValueTask<KinDefense> ContactAsync(KinBeat beat)
    {
        var soul = DanmakuGreenSoulTurn.FindActiveSoul();
        var actor = _sources[beat.Group.Role].Monster;
        var local = soul?.IsBoundToLocalPlayer() == true && soul.ParticipatesInDanmaku && actor.Creature.IsAlive;
        // A missing source is different from missing a block. The seated
        // player decides before this hit can itself trigger any retaliation.
        var result = actor.Creature.IsAlive ? KinDefense.Miss : KinDefense.Withdrawn;
        if (local)
        {
            if (DanmakuGreenSoulGameplay.ShieldFacing.Dot(KinMotion.Dir(beat.Side)) >= 0.7071f)
                result = DanmakuGreenSoulGameplay.PerfectWindowOpen ? KinDefense.Perfect : KinDefense.Block;
            else if (soul!.BoundPlayerNetId is { } id && DanmakuInvulnerability.IsInvulnerable(id, Time.GetTicksMsec()))
                result = KinDefense.Invulnerable;
        }
        result = (KinDefense)await DanmakuKinSync.ReadAsync(_index++, (byte)result,
            maximum: (byte)KinDefense.Withdrawn);
        if (!Alive || result == KinDefense.Withdrawn || !actor.Creature.IsAlive) return result;
        var blocked = result is KinDefense.Block or KinDefense.Perfect;
        var live = !_spent.Contains(beat.Group);
        if (blocked)
        {
            // The outbound and inbound boomerang are separate, including for TP.
            var earns = beat.Last && !_missed.Contains(beat.Group);
            DanmakuGreenSoulGameplay.NotifyShieldBlock(earns ? 6 : 0, result == KinDefense.Perfect);
        }
        else
        {
            _missed.Add(beat.Group);
            if (live && result == KinDefense.Miss)
            {
                if (local) Hit(beat.Group);
                else _spent.Add(beat.Group);
            }
        }
        _stage.Impact(beat, blocked, live, result == KinDefense.Perfect);
        return result;
    }

    private void Hit(KinGroup group)
    {
        var source = _sources[group.Role];
        var target = LocalContext.GetMe(source.Monster.CombatState);
        if (target == null || !target.Creature.IsAlive || !source.Monster.Creature.IsAlive
            || DanmakuInvulnerability.IsInvulnerable(target.Creature) || !_spent.Add(group)) return;

        StrAchievementTracker.NotifyBulletCollision(target.NetId);
        _hits.Add(DanmakuBulletNetworkState.RunWithEmissionAsync(_casts[group.Role], () =>
            DanmakuBulletResolveAction.ResolveContactAsync(target.Creature, source.Monster, source.Damage,
                "kin.contact", (uint)group.Role * 8 + (uint)group.Part)));
    }

    private void RedCollision(KinScore score, float frame)
    {
        _edges.Clear();
        if (_arena.LocalSoul is not { ParticipatesInDanmaku: true } soul
            || !GodotObject.IsInstanceValid(soul.Node) || soul.ScriptedMotion) return;
        var hitbox = soul.GetHitbox();
        var origin = _arena.PlayableBounds.GetCenter();
        var at = hitbox.GetCenter() - origin;
        var half = hitbox.Size / 2;
        foreach (var shade in score.Shades)
        {
            if (!shade.Lit(frame)) continue;
            var group = new KinGroup(KinRole.Priest, shade.Part);
            if (!shade.Covers(frame, at.X, half.X))
                Hit(group);
            else
            {
                var center = shade.Center(frame);
                var edge = center + (at.X < center ? -1 : 1) * shade.Width / 2;
                Graze(group, new Rect2(origin.X + edge - 0.5f, 0, 1, origin.Y * 2));
            }
        }

        foreach (var sweep in score.Sweeps)
        {
            if (!sweep.Active(frame)) continue;
            if (!sweep.Safe(at.X, at.Y, half.X, half.Y)) Hit(sweep.Group);
            else
            {
                var line = sweep.Below ? 10 : -10;
                var xEdge = Math.Abs(at.X - sweep.MinX) < Math.Abs(at.X - sweep.MaxX) ? sweep.MinX : sweep.MaxX;
                var edge = Math.Abs(at.Y - line) < Math.Abs(at.X - xEdge)
                    ? new Rect2(0, origin.Y + line - 0.5f, origin.X * 2, 1)
                    : new Rect2(origin.X + xEdge - 0.5f, 0, 1, origin.Y * 2);
                Graze(sweep.Group, edge);
            }
        }
    }

    private static readonly Rect2 Dormant = new(-10000, -10000, 0, 0);

    private void Graze(KinGroup group, Rect2 edge)
    {
        if (_spent.Contains(group) || !_sources[group.Role].Monster.Creature.IsAlive) return;
        if (!_grazes.ContainsKey(group))
        {
            var target = new DanmakuGrazeTarget
            {
                GrazePoints = 3,
                GetHitbox = () => _edges.GetValueOrDefault(group, Dormant)
            };
            _grazes.Add(group, target);
            _arena.BulletField.RegisterGrazeTarget(target);
        }
        // Count one grazing edge per intent segment, even at the corner of a shadow.
        _edges[group] = edge;
    }

    private async Task PaintAsync(bool windUp)
    {
        await AnimateAsync(45, frame =>
        {
            var progress = Mathf.SmoothStep(0f, 1f, frame / 43);
            _arena.SetOuterSize(Mathf.Lerp(KinMotion.OpenSize, DanmakuArena.ArenaSize, progress));
            foreach (var soul in _arena.Souls)
            {
                soul.ScriptedMotion = true;
                Place(soul, Vector2.Zero);
            }
            _stage.Paint(frame, windUp);
        });
        if (Alive) ChangeColor(true);
    }

    private void LeaveShield()
    {
        _memory.RedLandings.Clear();
        foreach (var soul in _arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node) || !soul.ParticipatesInDanmaku) continue;
            if (soul.BoundPlayerNetId is ulong player)
                _memory.RedLandings[player] = soul.GetHitbox().GetCenter() - _arena.PlayableBounds.GetCenter();

            // Ride the departing SOUL to its player anchor. FrameHidden fires
            // after the flight home, including on a cancelled transition.
            if (KinArt.Roof == null) continue;
            var fragment = new TextureRect
            {
                Name = "KinShieldSliver", Texture = KinArt.Roof,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Size = new Vector2(9, 33),
                Position = new Vector2(26, -8), MouseFilter = Control.MouseFilterEnum.Ignore
            };
            soul.Node.AddChild(fragment);
            _arena.FrameHidden += () =>
            {
                if (GodotObject.IsInstanceValid(fragment)) fragment.QueueFree();
            };
        }
    }

    private async Task FoldAsync(bool takesSeat)
    {
        var from = _arena.Souls.ToDictionary(s => s, s => s.GetHitbox().GetCenter() - _arena.PlayableBounds.GetCenter());
        await AnimateAsync(24, frame =>
        {
            var t = Mathf.SmoothStep(0, 1, frame / 24);
            _arena.SetOuterSize(KinMotion.RedSize.Lerp(Vector2.One * DanmakuArena.ArenaSize, t));
            foreach (var soul in _arena.Souls)
            {
                soul.ScriptedMotion = true;
                Place(soul, from.GetValueOrDefault(soul) * (1 - t));
            }
            _stage.Fold(frame);
        });
        if (!Alive) return;
        _memory.Red = false;
        _memory.RedLandings.Clear();
        if (takesSeat) ChangeColor(true);
        else
        {
            // Just a closing shot. There is no incoming attack and no turn in the rotation.
            DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Green);
            foreach (var soul in _arena.Souls) soul.StampActiveSoulColor();
        }
    }

    private void Place(DanmakuSoul soul, Vector2 offset)
    {
        if (GodotObject.IsInstanceValid(soul.Node))
            soul.Node.Position += _arena.PlayableBounds.GetCenter() + offset - soul.GetHitbox().GetCenter();
    }

    private void ChangeColor(bool green)
    {
        if (!green) DanmakuGreenSoulGameplay.Reset();
        DanmakuSoulColorOverride.Activate(green ? DanmakuSoulColor.Green : DanmakuSoulColor.Red);
        DanmakuGreenSoulTurn.OnDanmakuPhaseEntering();
        foreach (var soul in _arena.Souls)
        {
            var local = soul.IsBoundToLocalPlayer();
            soul.StampActiveSoulColor();
            soul.ScriptedMotion = false;
            soul.SetInputEnabled(local && soul.ParticipatesInDanmaku);
            soul.SetNetworkDisplayEnabled(!local && soul.ParticipatesInDanmaku);
            Place(soul, Vector2.Zero);
        }
        DanmakuSoulVisibility.ApplyToArena(_arena);
        DanmakuGreenSoulTurn.OnArenaSoulsReady();
        if (green)
        {
            DanmakuGreenSoulGameplay.OnPhaseEntered();
            DanmakuGreenSoulGameplay.SetGuideShape(DanmakuGreenSoulGuideShape.Square);
        }
        StrAchievementTracker.NotifySoulColorInUse();
    }

    private async Task OfferAsync()
    {
        if (_memory.Offer is not { } role || !_sources[role].Monster.Creature.IsAlive) return;
        _memory.Offer = null;
        var side = DanmakuGreenSoulGameplay.IntendedFacing.X > 0.5f ? KinSide.Left : KinSide.Right;
        side = (KinSide)await DanmakuKinSync.ReadAsync(_index++, (byte)side);
        var answered = false;
        await AnimateAsync(33, f =>
        {
            if (f >= 9 && DanmakuGreenSoulGameplay.ShieldFacing.Dot(KinMotion.Dir(side)) > 0.88f)
                answered = true;
            _stage.Offer(role, side, f, answered);
        });
        if (!Alive) return;
        _memory.Answered = await DanmakuKinSync.ReadAsync(_index++, answered ? (byte)1 : (byte)0, maximum: 1) == 1;
        if (_memory.Answered) DanmakuCombatSounds.PlayKinImpact(side == KinSide.Left, 0.43f);
    }

    private async Task AnimateAsync(float duration, Action<float> render)
    {
        var f = 0f;
        while (Alive)
        {
            render(f);
            if (f >= duration) return;
            f = Mathf.Min(duration, f + await NextFrame());
        }
    }

    private static async ValueTask<float> NextFrame()
    {
        await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
        var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
        return DanmakuDeathPresentationGate.IsBlocking || DanmakuTimeStopController.IsActive ? 0 : dt * 30f;
    }

    private static void Slam()
    {
        NCombatRoom.Instance?.RadialBlur(VfxPosition.Left);
        DanmakuCombatSounds.PlayColonImpact(1.85f);
        NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Normal, 180f);
        NGame.Instance?.DoHitStop(ShakeStrength.Weak, ShakeDuration.Short);
    }

    private void Cleanup()
    {
        if (!DanmakuPhase.CanAccessArena || _arena.BulletField.SimulationGeneration != _generation) return;
        foreach (var target in _grazes.Values) _arena.BulletField.UnregisterGrazeTarget(target);
        if (GodotObject.IsInstanceValid(_arena.Node))
        {
            if (_shifting)
            {
                _arena.SetOuterSize(DanmakuArena.ArenaSize);
                _arena.ApplyLayoutOffset(_baseOffset);
            }
            foreach (var soul in _arena.Souls) soul.ScriptedMotion = false;
        }
        _arena.BulletField.EndSimulation();
    }
}
