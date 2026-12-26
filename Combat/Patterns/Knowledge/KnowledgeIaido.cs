using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed class KnowledgeIaido : IDisposable
{
    private readonly KnowledgeExchange _party;
    private readonly DanmakuArena _arena;
    private readonly Vector2 _start;
    private readonly List<CyanTarget> _targets;
    private readonly CyanBlade _blade = new();
    private readonly Window _window;
    private readonly KnowledgeGrasp? _grasp;
    private readonly Node2D _prompt = new() { Name = "CutKey", ZAsRelative = false, ZIndex = 197, ProcessMode = Node.ProcessModeEnum.Always };
    private readonly CyanSoundCues _sounds = new((clip, gain) => DanmakuTimeStopSounds.Play(clip, gain * .86f));
    private CyanView? _view;
    private CyanRebound? _flight;
    private CyanPocketWatch? _leavingWatch;
    private DanmakuZHoldPrompt? _key;
    private KnowledgePress? _press;
    private float _idle;
    private bool _ended, _submitted, _tap, _suspend, _wave;
    internal bool Completed { get; private set; }
    internal float IntroElapsed { get; private set; }
    internal bool Presented { get; private set; }
    internal int CutCount => _flight == null ? 0 : 1;
    internal bool Prompt => _key != null;
    internal bool Aiming => _blade.Aiming;
    internal Vector2 Direction => _blade.Direction;
    internal Vector2 Mark => _targets[0].Center;

    internal KnowledgeIaido(KnowledgeExchange party, DanmakuArena arena, Vector2 start, KnowledgeGrasp? grasp)
    {
        _arena = arena;
        _grasp = grasp;
        _start = start;
        _party = party;
        _window = arena.Node.GetWindow();
        _targets = [new CyanTarget(default, KnowledgeRules.Palm(start, arena.PlayableBounds.Size))];
    }

    internal void Present()
    {
        Presented = true;
        _suspend = DanmakuInput.IsTimeStopHeld();
        DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Cyan);
        foreach (var soul in _arena.Souls)
            if (soul.ParticipatesInDanmaku && GodotObject.IsInstanceValid(soul.Node)) soul.StampActiveSoulColor();
        DanmakuTimeStopSounds.Begin(preserveAttack: true);
    }

    // The tree is already frozen and the actor is cyan. The screen pass
    // starts with its first time step, after the contact has been presented.
    internal void EnsureWave()
    {
        if (_wave) return;
        _wave = true;
        DanmakuTimeStopFx.BeginIntro(_arena.LocalSoul?.GetGlobalHitboxCenter() ?? _arena.Node.GetViewportRect().Size / 2, timed: false);
    }

    internal void AwaitHit(float dt, bool blocked)
    {
        if (blocked) Interrupt();
        else if (!DanmakuInput.IsTimeStopHeld()) _suspend = false;
        var next = blocked ? 0 : Mathf.Min(dt, 1.30f - IntroElapsed);
        IntroElapsed += next;
        EnsureWave();
        DanmakuTimeStopFx.Tick(next, blocked);
    }

    internal void Begin()
    {
        if (!Presented) Present();
        _window.FocusExited += Interrupt;
    }

    private void Interrupt()
    {
        _press?.Clear();
        _blade.Disarm(true, false);
        _tap = false;
        _suspend = true;
    }

    private void Hint()
    {
        if (_key != null) return;
        var button = DanmakuArenaHost.TouchPad?.Layout.Scheme.Buttons.FirstOrDefault(b => !b.Macro && b.Action == TouchAction.Stop);
        string label = button != null ?
            button.CustomLabel.Length > 0 ? button.CustomLabel : TouchPadView.Label(TouchAction.Stop) :
            DanmakuKeycap.Caption(DanmakuInput.GetSettings().TimeStop);
        if (label == "–") label = "Z";
        _key = DanmakuZHoldPrompt.Create(_prompt, 198, new DanmakuKeycap(label), tap: true);
        var anchor = _start - Vector2.Down * 95;
        _key.SetAnchorGlobal(_prompt.ToGlobal(anchor));
        var size = new Vector2(Mathf.Max(98, _key.MaxKeyWidth + 20), 96);
        _press = new KnowledgePress(_prompt, new Rect2(anchor - size / 2, size), () => _tap = true, Interrupt);
    }

    internal bool Tick(float dt, bool blocked, float intro)
    {
        if (_ended || !GodotObject.IsInstanceValid(_prompt)) return true;
        if (_prompt.GetParent() == null) _arena.Interior.AddChild(_prompt);
        _prompt.Visible = !blocked;
        // Present() already froze and recoloured the built-in heart. Leave
        // the first frame free of knife setup, then swap both renderers together.
        if (!blocked && _view == null && !_party.LocalDone)
        {
            _view = new CyanView(_arena);
            _arena.LocalSoul?.SetBuiltinSpriteVisible(false);
        }
        if (blocked) Interrupt();
        else if (_flight is { } flight)
        {
            flight.WindUp(dt);
            if (flight.StrikeAge >= .37f && !_submitted)
            {
                _submitted = true;
                _party.Submit(1);
            }
        }
        else if (!_party.LocalDone)
        {
            var down = DanmakuInput.IsTimeStopHeld() || _press?.Held == true || _tap ||
                (DanmakuInput.GetSettings().TimeStop.Count == 0 && Input.IsKeyPressed(Key.Z));
            _tap = false;
            if (!down) _suspend = false;
            var slow = DanmakuInput.IsSlowMoveHeld();
            if (intro < .84f || _suspend)
            {
                _blade.Disarm(_suspend && down, slow);
                _blade.Track(_targets, _start, true);
            }
            else
            {
                var path = _blade.Step(_targets, _start, true, down, slow, DanmakuInput.ReadMoveDirection());
                _idle = down ? 0 : _idle + dt;
                if (_idle > .65f) Hint();
                _key?.Tick(dt, down, 0);
                if (path != null)
                {
                    ClearHint();
                    _flight = new CyanRebound(path, _start, _blade.Direction, _arena.PlayableBounds);
                    _view?.Strike(_flight, true);
                    _sounds.Accept(true, 1);
                }
            }
        }
        Draw(dt, blocked, intro);
        return !blocked && (_submitted || _party.LocalDone) && _party.Complete();
    }

    private void Draw(float dt, bool blocked, float intro)
    {
        if (_view == null) return;
        _view.Palm(dt, blocked, intro, _start, _blade, _targets, _flight != null);
        _grasp?.Lock(dt, !blocked && intro >= 1 && _flight == null && _blade.Target != null, _blade.Aiming);
    }

    private void ClearHint()
    {
        _press?.Dispose(); _press = null;
        _key?.Free(); _key = null;
    }

    internal void End(bool cancelled)
    {
        if (_ended) return;
        _ended = true;
        Completed = !cancelled;
        if (Completed) _leavingWatch = DanmakuTimeStopFx.TakeLessonWatch();
        _grasp?.Lock(0, false, false);
        if (GodotObject.IsInstanceValid(_window)) _window.FocusExited -= Interrupt;
        ClearHint();
        if (GodotObject.IsInstanceValid(_prompt)) _prompt.QueueFree();
        if (!cancelled && _flight != null)
        {
            _flight.Release();
            _view?.Thaw();
            _sounds.Thaw();
        }
        if (DanmakuArenaHost.Arena != _arena) return;
        DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Red);
        foreach (var soul in _arena.Souls)
            if (soul.ParticipatesInDanmaku && GodotObject.IsInstanceValid(soul.Node))
            {
                soul.SetBuiltinSpriteVisible(true);
                soul.StampActiveSoulColor();
            }
    }

    internal void CoverWithdrawal(bool covered) => _leavingWatch?.CoverWithdrawal(covered);

    internal void Tail(float dt)
    {
        _leavingWatch?.Withdraw(dt);
        if (_flight is not { Released: true } shot || _view == null) return;
        var pending = shot.Broken == 0;
        shot.Advance(dt);
        if (pending && shot.Broken > 0)
        {
            _view.Impact(shot, 0);
            _sounds.Tick(true, true, 1);
        }
        _view.TickTail(dt);
    }

    public void Dispose()
    {
        _leavingWatch?.Dispose();
        _leavingWatch = null;
        if (!_ended) DanmakuTimeStopController.CancelLesson(this);
        if (!_ended)
        {
            if (Presented)
            {
                DanmakuTimeStopSounds.End();
                DanmakuTimeStopFx.End();
            }
            End(true);
        }
        _view?.Dispose(); _view = null;
    }
}
