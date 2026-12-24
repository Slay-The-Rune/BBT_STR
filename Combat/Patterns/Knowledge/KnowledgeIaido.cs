using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>A private blade inside the shared stop. The game records one
/// completion per living reader, after that reader actually releases a full cut.</summary>
internal sealed class KnowledgeIaido : IDisposable
{
    private readonly KnowledgeExchange _party;
    private readonly DanmakuArena _arena;
    private readonly Node2D _art = new() { Name = "DrawCut", ZAsRelative = false, ZIndex = 193, ProcessMode = Node.ProcessModeEnum.Always };
    private readonly KnowledgeCharge _charge = new();
    private readonly Vector2 _start;
    private readonly Vector2[] _targets;
    private readonly Window _window;
    private readonly Texture2D? _heart = DanmakuCyanSoulAssets.HeartForCharges(1);
    private readonly Texture2D? _orb = DanmakuYellowSoulAssets.ChargeOrb;
    private readonly Color _cyan = new("64f8ff"), _blue = new("008eb5"), _dark = new("071328"), _ice = new("efffff");
    private DanmakuZHoldPrompt? _key;
    private KnowledgePress? _press;
    private float _time, _idle, _sweep = -1, _entry;
    private bool _bed, _lit, _released, _ended, _suspend;
    internal bool Completed { get; private set; }
    internal float Charge => _charge.Amount;
    internal bool Prompt => _key != null;
    internal int CutCount => _sweep < .067f ? 0 : _sweep < .21f ? 1 : _targets.Length;

    internal KnowledgeIaido(MonsterModel enemy, DanmakuArena arena, Vector2 start, Vector2 left, Vector2 right)
    {
        _arena = arena;
        _party = new KnowledgeExchange(enemy);
        _window = arena.Node.GetWindow();
        _start = start;
        // The lesson sets the left hand as the initial magnetic anchor. Full
        // charge gathers the nearby second palm automatically.
        _targets = KnowledgeRules.LockTargets(left, [right]);
    }

    internal void Begin()
    {
        foreach (var soul in _arena.Souls)
            if (GodotObject.IsInstanceValid(soul.Node)) soul.StampActiveSoulColor();
        _arena.Interior.AddChild(_art);
        _art.Draw += Draw;
        _window.FocusExited += Interrupt;
    }

    private void Interrupt()
    {
        StopHum();
        _press?.Clear();
        _charge.Reset();
        _lit = false;
        _suspend = true;
    }

    private void StopHum()
    {
        if (_bed) DanmakuYellowSoulSounds.StopChargeBed();
        _bed = false;
    }

    private void Hint()
    {
        if (_key != null) return;
        var button = DanmakuArenaHost.TouchPad?.Layout.Scheme.Buttons
            .FirstOrDefault(b => !b.Macro && b.Action == TouchAction.Stop);
        string caption = button != null ?
            button.CustomLabel.Length > 0 ? button.CustomLabel : TouchPadView.Label(TouchAction.Stop) :
            DanmakuKeycap.Caption(DanmakuInput.GetSettings().TimeStop);
        if (caption == "–") caption = "Z";
        _key = DanmakuZHoldPrompt.Create(_art, 198, new DanmakuKeycap(caption), tap: false);
        var anchor = _start - Vector2.Down * 87;
        _key.SetAnchorGlobal(_art.ToGlobal(anchor));
        var size = new Vector2(Mathf.Max(95, _key.MaxKeyWidth + 20), 97);
        _press = new KnowledgePress(_art, new Rect2(anchor - size / 2, size), interrupted: Interrupt);
    }

