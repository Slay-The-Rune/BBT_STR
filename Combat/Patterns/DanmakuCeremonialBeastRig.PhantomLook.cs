using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class DanmakuCeremonialBeastRig
{
    /// <summary>
    /// 仪式兽嘶鸣后打在牌上的晕眩叠层。假身常驻这一层：
    /// <c>VisualLayer1</c> 是雾状光晕，<c>VisualLayer2</c> 是磨砂霜帧。
    /// 真身不挂。
    /// </summary>
    private const string RingingScenePath = "res://scenes/cards/overlays/afflictions/ringing.tscn";

    private const string RingingFrostFramePath =
        "res://images/card_overlays/afflictions/ringing/affliction_ringingb_00.png";

    /// <summary>光晕比半身包围盒再大一圈，仍贴着身体，不铺满整框。</summary>
    private const float RingingCover = 1.15f;

    /// <summary>坐进橙框时，剪影离内底边缘留出的屏幕像素。</summary>
    private const float SeatMarginPx = 16f;

    private Node2D? _flash;

    private float _flashWeight;

    private Color[]? _flashColors;

    private Control? _ringing;

    /// <summary>开场站位平移。<c>Place(0, 0)</c> 跟着走，真身结束时仍回到进招前的锚点。</summary>
    internal void ShiftHome(Vector2 delta)
    {
        if (delta.LengthSquared() < 0.0001f)
            return;

        _homeGlobal += delta;
        if (IsValid)
            _body.GlobalPosition += delta;
    }

    internal Vector2 BodyGlobal => IsValid ? _body.GlobalPosition : _homeGlobal;

    /// <summary>
    /// 两只都已缩到一半。真身剪影的水平中心对齐 <paramref name="interior"/> 的水平中心，
    /// 两只围成的盒子在内底里垂直居中；假身在真身右下方 <paramref name="offsetFrac"/>（按真身半身尺寸）。
    /// 装不下就把间距收到能进框为止。内底还没铺开时返回 false。
    /// </summary>
    internal bool SeatPairInside(DanmakuCeremonialBeastRig other, Rect2 interior, Vector2 offsetFrac)
    {
        if (!IsValid || !other.IsValid)
            return false;

        if (interior.Size.X < 64f || interior.Size.Y < 64f)
            return false;

        Place(0f, 0f);
        other.Place(0f, 0f);
        UpdateShape();
        other.UpdateShape();
        if (Bounds.Size.X < 8f || Bounds.Size.Y < 8f || other.Bounds.Size.X < 8f || other.Bounds.Size.Y < 8f)
            return false;

        var box = ShrinkInterior(interior, SeatMarginPx);
        var realOff = Bounds.Position - BodyGlobal;
        var otherOff = other.Bounds.Position - other.BodyGlobal;
        var realSize = Bounds.Size;
        var otherSize = other.Bounds.Size;
        var want = new Vector2(realSize.X * offsetFrac.X, realSize.Y * offsetFrac.Y);
        var sep = FitSeparation(want, realOff, otherOff, realSize, otherSize, box.Size);
        var union = UnionSize(sep, realOff, otherOff, realSize, otherSize);
        var unionLeftRel = Mathf.Min(realOff.X, sep.X + otherOff.X);
        var unionTopRel = Mathf.Min(realOff.Y, sep.Y + otherOff.Y);

        var realHomeX = box.GetCenter().X - realOff.X - realSize.X * 0.5f;
        var realHomeY = box.GetCenter().Y - unionTopRel - union.Y * 0.5f;
        realHomeX = ClampHome(realHomeX, unionLeftRel, union.X, box.Position.X, box.End.X);
        realHomeY = ClampHome(realHomeY, unionTopRel, union.Y, box.Position.Y, box.End.Y);

        var realHome = new Vector2(realHomeX, realHomeY);
        ShiftHome(realHome - BodyGlobal);
        other.ShiftHome(realHome + sep - other.BodyGlobal);
        UpdateShape();
        other.UpdateShape();
        return true;
    }

    /// <summary>
    /// 假身常驻鸣响晕眩叠层（雾状光晕 + 磨砂霜帧）。不改 Spine 的 normal material，
    /// 避免把身体糊成一块实心矩形。重复调用安全。
    /// </summary>
    internal void AttachPhantomLook()
    {
        if (!_phantom || !IsValid)
            return;

        EnsureRinging();
    }

    /// <summary>
    /// 预告闪白。调色拉向白，同时在鹿上面盖一层同形的白色剪影（加色），
    /// 层级高于不透明框底。权重 0 时剪影关掉，假身回到常驻雾和晕眩叠层。
    /// </summary>
    internal void SetTelegraphFlash(float weight)
    {
        SetFlash(weight);
        _flashWeight = Mathf.Clamp(weight, 0f, 1f);
        if (_flashWeight <= 0.001f)
        {
            if (_flash != null && GodotObject.IsInstanceValid(_flash))
                _flash.Visible = false;
            return;
        }

        EnsureFlash();
        if (_flash == null)
            return;

        _flash.Visible = true;
        _flash.ZIndex = _lifted ? _liftZ + 5 : 3015;
        _flash.QueueRedraw();
    }

    private void SyncPresentation()
    {
        SyncRinging();
        if (_flash != null && GodotObject.IsInstanceValid(_flash) && _flash.Visible)
            _flash.QueueRedraw();
    }

    private void FreePhantomPresentation()
    {
        _flashWeight = 0f;
        if (_flash != null && GodotObject.IsInstanceValid(_flash))
            _flash.QueueFree();

        _flash = null;
        _flashColors = null;
        if (_ringing != null && GodotObject.IsInstanceValid(_ringing))
            _ringing.QueueFree();

        _ringing = null;
    }

    private void EnsureFlash()
    {
        if (_flash != null && GodotObject.IsInstanceValid(_flash))
            return;

        var room = NCombatRoom.Instance;
        if (room == null)
            return;

        _flash = new Node2D
        {
            Name = _phantom ? "PlowPhantomFlash" : "PlowRealFlash",
            TopLevel = true,
            ZAsRelative = false,
            ZIndex = _lifted ? _liftZ + 5 : 3015,
            Visible = false,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
        };
        _flash.Draw += DrawFlash;
        room.AddChildSafely(_flash);
        _flash.GlobalPosition = Vector2.Zero;
    }

    private void DrawFlash()
    {
        if (_flash == null || !_shapeValid || _flashWeight <= 0.001f)
            return;

        var color = new Color(1f, 1f, 1f, _flashWeight);
        if (!UsesSkeletonShape || _verts.Length == 0)
        {
            _flash.DrawRect(_bounds, color, filled: true);
            return;
        }

        if (_flashColors == null || _flashColors.Length != _verts.Length)
            _flashColors = new Color[_verts.Length];

        if (_flashColors.Length == 0)
            return;

        if (Mathf.Abs(_flashColors[0].A - color.A) > 0.001f || _flashColors[0].R < 0.5f)
            Array.Fill(_flashColors, color);

        RenderingServer.CanvasItemAddTriangleArray(
            _flash.GetCanvasItem(),
            DanmakuCeremonialBeastHitShape.Triangles,
            _verts,
            _flashColors);
    }

    private void EnsureRinging()
    {
        if (_ringing != null && GodotObject.IsInstanceValid(_ringing))
            return;

        if (!ResourceLoader.Exists(RingingScenePath))
        {
            DanmakuCeremonialBeastPlowPattern.Log("phantom ringing scene missing");
            return;
        }

        var scene = GD.Load<PackedScene>(RingingScenePath);
        if (scene?.Instantiate(PackedScene.GenEditState.Disabled) is not Control overlay)
        {
            DanmakuCeremonialBeastPlowPattern.Log("phantom ringing instantiate failed");
            return;
        }

        var room = NCombatRoom.Instance;
        if (room == null)
        {
            overlay.QueueFree();
            return;
        }

        overlay.Name = "PlowPhantomRinging";
        overlay.TopLevel = true;
        overlay.ZAsRelative = false;
        overlay.ZIndex = _lifted ? _liftZ + 3 : 3013;
        overlay.MouseFilter = Control.MouseFilterEnum.Ignore;
        // 贴图本身就是半透明雾和疏霜。压到 0.85，实心预告剪影仍明显更亮。
        overlay.Modulate = new Color(1f, 1f, 1f, 0.85f);
        if (overlay.GetNodeOrNull("VisualLayer2") is Sprite2D frost
            && ResourceLoader.Exists(RingingFrostFramePath))
        {
            frost.Texture = GD.Load<Texture2D>(RingingFrostFramePath);
        }

        room.AddChildSafely(overlay);
        if (overlay.GetNodeOrNull("VisualLayer2/AnimationPlayer") is AnimationPlayer player)
        {
            try
            {
                player.Play("new_animation");
            }
            catch (Exception ex)
            {
                DanmakuCeremonialBeastPlowPattern.Log($"phantom ringing play {ex.GetType().Name}");
            }
        }

        _ringing = overlay;
        SyncRinging();
    }

    private void SyncRinging()
    {
        if (_ringing is not Control overlay || !GodotObject.IsInstanceValid(overlay) || !_shapeValid)
            return;

        if (overlay.GetParent() == null)
            return;

        var halo = RingingHaloSize(overlay);
        if (halo.X < 2f || halo.Y < 2f || _bounds.Size.X < 8f || _bounds.Size.Y < 8f)
            return;

        var cover = _bounds.Size * RingingCover;
        overlay.Scale = new Vector2(cover.X / halo.X, cover.Y / halo.Y);
        overlay.GlobalPosition = _bounds.GetCenter();
        overlay.ZIndex = _lifted ? _liftZ + 3 : 3013;
    }

    private static Vector2 RingingHaloSize(Control overlay)
    {
        if (overlay.GetNodeOrNull("VisualLayer1") is Sprite2D sprite && sprite.Texture != null)
            return sprite.Texture.GetSize() * new Vector2(Mathf.Abs(sprite.Scale.X), Mathf.Abs(sprite.Scale.Y));

        // affliction_ringinga.png 是 598×844，场景里精灵再缩 0.5。
        return new Vector2(299f, 422f);
    }

    private static Rect2 ShrinkInterior(Rect2 interior, float margin)
    {
        if (interior.Size.X <= margin * 2f + 32f || interior.Size.Y <= margin * 2f + 32f)
            return interior;

        return new Rect2(interior.Position + new Vector2(margin, margin), interior.Size - new Vector2(margin * 2f, margin * 2f));
    }

    private static Vector2 FitSeparation(
        Vector2 want,
        Vector2 realOff,
        Vector2 otherOff,
        Vector2 realSize,
        Vector2 otherSize,
        Vector2 boxSize)
    {
        var union = UnionSize(want, realOff, otherOff, realSize, otherSize);
        if (union.X <= boxSize.X && union.Y <= boxSize.Y)
            return want;

        var lo = 0f;
        var hi = 1f;
        for (var i = 0; i < 14; i++)
        {
            var mid = (lo + hi) * 0.5f;
            var size = UnionSize(want * mid, realOff, otherOff, realSize, otherSize);
            if (size.X <= boxSize.X && size.Y <= boxSize.Y)
                lo = mid;
            else
                hi = mid;
        }

        return want * lo;
    }

    private static Vector2 UnionSize(
        Vector2 sep,
        Vector2 realOff,
        Vector2 otherOff,
        Vector2 realSize,
        Vector2 otherSize)
    {
        var minX = Mathf.Min(realOff.X, sep.X + otherOff.X);
        var minY = Mathf.Min(realOff.Y, sep.Y + otherOff.Y);
        var maxX = Mathf.Max(realOff.X + realSize.X, sep.X + otherOff.X + otherSize.X);
        var maxY = Mathf.Max(realOff.Y + realSize.Y, sep.Y + otherOff.Y + otherSize.Y);
        return new Vector2(maxX - minX, maxY - minY);
    }

    /// <summary>盒子比内底窄时夹进边距里；比内底宽时改为居中。</summary>
    private static float ClampHome(float home, float unionStartRel, float unionLength, float boxStart, float boxEnd)
    {
        var start = home + unionStartRel;
        var boxLength = boxEnd - boxStart;
        if (unionLength > boxLength)
            return home + (boxStart + boxLength * 0.5f) - (start + unionLength * 0.5f);

        if (start < boxStart)
            return home + (boxStart - start);

        if (start + unionLength > boxEnd)
            return home - (start + unionLength - boxEnd);

        return home;
    }
}
