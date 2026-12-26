using Godot;

namespace BBT_STR.Combat;

internal sealed partial class DanmakuTpBar
{
    private Node2D _fracture = null!;
    private const float BreakDuration = 1.65f;
    private float _limit = 1, _fractureAge, _oldFill, _observedFill;
    private static readonly Color BreakInk = new("210f18"), BreakRed = new("ff555c"),
        BreakPaper = new("fff1d2"), DropShade = new("a33714"), DropLight = new("ffda66");
    private readonly Vector2[] _breakEdge = new Vector2[7];
    private readonly Vector2[] _flow = new Vector2[17];
    private Texture2D?[]? _capLabel;

    private void AttachBreak()
    {
        _fracture = new Node2D { Name = "SplitTip", Visible = false };
        _visualRoot.AddChild(_fracture);
        _fracture.Draw += DrawBreak;
        RefreshLimit(false);
    }

    private void RefreshLimit(bool animate)
    {
        float next = DanmakuTensionPoints.LimitFraction;
        // Changed is synchronous. Remember the local value before clamping,
        // even if the two animated fill layers have not caught up with it.
        float before = _observedFill;
        _observedFill = DanmakuTensionPoints.FillFraction;
        if (Mathf.IsEqualApprox(next, _limit)) return;
        _oldFill = before;
        _fractureAge = animate && next < _limit ? 0f : BreakDuration;
        _limit = next;
        _edgeFraction = Math.Min(_edgeFraction, next);
        _stableFraction = Math.Min(_stableFraction, next);
        if (!GodotObject.IsInstanceValid(_fracture)) return;
        _fracture.Visible = next < 1;
        if (next < 1)
        {
            const int cap = DanmakuTensionPoints.MindRotLimit;
            _capLabel ??= [
                TryLoadTexture(DanmakuTpBarAssets.MaxLetterM), TryLoadTexture(DanmakuTpBarAssets.MaxLetterA),
                TryLoadTexture(DanmakuTpBarAssets.MaxLetterX), TryLoadTexture(DanmakuTpBarAssets.DigitPath(cap / 10)),
                TryLoadTexture(DanmakuTpBarAssets.DigitPath(cap % 10)), TryLoadTexture(DanmakuTpBarAssets.PercentSign)
            ];
        }
        _fracture.QueueRedraw();
    }

    private void TickBreak(float dt)
    {
        if (_limit >= 1 || _fractureAge >= BreakDuration || !Node.IsVisibleInTree() ||
            Node.GetTree().Paused || Patterns.KnowledgeStage.Paused) return;
        _fractureAge = Math.Min(BreakDuration, _fractureAge + dt);
        _fracture.QueueRedraw();
    }

    private void DrawBreak()
    {
        if (_limit >= 1) return;
        var y = (1 - _limit) * BarSize.Y;
        var lip = _barOrigin + Vector2.Down * y;
        var age = _fractureAge;
        var flare = 1 - Mathf.SmoothStep(0, .66f, age);
        DrawLostCapacity(lip, age);
        ReadOnlySpan<Vector2> notch = [new(1, 1), new(6, -2), new(9, 1), new(14, -4), new(16, 0), new(20, -2), new(24, 1)];
        for (int i = 0; i < notch.Length; i++) _breakEdge[i] = lip + notch[i];
        _fracture.DrawPolyline(_breakEdge, BreakInk, 5);
        _fracture.DrawPolyline(_breakEdge, BreakRed.Lerp(Colors.White, flare), 2.2f);
        if (age < 1) DrawShards(lip, age, flare);
        if (_oldFill > _limit && age < BreakDuration)
            DrawOverflow(lip, age, Mathf.Clamp((_oldFill - _limit) / (1 - _limit), 0, 1));
        DrawCapacityLabel(lip, age);
    }

