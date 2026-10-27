using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// id=62 假拼刀的魂特写。黄魂蓄力那套读法：压暗之后，魂上套一圈可读的小框、
/// 两层黄心残影跟着尖头转，橙魂本身放大到能看清 180°。
/// 不调用建筑师 CG，也不复用横冲直撞的橙魂变身演出。Z 提示由招式自己挂，这里不拦截按键。
/// </summary>
internal sealed class DanmakuCrySoulCloseup
{
    internal const float HeartPx = 168f;

    internal const float FrameHalf = 118f;

    private const float Outer = FrameHalf * 2f;

    private const float Border = 8f;

    private static readonly Color FrameGreen = new(0.52f, 1f, 0.14f, 1f);

    private static readonly Color Plate = new(0f, 0f, 0f, 0.82f);

    private static readonly Color RingYellow = new(1f, 0.92f, 0.2f, 0.55f);

    private readonly Node2D _root;

    private readonly TextureRect? _heart;

    private readonly TextureRect? _ringA;

    private readonly TextureRect? _ringB;

    private DanmakuCrySoulCloseup(Node2D root, TextureRect? heart, TextureRect? ringA, TextureRect? ringB)
    {
        _root = root;
        _heart = heart;
        _ringA = ringA;
        _ringB = ringB;
    }

    internal static DanmakuCrySoulCloseup Create(Node parent, int zIndex)
    {
        var root = new Node2D
        {
            Name = "CrySoulCloseup",
            TopLevel = true,
            ZAsRelative = false,
            ZIndex = zIndex,
            Visible = false,
        };
        parent.AddChildSafely(root);

        var inner = Outer - Border * 2f;
        root.AddChild(new ColorRect
        {
            Name = "Plate",
            Position = new Vector2(-inner * 0.5f, -inner * 0.5f),
            Size = new Vector2(inner, inner),
            Color = Plate,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 0,
        });
        AddEdge(root, "Top", new Vector2(-FrameHalf, -FrameHalf), new Vector2(Outer, Border));
        AddEdge(root, "Bottom", new Vector2(-FrameHalf, FrameHalf - Border), new Vector2(Outer, Border));
        AddEdge(root, "Left", new Vector2(-FrameHalf, -FrameHalf), new Vector2(Border, Outer));
        AddEdge(root, "Right", new Vector2(FrameHalf - Border, -FrameHalf), new Vector2(Border, Outer));

        var yellow = DanmakuYellowSoulAssets.HeartFrame(0);
        var orange = DanmakuOrangeSoulAssets.HeartWhite(0);
        var ringTex = yellow ?? orange;
        var ringA = ringTex == null ? null : HeartRect(root, ringTex, "RingA", 1, RingYellow);
        var ringB = ringTex == null ? null : HeartRect(root, ringTex, "RingB", 2, RingYellow);
        var heart = orange == null ? null : HeartRect(root, orange, "Heart", 3, DanmakuOrangeSoulAssets.GmOrange);
        return new DanmakuCrySoulCloseup(root, heart, ringA, ringB);
    }

    /// <summary>跟魂的全局中心走。尖头角度和橙魂贴图同一套：0 朝右，π 朝左。</summary>
    internal void Tick(Vector2 globalCenter, float facingRadians, float weight, float time)
    {
        if (!GodotObject.IsInstanceValid(_root))
            return;

        weight = Mathf.Clamp(weight, 0f, 1f);
        _root.Visible = weight > 0.02f;
        if (!_root.Visible)
            return;

        _root.GlobalPosition = globalCenter;
        _root.Scale = Vector2.One * Mathf.Lerp(0.76f, 1f, weight);
        _root.Modulate = Colors.White with { A = weight };

        Face(_heart, facingRadians);
        Face(_ringA, facingRadians);
        Face(_ringB, facingRadians);

        var pulseA = 1.08f + 0.14f * Mathf.Abs(Mathf.Sin(time * 3.1f));
        var pulseB = 1.32f + 0.18f * Mathf.Abs(Mathf.Sin(time * 2.2f + 0.6f));
        if (_ringA != null)
        {
            _ringA.Scale = Vector2.One * pulseA;
            _ringA.Modulate = RingYellow with { A = 0.42f * weight };
        }

        if (_ringB != null)
        {
            _ringB.Scale = Vector2.One * pulseB;
            _ringB.Modulate = RingYellow with { A = 0.28f * weight };
        }
    }

    internal void Free()
    {
        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
    }

    private static void Face(TextureRect? rect, float facingRadians)
    {
        if (rect == null || !GodotObject.IsInstanceValid(rect))
            return;

        rect.Rotation = facingRadians;
    }

    private static TextureRect HeartRect(Node parent, Texture2D texture, string name, int z, Color modulate)
    {
        var rect = new TextureRect
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Size = new Vector2(HeartPx, HeartPx),
            Position = new Vector2(-HeartPx * 0.5f, -HeartPx * 0.5f),
            PivotOffset = new Vector2(HeartPx * 0.5f, HeartPx * 0.5f),
            Modulate = modulate,
            ZIndex = z,
        };
        parent.AddChild(rect);
        return rect;
    }

    private static void AddEdge(Node parent, string name, Vector2 position, Vector2 size)
    {
        parent.AddChild(new ColorRect
        {
            Name = name,
            Position = position,
            Size = size,
            Color = FrameGreen,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 1,
        });
    }
}
