using Godot;

namespace BBT_STR.Combat;

internal sealed partial class DanmakuTpBar
{
    private Node2D _fracture = null!;
    private float _limit = 1, _fractureAge, _oldFill;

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
        if (Mathf.IsEqualApprox(next, _limit)) return;
        _oldFill = _edgeFraction;
        _fractureAge = animate && next < _limit ? 0f : 1f;
        _limit = next;
        _edgeFraction = Math.Min(_edgeFraction, next);
        _stableFraction = Math.Min(_stableFraction, next);
        if (!GodotObject.IsInstanceValid(_fracture)) return;
        _fracture.Visible = next < 1;
        _fracture.QueueRedraw();
    }

    private void TickBreak(float dt)
    {
        if (_limit >= 1 || _fractureAge >= 1 || !Node.IsVisibleInTree() || DanmakuArenaHost.IsOverlayBlocking()) return;
        _fractureAge = Math.Min(1, _fractureAge + dt);
        _fracture.QueueRedraw();
    }

    private void DrawBreak()
    {
        if (_limit >= 1) return;
        var y = (1 - _limit) * BarSize.Y;
        var origin = _barOrigin;
        Vector2[] edge = [new(2, 1), new(6, -2), new(9, 1), new(14, -4), new(16, 0), new(20, -2), new(23, 1)];
        for (int i = 0; i < edge.Length; i++) edge[i] += origin + Vector2.Down * y;
        var age = _fractureAge;
        var flare = 1 - Mathf.SmoothStep(0, .66f, age);
        _fracture.DrawPolyline(edge, new Color("240f18"), 3.2f);
        _fracture.DrawPolyline(edge, new Color("e54d51").Lerp(Colors.White, flare), 1.25f);
        if (age >= 1) return;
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
        var point = origin + new Vector2(13, y);
        _fracture.DrawLine(point + Vector2.Left * flare * 21, point + Vector2.Right * flare * 36, new Color(1, .64f, .29f, flare), 1.5f);
        _fracture.DrawLine(point, point - Vector2.Down * flare * 26, new Color(1, 1, .76f, flare), 1.8f);
    }
}
