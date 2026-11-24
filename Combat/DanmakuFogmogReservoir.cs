using Godot;

namespace BBT_STR.Combat;

/// <summary>小框内的激光蓄液，仅绘制；由外层 Control 裁剪，不参与伤害和擦弹。</summary>
internal sealed class DanmakuFogmogReservoir
{
    // 只组合原生节点，不依赖发布 PCK 中的 C# 脚本映射或 _Draw 回调。
    internal Node2D Node { get; } = new() { Name = "FogmogReservoir" };
    private readonly Polygon2D _fill = new() { Color = new Color(0.02f, 0.78f, 0.12f, 1f) };
    private readonly Line2D _surface = new() { DefaultColor = new Color(0.65f, 1f, 0.4f, 0.95f), Width = 2f, Antialiased = true };
    private readonly Polygon2D[] _bubbles = new Polygon2D[9];

    internal DanmakuFogmogReservoir()
    {
        Node.AddChild(_fill);
        Node.AddChild(_surface);
        for (var i = 0; i < _bubbles.Length; i++)
        {
            var points = new Vector2[10];
            for (var j = 0; j < points.Length; j++)
                points[j] = Vector2.Right.Rotated(j * Mathf.Tau / points.Length) * (1.2f + i % 3 * 0.5f);
            _bubbles[i] = new Polygon2D { Polygon = points, Color = new Color(0.6f, 1f, 0.5f, 0.55f) };
            Node.AddChild(_bubbles[i]);
        }
        Node.Visible = false;
    }

    internal void Present(Vector2 size, float amount, float time)
    {
        amount = Mathf.Clamp(amount, 0f, 1f);
        Node.Visible = amount > 0f;
        if (!Node.Visible) return;
        var surface = size.Y * (1f - amount);
        var points = new Vector2[27];
        for (var i = 0; i <= 24; i++)
        {
            var x = size.X * i / 24f;
            var wave = Mathf.Sin(i * 0.55f + time * 9f) * 2f
                       + Mathf.Sin(i * 0.9f - time * 13f);
            // 波峰必须在框底之上，避免浅液时轮廓自交。
            points[i] = new Vector2(x, Mathf.Min(size.Y - 0.1f,
                surface + wave - (amount >= 0.999f ? 4f : 0f)));
        }
        points[25] = size;
        points[26] = new Vector2(0f, size.Y);
        _fill.Polygon = points;
        _surface.Points = points[..25];
        for (var i = 0; i < 9; i++)
        {
            var x = size.X * (0.1f + i * 0.099f) + Mathf.Sin(time * 3f + i) * 2f;
            var y = size.Y - Mathf.PosMod(time * (14f + i * 2f) + i * 17f, Mathf.Max(1f, size.Y));
            _bubbles[i].Position = new Vector2(x, y);
            _bubbles[i].Visible = y > surface + 5f;
        }
    }
}