    private void DrawLostCapacity(Vector2 lip, float age)
    {
        var start = _barOrigin + new Vector2(22, BarOpaqueTop - 1);
        var shoulder = _barOrigin + new Vector2(3, 23);
        var bottom = lip + new Vector2(3, 0);
        var right = lip + new Vector2(22, 0);
        Vector2[] shell = [bottom, shoulder, start, right];
        _fracture.DrawColoredPolygon(shell, new Color("36121f", .91f));
        // The stripes stop at the old bevel. Keep the broken-off section
        // recognisable after the flash has faded and on an empty meter.
        var fall = Mathf.SmoothStep(0, .26f, age);
        for (int i = 0; i < 4; i++)
        {
            float run = 21 - i * 5;
            var from = bottom + Vector2.Right * Math.Max(0, 19 - run);
            from.Y -= Math.Max(0, run - 19);
            _fracture.DrawLine(from, right + Vector2.Up * run, new Color("b24651"), 1.7f);
        }
        _fracture.DrawPolyline(shell, new Color("893647"), 1.4f);
        if (fall < 1)
        {
            var point = start.Lerp(right, fall);
            _fracture.DrawLine(point + Vector2.Left * (19 * fall), point, BreakPaper, 2.4f);
        }
    }

    private void DrawCapacityLabel(Vector2 lip, float age)
    {
        if (_capLabel == null) return;
        float on = Mathf.SmoothStep(.07f, .29f, age);
        if (on <= .01f) return;
        var basePoint = lip + new Vector2(30, -11 - 12 * (1 - on));
        var accent = BreakRed.Lerp(BreakPaper, 1 - Mathf.SmoothStep(.24f, .78f, age));
        Vector2[] bracket = [lip + new Vector2(20, -3), basePoint, basePoint + Vector2.Right * 53];
        _fracture.DrawPolyline(bracket, new Color(BreakInk, on), 3.5f);
        _fracture.DrawPolyline(bracket, new Color(accent, on), 1.5f);
        _fracture.DrawRect(new Rect2(basePoint + Vector2.Up * 14, new Vector2(53, 13)), new Color(BreakInk, .94f * on));
        var at = basePoint + new Vector2(3, -12);
        for (int i = 0; i < _capLabel.Length; i++)
        {
            // Half the source size on the double-size TP canvas preserves the original pixel grid.
            float w = i == 0 || i == 5 ? 7 : 6;
            if (_capLabel[i] is { } tex)
                _fracture.DrawTextureRect(tex, new Rect2(at, new Vector2(w, 9)), false,
                    new Color(i < 3 ? accent : BreakPaper, on));
            at.X += w + (i == 2 ? 4 : 1);
        }
    }

    private void DrawShards(Vector2 lip, float age, float flare)
    {
        var origin = _barOrigin;
        for (int i = 0; i < 30; i++)
        {
            var a = Patterns.KnowledgeStage.Hash(i, 27);
            var b = Patterns.KnowledgeStage.Hash(i, 33);
            var offset = new Vector2((i % 5) * 5, (i / 5) * 5);
            var time = Mathf.Clamp((age - .055f * b) * 1.23f, 0, 1);
            if (time >= 1) continue;
            var center = origin + offset + Vector2.One * 2.5f;
            var p = center + new Vector2(102 * a - 27, -43 - b * 81) * time + Vector2.Down * (time * time * 145);
            var color = new Color(1, 1, 1, 1 - time * time);
            var texture = offset.Y + 2 >= (1 - _oldFill) * BarSize.Y ? _stableFillSprite.Texture : _emptyBarSprite.Texture;
            _fracture.DrawSetTransform(p, (a - .4f) * time * 9, Vector2.One * (1 - time * .51f));
            if (texture != null)
                _fracture.DrawTextureRectRegion(texture, new Rect2(-2.5f, -2.5f, 5, 5), new Rect2(offset, Vector2.One * 5), color);
            if (i % 3 == 0)
                _fracture.DrawPolyline([new(-2, 2), new(-2, -2), new(2, -2)],
                    new Color(1, .56f, .43f, 1 - time), 1.35f);
            _fracture.DrawSetTransform(Vector2.Zero);
            if (i % 2 == 0) _fracture.DrawLine(p, p + new Vector2(-4 * a, 2 * b), new Color(1, .70f, .42f, flare), 1.1f);
        }
        var point = lip + new Vector2(13, 0);
        _fracture.DrawLine(point + Vector2.Left * flare * 21, point + Vector2.Right * flare * 36, new Color(1, .64f, .29f, flare), 1.5f);
        _fracture.DrawLine(point, point - Vector2.Down * flare * 26, new Color(1, 1, .76f, flare), 1.8f);
    }

