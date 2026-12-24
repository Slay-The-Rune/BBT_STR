using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private readonly KnowledgeReading _reading = new();
    private float _book, _trial, _noise, _fold;
    private int _testSide, _chosen, _hover;
    private bool _perfect = true, _shelved;
    private Texture2D? _leftImage, _rightImage;
    private string _leftTitle = "", _rightTitle = "";

    private Vector2 Leaf(int side) => Mid + Right * side * Mathf.Lerp(
        Mathf.Min(Size.X * .275f, 190), 105, Ease((_book - 9.9f) / .95f)) - Down * 18;
    private Vector2 Seal(int side) => Leaf(side) + Down * 6;

    private async Task Gift()
    {
        var local = _memory.Local;
        var exchange = new KnowledgeExchange(_enemy);
        var pending = !_memory.Resuming;
        var demo = _memory.Pages.Count == 0;
        var pages = local ?? _memory.Pages.FirstOrDefault();
        if (pages != null)
        {
            _leftImage = pages.Left.Portrait;
            _rightImage = pages.Right.Portrait;
            _leftTitle = pages.Left.Title;
            _rightTitle = pages.Right.Title;
        }
        else
        {
            _leftTitle = T("left");
            _rightTitle = T("right");
        }
        var active = Soul != null && (pending || demo || local is { Practised: false, Index: not null });
        if (active && (pending || demo))
        {
            Fx("paper_rise", .58f, .8f);
            _hint = T("receive");
            _draw = Pages;
            var sent = false;
            while (Live)
            {
                await Step();
                if (!Live) return;
                _book += _dt;
                _alpha = Ease(_book * 2);
                var pos = P;
                var input = DanmakuInput.ReadMoveDirection();
                _hover = Math.Abs(pos.X - Mid.X) > Size.X * .112f ? Math.Sign(pos.X - Mid.X) : 0;
                var approached = _hover != 0 && Math.Sign(input.X) == _hover ? _hover : 0;
                if (_book >= KnowledgeReading.Flood && _book < KnowledgeReading.Quiet && _reading.Last != 0)
                {
                    var current = Seal(_reading.Last);
                    var force = Ease((_book - KnowledgeReading.Flood) * .6f);
                    Soul?.TranslateBy((current - pos).LimitLength(240 * force * _dt));
                    pos = P;
                }
                if (!sent && _book >= KnowledgeReading.Quiet)
                {
                    sent = true;
                    Fx("paper_rise", .49f, .62f);
                    _hint = T("which");
                }
                int inside = pos.DistanceTo(Seal(-1)) < KnowledgeReading.Reach ? -1 :
                    pos.DistanceTo(Seal(1)) < KnowledgeReading.Reach ? 1 : 0;
                _reading.Tick(_dt, _book < .45f ? 0 : inside, approached);
                _noise = Mathf.Max(0, _noise - _dt);
                if (_book < KnowledgeReading.Quiet && _hover != 0 && _noise == 0 &&
                    GlyphStream(_hover, _book, false)) Interference();
                _rig?.Offer(_alpha, Leaf(-1), Leaf(1), _hover);
                Paint();
                if (_reading.Accepted)
                {
                    _chosen = _reading.Side;
                    break;
                }
                if (_book >= KnowledgeReading.Picker) break;
            }
        }
        else if (active && local?.Index is { } resumed)
            _chosen = resumed * 2 - 1;

        _alpha = 1;
        if (_chosen != 0 && Live)
        {
            _hint = null;
            Fx("bellring", .42f, .77f);
            await Act(.48f, Pages, () =>
            {
                _fold = Ease(_t);
                _rig?.Offer(1 - _fold, Leaf(-1), Leaf(1), _chosen);
            });
            _testSide = _chosen;
            _noise = 0;
            Fx(_chosen < 0 ? "scratch" : "arise", .45f, .83f);
            await Act(3.55f, Examination, () =>
            {
                _trial = _elapsed;
                _noise = Mathf.Max(0, _noise - _dt);
                if (_noise <= 0 && Threat(false))
                {
                    Interference();
                    _perfect = false;
                }
            });
            if (_perfect) Fx("secret_revealed", .31f, 1.18f);
            await Act(.85f, FoldedPage, () => _fold = _t);
        }
        if (!Live) return;
        _shelved = true;
        _hint = T("readers");
        _draw = FoldedPage;
        Paint();
        // 0/1 select the original pair. Bit 1 is the optional insight.
        // 4 means there was no decision. The vanilla screen runs outside this phase.
        var code = _chosen == 0 ? 4 : (_chosen > 0 ? 1 : 0) | (_perfect ? 2 : 0);
        var results = await exchange.Collect(_me, code, WaitForReaders);
        foreach (var page in _memory.Pages)
        {
            if (page.Practised || !results.TryGetValue(page.Owner.NetId, out var answer) || answer is < 0 or > 3)
                continue;
            page.Index = answer & 1;
            page.Insight = (answer & 2) != 0;
            page.Practised = true;
        }
        _hint = null;
        await Act(.28f, FoldedPage, () => _alpha = 1 - Ease(_t));
    }

    private async Task WaitForReaders()
    {
        await Step();
        DanmakuPhase.ThrowIfWorkCancelled();
        if (!Live) throw new OperationCanceledException();
        Paint();
    }

    private void Interference()
    {
        _noise = .34f;
        Fx("scratch", .23f, 1.32f);
    }

    private void Pages()
    {
        var f = Ease((_book - KnowledgeReading.Flood) / 3.8f) * (1 - Ease((_book - 9.85f) * 5));
        if (f > 0)
        {
            for (var i = 0; i < 13; i++)
            {
                var off = Mathf.PosMod(_book * 105 + i * 36, Size.Y) - 5;
                Text(_ink, new Vector2(Mid.X, off), T("offer"), 32, A(Gold, .36f * f), Size.X - 5);
            }
            for (var side = -1; side <= 1; side += 2)
            {
                var x = Mid.X * (1 + side * (1 - f));
                for (var k = 0; k < 15; k++)
                    Line(_ink, new Vector2(x + k * 5 * side, 0), new(x + k * 5 * side, Size.Y),
                        A(Ivory, f * (15 - k) / 32), 3);
            }
        }
        for (var side = -1; side <= 1; side += 2)
        {
            var p = Leaf(side) + Down * 72 * (1 - _alpha);
            var active = side == _hover;
            var u = active ? .5f + .5f * Mathf.Cos(_clock * 6) : 0;
            var color = side < 0 ? Gold : Plum;
            if (_fold > 0)
            {
                var take = _chosen == side;
                p = p.Lerp(take ? Mid : new Vector2(Size.X + 195, Mid.Y), _fold);
                _ink.DrawSetTransform(p, (take ? 0 : .35f) * _fold,
                    new Vector2(1 - (take ? .98f : .89f) * _fold, 1 - .5f * _fold));
            }
            else _ink.DrawSetTransform(p);
            var rect = new Rect2(-114, -143, 228, 286);
            _ink.DrawRect(rect.Grow(9), A(color, .07f + u * .2f));
            _ink.DrawRect(rect, new Color("171625"));
            _ink.DrawRect(rect, active ? Ivory : color, false, active ? 4 : 2);
            _ink.DrawRect(rect.Grow(-7), A(color, .5f), false, 1);
            var image = side < 0 ? _leftImage : _rightImage;
            if (image != null)
                _ink.DrawTextureRect(image, new Rect2(-104, -92, 208, 144), false, new Color(.83f, .84f, .89f, .84f));
            var title = side < 0 ? _leftTitle : _rightTitle;
            Text(_ink, -Down * 116, title, 32, color, 194);
            Text(_ink, Down * 79, T(side < 0 ? "leftA" : "rightA"), 25, Ivory, 205);
            Text(_ink, Down * 110, T(side < 0 ? "leftB" : "rightB"), 25, Ivory, 205);
            _ink.DrawSetTransform(Vector2.Zero);
            if (_fold > 0) continue;
            var seal = p + Down * 6;
            _ink.DrawCircle(seal, 47, A(Ink, .64f));
            Ring(_ink, seal, KnowledgeReading.Reach, Ink, 8);
            Ring(_ink, seal, KnowledgeReading.Reach, color, 2);
            Rays(_ink, seal, 41, 47, 36, -_clock * .4f, A(color, .8f));
            if (_reading.Side == side)
                Ring(_ink, seal, KnowledgeReading.Reach, Ivory, 7, -Mathf.Pi / 2,
                    Mathf.Tau * _reading.Progress / KnowledgeReading.Duration);
            Heart(_ink, seal, 26, A(Ivory, .88f));
            if (active && _book < KnowledgeReading.Quiet) GlyphStream(side, _book, true);
            if (_hover == -side)
            {
                var v = p + new Vector2(side * 108, -136);
                _ink.DrawColoredPolygon([v, v + Down * 40, v - Right * side * 40], Gold);
                Star(_ink, v + new Vector2(-side * 10, 10), 8, Ink);
            }
        }
        if (_book > .45 && _book < 3)
        {
            var ghost = Mid - Down * 128 + Right * Mathf.Sin(_clock * 1.7f) * 9;
            Light(_ink, ghost, 33, A(Sea, .75f));
            Heart(_ink, ghost, 28, Sea);
        }
        Static();
    }

    private bool GlyphStream(int side, float time, bool draw)
    {
        var center = Seal(side);
        var hit = false;
        for (int i = 0; i < 13; i++)
        {
            float u = Mathf.PosMod(time * .82f + i / 13f, 1);
            var p = center + Dir(i * 2.4f + .47f * time) * (34 + u * 150);
            if (!Field.PlayableBounds.Grow(-10).HasPoint(p)) continue;
            if (draw) Diamond(_ink, p, 8, A(Ivory, 1 - u));
            else hit |= Box.Grow(5).HasPoint(p);
        }
        return hit;
    }

    private bool Threat(bool draw)
    {
        var split = _testSide < 0;
        var hit = false;
        var box = Box.Grow(7);
        // Strips are sampled analytically at encounter time. They never enter the
        // replicated damage ledger or give TP for delaying a choice.
        for (var i = 0; i < (split ? 45 : 72); i++)
        {
            float age = _trial - (i / (split ? 9 : 12)) * (split ? .59f : .44f);
            if (age < 0 || age > 1.3f) continue;
            var u = age / 1.3f;
            Vector2 p;
            if (split)
            {
                var from = Mid + Dir(i * 2.39996f + .31f) * 408;
                p = from.Lerp(Mid, u);
                if (draw && i % 2 == 0)
                    Line(_ink, p, p + (from - Mid).Normalized() * 31, A(Gold, .57f * (1 - u)));
            }
            else
            {
                var x = Mathf.PosMod(77 * i + Mathf.Sin(age * 5 + i) * 48, Size.X);
                p = new Vector2(x, -10 + (Size.Y + 20) * (i % 2 == 0 ? u : 1 - u));
            }
            if (!Field.PlayableBounds.Grow(-7).HasPoint(p)) continue;
            if (!draw) hit |= box.HasPoint(p);
            else if (split) Diamond(_ink, p, 12, Ivory);
            else Heart(_ink, p, 19, Plum, 11 * Ease((u - .73f) * 4));
        }
        return hit;
    }

    private void Examination()
    {
        if (_testSide < 0)
        {
            Ring(_ink, Mid, 72 - Mathf.PosMod(_trial * 88, 65), A(Gold, .37f), 2);
            Heart(_ink, Mid, 106, A(Gold, .42f), _trial * 11);
            for (int i = 0; i < 9; i++)
            {
                var v = Dir(i * 2.39996f);
                var q = Mid + v * (Mathf.PosMod(_trial * 160 + i * 20, 173));
                Line(_ink, q, q + v.Rotated(.33f) * 26, A(Gold, .3f));
            }
        }
        else
        {
            for (var i = 0; i < 160; i++)
            {
                var v = Mathf.PosMod(_trial * (54 + i % 4 * 13) + i * 211, Size.Y - 38);
                var x = 14 + Mathf.PosMod(i * 151 + 20 * Mathf.Sin(i + v * .03f), Size.X - 28);
                Heart(_ink, new(x, v + 18), 12, A(Plum, .16f), v < 90 ? 0 : (v - 90) * .06f);
            }
        }
        Threat(true);
        Static();
    }

    private void Static()
    {
        if (_noise <= 0) return;
        for (int i = 0; i < 6; i++)
            Text(_ink, Mid + new Vector2((i % 2 == 0 ? -1 : 1) * (100 + i * 13), i * 46 - 130),
                T("offer"), 16, A(Berry, _noise * 2.2f), 212);
    }

    private void FoldedPage()
    {
        if (_shelved) return;
        var a = Mathf.Sin(_fold * Mathf.Pi);
        var start = Mid - Right * 122;
        for (int i = 0; i < 4; i++)
        {
            var q = start + Right * i * 81;
            if (_perfect && i != 3) Line(_ink, q, q + Right * 81, A(Sea, a), 2);
            Heart(_ink, q, 30, A(i == 3 ? Berry : Ivory, a), i == 3 ? 10 * _fold : 0);
            if (_perfect && i == 0) Ring(_ink, q, 29, A(Sea, a), 3);
        }
        if (_perfect) Text(_ink, Mid + Down * 68, T(_testSide < 0 ? "thread" : "fracture"), 26, A(Sea, a), 540);
    }
}
