using Godot;
using BBT_STR.Patches;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    internal static Vector2 PonderFrame => new(KnowledgeWildfire.Width + 2 * DanmakuArena.FrameBorderWidth,
        KnowledgeWildfire.Height + 2 * DanmakuArena.FrameBorderWidth);

    private const float BookOpen = 1.45f, BookClose = 15.05f;
    private const string RecoverySite = "knowledge.regrow", FireSite = "knowledge.wildfire";
    private KnowledgeWildfire? _wildfire;
    private Node2D? _embers, _cords, _gripShade;
    private Control? _health;
    private Vector2 _restingBar;
    private Control? _glass;
    private float _wildfireTime, _wildAngle, _wildSpread, _wildPan;
    private int _wildWave, _healedHands, _wildHits, _sentRecoveries;
    private readonly int[] _recoveredHp = new int[6];
    private readonly Vector2[] _sockets = new Vector2[6];
    private bool _wildResolved;
    private DanmakuBulletNetworkState.Emission? _wildCast;

    private async Task UnfoldWildfire()
    {
        _wildfire = new KnowledgeWildfire();
        _held = Screen * new Vector2(.535f, .525f);
        _focus += Down * 59;
        _health = _room.GetCreatureNode(_enemy.Creature)?.GetNodeOrNull<Control>("%HealthBar");
        if (_health != null) _restingBar = _health.Position;
        _arena.Node.ZIndex = 5;
        if (DisplayServer.GetName() != "headless")
        {
            PrepareWildfireInk();
            _gripShade = new Node2D { Name = "GripShade", Position = _arena.OuterSize * .5f };
            _arena.Node.AddChild(_gripShade);
            _gripShade.Draw += () => _rig?.DrawContacts(_gripShade);
            _cords = new Node2D { Name = "ArmContours", ZAsRelative = false, ZIndex = 3 };
            _room.AddChild(_cords);
            _cords.Draw += DrawCords;
            _embers = new Node2D { Name = "Kindling", ZAsRelative = false, ZIndex = 8 };
            _room.AddChild(_embers);
            _embers.Draw += DrawEmbers;
        }
        Fx("paper_rise", .37f, .69f);
        Task? arrival = null;
        await Act(BookOpen, () =>
        {
            SetWildTime(Math.Min(_elapsed, BookOpen));
            if (arrival == null && _wildfireTime >= BookOpen - DanmakuSoul.TransitionDurationSeconds
                - DanmakuSoul.AfterimageFadeSeconds - .025f)
                arrival = _arena.PlaySoulAppearAsync();
        });
        if (arrival != null) await arrival;
        if (!Live) return;
        foreach (var soul in _arena.Souls) soul.SetDrawAboveWorldVfx(true);
    }

    private void SetWildTime(float time)
    {
        if (_wildfireTime < 14.63f && time >= 14.63f) Fx("snd_bell_bounce_short", .18f, 1.14f);
        if (_wildfireTime < 15.18f && time >= 15.18f) Fx("snd_swing", .21f, .74f);
        _wildfireTime = time;
        _wildSpread = Ease((time - .36f) / .98f) * (1 - Ease((time - BookClose) / .74f));
        _wildPan = Ease(time / .93f) * (1 - Ease((time - 15.2f) / .86f));
        _wildAngle = KnowledgeWildfire.Angle(time);
        var middle = Camera(_wildPan) + KnowledgeWildfire.Offset(time);
        SetCenter(middle);
        if (GodotObject.IsInstanceValid(_health))
            _health!.Position = _restingBar + Down * (141 * _wildPan);
        var scale = Math.Max(.001f, _wildSpread);
        _arena.Node.Scale = Vector2.One * scale;
        _arena.Node.Rotation = _wildAngle;
        _arena.Node.Modulate = A(Colors.White, Sat(_wildSpread * 8));
        float hold = Ease((time - .05f) / .33f) * (1 - Ease((time - 15.36f) / .71f));
        for (int i = 0; i < _sockets.Length; i++)
        {
            var p = KnowledgeWildfire.Socket(i);
            var grip = new Vector2(Math.Sign(p.X) * 21, Math.Sign(p.Y) * 27);
            _sockets[i] = middle + grip.Lerp(p, _wildSpread).Rotated(_wildAngle);
        }
        _rig?.Mend(_sockets, time, _wildAngle, hold, _wildSpread);
    }

    private async Task Ponder()
    {
        if (_wildfire == null) return;
        _wildCast = DanmakuBulletNetworkState.PatternEmission;
        _wildfire.Advance(_wildfireTime, P - Mid, Box.Size * .5f);
        while (Live)
        {
            SetWildTime(Math.Min(_clock, KnowledgeWildfire.Stop));
            // Let the action reach the queue before the pulse. Each simulation
            // keeps moving locally while the receiver waits for its own wrist.
            if (DanmakuBulletResolveAction.UsesActionQueue && _wildCast != null && _me != null)
                while (_sentRecoveries < KnowledgeWildfire.Waves &&
                       _wildfireTime >= KnowledgeWildfire.Beat(_sentRecoveries) - .22f)
                {
                    if (_me.Creature.IsAlive)
                        DanmakuBulletResolveAction.RequestRecovery(_me, _enemy,
                            _wildCast.Contact(RecoverySite, (uint)_sentRecoveries));
                    _sentRecoveries++;
                }
            while (_wildWave < KnowledgeWildfire.Waves && _wildfireTime >= KnowledgeWildfire.Beat(_wildWave))
                Rekindle(_wildWave++);
            var rect = Box;
            bool hit = _wildfire.Advance(_wildfireTime, rect.GetCenter() - Mid, rect.Size / 2);
            if (hit && !_wildResolved && Soul != null && _me != null && !_me.Creature.IsDead &&
                !DanmakuInvulnerability.IsInvulnerable(_me.Creature)) ReportFire(true);
            Paint();
            if (_wildfireTime >= KnowledgeWildfire.Stop) break;
            await Step();
        }
        if (!Live) return;
        if (!_wildResolved) ReportFire(false);
        await WaitForFire();
    }

    private void ReportFire(bool hit)
    {
        _wildResolved = true;
        if (_me == null || _me.Creature.IsDead) return;
        if (hit) _wildHits++;
        if (hit || DanmakuBulletResolveAction.UsesActionQueue)
            _contacts.Add(DanmakuBulletResolveAction.ResolveContactAsync(_me.Creature, _enemy,
                hit ? _damage : 0, FireSite, 0, reportMiss: true));
    }

    private void Rekindle(int wave)
    {
        if (wave == 0) NRunMusicController.Instance?.UpdateMusicParameter("knowledge_demon_progress", 2f);
        Fx("snd_smallswing", .21f + .015f * wave, 1.17f - .042f * wave);
        Fx("impact", .18f, .76f + .048f * wave);
        if (!DanmakuBulletResolveAction.UsesActionQueue)
            _contacts.Add(Recover(wave));
    }

    // One transaction per wrist, even when two readers' clocks or messages overlap.
    private static async Task AcceptRecovery(MonsterModel monster, DanmakuBulletKey key)
    {
        if (monster is not KnowledgeDemon demon || demon.CombatState is not { } combat ||
            key.Cast.Pattern != PonderId || key.Ordinal >= KnowledgeWildfire.Waves ||
            KnowledgeOpening.For(demon)?.Current is not { _move: PonderId } page || !page.Live) return;
        // A faster peer can arrive during our opening or a local pause. Keep the
        // network action ordered. No part of the local animation waits on it.
        while (page.Live && (page._wildWave <= key.Ordinal || Paused))
        {
            if (!combat.Players.Any(p => p.Creature.IsAlive)) return;
            await DanmakuFrameWait.NextClampedProcessDeltaAsync();
        }
        if (!page.Live || page._wildCast?.Contact(RecoverySite, key.Ordinal) != key) return;
        var state = DanmakuBulletNetworkState.For(combat);
        if (!state.TryApply(key, combat.RoundNumber, 0, consumes: true)) return;
        await page.Recover((int)key.Ordinal);
    }

    private async Task Recover(int wave)
    {
        var creature = _enemy.Creature;
        if (creature.IsDead || _enemy.CombatState is not { } combat) return;
        int n = Math.Min(5 * combat.Players.Count, Math.Max(0, creature.MaxHp - creature.CurrentHp));
        _recoveredHp[wave] = n;
        _mendingLabels[wave] = "+" + n;
        await CreatureCmd.Heal(creature, n, playAnim: false);
        _healedHands++;
    }

    private async Task WaitForFire()
    {
        await Task.WhenAll(_contacts).WaitAsync(DanmakuPhase.WorkCancellation);
        var cast = _wildCast;
        if (!DanmakuBulletResolveAction.UsesActionQueue || cast == null || _enemy.CombatState is not { } combat) return;
        var state = DanmakuBulletNetworkState.For(combat);
        bool Settled()
        {
            if (!combat.Players.Any(p => p.Creature.IsAlive)) return true;
            if (_healedHands < KnowledgeWildfire.Waves) return false;
            foreach (var reader in combat.Players)
            {
                if (reader.Creature.IsDead) continue;
                if (RunManager.Instance.RunLobby is { } lobby && !lobby.PlayerIds.Contains(reader.NetId)) continue;
                if (!state.HasSettled(cast.Contact(FireSite, 0), combat.RoundNumber, reader.NetId)) return false;
            }
            return true;
        }
        while (Live && !Settled()) await Step();
    }

    private async Task FoldWildfire()
    {
        var leaving = _arena.PlaySoulDisappearAsync();
        await Act(KnowledgeWildfire.End - KnowledgeWildfire.Stop, () =>
        {
            SetWildTime(Math.Min(KnowledgeWildfire.End, KnowledgeWildfire.Stop + _elapsed));
            _wildfire?.Advance(_wildfireTime, Vector2.Zero, Vector2.Zero);
        });
        await leaving;
        if (!Live) return;
        _arena.Node.Hide();
        _arena.ResetFrameVisualState();
        _rig?.EndMending();
    }
}
