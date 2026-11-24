using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class DanmakuCeremonialBeastRig
{
    /// <summary>夹边时离内底边缘留出的屏幕像素。</summary>
    private const float SeatMarginPx = 16f;

    private Node2D? _flash;

    private float _flashWeight;

    private Color[]? _flashColors;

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
    /// 两只都已缩到一半。真身不挪：水平中轴高度和 X 都锁在开场原站位，
    /// 不要坐进橙框中心。假身按 <paramref name="offsetFrac"/> 放在真身右下方（半身尺寸）。
    /// 内底还没铺开时返回 false；间距若过大只收假身，不挪真身。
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
        // 先按右下相对偏移站位；再按假身「整框」收进战斗框，优先缩短 sep，尽量不挪真身站位 X。
        var sep = new Vector2(Bounds.Size.X * offsetFrac.X, Bounds.Size.Y * offsetFrac.Y);

        for (var iter = 0; iter < 12; iter++)
        {
            ApplyPairSep(other, sep);
            var pb = other.Bounds;
            var rb = Bounds;

            // 1) 右/下越界：先缩短右下 sep。
            var wantSep = sep;
            if (pb.End.X > box.End.X)
                wantSep.X = Mathf.Max(0f, sep.X - (pb.End.X - box.End.X));
            if (pb.End.Y > box.End.Y)
                wantSep.Y = Mathf.Max(0f, sep.Y - (pb.End.Y - box.End.Y));

            if (wantSep != sep)
            {
                sep = wantSep;
                continue;
            }

            // 2) sep 已收尽仍越界，或左/上越界：真假身一起平移进框。
            var shift = Vector2.Zero;
            if (pb.End.X > box.End.X)
                shift.X = Mathf.Min(shift.X, box.End.X - pb.End.X);
            if (rb.End.X > box.End.X)
                shift.X = Mathf.Min(shift.X, box.End.X - rb.End.X);
            if (pb.End.Y > box.End.Y)
                shift.Y = Mathf.Min(shift.Y, box.End.Y - pb.End.Y);
            if (rb.End.Y > box.End.Y)
                shift.Y = Mathf.Min(shift.Y, box.End.Y - rb.End.Y);
            if (pb.Position.X < box.Position.X)
                shift.X = Mathf.Max(shift.X, box.Position.X - pb.Position.X);
            if (rb.Position.X < box.Position.X)
                shift.X = Mathf.Max(shift.X, box.Position.X - rb.Position.X);
            if (pb.Position.Y < box.Position.Y)
                shift.Y = Mathf.Max(shift.Y, box.Position.Y - pb.Position.Y);
            if (rb.Position.Y < box.Position.Y)
                shift.Y = Mathf.Max(shift.Y, box.Position.Y - rb.Position.Y);

            if (Mathf.Abs(shift.X) < 0.25f && Mathf.Abs(shift.Y) < 0.25f)
                break;

            ShiftHome(shift);
            other.ShiftHome(shift);
        }

        Place(0f, 0f);
        other.Place(0f, 0f);
        UpdateShape();
        other.UpdateShape();
        return true;
    }

    private void ApplyPairSep(DanmakuCeremonialBeastRig other, Vector2 sep)
    {
        var phantomHome = BodyGlobal + sep;
        other.ShiftHome(phantomHome - other.BodyGlobal);
        Place(0f, 0f);
        other.Place(0f, 0f);
        UpdateShape();
        other.UpdateShape();
    }

    /// <summary>
    /// 假身常驻外观：开场白叠层褪尽后只留雾层，不再挂卡牌 ringing，也不再画头顶晕眩星。
    /// </summary>
    internal void AttachPhantomLook()
    {
        // 故意留空：晕眩星观感像异常状态，磨砂也不够显眼；开场咆哮变白 + 常驻雾负责区分。
    }

    /// <summary>
    /// 预告闪白。调色拉向白，同时在鹿上面盖一层同形的白色剪影（加色），
    /// 层级高于不透明框底。权重 0 时剪影关掉。
    /// </summary>
    internal void SetTelegraphFlash(float weight)
    {
        // Modulate flash on both; phantom skips the additive white triangle overlay
        // so resting/ghost look stays a semi-transparent deer, not a solid white stack.
        SetFlash(weight);
        _flashWeight = Mathf.Clamp(weight, 0f, 1f);
        if (_phantom)
        {
            if (_flash != null && GodotObject.IsInstanceValid(_flash))
                _flash.Visible = false;
            return;
        }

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

    private static Rect2 ShrinkInterior(Rect2 interior, float margin)
    {
        if (interior.Size.X <= margin * 2f + 32f || interior.Size.Y <= margin * 2f + 32f)
            return interior;

        return new Rect2(interior.Position + new Vector2(margin, margin), interior.Size - new Vector2(margin * 2f, margin * 2f));
    }

    /// <summary>原版野兽咆哮：AnimationTree 触发名 <c>Cast</c>（BeastCryMove）。</summary>
    internal void PlayCry()
    {
        if (!IsValid || _phantom)
            return;

        _node.SetAnimationTrigger("Cast");
    }

    /// <summary>原版踩踏、碾碎：触发名 <c>Attack</c>（任意状态进 <c>attack</c>，播完回待机）。连着触发会从头再播。</summary>
    internal void PlayStomp()
    {
        if (!IsValid || _phantom)
            return;

        _node.SetAnimationTrigger("Attack");
    }

    /// <summary>
    /// Parent a roar wave to the lifted body so it scrolls with <see cref="DanmakuCeremonialBeastRig.Place"/>
    /// and stays in that sprite's z family.
    /// CenterPos is a sibling of the sprite. <c>Place</c> moves only the body, so a wave spawned at the
    /// marker stays in the creature slot while the deer travels, and CombatVfxContainer draws it under the dim.
    /// Inverse scale keeps the rings world-sized on the scaled sprite. Relative z 1 sits just in front of
    /// the body (absolute 3012) and under the Z prompt (3024).
    /// </summary>
    internal bool TryMountCryWave(Node2D wave)
    {
        if (!IsValid || !GodotObject.IsInstanceValid(wave))
            return false;

        var target = _body.GlobalPosition + _cryCenterOffset;
        var marker = _node.Visuals.VfxSpawnPosition;
        if (_cryCenterOffset == Vector2.Zero
            && marker != null
            && GodotObject.IsInstanceValid(marker)
            && marker.IsInsideTree()
            && _body.IsAncestorOf(marker))
            target = marker.GlobalPosition;

        var scale = _body.GlobalScale;
        wave.Scale = new Vector2(
            Mathf.Abs(scale.X) < 0.0001f ? 1f : 1f / scale.X,
            Mathf.Abs(scale.Y) < 0.0001f ? 1f : 1f / scale.Y);
        wave.TopLevel = false;
        wave.ZAsRelative = true;
        wave.ZIndex = 1;
        wave.ShowBehindParent = false;
        if (wave.YSortEnabled)
            wave.YSortEnabled = false;

        _body.AddChildSafely(wave);
        if (wave.GetParent() != _body)
            return false;

        // _Ready already started the particles in local space. Put the world scale and the origin
        // back after parenting, before the frame draws, so the rings are not born at the unmoved marker
        // or shrunk by the sprite scale.
        wave.Scale = new Vector2(
            Mathf.Abs(scale.X) < 0.0001f ? 1f : 1f / scale.X,
            Mathf.Abs(scale.Y) < 0.0001f ? 1f : 1f / scale.Y);
        wave.GlobalPosition = target;
        wave.ZAsRelative = true;
        wave.ZIndex = 1;
        if (wave.ShowBehindParent)
            wave.ShowBehindParent = false;
        if (wave.TopLevel)
            wave.TopLevel = false;
        return true;
    }
}
