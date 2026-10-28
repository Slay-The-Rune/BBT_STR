using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>擦弹可见反馈（grazeappear）：纯 Control 节点 + 逻辑包装。</summary>
internal sealed class DanmakuGrazeAppearVisual
{
    /// <summary>黄魂相对红魂逆时针 90° 平躺时，擦弹环同步旋转。</summary>
    private const float LyingFlatRotationDegrees = -90f;

    internal Control Node { get; }

    internal const float DimDurationSeconds = 0.35f;

    internal const float FadeOutDurationSeconds = 0.35f;

    private static readonly Color DimTint = new(0.45f, 0.45f, 0.45f, 1f);

    private readonly TextureRect? _sprite;

    private readonly Vector2 _textureSize;

    /// <summary>Matches the orange heart's interpolated draw offset. Hit testing stays on the logic node.</summary>
    private Vector2 _heartOffset;

    private bool _lyingFlat;

    /// <summary>尖头朝向。平躺时环的旋转是 -90° 加上这个角：0 朝右，π 朝左。</summary>
    private float _tipRadians;

    private bool _grazing;

    /// <summary>Cry keeps the graze frame up even between overlaps, including after the scroll sign flips.</summary>
    private bool _holdFrame;

    private bool _dimming;

    private bool _fadingOut;

    private float _dimElapsed;

    private float _fadeElapsed;

    private Color _fadeStartColor = Colors.White;

    private static readonly Color HeldFrameColor = new(1f, 1f, 1f, 0.92f);

    private DanmakuGrazeAppearVisual(Control node, TextureRect? sprite, Vector2 textureSize)
    {
        Node = node;
        _sprite = sprite;
        _textureSize = textureSize;
    }

    private bool IsNodeAlive => GodotObject.IsInstanceValid(Node);

    internal static DanmakuGrazeAppearVisual Create()
    {
        var node = new Control
        {
            Name = "GrazeAppear",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
            ZIndex = -1,
        };

        if (!ResourceLoader.Exists(DanmakuGrazeAssets.GrazeAppear))
            return new DanmakuGrazeAppearVisual(node, null, Vector2.Zero);

        var texture = GD.Load<Texture2D>(DanmakuGrazeAssets.GrazeAppear);
        var textureSize = texture.GetSize();
        node.Position = DanmakuSoul.HitboxSize * 0.5f - textureSize * 0.5f;

        var sprite = new TextureRect
        {
            Name = "Sprite",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            Size = textureSize,
            PivotOffset = textureSize * 0.5f,
        };
        node.AddChildSafely(sprite);

        return new DanmakuGrazeAppearVisual(node, sprite, textureSize);
    }

    /// <summary>黄魂平躺时为 true：grazeappear 逆时针旋转 90°。</summary>
    internal void SetLyingFlat(bool lyingFlat)
    {
        if (_lyingFlat == lyingFlat)
            return;

        _lyingFlat = lyingFlat;
        ApplyOrientation();
    }

    /// <summary>橙魂尖头。平躺环从朝右的 -90° 再转到这个角，π 时朝左，不再钉死朝右。</summary>
    internal void SetTipRadians(float radians)
    {
        if (Mathf.IsEqualApprox(_tipRadians, radians))
            return;

        _tipRadians = radians;
        ApplyOrientation();
    }

    /// <summary>
    /// Cry holds this frame while the orange heart is drawn on an interpolated offset.
    /// This node is a sibling of that heart, so it takes the same offset. The hitbox stays on the logic sample.
    /// </summary>
    internal void SetHeartOffset(Vector2 offset)
    {
        if (_heartOffset.IsEqualApprox(offset))
            return;

        _heartOffset = offset;
        ApplyFramePosition();
    }

    private void ApplyOrientation()
    {
        if (_sprite == null || !GodotObject.IsInstanceValid(_sprite))
            return;

        var degrees = Mathf.RadToDeg(_tipRadians);
        if (_lyingFlat)
            degrees += LyingFlatRotationDegrees;

        _sprite.RotationDegrees = degrees;
        // 绕中心旋转。贴图为正方形时 AABB 不随 0 / π 改变。
        _sprite.Position = Vector2.Zero;
        _sprite.PivotOffset = _textureSize * 0.5f;
        ApplyFramePosition();
    }

