using Godot;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private enum Vision { Entry, Chase, Stop, Blank, Carry, Prophecy, Prayers, Ash }
    private Vision _scene;
    private KnowledgePalms _plan;
    private float _stopped, _density, _carry, _flash, _palmsTime = -10, _last, _ash;
    private bool _knot, _full, _teaching;
    private int _contacts;
    private readonly Vector2[] _actual = new Vector2[3];
    private Vector2 _past;
    private const float Accent = KnowledgePalms.Interval;
    private const float Beat = KnowledgePalms.Beat;

    private void DuringStop()
    {
        if (_move != OverloadId || !Live || !Field.Reading || !DanmakuTimeStopController.IsActive ||
            SoulSimulation.IsPractice || Paused) return;
        _scene = Vision.Stop;
        _hint = null;
        _stopped += Mathf.Min(.06f, (float)_arena.Node.GetProcessDeltaTime());
        Paint();
    }

    private void ReturnToRed()
    {
        DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Red);
        foreach (var soul in _arena.Souls)
            if (GodotObject.IsInstanceValid(soul.Node)) soul.StampActiveSoulColor();
    }

    private async Task Overload()
    {
        var snap = new KnowledgeExchange(_enemy);
        var original = CenterOnScreen;
        var brain = _rig?.Brain ?? Mid + new Vector2(414, 148);
        var approach = (brain - Mid).LimitLength(285);
        var view = Screen;
        var held = new Vector2(view.X * .52f, view.Y * .62f);
        GatherWords();
        _ = DanmakuCyanSoulAssets.HeartForCharges(1);
        _scene = Vision.Entry;
        _alpha = 0;
        Fx("arise", .37f, .52f);
        await Act(1.45f, Torrent, () =>
        {
            var advance = Ease(_t);
            _density = Ease((_t - .31f) / .69f);
            _alpha = Ease(_t * 1.7f);
            SetCenter(original.Lerp(view / 2, advance) + approach * Mathf.Sin(_t * Mathf.Pi));
            _rig?.Dive(advance);
        });
        if (!Live) return;

        _scene = Vision.Chase;
        _draw = Torrent;
        _near = 0;
        _elapsed = 0;
        _hint = T("patience").Replace("{slow}", SlowKey());
        Fx("paper_rise", .52f, .69f);
        // Keep the frame-zero crystal positions fixed while the world fills up.
        // On slower peers a confirmed stop waits until the final seal is available.
        var request = false;
        while (Live)
        {
            await Step();
            if (!Live) return;
            if (DanmakuNetworkPhase.Current?.TimeStopAccepted == true) break;
            if (_elapsed < .65f || _past == Vector2.Zero) _past = P;
            _density = 1 + .85f * Ease(_elapsed / 2);
            _rig?.PointToLine(LinePointer());
            if (_elapsed >= 1.2f)
            {
                if (!Field.Reading)
                {
                    KnowledgeSeal.Open(_arena, _enemy);
                    if (DanmakuNetworkPhase.Current?.TimeStopAccepted == true)
                    {
                        await Step();
                        break;
                    }
                    Fx("bell_left", .36f, 1.15f);
                }
                _near = Mathf.MoveToward(_near, Patient ? 1 : 0, _dt * (Patient ? 1 / .64f : 2.8f));
                _teaching = _elapsed >= 3.4f;
                if (!request && (_near >= .999f || _elapsed >= 3.85f))
                {
                    request = true;
                    DanmakuTimeStopController.TryBeginFromLocal();
                }
                // A disconnected or unsupported transport must not strand the move.
                if (_elapsed > 6 && !DanmakuTimeStopController.IsActive) break;
            }
            Paint();
        }
        if (!Live) return;
        _hint = null;
        ReturnToRed();
        var cuts = DanmakuCyanSoulGameplay.Cuts;
        _scene = Vision.Blank;
        _last = 0;
        Fx("scratch", .38f, .51f);
        await Act(.82f, Torrent, () =>
        {
            _last = _t;
            _density = Mathf.Lerp(1.85f, 1, Ease(_t));
            _rig?.PointToLine(LinePointer());
        });
        if (!Live) return;
        while (Live && cuts != null && (!cuts.FinishReading() || cuts.Reserved > 0))
        {
            await Step();
            Paint();
        }
        if (!Live) return;
        _knot = cuts?.CutOrdinal(KnowledgeSeal.Knot) == true;
        _full = cuts?.FullChain == true;
        // Settle all contacts before collecting the final preview. A late cut
        // accepted on the host counts even if its echo is still in flight.
        Field.RemoveByTypeId(KnowledgeSeal.Kind);
        var direction = DanmakuInput.ReadMoveDirection();
        var stamp = KnowledgeStamp.Encode(_past, P, direction, Mid, _knot, _full);
        var words = await snap.Collect(_me, stamp, WaitForReaders);
        if (!Live) return;
        var first = _enemy.CombatState!.Players.FirstOrDefault(p => p.Creature.IsAlive && words.ContainsKey(p.NetId));
        var lead = first == null ? stamp : words[first.NetId];
        _knot = words.Values.Any(KnowledgeStamp.Edited);
        _full = words.Values.Any(KnowledgeStamp.Full);
        _plan = KnowledgeStamp.Decode(lead, Size, _knot);
        _memory.Palms = _plan;

        _scene = Vision.Carry;
        var transport = CenterOnScreen;
        Fx("rumble", .36f, .65f);
        await Act(1.94f, InArms, () =>
        {
            _carry = Ease(_t);
            _density = 1 - Ease(_t * 1.2f);
            var arc = new Vector2(.093f * view.X, -.075f * view.Y) * Mathf.Sin(Mathf.Pi * _t);
            SetCenter(transport.Lerp(held, _carry) + arc);
            _rig?.Inspect(_carry, P, -2);
        });
        if (!Live) return;
        _scene = Vision.Prophecy;
        var duration = _plan.LeadIn(Size);
        var cue = -1;
        var music = new KnowledgeMusic();
        var wait = music.Approach(duration);
        await Act(.46f + wait, InArms, () => _rig?.Inspect(1, P, -2));
        if (!Live) return;
        var musicSent = false;
        await Act(duration, InArms, () =>
        {
            _palmsTime = _elapsed - duration;
            var count = Math.Min(2, (int)(_elapsed / Beat));
            if (count != cue)
            {
                cue = count;
                Fx("paper_rise", .225f, .76f + cue * .14f);
            }
            if (!musicSent && _palmsTime >= -.29f)
            {
                musicSent = true;
                music.SubLayer();
            }
            _rig?.Inspect(1, P, _palmsTime);
        });
        if (!Live) return;
        _scene = Vision.Prayers;
        var next = 0;
        var previous = P;
        var before = 0f;
        var damage = Task.CompletedTask;
        await Act(2 * Accent + .39f, InArms, () =>
        {
            _palmsTime = _elapsed;
            var current = P;
            while (next < 3 && _palmsTime + .00001f >= next * Accent)
            {
                var progress = _palmsTime <= before ? 1 : Sat((next * Accent - before) / (_palmsTime - before));
                var point = previous.Lerp(current, progress);
                _actual[next] = point;
                if (Vulnerable && _plan.Touches(next, point, Box.Size / 2)) _contacts |= 1 << next;
                Crash(next);
                next++;
                if (next == 3)
                {
                    if (_enemy is KnowledgeDemon demon) demon.IsBurnt = true;
                    if (_contacts != 0) damage = Resolve("knowledge.three-palms");
                }
            }
            previous = current;
            before = _palmsTime;
            _flash = Mathf.Max(0, _flash - _dt * 6.8f);
            _rig?.Inspect(1, P, _palmsTime);
        });
        await damage;
        if (!Live) return;
        _memory.Answers = _actual.Select(x => x - Mid + new Vector2(168, 168)).ToArray();
        _scene = Vision.Ash;
        _flash = 0;
        var burnt = false;
        await Act(2.6f, Cinders, () =>
        {
            _ash = _t;
            _carry = 1 - Ease((_t - .47f) / .53f);
            _alpha = 1 - Ease((_t - .65f) / .35f);
            if (!burnt && _carry < .8f && _enemy is KnowledgeDemon demon)
            {
                burnt = true;
                // The original heavy clip performs its own clap a second
                // later. Enter its actual resting pose without replaying it.
                NCombatRoom.Instance?.GetCreatureNode(demon.Creature)?.SpineAnimation
                    .GetAnimationState()?.SetAnimation("burnt_loop", true);
            }
            SetCenter(original.Lerp(held, _carry));
            _rig?.Release(_carry);
        });
        if (Live) Field.PracticeTargets = null;
    }

    private void Crash(int hand)
    {
        _flash = 1;
        switch (hand)
        {
            case 0: Fx("impact", .36f, 1.18f); break;
            case 1:
                Fx("snd_punchmed", .83f, .93f);
                Fx("kin_highfive", .37f, .89f);
                break;
            case 2:
                Fx("heavier_impact", .86f, .89f);
                break;
        }
    }
}

/// <summary>We may hold the look before the tell, never stretch an accent after
/// the forecast is public. Read the game's live event, not an external music file.</summary>
internal sealed class KnowledgeMusic
{
    internal float Approach(float duration)
    {
        if (DanmakuBulletResolveAction.UsesActionQueue) return 0;
        try
        {
            if (NRunMusicController.Instance is not { } music ||
                HarmonyLib.AccessTools.Field(music.GetType(), "_proxy")?.GetValue(music) is not GodotObject proxy ||
                proxy.Get("_musicEv").AsGodotObject() is not { } ev || !ev.HasMethod("get_timeline_position"))
                return 0;
            var timeline = ev.Call("get_timeline_position").AsInt32() / 1000f;
            if (timeline <= 0) return 0;
            return Mathf.PosMod(-timeline - .46f - duration, KnowledgePalms.Beat);
        }
        catch (Exception) { return 0; }
    }

    internal void SubLayer() => NRunMusicController.Instance?.UpdateMusicParameter("knowledge_demon_progress", 1f);
}
