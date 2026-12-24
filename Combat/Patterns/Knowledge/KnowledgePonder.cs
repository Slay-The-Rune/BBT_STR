using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private const float Pass = 1.35f;
    private float _ask, _pen, _gap;
    private int _attempt;

    private async Task Ponder()
    {
        var palms = _memory.Palms ?? new KnowledgePalms(new Vector2(168, 168), 1, false);
        var hit = Task.CompletedTask;
        var old = -1;
        var touched = false;
        for (int i = 0; i < 3; i++)
        {
            var pass = i;
            Field.RegisterGrazeTarget(new DanmakuGrazeTarget
            {
                GrazePoints = 2,
                GetHitbox = () =>
                {
                    if (_spent || pass != _attempt || _ask > 0 || _pen < 0 || _pen > Size.Y)
                        return new Rect2(-500, -500, 1, 1);
                    return P.X < _gap ? new Rect2(0, _pen - 6, _gap - 56, 12)
                        : new Rect2(_gap + 56, _pen - 6, Size.X - _gap - 56, 12);
                }
            });
        }
        Fx("paper_rise", .37f, .7f);
        await Act(Pass * 3, Proof, () =>
        {
            _alpha = Ease(_elapsed * 2);
            _attempt = Math.Min(2, (int)(_elapsed / Pass));
            var u = (_elapsed - _attempt * Pass) / Pass;
            var before = _pen;
            if (_attempt != old)
            {
                old = _attempt;
                var sample = _memory.Answers.Length == 3 ? _memory.Answers[_attempt] : palms.Gap(_attempt);
                // He repeats the first reading verbatim, then shifts the page
                // left and right even if the player stood perfectly still.
                var shift = _attempt switch { 0 => 0, 1 => -74 * palms.Side, _ => 74 * palms.Side };
                _gap = Mid.X + shift + Mathf.Clamp((sample.X - palms.Center.X) * .79f, -32, 32);
                before = -20;
                Fx("scratch", .34f, 1.14f);
                touched = false;
            }
            _pen = Mathf.Lerp(-20, Size.Y + 20, Sat((u - .41f) / .53f));
            var p = P;
            if (u > .41f && Vulnerable && !_spent && before <= p.Y + 14 && _pen >= p.Y - 14
                && Mathf.Abs(p.X - _gap) >= 48)
                hit = Resolve("knowledge.ponder");
            if (!touched && _pen >= Mid.Y - 32)
            {
                touched = true;
                Fx("cue_hit", .31f, .8f + _attempt * .08f);
            }
            _rig?.PointAt(new Vector2(_gap, Mathf.Clamp(_pen, 24, Size.Y - 24)), .82f * _alpha);
        });
        await hit;
        if (!Live) return;
        _hint = null;
        Fx("bell", .27f, .63f);
        await Act(3.65f, Proof, () =>
        {
            _ask = _elapsed;
            _alpha = Ease((1 - _t) * 6);
            _rig?.LookUp(Ease(_ask / 1.1f), Ease((3.65f - _ask) / .61f));
        });
    }

    private void Margins()
    {
        var f = _alpha * (.5f + .5f * Ease(_ask));
        for (int i = -1; i <= 1; i += 2)
        {
            var x = Mid.X + i * (Mid.X + 33);
            Line(_sky, new(x, 0), new(x, Size.Y), A(Gold, .8f * f));
            for (var j = 0; j < 3; j++)
            {
                var p = new Vector2(x, Mid.Y + (j - 1) * 62);
                Diamond(_sky, p, 16, Ink);
                Diamond(_sky, p, 10, A(j <= _attempt ? Ivory : Gold, f));
            }
        }
    }

    private void Proof()
    {
        var a = 1 - Ease(_ask * 1.7f);
        var g = new Vector2(_gap, Mid.Y);
        for (var i = 1; i < 10; i++)
        {
            var y = Size.Y * i / 10;
            Line(_ink, new(13, y), new(Size.X - 13, y), A(Gold, .19f * a), 1);
        }
        if (_ask <= 0)
        {
            var rehearsal = Sat((_elapsed - Pass * _attempt) / (Pass * .41f));
            var ink = Mid - Down * 83;
            if (rehearsal < 1)
            {
                _ink.DrawRect(new Rect2(ink - new Vector2(182, 26), new Vector2(364, 52)), A(Ink, .92f));
                Text(_ink, ink, T("passage"), 26, Ivory, 348);
                Line(_ink, ink + new Vector2(-158, 22), ink + new Vector2(158, 22), A(Gold, .65f));
                Star(_ink, ink + new Vector2(Mathf.Lerp(-142, 0, Ease(rehearsal)), 22), 14, Gold);
            }
            foreach (var side in new[] { -1, 1 })
            {
                var x = _gap + side * 56;
                Line(_ink, new(x, 0), new(x, Size.Y), A(Sea, .7f), 2.5f);
                var p = new Vector2(x, 0);
                var w = side < 0 ? x : Size.X - x;
                if (side < 0) p.X = 0;
                _ink.DrawRect(new Rect2(p, new Vector2(w, Size.Y)), A(Berry, .13f));
                var y = Mathf.Clamp(_pen, 6, Size.Y - 6);
                var center = p + new Vector2(w / 2, y);
                _ink.DrawRect(new Rect2(p.X, y - 6, w, 12), A(Berry, .97f));
                Line(_ink, center - Right * w / 2, center + Right * w / 2, Ivory, 3);
                if (_pen > 32 && _pen < Size.Y)
                    Text(_ink, center - Down * 19, T("passage"), 18, Gold, w - 4, true);
            }
            Heart(_ink, g, 30, A(Sea, .79f));
            if (_pen >= Mid.Y) Ring(_ink, g, 20 + .19f * (_pen - Mid.Y), A(Gold, .64f));
            if (_pen >= 0 && _pen <= Size.Y) Star(_ink, new Vector2(_gap, _pen), 19, Gold);
        }
        else
        {
            for (int i = -2; i <= 2; i++)
            {
                if (i == 0) continue;
                Text(_ink, Mid + Right * i * 75, T("you"), 36, A(Gold, .33f * _alpha), 68);
            }
            var p = Mid - Down * 74;
            var write = T("you") == "你" ? Ease((_ask - 2.15f) * 3.2f) : 0;
            Text(_ink, p, T("you"), 54, A(Ivory, (1 - write) * _alpha), 178);
            if (_ask > 1.46f)
            {
                var t = Ease((_ask - 1.46f) * 2.1f);
                Heart(_ink, P.Lerp(p + Down * 39, t), 28, A(Berry, (1 - write) * _alpha));
                if (write > 0) Text(_ink, p + Down * 14, T("read")[..1], 72, A(Gold, write * _alpha), 178);
                Ring(_ink, p + Down * 14, 69 + t * 9, A(Gold, .47f * t * _alpha));
            }
        }
    }

    private void Inquiry()
    {
        if (_ask <= 0) return;
        var a = Ease(_ask * 3.1f) * _alpha;
        var y = Mathf.Min(Size.Y + 75, Sight.Y + Screen.Y * .32f);
        var p = new Vector2(Mid.X, y);
        var panel = new Rect2(p - new Vector2(385, 35), new Vector2(770, 126));
        _type.DrawRect(panel, A(Ink, .92f * a));
        Line(_type, panel.Position, panel.Position + Right * panel.Size.X, A(Gold, a));
        Text(_type, p, T("line"), 34, A(Ivory, a), 731);
        Text(_type, p + Down * 51, T("read"), 42, A(Gold, a * Ease((_ask - 1.48f) * 4)), 731);
    }
}
