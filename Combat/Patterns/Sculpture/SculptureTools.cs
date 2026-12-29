using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class SculptureStage
{
    private readonly List<(Vector2 At, float Time, int Seed, bool Spark)> _chips = [];

    private void Chip(Vector2 at, int seed, bool spark = false)
    {
        _chips.RemoveAll(c => _clock - c.Time > .45f);
        _chips.Add((at, _clock, seed, spark));
    }

    private void DrawTools()
    {
        if (_disposed || _rules == null || _beat == Beat.Exit) return;
        var c = _front;
        for (int i = 0; i < _dressed; i++)
        {
            var soul = _class[i];
            if (!Present(soul) || !soul.Node.Visible || soul.IsTransitioning) continue;
            var at = soul.GetHitbox().GetCenter();
            bool local = soul.IsBoundToLocalPlayer();
            float scale = _beat == Beat.Carve && _tier > 1 ? .75f : 1;
            var alpha = local ? 1 : DanmakuInput.GetMultiplayerSoulAlpha();
            Beret(c, at, scale, alpha);
            if (_beat is Beat.Gather or Beat.Strike) continue;
            float t = (_clock - _swing) * 7;
            float swing = local && t is >= 0 and < 1 ? Mathf.Sin(t * Mathf.Pi) : 0;
            Tools(c, at + new Vector2(18, 8) * scale, swing, scale, alpha);
        }
        if (_beat == Beat.Dress && _progress >= .41f)
            Smoke(Mid + Seat(_student, _class.Length), (_progress - .41f) / .59f);
        if (_beat == Beat.Demo && _tool != default)
        {
            if (_progress > .60f) CursorOnSample(_tool);
            Tools(c, _tool, Mathf.Sin(Sat(_progress / .65f) * Mathf.Pi), 1.55f, 1);
        }
        if (_beat == Beat.Strike)
        {
            int count = _class.Length;
            for (int i = 0; i < count; i++)
                if (Present(_class[i])) Tools(c, _hand + PalmSlot(i, count) - Y * 11, _hammer, 1.68f, 1);
        }
        if (_beat is Beat.Demo or Beat.Carve or Beat.Wait) Clock();
        if (_line.Length > 0) Bubble();
        if (_beat == Beat.React && _hits == 2)
        {
            _rage ??= ModelDb.Power<EnragePower>().Icon;
            var at = Rest + new Vector2(-30, -427 - 9 * Mathf.Sin(_elapsed * 14));
            if (_rage != null) c.DrawTextureRect(_rage, new Rect2(at - Vector2.One * 39, Vector2.One * 78), false);
        }
        if (_beat == Beat.Burst) Firework();
        foreach (var chip in _chips)
        {
            var t = (_clock - chip.Time) / .42f;
            if (t is < 0 or > 1) continue;
            for (int i = 0; i < 7; i++)
            {
                var ray = Vector2.FromAngle(i * 2.4f + chip.Seed);
                var p = chip.At + ray * ((35 + 50 * Noise(i + chip.Seed)) * t) + Y * (83 * t * t - 40 * t);
                Box(c, p, (1 - t) * 9 + 1, (1 - t) * 6 + 1, i % 2 == 0 ? Cream : chip.Spark ? Gold : Pewter);
            }
        }
    }

    private void CursorOnSample(Vector2 at)
    {
        _front.DrawRect(new Rect2(at - Vector2.One * (CellWidth * .5f), Vector2.One * CellWidth), Cream, false, 3);
    }

    private static void Beret(Node2D c, Vector2 at, float scale, float alpha)
    {
        c.DrawSetTransform(at.Round() - Y * 10, -.16f, Vector2.One * scale);
        var dark = Fade(Ink, alpha);
        var felt = Fade(Colors.White, alpha);
        var fold = Fade(new Color("bcc3d7"), alpha);
        Box(c, new(-2, -6), 32, 13, dark);
        Box(c, new(-5, -8), 34, 8, dark);
        Box(c, new(-3, -13), 22, 6, dark);
        Box(c, new(-3, -16), 6, 6, dark);
        Box(c, new(-3, -16), 3, 5, felt);
        Box(c, new(-3, -10), 23, 8, felt);
        Box(c, new(-4, -8), 30, 7, felt);
        Box(c, new(-1, -4), 25, 4, fold);
        Box(c, new(-12, -6), 10, 4, fold);
        Box(c, new(8, -5), 4, 4, Fade(Gold, alpha));
        c.DrawSetTransform(Vector2.Zero);
    }

    private static void Tools(Node2D c, Vector2 tip, float swing, float scale, float alpha)
    {
        var dark = Fade(Ink, alpha);
        var metal = Fade(new Color("dce8f7"), alpha);
        var wood = Fade(new Color("da8d47"), alpha);
        c.DrawSetTransform(tip.Round(), .45f, Vector2.One * scale);
        Box(c, new(0, -9), 7, 19, dark);
        Box(c, new(0, -9), 3, 16, metal);
        Box(c, new(0, -13), 5, 6, wood);
        Box(c, new(0, -17), 7, 3, metal);
        var pivot = tip + new Vector2(23, -10) * scale;
        c.DrawSetTransform(pivot.Round(), .41f + .98f * swing, Vector2.One * scale);
        Box(c, new(-6, 0), 26, 7, dark);
        Box(c, new(-6, 0), 24, 3, wood);
        Box(c, new(-16, 0), 11, 18, dark);
        Box(c, new(-16, 0), 7, 14, Fade(Pewter, alpha));
        Box(c, new(-18, 0), 3, 14, metal);
        Box(c, new(-16, -5), 7, 3, metal);
        c.DrawSetTransform(Vector2.Zero);
    }

    private void Smoke(Vector2 at, float t)
    {
        for (int i = 0; i < 22; i++)
        {
            float u = Sat((t - .21f * Noise(i)) * 1.24f);
            float r = Mathf.Sin(u * Mathf.Pi) * (31 + Noise(i * 19) * 34);
            var p = at + Vector2.FromAngle(i * 2.4f) * (u * 114) + Y * (17 - 55 * u);
            if (r <= 1) continue;
            _front.DrawCircle(p, r + 3, Pewter);
            _front.DrawCircle(p - Y * 5, r, i % 3 == 0 ? new Color("e6edf7") : Cream);
        }
    }

    private void Clock()
    {
        var c = _front;
        var at = Mid + new Vector2(Gap * .5f, -309);
        var remain = _beat == Beat.Demo ? _rules.Seconds : _beat == Beat.Wait ? 0 : Mathf.Max(0, _rules.Seconds - _elapsed);
        var tint = remain <= 5 ? Red : Cream;
        Box(c, at, 414, 68, Ink);
        Box(c, at + Y * 28, 396, 6, Pewter.Darkened(.45f));
        var width = 396 * remain / _rules.Seconds;
        Box(c, at + new Vector2((width - 396) / 2, 28), width, 6, tint);
        Text(c, at - new Vector2(105, 4), Ui($"tier{_tier}"), 25, Gold, 155);
        int sec = Mathf.CeilToInt(remain);
        Text(c, at + new Vector2(75, -4), $"{sec / 60:00}:{sec % 60:00}", 39, tint, 184);
        var prompt = _beat == Beat.Demo ? Ui("watch") : _beat == Beat.Wait ? Ui("wait") : _hint;
        float panel = _beat == Beat.Carve ? 680 : 350;
        var below = Mid + new Vector2(Gap * .5f, 288);
        Box(c, below, panel, 52, Ink);
        Text(c, below, prompt, 27, _beat == Beat.Demo ? Gold : Cream, panel - 32);
    }

    private void Bubble()
    {
        var at = Mid + new Vector2(48, -308);
        var c = _front;
        var tone = _beat == Beat.React && _hits == 3 ? Red : Cream;
        if (tone == Red) at += new Vector2(4 * Mathf.Sin(77 * _clock), 4 * Mathf.Cos(59 * _clock));
        float w = tone == Red ? 330 : 588;
        Box(c, at, w, 82, Ink);
        Box(c, at, w - 8, 74, tone);
        Box(c, at, w - 16, 66, Ink);
        c.DrawColoredPolygon([at + new Vector2(w / 2 - 60, 33), at + new Vector2(w / 2 - 15, 33),
            at + new Vector2(w / 2 + 5, 62)], tone);
        Text(c, at, _line, 33, tone, w - 36);
    }

    // Quantized rosettes flash from white to molten gold, then break into
    // dark-edged pixel clouds. Only the separately tracked marble can graze.
    private void Firework()
    {
        var c = _front;
        for (int i = 0; i < 11; i++)
        {
            float t = Mathf.Floor((_elapsed - i * .034f) * 30) / 20;
            if (t is < 0 or >= 1) continue;
            var p = Stone + Vector2.FromAngle(i * 2.4f) * Mathf.Sqrt(i) * 42;
            int radius = 2 + (int)(Mathf.Sin(Mathf.Sqrt(t) * Mathf.Pi) * (i == 0 ? 13 : 9));
            for (int j = -radius; j <= radius; j++)
            {
                int span = 1 + (int)Mathf.Sqrt(radius * radius - j * j);
                var q = (p / 8).Round() * 8 + Y * (j * 8);
                Box(c, q, span * 16, 8, t < .55f ? new Color("a8323c") : Ink);
                if (span > 1) Box(c, q, (span - 1) * 16, 8, t < .52f ? new Color("ff802b") : Pewter);
                if (span > 3) Box(c, q, (span - 3) * 16, 8, t < .3f ? Colors.White : t < .6f ? Gold : Ink);
            }
        }
        for (int i = 0; i < _shards.Count; i++)
        {
            var shard = _shards[i];
            c.DrawSetTransform(shard.Position, i + _elapsed * 9, Vector2.One);
            Box(c, Vector2.Zero, 14, 14, Ink);
            Box(c, Vector2.Zero, 11, 11, Gold);
            Box(c, -Y * 4, 11, 4, Cream);
            c.DrawSetTransform(Vector2.Zero);
        }
    }
}