    private void DrawOverflow(Vector2 lip, float age, float volume)
    {
        float size = MathF.Sqrt(volume);
        float spread = Mathf.SmoothStep(.025f, .24f, age);
        float drain = Mathf.SmoothStep(.30f, .93f, age);
        var source = lip + new Vector2(15, -.5f);
        var rim = lip + new Vector2(25 + 4 * size, -2);
        float radius = 1.1f + 3.8f * size;
        var level = (_oldFill - _limit) * BarSize.Y * (1 - spread);
        if (level > .25f && _stableFillSprite.Texture is { } orange)
        {
            var crop = new Rect2(lip - _barOrigin - Vector2.Down * level, new Vector2(BarSize.X, level));
            _fracture.DrawTextureRectRegion(orange, new Rect2(_barOrigin + crop.Position, crop.Size), crop);
        }
        if (spread > .001f && drain < 1)
        {
            // Orange TP flows across the lip and rolls down the right edge.
            // As the stream thins it pinches off into the first falling drop.
            var reach = (9 + 32 * size) * Mathf.SmoothStep(.10f, .58f, age);
            var tip = rim + new Vector2(-1.5f * spread, reach);
            var end = rim.Lerp(tip,spread);
            var width = radius * spread * (1 - drain);
            if (width > .09f)
            {
                var bend = rim + new Vector2(1.4f, -2.2f);
                for (int i = 0; i < _flow.Length; i++)
                    _flow[i] = source.BezierInterpolate(rim, bend, end, spread * i / (_flow.Length - 1));
                _fracture.DrawPolyline(_flow, BreakInk, width * 2.4f, true);
                _fracture.DrawPolyline(_flow, StableFillSample, width * 1.8f, true);
                _fracture.DrawPolyline(_flow, DropLight, width * .56f, true);
                Drop(end, width * 1.05f, 1);
            }
        }
        int count = 1 + Mathf.RoundToInt(volume * 8);
        for (int i = 0; i < count; i++)
        {
            float seed = Patterns.KnowledgeStage.Hash(i, 55);
            float u = age - (i == 0 ? .50f : .08f + .052f * i + .035f * seed);
            if (u < 0 || u >= 1.05f) continue;
            float time = u / 1.05f;
            float kick = i == 0 ? 0 : (1 - seed) * size;
            var p = rim + new Vector2(-1.5f + u * (7 + 56 * kick), (i == 0 ? 9 + 32 * size : 1) + u * (232 * u - 42 * kick));
            float r = radius * (i == 0 ? .85f : .32f + .4f * seed) * Mathf.SmoothStep(0, .085f, u);
            float fade = 1 - Mathf.SmoothStep(.67f, 1, time);
            Drop(p, r, fade);
            if (i % 2 == 0 && u > .25f)
                Drop(p + new Vector2(3 + 17 * (u - .25f), -6 - 31 * (u - .25f)), r * .43f, fade);
        }
    }

    private void Drop(Vector2 p, float r, float alpha)
    {
        if (alpha < .01f || r < .4f) return;
        var top = p - Vector2.Down * r * 1.94f;
        _fracture.DrawColoredPolygon([top, p + Vector2.Right * r, p + Vector2.Down * r, p - Vector2.Right * r],
            new Color(StableFillSample, alpha));
        _fracture.DrawCircle(p, r + .6f, new Color(DropShade, alpha));
        _fracture.DrawCircle(p - Vector2.Down * .28f, r, new Color(StableFillSample, alpha));
        _fracture.DrawCircle(p - new Vector2(.27f, .61f) * r, r * .41f, new Color(DropLight, alpha));
    }
}