    internal bool Tick(float dt, bool blocked, float intro)
    {
        if (_ended || !GodotObject.IsInstanceValid(_art)) return true;
        _art.Visible = !blocked;
        if (blocked) { Interrupt(); return false; }
        _time += dt;
        _entry = Mathf.SmoothStep(.05f, .68f, intro);
        if (_sweep >= 0)
        {
            var prior = _sweep;
            _sweep += dt;
            if (prior < .182f && _sweep >= .182f) KnowledgeStage.Fx("snd_wideslash_low", .56f, 1.17f);
            if (_sweep >= .71f && !_released)
            {
                _released = true;
                _party.Submit(1);
            }
        }
        else if (intro >= .5f && !_party.LocalDone)
        {
            var down = DanmakuInput.IsTimeStopHeld() || _press?.Held == true ||
                (DanmakuInput.GetSettings().TimeStop.Count == 0 && Input.IsKeyPressed(Key.Z));
            if (!down) _suspend = false;
            down &= !_suspend;
            var released = _charge.Step(down, dt);
            _idle = down ? 0 : _idle + dt;
            if (_charge.Sound)
            {
                if (!_bed)
                {
                    DanmakuYellowSoulSounds.BeginChargeBed(.1f);
                    _bed = true;
                }
                DanmakuYellowSoulSounds.TickChargeBed(dt, SoulCharge.Pitch(_charge.Held));
            }
            else StopHum();
            if (_charge.Armed && !_lit)
            {
                _lit = true;
                KnowledgeStage.Fx("bell_left", .36f, 1.32f);
            }
            if (!down) _lit = false;
            if (_idle > .72f) Hint();
            _key?.Tick(dt, down, _charge.Amount);
            if (released)
            {
                _sweep = 0;
                _press?.Dispose(); _press = null;
                _key?.Free();
                _key = null;
                _arena.LocalSoul?.SetBuiltinSpriteVisible(false);
                KnowledgeStage.Fx("cyan_cut", .89f, .92f);
                KnowledgeStage.Fx("knight_cut", .52f, 1.4f);
            }
        }
        _art.QueueRedraw();
        return (_released || _party.LocalDone) && _party.Complete();
    }

