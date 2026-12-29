using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class SculptureStage
{
    private readonly List<(Vector2 At, float Time, int Seed, bool Spark)> _chips = [];
    private readonly List<Node2D> _caps = [];

    // Spine can update the hand after the canvas draw list has been built.
    // Attaching the cap to the SOUL keeps both on the same transform during
    // the fast downswing, even if the player hides other SOULs locally.
    private void FitCaps()
    {
        while (_caps.Count < _dressed)
        {
            var soul = _class[_caps.Count];
            var cap = new Node2D { Name = "Beret", ZAsRelative = false, ZIndex = 6 };
            _caps.Add(cap);
            if (!Present(soul)) { cap.Free(); continue; }
            cap.Position = soul.GetHitbox().GetCenter() - soul.Node.Position;
            cap.Draw += () => Beret(cap);
            soul.Node.AddChild(cap);
        }
        float size = _beat == Beat.Carve && _tier > 1 ? .75f : 1;
        foreach (var cap in _caps)
            if (GodotObject.IsInstanceValid(cap)) cap.Scale = Vector2.One * size;
    }

    private void RemoveCaps()
    {
        foreach (var cap in _caps)
        {
            if (!GodotObject.IsInstanceValid(cap)) continue;
            cap.Hide();
            cap.QueueFree();
        }
        _caps.Clear();
    }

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
            if (_beat == Beat.Carve && local && _submission.Inside)
            {
                DrawSubmitRing(at);
                continue;
            }
            if (_beat == Beat.Wait && local) continue;
            float scale = _beat == Beat.Carve && _tier > 1 ? .75f : 1;
            var alpha = local ? 1 : DanmakuInput.GetMultiplayerSoulAlpha();
            if (_beat is Beat.Gather or Beat.Strike)
            {
                if (_pinned) Pin(c, at, alpha);
                continue;
            }
            float t = (_clock - _swing) * 10;
            float strike = local && t is >= 0 and < 1 ? 1 - Ease(t) : 0;
            SoulTools(c, at, strike, scale, alpha);
        }
        if (_beat == Beat.Dress && _progress >= .41f)
            Smoke(Mid + Seat(_student, _class.Length), (_progress - .41f) / .59f);
        if (_beat is Beat.Demo or Beat.Carve or Beat.Wait) Clock();
        if (_beat is Beat.Inspect or Beat.Speak or Beat.React && _score < 1000) ShowErrors();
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

    private static void Beret(Node2D c)
    {
        c.DrawSetTransform(-Y * 10, -.16f);
        var dark = Ink;
        var felt = Colors.White;
        var fold = new Color("bcc3d7");
        Box(c, new(-2, -6), 32, 13, dark);
        Box(c, new(-5, -8), 34, 8, dark);
        Box(c, new(-3, -13), 22, 6, dark);
        Box(c, new(-3, -16), 6, 6, dark);
        Box(c, new(-3, -16), 3, 5, felt);
        Box(c, new(-3, -10), 23, 8, felt);
        Box(c, new(-4, -8), 30, 7, felt);
        Box(c, new(-1, -4), 25, 4, fold);
        Box(c, new(-12, -6), 10, 4, fold);
        Box(c, new(8, -5), 4, 4, Gold);
        c.DrawSetTransform(Vector2.Zero);
    }

    // Sample the equipped tools from the installed monster atlas. No second
    // set is drawn over the actor. Atlas coordinates follow the 0.115 rig.
    private const string AtlasPath = "res://animations/monsters/devoted_sculptor/devoted_sculptor.png";
    private readonly Texture2D? _atlas = ResourceLoader.Exists(AtlasPath) ? ResourceLoader.Load<Texture2D>(AtlasPath) : null;
    private static readonly Rect2 PickRegion = new(1426, 2, 55, 15), HeadRegion = new(1449, 67, 30, 31),
        HammerRegion = new(906, 15, 101, 62);

    private void Chisel(Node2D c, Vector2 tip, float angle, float length, float gauge, float alpha, bool through = false)
    {
        if (_atlas == null) return;
        c.DrawSetTransform(tip, angle, Vector2.One);
        var color = Fade(Colors.White, alpha);
        if (through)
        {
            // The point exits below the SOUL. Its opaque centre occludes
            // the middle of the shaft, leaving the striking end above it.
            c.DrawTextureRectRegion(_atlas, new Rect2(0, -gauge / 2, 17, gauge), new Rect2(1426, 2, 16, 15), color);
            c.DrawCircle(new Vector2(30, 0), 5, Fade(Ink, alpha));
            c.DrawTextureRectRegion(_atlas, new Rect2(30, -gauge / 2, length - 30, gauge), new Rect2(1454, 2, 27, 15), color);
        }
        else c.DrawTextureRectRegion(_atlas, new Rect2(0, -gauge / 2, length, gauge), PickRegion, color);
        c.DrawTextureRectRegion(_atlas, new Rect2(length - gauge * .7f, -gauge, gauge * 1.85f, gauge * 2), HeadRegion, color);
        c.DrawSetTransform(Vector2.Zero);
    }

    private void Pin(Node2D c, Vector2 at, float alpha)
    {
        // Only the first impact transfers the pin. The shaft continues below
        // the point of the heart and stays embedded through the follow-ups.
        Chisel(c, at + new Vector2(-6, 29), -1.34f, 58, 8, alpha, through: true);
    }

    private void SoulTools(Node2D c, Vector2 at, float strike, float scale, float alpha)
    {
        if (_atlas == null) return;
        // The left hand tips the chisel inward as the right hammer lands.
        var tip = at + new Vector2(-14 - 7 * strike, 14 - 5 * strike) * scale;
        var angle = Mathf.Lerp(-1.98f, -1.32f, strike);
        Chisel(c, tip, angle, 27 * scale, 7 * scale, alpha);

        // Anchor the striking face to the ferrule on the chip frame. The
        // hammer rebounds above the SOUL and settles on its right.
        var contact = tip + Vector2.FromAngle(angle) * (32 * scale);
        var rest = at + new Vector2(21, -14) * scale;
        var face = rest.Lerp(contact, strike) - Y * (52 * strike * (1 - strike) * scale);
        var turn = Mathf.Lerp(1.6f, .62f, strike);
        var pivot = face - new Vector2(-23, 5).Rotated(turn) * scale;
        c.DrawSetTransform(pivot, turn, Vector2.One * scale);
        c.DrawTextureRectRegion(_atlas, new Rect2(-31, -15, 38, 23), HammerRegion, Fade(Colors.White, alpha));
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

    private void ShowErrors()
    {
        var at = Mid + Y * 288;
        var fault = _verdict.Structure;
        bool penalized = fault != SculptureRules.Fault.None;
        Box(_front, at, penalized ? 690 : 370, 50, Ink);
        var first = at - X * (penalized ? 248 : 87);
        Text(_front, first, $"{Ui("missed")} {_verdict.Missed}", 24, Red, 164);
        Text(_front, first + X * 174, $"{Ui("excess")} {_verdict.Excess}", 24, new Color("f4aada"), 164);
        if (penalized)
        {
            string reason = Ui(fault == SculptureRules.Fault.Body ? "body" : "opening");
            Text(_front, at + X * 175, reason + " ×0.7", 24, Gold, 308);
        }
    }

    private void DrawSubmitRing(Vector2 soul)
    {
        // Keep the ring off the upper rail and clear of the beret.
        var at = new Vector2(soul.X - 40, Mathf.Max(21, soul.Y)).Round();
        _front.DrawCircle(at, 20, Ink);
        _front.DrawArc(at, 14, 0, Mathf.Tau, 56, new Color("625844"), 5, true);
        if (_submission.Progress > 0)
            _front.DrawArc(at, 14, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * _submission.Progress,
                56, Gold, 5, true);
    }

    private void Clock()
    {
        var c = _front;
        var at = Mid + new Vector2(Gap * .5f, -309);
        var remain = _beat == Beat.Demo ? _rules.Seconds : Mathf.Max(0, _rules.Seconds - (_clock - _carveStart));
        var tint = remain <= 5 ? Red : Cream;
        Box(c, at, 414, 68, Ink);
        Box(c, at + Y * 28, 396, 6, Pewter.Darkened(.45f));
        var width = 396 * remain / _rules.Seconds;
        Box(c, at + new Vector2((width - 396) / 2, 28), width, 6, tint);
        Text(c, at - new Vector2(105, 4), Ui($"tier{_tier}"), 25, Gold, 155);
        int sec = Mathf.CeilToInt(remain);
        Text(c, at + new Vector2(75, -4), $"{sec / 60:00}:{sec % 60:00}", 39, tint, 184);
        if (_beat == Beat.Demo) return;
        var prompt = _beat == Beat.Wait ? Ui("wait") : _hint;
        float panel = _beat == Beat.Carve ? 680 : 350;
        var below = Mid + new Vector2(Gap * .5f, 288);
        Box(c, below, panel, 52, Ink);
        Text(c, below, prompt, 27, Cream, panel - 32);
    }

    // The supplied GIF has 8 blank lead frames and 17 blank tail frames.
    // The sheet stores the 14 visible frames at the original 60 ms cadence.
    private const string BurstPath = "res://BBT_STR/images/danmaku/vfx/sculpture_burst.png";
    private readonly Texture2D? _burst = ResourceLoader.Load<Texture2D>(BurstPath);

    private void Firework()
    {
        var c = _front;
        int frame = Mathf.FloorToInt(_elapsed / .06f);
        if (frame < 14 && _burst != null)
        {
            var source = new Rect2(frame % 4 * 640, frame / 4 * 640, 640, 640);
            const float size = 810;
            c.DrawTextureRectRegion(_burst, new Rect2(Stone - new Vector2(.5f, .56f) * size,
                Vector2.One * size), source);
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