    private void ApplyFramePosition()
    {
        if (_textureSize.X <= 1f || !GodotObject.IsInstanceValid(Node))
            return;

        Node.Size = _textureSize;
        Node.Position = DanmakuSoul.HitboxSize * 0.5f - _textureSize * 0.5f + _heartOffset;
        Node.PivotOffset = Vector2.Zero;
        Node.Rotation = 0f;
        Node.ClipContents = false;
    }

    /// <summary>
    /// Keep the graze frame drawn on the soul. Overlap still flashes it; leaving an overlap
    /// does not hide it. Cry calls this every frame so a FakeCam sign flip cannot drop the box.
    /// </summary>
    internal void SetHoldFrame(bool hold)
    {
        _holdFrame = hold;
        if (!IsNodeAlive)
            return;

        if (hold)
        {
            PresentHeldFrame();
            return;
        }

        if (!_grazing && !_fadingOut)
        {
            Node.Visible = false;
            Node.Modulate = Colors.White;
        }
    }

    private void PresentHeldFrame()
    {
        if (!IsNodeAlive)
            return;

        Node.Visible = true;
        Node.ZIndex = 6;
        Node.ClipContents = false;
        Node.ClipChildren = CanvasItem.ClipChildrenMode.Disabled;
        if (Node.GetParent() is Control parent)
        {
            parent.ClipContents = false;
            parent.ClipChildren = CanvasItem.ClipChildrenMode.Disabled;
        }

        ApplyFramePosition();

        if (!_grazing && !_fadingOut && !_dimming)
            Node.Modulate = HeldFrameColor;

        ApplyOrientation();
    }

    internal void NotifyGrazing(bool isGrazing)
    {
        if (!IsNodeAlive)
            return;

        if (isGrazing)
        {
            if (!_grazing)
            {
                Node.Visible = true;
                _dimming = false;
                _fadingOut = false;
                _dimElapsed = 0f;
                _fadeElapsed = 0f;
                Node.Modulate = Colors.White;
            }

            _grazing = true;
            return;
        }

        if (_holdFrame)
        {
            _grazing = false;
            _fadingOut = false;
            _dimming = false;
            PresentHeldFrame();
            return;
        }

        if (_grazing && Node.Visible)
        {
            _fadeStartColor = Node.Modulate;
            _fadingOut = true;
            _dimming = false;
            _fadeElapsed = 0f;
        }

        _grazing = false;
    }

    internal void NotifyFirstGrazeReward()
    {
        if (!IsNodeAlive || !_grazing)
            return;

        Node.Visible = true;
        _fadingOut = false;
        Node.Modulate = Colors.White;
        _dimming = true;
        _dimElapsed = 0f;
    }

    internal void TickFade(double delta)
    {
        if (!IsNodeAlive)
            return;

        if (!Node.Visible)
            return;

        if (_fadingOut)
        {
            _fadeElapsed += (float)delta;
            var t = Mathf.Clamp(_fadeElapsed / FadeOutDurationSeconds, 0f, 1f);
            Node.Modulate = _fadeStartColor.Lerp(DimTint with { A = 0f }, t);

            if (t >= 1f)
            {
                _fadingOut = false;
                if (_holdFrame)
                {
                    PresentHeldFrame();
                    return;
                }

                Node.Visible = false;
                Node.Modulate = Colors.White;
            }

            return;
        }

        if (!_dimming)
            return;

        _dimElapsed += (float)delta;
        var dimT = Mathf.Clamp(_dimElapsed / DimDurationSeconds, 0f, 1f);
        Node.Modulate = Colors.White.Lerp(DimTint, dimT);

        if (dimT >= 1f)
        {
            _dimming = false;
            Node.Modulate = DimTint;
        }
    }

    internal void Reset()
    {
        _grazing = false;
        _holdFrame = false;
        _dimming = false;
        _fadingOut = false;
        _dimElapsed = 0f;
        _fadeElapsed = 0f;
        _tipRadians = 0f;
        _heartOffset = Vector2.Zero;
        ApplyOrientation();

        if (!GodotObject.IsInstanceValid(Node))
            return;

        Node.Visible = false;
        Node.Modulate = Colors.White;
    }
}