    internal void End(bool cancelled)
    {
        if (_ended) return;
        _ended = true;
        Completed = !cancelled;
        StopHum();
        if (GodotObject.IsInstanceValid(_window)) _window.FocusExited -= Interrupt;
        _press?.Dispose(); _press = null;
        _key?.Free(); _key = null;
        if (GodotObject.IsInstanceValid(_art))
        {
            _art.Hide();
            _art.Draw -= Draw;
            _art.QueueFree();
        }
        if (DanmakuArenaHost.Arena != _arena) return;
        DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Red);
        foreach (var soul in _arena.Souls)
            if (GodotObject.IsInstanceValid(soul.Node))
            {
                soul.SetBuiltinSpriteVisible(true);
                soul.StampActiveSoulColor();
            }
    }

    public void Dispose()
    {
        if (_ended) return;
        DanmakuTimeStopController.CancelLesson(this);
        if (!_ended) End(true);
    }

    private void Draw()
    {
        if (_ended || _party.LocalDone && _sweep < 0) return;
        if (_sweep >= 0) { Slash(); return; }
        var u = _charge.Amount;
        var a = _entry;
        var towards = (_targets[0] - _start).Normalized();
        var pivot = _start + towards * (18 + a * 41 + 4 * Mathf.Sin(_time * 4) - u * 13);
        var tip = pivot + towards * 38;
        var angle = towards.Angle() + Mathf.Tau * (1 - _entry);
        Reticle(_targets[0], a, _time);
        if (u > .05f) Reticle(_targets[1], Mathf.SmoothStep(.05f, .94f, u), -_time);
        if (a > .4f)
        {
            _art.DrawDashedLine(tip, _targets[0], new Color(_cyan, a * .7f), 1.7f, 9, true, true);
            if (u > .6f) _art.DrawDashedLine(_start, _targets[1], new Color(_cyan, (u - .6f) * 1.7f), 1.6f, 7, true, true);
        }
        _art.DrawCircle(_start, 20 + u * 9, new Color(_blue, .3f));
        Heart(_start, 1, a);
        if (u > 0)
        {
            _art.DrawArc(_start, 29, -Mathf.Pi * .5f, Mathf.Tau * u - Mathf.Pi * .5f, 64, _ice, 3, true);
            if (_orb != null)
                for (int i = 0; i < 4; i++)
                {
                    var spin = Vector2.FromAngle(_time * 8 + i * Mathf.Pi / 2);
                    var pos = _start + spin * Mathf.Lerp(75, 27, u);
                    _art.DrawTextureRect(_orb, new Rect2(pos - Vector2.One * 8, Vector2.One * 16), false, new Color(_ice, u));
                }
        }
        if (_lit)
        {
            _art.DrawCircle(pivot, 33, new Color(_cyan, .31f));
            _art.DrawArc(_start, 35 + Mathf.Sin(_time * 19) * 3, 0, Mathf.Tau, 48, _cyan, 2, true);
        }
        _art.DrawSetTransform(pivot, angle, Vector2.One * (.85f + .60f * a + .2f * u));
        _art.DrawLine(new(-17, 0), new(-2, 0), new Color(_dark, a), 11);
        _art.DrawLine(new(-15, 0), Vector2.Zero, new Color(_cyan, a), 6);
        _art.DrawColoredPolygon([new(-2, -5), new(13, -5), new(31, -2), new(14, 4), new(-2, 5)], new Color(_lit ? _ice : new Color("b39fe6"), a));
        _art.DrawLine(new(-2, 4), new(25, -1), new Color(_ice, a), 2);
        _art.DrawLine(new(-3, -9), new(-3, 9), new Color(_cyan, a), 4);
        _art.DrawSetTransform(Vector2.Zero);
    }

    private void Heart(Vector2 p, float scale, float alpha)
    {
        if (_heart == null) return;
        var size = Vector2.One * (38 * scale);
        _art.DrawTextureRect(_heart, new Rect2(p - size / 2, size), false, new Color(Colors.White, alpha));
    }

    private void Reticle(Vector2 p, float alpha, float angle)
    {
        for (int i = 0; i < 4; i++)
        {
            var a = angle * 1.7f + Mathf.Pi / 2 * i;
            _art.DrawArc(p, 32, a, a + 1.05f, 14, new Color(_cyan, alpha), 2.6f, true);
            var d = Vector2.FromAngle(a + .53f);
            _art.DrawLine(p + d * 23, p + d * 39, new Color(_ice, alpha), 3);
        }
        _art.DrawCircle(p, 4, new Color(_ice, alpha));
    }

    private void Slash()
    {
        var left = _targets[0];
        var right = _targets[^1];
        var exitLeft = left + new Vector2(-88, 33);
        var exitRight = right + new Vector2(88, 33);
        var bridge = (left + right) * .5f + Vector2.Up * 91;
        var cursor = _sweep switch
        {
            < .067f => _start.Lerp(left, Mathf.Pow(_sweep / .067f, 1.6f)),
            < .12f => left.Lerp(exitLeft, Mathf.SmoothStep(.067f, .12f, _sweep)),
            < .21f => exitLeft.Lerp(right, Mathf.Pow((_sweep - .12f) / .09f, 1.45f)),
            < .266f => right.Lerp(exitRight, Mathf.SmoothStep(.21f, .266f, _sweep)),
            _ => exitRight.Lerp(_start, Mathf.SmoothStep(.28f, .41f, _sweep))
        };
        for (int i = 0; i < _targets.Length; i++)
        {
            var t = _sweep - (i == 0 ? .067f : .21f);
            if (t < -.04f || t > .51f) continue;
            var reach = Mathf.SmoothStep(-.04f, .04f, t);
            var alpha = 1 - Mathf.SmoothStep(.07f, .51f, t);
            var direction = (_targets[i] - bridge).Normalized();
            var start = bridge - direction * 42;
            var end = start + direction * (reach * 538);
            if (reach > .01f)
            {
                var n = direction.Orthogonal() * (.38f + .62f * alpha);
                var at = start.Lerp(end, .57f);
                void Trail(Color ink, float w, float light)
                {
                    _art.DrawColoredPolygon([start, at + n * w, end, at - n * w], new Color(ink, alpha * light));
                }
                Trail(_blue, 24, .33f);
                Trail(_cyan, 10, .78f);
                Trail(_ice, 4, 1f);
                _art.DrawLine(start, end, new Color(_ice, .88f * alpha), 1.2f, true);
            }
            if (t < 0) continue;
            var blink = 1 - Mathf.SmoothStep(0, .125f, t);
            if (blink > 0)
            {
                _art.DrawCircle(_targets[i], 31 * blink, new Color(_cyan, .55f * blink));
                _art.DrawCircle(_targets[i], 14 * blink, new Color(_ice, blink));
            }
            for (int j = 0; j < 26; j++)
            {
                var axis = Vector2.FromAngle(2.4f * j);
                var p = _targets[i] + axis * t * (160 + 17 * j);
                _art.DrawLine(p, p + axis * 17, new Color(_ice, alpha), 1.7f, true);
            }
        }
        if (_sweep < .43f)
        {
            var tail = _sweep < .12f ? _start : _sweep < .28f ? exitLeft : exitRight;
            for (int i = 0; i < 10; i++) Heart(tail.Lerp(cursor, i * .1f), .82f, i * .046f);
        }
        Heart(cursor, 1, 1);
    }
}
