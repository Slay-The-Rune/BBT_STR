using Godot;

namespace BBT_STR.Combat;

// 所有坐标以魂心为原点。残滴、细丝和盾沿共享同一条运动轨迹。
internal sealed class DanmakuFogmogShieldBirth
{
    internal Node2D Node { get; } = new() { Name = "FogmogShieldBirth", ZIndex = 12 };
    private readonly Line2D _liquid = new()
    {
        DefaultColor = new Color("72f667"), BeginCapMode = Line2D.LineCapMode.Round,
        EndCapMode = Line2D.LineCapMode.Round, Antialiased = true,
    };
    private readonly Line2D _thread = new() { DefaultColor = new Color("93ff85"), Antialiased = true };
    private readonly Line2D _highlight = new() { Width = 1.8f, DefaultColor = new Color("daffc8"),
        BeginCapMode = Line2D.LineCapMode.Round, EndCapMode = Line2D.LineCapMode.Round, Visible = false };
    private readonly Sprite2D _shield;
    private readonly Sprite2D _spore;
    private readonly Line2D _glint = new() { Width = 2f, DefaultColor = Colors.White, Visible = false };
    private readonly float _orbit;
    private readonly Vector2 _shieldScale;
    internal static readonly Vector2 Incoming = new Vector2(1f, -1f).Normalized();

    internal DanmakuFogmogShieldBirth(Texture2D? shield, Texture2D? spore, float orbit, Vector2 shieldScale)
    {
        _orbit = orbit;
        _shieldScale = shieldScale;
        _shield = new Sprite2D { Texture = shield, Offset = new Vector2(-23f, 0.5f),
            Visible = false, Scale = shieldScale, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        _spore = new Sprite2D { Texture = spore, Visible = false,
            Scale = Vector2.One * (19f / Mathf.Max(1, spore?.GetWidth() ?? 19)) };
        Node.AddChild(_thread);
        Node.AddChild(_liquid);
        Node.AddChild(_shield);
        Node.AddChild(_spore);
        Node.AddChild(_glint);
        Node.AddChild(_highlight);
        _thread.Visible = _liquid.Visible = false;
    }

    internal void Form(float t, float heartTop)
    {
        var bud = new Vector2(0f, heartTop - 3f);
        var open = Mathf.SmoothStep(0f, 1f, t);
        var center = bud.Lerp(Vector2.Up * _orbit, open);
        var halfSpan = Mathf.Lerp(0.7f, 31f * _shieldScale.Y, open);
        // 横置后，正式盾图的直边位于原图 x=62..63，左端折钩向魂心收回。
        // 让液体在同一条像素边上凝固，叠化期间也只有一条盾沿。
        var rail = center + Vector2.Up * (7.5f * _shieldScale.X * open);
        var left = rail + Vector2.Left * halfSpan;
        _liquid.Visible = true;
        _liquid.Width = Mathf.Lerp(11f, 3f, open);
        _liquid.Points = [left + new Vector2(10f * _shieldScale.Y, 15f * _shieldScale.X) * open,
            left, rail + Vector2.Right * halfSpan];
        _liquid.DefaultColor = new Color("72f667").Lerp(new Color("5ac7d9"), open);
        _highlight.Visible = t < 0.58f;
        _highlight.Points = [center + new Vector2(-2.6f, -1.5f), center + new Vector2(-0.5f, -3f)];
        _highlight.Modulate = Colors.White with { A = 0.9f * Mathf.Max(0f, 1f - t / 0.58f) };
        _thread.Visible = t < 0.96f;
        _thread.Width = Mathf.Lerp(3.2f, 0.7f, open);
        _thread.Points = [new Vector2(0f, heartTop + 4f), bud.Lerp(rail, 0.45f) + Vector2.Right * (2f * open), rail];
        var solid = Mathf.Clamp((t - 0.62f) / 0.38f, 0f, 1f);
        _liquid.Modulate = Colors.White with { A = 1f - solid };
        _shield.Visible = solid > 0f;
        _shield.Position = center;
        _shield.Rotation = -Mathf.Pi / 2f;
        _shield.Scale = _shieldScale * new Vector2(1f, Mathf.Max(0.01f, open));
        _shield.Modulate = Colors.White with { A = solid };
    }

    internal void Guard(float angle, float radialOffset = 0f)
    {
        _liquid.Visible = _thread.Visible = _highlight.Visible = false;
        _shield.Visible = true;
        _shield.Scale = _shieldScale;
        _shield.Modulate = Colors.White;
        _shield.Rotation = angle;
        _shield.Position = Vector2.Right.Rotated(angle) * (_orbit + radialOffset);
    }

    internal void FlySpore(Vector2 from, Vector2 contact, float t)
    {
        // 一条连续的抛物线。出束时向右上甩出，在玩家看清成盾之后才落到盾面。
        var bend = new Vector2(122f, -126f);
        _spore.Visible = true;
        _spore.Position = from.Lerp(contact, t) + bend * (4f * t * (1f - t));
        _spore.Rotation = -3f * t;
    }

    internal void Deflect(Vector2 contact, float t)
    {
        _spore.Position = contact + new Vector2(155f * t, -100f * t + 32f * t * t);
        _spore.Rotation = -3f + 6f * t;
        _spore.Modulate = Colors.White with { A = 1f - t };
        var tangent = Incoming.Orthogonal();
        var span = tangent * (3f + 11f * Mathf.Min(1f, t * 6f));
        _glint.Visible = t < 0.23f;
        _glint.Points = [contact - span, contact + Incoming * 3f, contact + span];
        _glint.Modulate = Colors.White with { A = Mathf.Max(0f, 1f - t / 0.23f) };
    }
}
