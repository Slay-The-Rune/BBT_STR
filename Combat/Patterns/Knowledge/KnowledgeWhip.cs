using Godot;
using MegaCrit.Sts2.Core.Commands;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private readonly List<Vector2> _trail = [];
    private float _near, _follow, _lashing;
    private static bool Patient => DanmakuInput.IsSlowMoveHeld() || DanmakuInput.ReadMoveDirection() == Vector2.Zero;
    private static string SlowKey()
    {
        var b = DanmakuArenaHost.TouchPad?.Layout.Scheme.Buttons
            .FirstOrDefault(k => !k.Macro && k.Action == TouchAction.Slow);
        if (b != null) return b.CustomLabel.Length == 0 ? TouchPadView.Label(TouchAction.Slow) : b.CustomLabel;
        return DanmakuKeycap.Caption(DanmakuInput.GetSettings().SlowMove);
    }

    private Vector2 Past(float at)
    {
        if (_trail.Count == 0) return Mid;
        var i = Mathf.Clamp(at, 0, _trail.Count - 1);
        var a = (int)i;
        return _trail[a].Lerp(_trail[Math.Min(a + 1, _trail.Count - 1)], i - a);
    }

    private async Task Whip()
    {
        // The point that can hurt you follows an old, visible position. No part
        // of the arm or the slack between knots is a second damage source.
        const float warning = 1.52f, chase = 3.65f;
        const int rate = 24;
        var launch = false;
        var drag = 0;
        var tip = P;
        var hit = Task.CompletedTask;
        Field.RegisterGrazeTarget(new DanmakuGrazeTarget
        {
            GrazePoints = 3,
            GetHitbox = () => _lashing >= 0 && _lashing < chase && !_spent
                ? new Rect2(tip - Vector2.One * 12, Vector2.One * 24)
                : new Rect2(-500, -500, 1, 1)
        });
        _hint = T("whip");
        Fx("knight_rotating_line", .39f, .84f);
        await Act(warning + chase + .65f, Lash, () =>
        {
            _alpha = Ease(_elapsed * 2) * Ease((1 - _t) * 9);
            _lashing = _elapsed - warning;
            _follow = _lashing * rate;
            while (_trail.Count <= Mathf.Min(_elapsed, chase) * rate) _trail.Add(P);
            var contact = Past(_follow);
            if (_lashing >= -.49f && !launch)
            {
                launch = true;
                _ = CreatureCmd.TriggerAnim(_enemy.Creature, "MediumAttackTrigger", 0f);
                Fx("snd_heavyswing", .48f, 1.11f);
                SfxCmd.Play("event:/sfx/enemy/enemy_attacks/knowledge_demon/knowledge_demon_slap", .56f);
            }
            if (_lashing >= 0 && _lashing < chase && !_spent && Vulnerable &&
                Geometry2D.GetClosestPointToSegment(P, tip, contact).DistanceTo(P) < 21)
                hit = Resolve("knowledge.whip");
            if (drag < 2 && _lashing > 1.1f + drag * 1.25f && contact.DistanceTo(tip) > .3f)
            {
                Fx("scratch", .16f, drag == 0 ? .8f : .68f);
                drag++;
            }
            tip = contact;
            if (_lashing > 1.3f && _hint != null) _hint = null;
            _near = Mathf.MoveToward(_near, Patient ? 1 : 0, _dt * 1.4f);
        });
        await hit;
        _memory.Footsteps = _trail.Select(pt => (pt - Mid) / Size).ToArray();
    }

    private void Lash()
    {
        if (_trail.Count == 0) return;
        var t = _follow;
        var tip = Past(t);
        var lift = 1 - Ease((_lashing - 3.65f) / .55f);
        for (int i = Mathf.Max(1, (int)t + 1); i < _trail.Count; i++)
        {
            Line(_ink, _trail[i - 1], _trail[i], A(Gold, .78f), 2);
            if (i % 5 == 0) Heart(_ink, _trail[i], 20, A(Gold, .65f));
        }

        var warn = Past(t + 10);
        Ring(_ink, warn, 21, A(Ivory, .95f), 2.5f);
        Ring(_ink, warn, 28, Gold, 2, _clock * 7, Mathf.Pi * 1.4f);

        var from = _rig?.Point("hand_5") ?? (Size + new Vector2(220, -410));
        var end = tip.Lerp(from, 1 - lift + lift * (1 - Ease((_lashing + .65f) / .65f)));
        var wave = 85 + 75 * Mathf.Sin(_clock * 4);
        var c1 = from + new Vector2(-210, -215 - wave);
        var c2 = end + new Vector2(260, 145 + wave);
        var prev = from;
        for (int i = 1; i <= 57; i++)
        {
            float u = i / 57f;
            var q = from.BezierInterpolate(c1, c2, end, u);
            var ortho = (q - prev).Normalized().Orthogonal();
            var w = Mathf.Lerp(14, 4, u);
            Line(_ink, prev, q, Ink, w + 4);
            Line(_ink, prev, q, new Color("705746"), w);
            Line(_ink, prev + ortho * w / 4, q + ortho * w / 4, i % 3 == 0 ? Gold : Ivory, w * .18f);
            if (i % 6 == 0) Diamond(_ink, q, 9, Gold);
            prev = q;
        }
        if (_lashing < 0)
        {
            var a = Sat(1 + _lashing / 1.52f);
            Ring(_ink, tip, 65 - a * 48, Berry, 3, -Mathf.Pi / 2, a * Mathf.Tau);
            Text(_ink, tip - Down * 57, "!", 38, Berry, 50, true);
        }
        if (_lashing >= 0 && _lashing < 3.65f)
        {
            for (var k = 6; k > 0; k--)
            {
                var old = Past(t - k);
                _ink.DrawCircle(old, 13 - k, A(Berry, .65f / k));
            }
            Light(_ink, tip, 34, Berry);
            _ink.DrawCircle(tip, 14, Berry);
            Star(_ink, tip, 22, Ivory);
        }
        var dir = (Mid - P).Normalized();
        if (dir == Vector2.Zero) dir = Vector2.Up;
        var quiet = P + dir * Mathf.Lerp(139, 54, Ease(_near));
        Light(_ink, quiet, 34, A(Sea, .8f * _alpha));
        Heart(_ink, quiet, 26, A(Sea, _alpha));
        if (_near > .25f && _lashing > 0)
            Ring(_ink, quiet, 26, A(Sea, .72f), 2, -.5f * Mathf.Pi, _near * Mathf.Tau);
    }
}
