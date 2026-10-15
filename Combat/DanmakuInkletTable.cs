using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>两只墨宝时的台球桌：绿呢、八个袋，以及三点共线的虚线瞄准。</summary>
internal sealed class DanmakuInkletTable : IDisposable
{
    private const float PadPx = 120f;

    private readonly Control _root;

    private readonly Node2D _aim;

    private readonly List<Line2D> _dashes = [];

    private readonly List<TextureRect> _dots = [];

    private int _dashCount;

    private int _dotCount;

    private readonly float _ballRadius;

    private bool _disposed;

    internal DanmakuInkletTable(DanmakuBulletField field, Rect2 bounds, float ballRadius)
    {
        _ballRadius = ballRadius;
        _root = new Control
        {
            Name = "InkletTable",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(-PadPx, -PadPx),
            Size = bounds.Size + new Vector2(PadPx * 2f, PadPx * 2f),
            ZIndex = -1,
        };
        field.Node.AddChildSafely(_root);
        _root.AddChildSafely(new ColorRect
        {
            Name = "Felt",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(PadPx, PadPx),
            Size = bounds.Size,
            Color = new Color(0.035f, 0.16f, 0.09f, 1f),
            ZIndex = -2,
        });

        var pockets = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(bounds.Size.X, 0f),
            new Vector2(0f, bounds.Size.Y),
            new Vector2(bounds.Size.X, bounds.Size.Y),
            new Vector2(bounds.Size.X * 0.5f, 0f),
            new Vector2(bounds.Size.X * 0.5f, bounds.Size.Y),
            new Vector2(0f, bounds.Size.Y * 0.5f),
            new Vector2(bounds.Size.X, bounds.Size.Y * 0.5f),
        };
        DanmakuInkletBallBullet.Pockets = pockets;
        foreach (var pocket in pockets)
            AddPocket(pocket);

        _aim = new Node2D
        {
            Name = "InkletAim",
            ZAsRelative = false,
            ZIndex = 40,
        };
        _root.AddChildSafely(_aim);
    }

    internal void SetAim(Vector2? striker, Vector2? cue, Vector2? soul)
    {
        _dashCount = 0;
        _dotCount = 0;
        if (striker is not { } from || cue is not { } mid || soul is not { } to)
        {
            HideUnused();
            return;
        }

        var span = to - from;
        if (span.LengthSquared() < 4f)
        {
            HideUnused();
            return;
        }

        var end = to + span.Normalized() * 28f;
        AddDashed(ToLocal(from), ToLocal(end));
        AddDot(ToLocal(from));
        AddDot(ToLocal(mid));
        AddDot(ToLocal(to));
        HideUnused();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        DanmakuInkletBallBullet.Pockets = [];
        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
    }

    private void AddPocket(Vector2 fieldPoint)
    {
        var diameter = Mathf.Max(28f, _ballRadius * 3.3f);
        var center = ToLocal(fieldPoint);
        _root.AddChildSafely(MakeCircle(center, diameter + 8f, new Color(0.55f, 0.42f, 0.22f, 1f), 2));
        _root.AddChildSafely(MakeCircle(center, diameter, new Color(0.01f, 0.01f, 0.012f, 1f), 3));
    }

    private static TextureRect MakeCircle(Vector2 center, float diameter, Color color, int z)
    {
        var size = new Vector2(diameter, diameter);
        return new TextureRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = DanmakuInkletBallBullet.CircleTexture(),
            Modulate = color,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = size,
            Position = center - size * 0.5f,
            ZIndex = z,
        };
    }

    private void AddDashed(Vector2 from, Vector2 to)
    {
        var span = to - from;
        var length = span.Length();
        if (length < 1f)
            return;

        var direction = span / length;
        const float dash = 10f;
        const float gap = 7f;
        for (var traveled = 0f; traveled < length; traveled += dash + gap)
        {
            var start = from + direction * traveled;
            var finish = from + direction * Mathf.Min(traveled + dash, length);
            var line = NextDash();
            line.ClearPoints();
            line.AddPoint(start);
            line.AddPoint(finish);
            line.Visible = true;
        }
    }

    private void AddDot(Vector2 center)
    {
        var dot = NextDot();
        var size = new Vector2(8f, 8f);
        dot.Position = center - size * 0.5f;
        dot.Visible = true;
    }

    private Line2D NextDash()
    {
        if (_dashCount < _dashes.Count)
            return _dashes[_dashCount++];

        var line = new Line2D
        {
            Width = 2.5f,
            DefaultColor = new Color(1f, 1f, 1f, 0.92f),
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
        };
        _aim.AddChildSafely(line);
        _dashes.Add(line);
        _dashCount++;
        return line;
    }

    private TextureRect NextDot()
    {
        if (_dotCount < _dots.Count)
            return _dots[_dotCount++];

        var dot = new TextureRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = DanmakuInkletBallBullet.CircleTexture(),
            Modulate = Colors.White,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = new Vector2(8f, 8f),
        };
        _aim.AddChildSafely(dot);
        _dots.Add(dot);
        _dotCount++;
        return dot;
    }

    private void HideUnused()
    {
        for (var i = _dashCount; i < _dashes.Count; i++)
            _dashes[i].Visible = false;
        for (var i = _dotCount; i < _dots.Count; i++)
            _dots[i].Visible = false;
    }

    private static Vector2 ToLocal(Vector2 fieldPoint) => fieldPoint + new Vector2(PadPx, PadPx);
}
