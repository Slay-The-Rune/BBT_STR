using System.Linq;
using BBT_STR.Monsters;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

internal enum DanmakuSoulHalf
{
    Left,
    Right,
}

/// <summary>
/// 战斗框内玩家判定点：方向键 / WASD 移动，位置限制在可玩区域内。
/// </summary>
internal sealed class DanmakuSoul
{
    internal const string TexturePath = "res://BBT_STR/images/danmaku/soul/red/redheart.png";

    internal const float MoveSpeedPxPerSec = 300f;

    internal const float SlowMoveSpeedMultiplier = 0.5f;

    /// <summary>自机狙回溯窗口（毫秒）。</summary>
    private const int CenterHistoryWindowMs = 500;

    private float _stackedSpeedMultiplier = 1f;

    private readonly List<(ulong Msec, Vector2 Center)> _centerHistory = [];

    internal const float TransitionDurationSeconds = 0.6f;

    internal const float AfterimageSpawnIntervalSeconds = 0.0024f;

    internal const float AfterimageFadeSeconds = 0.18f;

    /// <summary>挂在战斗场景父节点上时的绘制层级（低于心形描边脉冲）。</summary>
    internal const int TransitionZIndex = 10;

    /// <summary>排出大激光等世界 VFX 之上，仍低于 TP / 死亡层。</summary>
    internal const int WorldVfxOverlayZIndex = 90;

    /// <summary>弹幕判定盒（16×16，居中）。框夹紧不用它，否则可见心会吃进框壁。</summary>
    internal static readonly Vector2 HitboxSize = new(16f, 16f);

    /// <summary>站立实体碰撞，对齐 <c>Player.normalHitbox</c>（8×11，脚底在原点）。</summary>
    internal static readonly Vector2 StandingColliderCeleste = new(8f, 11f);

    /// <summary>蔚蓝 duckHitbox 高 6 / 站立 11。</summary>
    internal const float DuckHeightRatio = 6f / 11f;

    /// <summary>
    /// 受伤盒比实体碰撞矮，从脚底向上空出的像素。站立 11→9，下蹲 6→4。
    /// </summary>
    internal const float HurtboxFeetInsetCeleste = 2f;

    internal Control Node { get; }

    internal DanmakuSoul? RightHalf { get; private set; }
    internal bool ControlsRightHalf { get; private set; }
    internal DanmakuSoul ActiveHalf => ControlsRightHalf && RightHalf is { } right ? right : this;
    internal DanmakuVantomSpinFrame? SpinFrame { get; set; }

    private bool _splitSwitchWasDown;
    private bool _showHalfOutline;

    private Rect2 _playableBounds;

    private Vector2? _circlePlayableCenter;

    private float _circlePlayableRadius;

    private bool _hasRotatedPlayable;

    private Vector2 _rotatedCenter;

    private Vector2 _rotatedHalfExtents;

    private float _rotatedAngleRadians;

    private float? _axisMinCenterX;

    private float? _axisMaxCenterX;

    private Vector2[]? _polygonPlayable;

    /// <summary>脚本在搬灵魂（被吃进嘴里、吐出来）时，可玩区夹紧和绿魂回中都先让开。</summary>
    internal bool ScriptedMotion { get; set; }

    internal bool AllowScriptedShieldInput { get; set; }

    internal bool HasPolygonPlayable => _polygonPlayable is { Length: >= 3 };
    internal Vector2[]? PlayablePolygon => _polygonPlayable;

    private Vector2 _visualOffset;

    private Vector2 _visualSize;

    private bool _inputEnabled;

    private Callable? _processFrameCallable;

    private SceneTree? _processFrameTree;

    private ulong _lastSignalTickMsec;

    private ulong? _boundPlayerNetId;

    private bool _debugHitKeyWasDown;

    private DanmakuGrazeAppearVisual _grazeAppear = null!;

    private readonly List<AfterimageGhostFade> _afterimages = [];

    private float _afterimageSpawnCooldown;

    private bool _isTransitioning;

    private bool _drawAboveWorldVfx;

    private int _savedZIndex;

    private bool _savedZAsRelative;

    private bool _participatesInDanmaku = true;

    private bool _networkDisplayEnabled;

    private bool _hasNetworkTarget;

    private Vector2 _networkTargetPosition;

    private Vector2 _networkDisplayPosition;

    private Texture2D? _spriteTexture;

    private Texture2D? _wholeSoulTexture;

    private DanmakuSoulHalf? _horizontalHalf;

    private TextureRect? _sprite;
    private Node2D? _groundPose;

    /// <summary>过场把心尖转到指定方向时锁定几何中心，避免脚底对齐在旋转时跳动。</summary>
    private bool _lockSpriteCenter;

    private float _spriteRotation;

    private float _arenaShrinkFraction;

    private bool _physicsDucking;

    /// <summary>0 = 站立外观，1 = 蹲下外观；可过冲以做出 Q 弹。</summary>
    private float _duckVisual;

    private float _duckVisualVel;

    /// <summary>横向挤压/拉宽，1 为正常；蹲下瞬间拉宽、起身瞬间收窄。</summary>
    private float _duckStretchX = 1f;

    /// <summary>脚本演出用的额外压扁。1 为原形，绕判定中心缩放，不改碰撞箱。</summary>
    private Vector2 _scriptedStretch = Vector2.One;

    internal const float MaxArenaShrinkFraction = 0.60f;

    /// <summary>弹场内已叠加缩小比例（0～0.6 线性，每道光波 +4%）。</summary>
    internal float ArenaShrinkFraction => _arenaShrinkFraction;

    /// <summary>无敌帧闪烁时与正常状态交替的变暗 Modulate。</summary>
    private static readonly Color FlashDimModulate = new(0.42f, 0.42f, 0.42f, 1f);

    /// <summary>联机显示用不透明度（0–1）；本地自机通常为 1。</summary>
    private float _displayOpacity = 1f;

    /// <summary>
    /// 脚本让心暂时看不见（被吃进嘴里）。只把画面透明度压到 0，节点照常可见，
    /// 判定、无敌和擦弹都不受影响；<see cref="DanmakuSoulVisibility"/> 每帧设回可见也盖不掉它。
    /// </summary>
    private bool _scriptHidden;

    private DanmakuSoul(Control node) => Node = node;

    internal static DanmakuSoul Create()
    {
        var node = new Control
        {
            Name = "Soul",
            UniqueNameInOwner = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };

        node.CustomMinimumSize = HitboxSize;
        node.Size = HitboxSize;
        node.ClipContents = false;

        var soul = new DanmakuSoul(node);

        if (ResourceLoader.Exists(TexturePath))
        {
            var texture = GD.Load<Texture2D>(TexturePath);
            soul._spriteTexture = texture;
            var textureSize = texture.GetSize();
            var spriteOffset = HitboxSize * 0.5f - textureSize * 0.5f;
            var sprite = new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep,
                Size = textureSize,
                Position = spriteOffset,
            };
            soul._sprite = sprite;
            var pivot = textureSize * 0.5f;
            sprite.PivotOffset = pivot;
            sprite.Position = HitboxSize * 0.5f - pivot;
            node.AddChildSafely(sprite);
            soul._visualOffset = spriteOffset;
            soul._visualSize = textureSize;
        }
        else
        {
            const int pixel = 2;
            var heartSize = new Vector2(7 * pixel, 6 * pixel);
            soul._visualOffset = HitboxSize * 0.5f - heartSize * 0.5f;
            soul._visualSize = heartSize;
            AddFallbackHeartVisual(node, soul._visualOffset);
        }

        var graze = DanmakuGrazeAppearVisual.Create();
        soul._grazeAppear = graze;
        node.AddChildSafely(graze.Node);

        return soul;
    }

    internal DanmakuGrazeAppearVisual GrazeAppear => _grazeAppear;

    internal void ConfigurePlayableBounds(Rect2 bounds) => _playableBounds = bounds;

    /// <summary>框顶平移时改框内坐标，屏幕上的心不跟着跳。联机插值目标一起挪。</summary>
    internal void ShiftInteriorPosition(float dy)
    {
        if (!GodotObject.IsInstanceValid(Node) || Mathf.IsZeroApprox(dy))
            return;

        Node.Position += new Vector2(0f, dy);
        if (!_networkDisplayEnabled)
            return;

        _networkDisplayPosition.Y += dy;
        _networkTargetPosition.Y += dy;
    }

    /// <summary>框心锁定缩放时平移框内坐标，屏幕上的心不跟着跳。</summary>
    internal void ShiftPlayableBy(Vector2 delta)
    {
        if (!GodotObject.IsInstanceValid(Node) || delta == Vector2.Zero)
            return;

        Node.Position += delta;
        if (!_networkDisplayEnabled)
            return;

        _networkDisplayPosition += delta;
        _networkTargetPosition += delta;
    }

    /// <summary>Applies a render-only ground projection, keeping input, hitboxes and packets in arena space.</summary>
    internal void SetGroundProjection(Vector2 projectedCenter, float scale, int depth)
    {
        if (_groundPose == null)
        {
            _groundPose = new Node2D { Name = "GroundPose", ZAsRelative = false };
            Node.AddChild(_groundPose);
            var heart = _sprite ?? Node.GetNodeOrNull<Control>("FallbackHeart");
            heart?.Reparent(_groundPose, keepGlobalTransform: false);
            _grazeAppear.Node.Reparent(_groundPose, keepGlobalTransform: false);
        }

        var localCenter = GetHitbox().GetCenter() - Node.Position;
        _groundPose.Scale = Vector2.One * scale;
        _groundPose.Position = projectedCenter - Node.Position - localCenter * scale;
        _groundPose.ZIndex = depth;
    }

    internal void ClearGroundProjection()
    {
        if (_groundPose == null)
            return;

        foreach (var child in _groundPose.GetChildren())
            child.Reparent(Node, keepGlobalTransform: false);
        _groundPose.QueueFree();
        _groundPose = null;
    }

    /// <summary>可玩区，坐标系与魂节点的父节点一致。橙魂用它锁横向并夹纵向。</summary>
    internal Rect2 PlayableBounds => _playableBounds;

    internal void SetCirclePlayable(Vector2 center, float radius, bool carryWithCenter = false)
    {
        if (carryWithCenter && _circlePlayableCenter is Vector2 previous)
        {
            var shift = center - previous;
            Node.Position += shift;
            if (_hasNetworkTarget)
                _networkDisplayPosition += shift;
        }

        _circlePlayableCenter = center;
        _circlePlayableRadius = Mathf.Max(0f, radius);
        ClampToPlayable();
    }

    internal void ClearCirclePlayable()
    {
        _circlePlayableCenter = null;
        _circlePlayableRadius = 0f;
    }

    /// <summary>可玩区为绕中心旋转的矩形（45° 时即菱形）。角度与 Control 一样：正值顺时针。</summary>
    internal void SetRotatedRectPlayable(Vector2 center, Vector2 halfExtents, float clockwiseRadians)
    {
        _hasRotatedPlayable = true;
        _rotatedCenter = center;
        _rotatedHalfExtents = new Vector2(Mathf.Max(1f, halfExtents.X), Mathf.Max(1f, halfExtents.Y));
        _rotatedAngleRadians = clockwiseRadians;
        ClampToPlayable();
    }

    internal void ClearRotatedRectPlayable()
    {
        _hasRotatedPlayable = false;
        _rotatedAngleRadians = 0f;
        _axisMinCenterX = null;
        _axisMaxCenterX = null;
    }

    internal void SetPolygonPlayable(IReadOnlyList<Vector2> polygon)
    {
        if (polygon.Count < 3)
        {
            _polygonPlayable = null;
            return;
        }

        var copy = new Vector2[polygon.Count];
        for (var i = 0; i < polygon.Count; i++)
            copy[i] = polygon[i];
        _polygonPlayable = copy;
        if (!ScriptedMotion)
            ClampPolygonPlayable();
    }

    internal void ClearPolygonPlayable() => _polygonPlayable = null;

    internal void ClampIntoPlayable() => ClampToPlayable();

    internal void ClampPolygonPlayable()
    {
        if (ScriptedMotion || _polygonPlayable is not { Length: >= 3 } polygon)
            return;

        for (var i = 0; i < 4; i++)
        {
            if (!DanmakuVineShamblerChompGeometry.TryPushRectInside(polygon, GetPlayableClampWorldRect(), out var delta, out _))
                break;
            if (delta.LengthSquared() < 0.01f)
                break;

            Node.Position += delta;
        }
    }

    /// <summary>
    /// 蓝魂撞上咬过的多边形时，按推开方向认地面和墙，重力、爬墙、蹬墙仍走原来的速度。
    /// </summary>
    internal void ResolvePolygonCollision(
        ref float speedX,
        ref float speedY,
        ref bool onGround,
        ref bool againstLeftWall,
        ref bool againstRightWall,
        ref bool againstCeiling)
    {
        if (ScriptedMotion || _polygonPlayable is not { Length: >= 3 } polygon)
            return;

        var before = Node.Position;
        ClampPolygonPlayable();
        var push = Node.Position - before;
        if (push.LengthSquared() > 0.04f)
        {
            var normal = push.Normalized();
            if (normal.Y < -0.45f && speedY > 0f)
            {
                speedY = 0f;
                onGround = true;
            }
            else if (normal.Y > 0.45f && speedY < 0f)
            {
                speedY = 0f;
                againstCeiling = true;
            }

            if (normal.X < -0.45f && speedX > 0f)
            {
                speedX = 0f;
                againstRightWall = true;
            }
            else if (normal.X > 0.45f && speedX < 0f)
            {
                speedX = 0f;
                againstLeftWall = true;
            }
        }

        if (!onGround && DanmakuVineShamblerChompGeometry.IsRestingOnFloor(polygon, GetPlayableClampWorldRect(), 1.6f))
        {
            onGround = true;
            if (speedY > 0f)
                speedY = 0f;
        }
    }

    internal bool IsAgainstPolygonWall(int direction, float distance)
    {
        if (_polygonPlayable is not { Length: >= 3 } polygon || direction == 0)
            return false;

        return DanmakuVineShamblerChompGeometry.IsAgainstWall(polygon, GetPlayableClampWorldRect(), direction, distance);
    }

    /// <summary>竖切半框时限制灵魂不得跨过中缝（中心点 X）。</summary>
    internal void SetAxisLimitX(float? minCenterX, float? maxCenterX)
    {
        _axisMinCenterX = minCenterX;
        _axisMaxCenterX = maxCenterX;
        ClampToPlayable();
    }

    internal void TranslateBy(Vector2 delta)
    {
        if (delta == Vector2.Zero || !GodotObject.IsInstanceValid(Node))
            return;

        if (SpinFrame is { } spin)
        {
            var bounds = GetPlayableClampWorldRect();
            var center = bounds.GetCenter();
            Node.Position += spin.ClampHeart(center + delta, bounds.Size, center.X) - center;
            return;
        }

        Node.Position += delta;
        ClampToPlayable();
    }

    internal void ResetToCenter()
    {
        ResetArenaScale();
        var center = _circlePlayableCenter ?? _playableBounds.GetCenter();
        Node.Position = center - Node.Size * 0.5f;
        ClampToPlayable();
        _participatesInDanmaku = true;
        _grazeAppear.Reset();
    }

    /// <summary>绿魂：锁在可玩区中心，不改参战标记。</summary>
    internal void SnapToPlayableCenter()
    {
        if (!GodotObject.IsInstanceValid(Node) || ScriptedMotion)
            return;

        var center = _circlePlayableCenter ?? _playableBounds.GetCenter();
        Node.Position = center - Node.Size * 0.5f;
        ClampToPlayable();
    }

    /// <summary>夹紧用的心形中心（节点坐标 + 可见心包围中心）。</summary>
    internal Vector2 GetPlayableClampCenter() =>
        Node.Position + GetPlayableClampBoundsInNode().GetCenter();

    /// <summary>把可见心中心放到框内坐标。紫魂用它粘在轨道上。</summary>
    internal void PlacePlayableClampCenter(Vector2 center)
    {
        if (!GodotObject.IsInstanceValid(Node) || ScriptedMotion)
            return;

        Node.Position = center - GetPlayableClampBoundsInNode().GetCenter();
    }

    internal void ApplyArenaShrinkFraction(float fraction)
    {
        if (fraction <= 0f || _arenaShrinkFraction >= MaxArenaShrinkFraction)
            return;

        _arenaShrinkFraction = Mathf.Min(MaxArenaShrinkFraction, _arenaShrinkFraction + fraction);
        SyncArenaVisualScale();
    }

    internal void ResetArenaScale()
    {
        _arenaShrinkFraction = 0f;
        SyncArenaVisualScale();
    }

    /// <summary>联机展示用：用对方上报的缩小比例覆盖本机上的远端 soul 外观（不参与碰撞）。</summary>
    internal void SetNetworkDisplayShrinkFraction(float fraction)
    {
        var clamped = Mathf.Clamp(fraction, 0f, MaxArenaShrinkFraction);
        if (Mathf.IsEqualApprox(_arenaShrinkFraction, clamped))
            return;

        _arenaShrinkFraction = clamped;
        SyncArenaVisualScale(clampToPlayable: false);
    }

    private void SyncArenaVisualScale(bool clampToPlayable = true)
    {
        ApplySpriteLayout();

        if (clampToPlayable && !_networkDisplayEnabled)
            ClampToPlayable();
    }

    internal void SetPhysicsDucking(bool ducking)
    {
        if (_physicsDucking == ducking)
            return;

        _physicsDucking = ducking;
        if (ducking)
        {
            _duckVisualVel = Mathf.Max(_duckVisualVel, 10f);
            _duckStretchX = 1.32f;
        }
        else
        {
            _duckVisualVel = Mathf.Min(_duckVisualVel, -10f);
            _duckStretchX = 0.78f;
        }

        ApplySpriteLayout();
    }

    /// <summary>演出压扁。下一次布局会绕心形中心缩放，松手后调用 <see cref="ClearScriptedStretch"/>。</summary>
    internal void SetScriptedStretch(Vector2 stretch)
    {
        _scriptedStretch = new Vector2(Mathf.Max(0.2f, stretch.X), Mathf.Max(0.2f, stretch.Y));
        ApplySpriteLayout();
    }

    internal void ClearScriptedStretch()
    {
        if (_scriptedStretch == Vector2.One)
            return;

        _scriptedStretch = Vector2.One;
        ApplySpriteLayout();
    }

    internal void TickDuckVisual(double delta)
    {
        if (!DanmakuBlueSoulGameplay.IsActive && _physicsDucking)
            SetPhysicsDucking(false);

        var dt = (float)Math.Min(0.05, delta);
        var target = _physicsDucking ? 1f : 0f;
        const float stiffness = 220f;
        const float damping = 16f;
        _duckVisualVel += ((target - _duckVisual) * stiffness - _duckVisualVel * damping) * dt;
        _duckVisual += _duckVisualVel * dt;

        _duckStretchX = Mathf.Lerp(_duckStretchX, 1f, 1f - Mathf.Exp(-16f * dt));

        ApplySpriteLayout();
    }

    private void ApplySpriteLayout()
    {
        if (_sprite == null || !GodotObject.IsInstanceValid(_sprite))
            return;

        var visualScale = 1f - _arenaShrinkFraction;
        var duck = _duckVisual;
        var yRatio = Mathf.Lerp(1f, DuckHeightRatio, duck);
        yRatio = Mathf.Clamp(yRatio, DuckHeightRatio * 0.7f, 1.18f);

        var xScale = visualScale * _duckStretchX * _scriptedStretch.X;
        var yScale = visualScale * yRatio * _scriptedStretch.Y;

        var stand = GetStandingMovementBoundsInNode();
        var feetY = stand.End.Y;
        var feetX = stand.Position.X + stand.Size.X * 0.5f;
        var drawnW = _visualSize.X * xScale;
        var drawnH = _visualSize.Y * yScale;
        var bottom = HeartVisibleBottomRatio;

        _sprite.Scale = new Vector2(xScale, yScale);
        _sprite.Rotation = _spriteRotation;
        if (_lockSpriteCenter || _scriptedStretch != Vector2.One)
        {
            var pivot = _visualSize * 0.5f;
            _sprite.PivotOffset = pivot;
            _sprite.Position = HitboxSize * 0.5f - pivot;
            _visualOffset = _sprite.Position;
            return;
        }

        _sprite.PivotOffset = Vector2.Zero;
        _sprite.Position = new Vector2(feetX - drawnW * 0.5f, feetY - drawnH * bottom);
        _visualOffset = _sprite.Position;
    }

    internal static Rect2 ShrinkFromTop(Rect2 rect, float heightRatio)
    {
        var h = rect.Size.Y * heightRatio;
        return new Rect2(rect.Position.X, rect.End.Y - h, rect.Size.X, h);
    }

    private Vector2 GetEffectiveHitboxSize()
    {
        var visualScale = 1f - _arenaShrinkFraction;
        var size = HitboxSize * visualScale;
        return _horizontalHalf.HasValue ? new Vector2(size.X * 0.5f, size.Y) : size;
    }

    private Vector2 GetHitboxOffsetInNode()
    {
        var size = GetEffectiveHitboxSize();
        return (HitboxSize - size) * 0.5f;
    }

    /// <summary>40×40 心形贴图四边各 4px 黑边，可见底边在高度的 36/40。</summary>
    private float HeartVisibleBottomRatio => _visualSize.Y >= 39f ? 36f / 40f : 1f;

    /// <summary>
    /// 平台碰撞用站立判定（乘当前倍率），脚底对齐可见心形底边。
    /// 心形贴图更宽，不能拿它当碰撞，否则碎块消失后仍会卡在两侧平台上。
    /// </summary>
    internal Rect2 GetStandingMovementBoundsInNode()
    {
        var visualScale = 1f - _arenaShrinkFraction;
        var size = StandingColliderCeleste * DanmakuBlueSoulGameplay.WorldScale * visualScale;
        var centerX = HitboxSize.X * 0.5f;
        var textureBottom = HitboxSize.Y * 0.5f + _visualSize.Y * visualScale * 0.5f;
        var feet = textureBottom - _visualSize.Y * visualScale * (1f - HeartVisibleBottomRatio);
        return new Rect2(centerX - size.X * 0.5f, feet - size.Y, size);
    }

    /// <summary>蹲下时的移动包围（自顶缩短，脚底不动）。对齐 <c>duckHitbox</c> 8×6。</summary>
    internal Rect2 GetDuckingMovementBoundsInNode() =>
        ShrinkFromTop(GetStandingMovementBoundsInNode(), DuckHeightRatio);

    /// <summary>
    /// 受伤判定。和实体碰撞同宽、同顶，脚底空出 2 像素。尖刺和弹幕打这只盒子，不打脚底。
    /// </summary>
    internal Rect2 GetHurtboxInNode()
    {
        var body = GetMovementBoundsInNode();
        var visualScale = 1f - _arenaShrinkFraction;
        var inset = HurtboxFeetInsetCeleste * DanmakuBlueSoulGameplay.WorldScale * visualScale;
        inset = Mathf.Min(inset, body.Size.Y - 1f);
        return new Rect2(body.Position, new Vector2(body.Size.X, body.Size.Y - inset));
    }

    internal Rect2 GetHurtboxWorldRect()
    {
        var bounds = GetHurtboxInNode();
        return new Rect2(Node.Position + bounds.Position, bounds.Size);
    }

    /// <summary>
    /// 蓝魂移动 / 平台碰撞盒（站立或蹲下）。蔚蓝手感只认这只盒子。
    /// 非蓝魂的战斗框夹紧不要用它：它比可见心更窄，贴边时心形外缘会吃进框壁。
    /// </summary>
    internal Rect2 GetMovementBoundsInNode() =>
        _physicsDucking ? GetDuckingMovementBoundsInNode() : GetStandingMovementBoundsInNode();

    /// <summary>蓝魂移动碰撞盒的世界坐标（平台碰撞用）。</summary>
    internal Rect2 GetMovementWorldRect()
    {
        var bounds = GetMovementBoundsInNode();
        return new Rect2(Node.Position + bounds.Position, bounds.Size);
    }

    /// <summary>
    /// 战斗框夹紧用的节点内包围。蓝魂保持当前移动碰撞盒；其余颜色用整颗绘制出来的心
    /// （含黑描边，随缩放和旋转），贴边时外缘停在可玩区内侧。
    /// </summary>
    internal Rect2 GetPlayableClampBoundsInNode() =>
        !_horizontalHalf.HasValue && DanmakuBlueSoulGameplay.IsActive
            ? GetMovementBoundsInNode()
            : GetVisibleHeartBoundsInNode();

    /// <summary>夹紧包围的世界坐标。蓝魂是蔚蓝碰撞盒，其余颜色是整颗心。</summary>
    internal Rect2 GetPlayableClampWorldRect()
    {
        var bounds = GetPlayableClampBoundsInNode();
        return new Rect2(Node.Position + bounds.Position, bounds.Size);
    }

    /// <summary>绘制中的心形在节点内的轴对齐包围（整张贴图，含黑描边）。</summary>
    internal Rect2 GetVisibleHeartBoundsInNode()
    {
        if (_sprite == null || !GodotObject.IsInstanceValid(_sprite))
            return new Rect2(_visualOffset, _visualSize);

        var content = new Rect2(Vector2.Zero, _sprite.Size);
        var scale = _sprite.Scale;
        var pivot = _sprite.PivotOffset;
        var origin = _sprite.Position;
        var rotation = _sprite.Rotation;
        var min = MapHeartTexPoint(content.Position, origin, pivot, scale, rotation);
        var max = min;
        IncludeHeartTexPoint(
            new Vector2(content.End.X, content.Position.Y),
            origin,
            pivot,
            scale,
            rotation,
            ref min,
            ref max);
        IncludeHeartTexPoint(content.End, origin, pivot, scale, rotation, ref min, ref max);
        IncludeHeartTexPoint(
            new Vector2(content.Position.X, content.End.Y),
            origin,
            pivot,
            scale,
            rotation,
            ref min,
            ref max);

        var size = max - min;
        if (size.X < 1f || size.Y < 1f)
            return new Rect2(GetHitboxOffsetInNode(), GetEffectiveHitboxSize());

        return new Rect2(min, size);
    }

    private static Vector2 MapHeartTexPoint(
        Vector2 texPoint,
        Vector2 origin,
        Vector2 pivot,
        Vector2 scale,
        float rotation) =>
        origin + pivot + ((texPoint - pivot) * scale).Rotated(rotation);

    private static void IncludeHeartTexPoint(
        Vector2 texPoint,
        Vector2 origin,
        Vector2 pivot,
        Vector2 scale,
        float rotation,
        ref Vector2 min,
        ref Vector2 max)
    {
        var point = MapHeartTexPoint(texPoint, origin, pivot, scale, rotation);
        min = new Vector2(Mathf.Min(min.X, point.X), Mathf.Min(min.Y, point.Y));
        max = new Vector2(Mathf.Max(max.X, point.X), Mathf.Max(max.Y, point.Y));
    }

    /// <summary>蓝魂物理：节点 <c>Position</c> 允许的矩形（已扣当前移动碰撞盒）。</summary>
    internal Rect2 GetAllowedNodePositionRect() =>
        GetAllowedNodePositionRectFor(GetMovementBoundsInNode());

    internal Rect2 GetAllowedNodePositionRectFor(Rect2 movementInNode)
    {
        if (_polygonPlayable is { Length: >= 3 } polygon)
        {
            var bounds = DanmakuVineShamblerChompGeometry.BoundsOf(polygon);
            var min = bounds.Position - movementInNode.Position;
            var max = bounds.End - movementInNode.End;
            var size = max - min;
            size.X = Mathf.Max(1f, size.X);
            size.Y = Mathf.Max(1f, size.Y);
            return new Rect2(min, size);
        }

        var rectMin = _playableBounds.Position - movementInNode.Position;
        var rectMax = _playableBounds.End - movementInNode.End;
        return new Rect2(rectMin, rectMax - rectMin);
    }

    /// <summary>把移动判定的脚底放到世界坐标。</summary>
    internal void SetMovementFeet(Vector2 feetWorld)
    {
        var bounds = GetMovementBoundsInNode();
        var feetInNode = new Vector2(bounds.GetCenter().X, bounds.End.Y);
        Node.Position = feetWorld - feetInNode;
    }

    /// <summary>把移动判定中心放到世界坐标。</summary>
    internal void SetMovementCenter(Vector2 centerWorld) =>
        Node.Position = centerWorld - GetMovementBoundsInNode().GetCenter();

    /// <summary>
    /// 摄像机和跟随物的锚点。始终用站立碰撞中心：下蹲只从上方缩短判定，中心不跟着下移。
    /// </summary>
    internal Vector2 GetTrailSampleCenter() =>
        Node.Position + GetStandingMovementBoundsInNode().GetCenter();

    /// <summary>弹幕命中叠乘速度（如酸液 ×0.93）；与按键慢走独立。</summary>
    internal void ApplyStackedSpeedMultiplier(float factor)
    {
        if (factor <= 0f)
            return;

        _stackedSpeedMultiplier *= factor;
    }

    /// <summary>弹幕回合结束时清零叠乘速度。</summary>
    internal void ClearStackedSpeedMultiplier() => _stackedSpeedMultiplier = 1f;

    /// <summary>取约 <paramref name="secondsAgo"/> 秒前的判定点中心；样本不足则返回当前中心。</summary>
    internal Vector2 GetTrailSampleCenterAgo(float secondsAgo)
    {
        if (_centerHistory.Count == 0 || secondsAgo <= 0f)
            return GetTrailSampleCenter();

        var targetMsec = Time.GetTicksMsec() - (ulong)Mathf.RoundToInt(secondsAgo * 1000f);
        var best = _centerHistory[0];
        var bestDelta = AbsDelta(best.Msec, targetMsec);

        for (var i = 1; i < _centerHistory.Count; i++)
        {
            var sample = _centerHistory[i];
            var delta = AbsDelta(sample.Msec, targetMsec);
            if (delta < bestDelta)
            {
                best = sample;
                bestDelta = delta;
            }
        }

        return best.Center;
    }

    /// <summary>
    /// 用近段位移外推约 <paramref name="secondsAhead"/> 秒后的中心（匀速假设）。
    /// </summary>
    internal Vector2 GetTrailSampleCenterAhead(float secondsAhead)
    {
        var now = GetTrailSampleCenter();
        if (secondsAhead <= 0f)
            return now;

        const float sampleBackSeconds = 0.15f;
        var past = GetTrailSampleCenterAgo(sampleBackSeconds);
        var velocity = (now - past) / sampleBackSeconds;
        return now + velocity * secondsAhead;
    }

    /// <summary>死者或演出期间设为 false，不参与碰撞 / 擦弹。</summary>
    internal bool ParticipatesInDanmaku => _participatesInDanmaku;

    internal void SetDanmakuParticipation(bool participates)
    {
        _participatesInDanmaku = participates;
        RightHalf?.SetDanmakuParticipation(participates);

        if (!participates)
            _grazeAppear.Reset();
    }

    internal bool IsNetworkDisplayEnabled => _networkDisplayEnabled;

    private bool _movingSplitNetworkSpace;

    internal void SetMovingSplitNetworkSpace(bool enabled)
    {
        if (_movingSplitNetworkSpace == enabled)
            return;

        _movingSplitNetworkSpace = enabled;
        _hasNetworkTarget = false;
    }

    internal void SetNetworkDisplayEnabled(bool enabled)
    {
        _networkDisplayEnabled = enabled;
        RightHalf?.SetNetworkDisplayEnabled(enabled);

        if (!enabled)
            _hasNetworkTarget = false;
    }

    internal void SetNetworkTargetPosition(Vector2 position)
    {
        if (!_networkDisplayEnabled)
            return;

        if (!_hasNetworkTarget)
        {
            if (SpinFrame == null)
                Node.Position = position + NetworkFrameOrigin;
            _networkDisplayPosition = PositionForNetwork();
            _hasNetworkTarget = true;
        }

        _networkTargetPosition = position;
    }

    internal void TickRemoteFrame(double delta)
    {
        if (!_networkDisplayEnabled)
            return;

        if (_hasNetworkTarget)
        {
            var t = 1f - Mathf.Exp(-DanmakuSoulPositionSync.InterpolationSpeed * (float)delta);
            _networkDisplayPosition = _networkDisplayPosition.Lerp(_networkTargetPosition, t);
            if (SpinFrame is { } spin)
            {
                var active = ActiveHalf;
                var bounds = active.GetPlayableClampBoundsInNode();
                var center = spin.OpenPoint(_networkDisplayPosition);
                active.Node.Position = spin.ClampHeart(center, bounds.Size, center.X) - bounds.GetCenter();
                ConstrainSpinPair();
                TickInvulnerabilityFlash(Time.GetTicksMsec());
                return;
            }
            Node.Position = _networkDisplayPosition + NetworkFrameOrigin;
            if (_movingSplitNetworkSpace)
                ClampPlayableAxes();
            if (_circlePlayableCenter.HasValue)
            {
                ClampPlayableAxes();
                _networkDisplayPosition = Node.Position;
            }
        }

        if (SpinFrame != null)
            ConstrainSpinPair();
        else if (RightHalf is { } right)
            MirrorHalfPosition(this, right);
        TickInvulnerabilityFlash(Time.GetTicksMsec());
    }

    internal void BindPlayer(Player? player)
    {
        _boundPlayerNetId = player?.NetId;
        ApplySoulTexture(player);
    }

    /// <summary>
    /// Re-stamp builtin sprite from the active soul-color override (orange HeartWhite + GmOrange).
    /// Call after Activate(Orange) / ClearFx so exit/appear never fall back to redheart.
    /// </summary>
    internal void StampActiveSoulColor()
    {
        Player? player = null;
        if (_boundPlayerNetId is ulong netId)
        {
            var combatState = CombatManager.Instance?.DebugOnlyGetState();
            player = combatState?.Players.FirstOrDefault(p => p.NetId == netId);
        }

        ApplySoulTexture(player);
    }

    private void ApplySoulTexture(Player? player)
    {
        if (_sprite == null)
            return;

        _sprite.StretchMode = TextureRect.StretchModeEnum.Keep;
        _sprite.TextureFilter = CanvasItem.TextureFilterEnum.ParentNode;
        SetSpriteSelfModulate(Colors.White);

        if (_horizontalHalf.HasValue)
        {
            ApplyExternalSoulTexture(DanmakuSoulTexture.GetForPlayer(player));
            return;
        }

        if (DanmakuSoulColorOverride.TryGetActive(out var color)
            && color == DanmakuSoulColor.Orange
            && DanmakuOrangeSoulAssets.HeartWhite(0) is Texture2D white)
        {
            // 原作白心是 20×20。入场时还没切到橙魂绘制，拉满现有 40×40 框并乘 c_orange。
            _spriteTexture = white;
            _sprite.Texture = white;
            _sprite.StretchMode = TextureRect.StretchModeEnum.Scale;
            _sprite.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
            SetSpriteSelfModulate(DanmakuOrangeSoulAssets.GmOrange);
            return;
        }

        _spriteTexture = DanmakuSoulTexture.GetForPlayer(player);
        _sprite.Texture = _spriteTexture;
    }

    /// <summary>橙魂用原作精灵另画时藏起内置心图。藏起后受击框仍是这个节点。</summary>
    internal void SetBuiltinSpriteVisible(bool visible)
    {
        if (_sprite == null || !GodotObject.IsInstanceValid(_sprite))
            return;

        _sprite.Visible = visible;
    }

    /// <summary>橙魂结束或碎裂前，把内置心图恢复成普通红心贴图。</summary>
    internal void ShowBuiltinSoulSprite()
    {
        if (_sprite == null || !GodotObject.IsInstanceValid(_sprite))
            return;

        _sprite.Visible = true;
        _sprite.StretchMode = TextureRect.StretchModeEnum.Keep;
        _sprite.TextureFilter = CanvasItem.TextureFilterEnum.ParentNode;
        SetSpriteSelfModulate(Colors.White);
        var texture = DanmakuSoulTexture.GetBaseSoulTexture();
        _spriteTexture = texture;
        _sprite.Texture = texture;
    }

    internal void ApplyExternalSoulTexture(Texture2D texture)
    {
        if (_sprite == null || !GodotObject.IsInstanceValid(_sprite))
            return;

        _wholeSoulTexture = texture;
        ApplyHorizontalHalfTexture();
        RightHalf?.ApplyExternalSoulTexture(texture);
    }

    internal void SetRightHalf(DanmakuSoul? right)
    {
        RightHalf = right;
        LatchSplitSwitchKey();
        if (right == null)
        {
            ControlsRightHalf = false;
            SetHalfOutline(false);
            return;
        }

        right._boundPlayerNetId = _boundPlayerNetId;
        right.SetDanmakuParticipation(ParticipatesInDanmaku);
        right.SetSoulVisible(Node.Visible);
        right.Node.Modulate = Node.Modulate;
        right.SetHalfOutline(true);
    }

    internal void ResetPracticePair()
    {
        if (RightHalf is not { } other) return;
        ControlsRightHalf = false;
        SetHalfOutline(false);
        other.SetHalfOutline(true);
        ResetToCenter();
        other.ResetToCenter();
        LatchSplitSwitchKey();
    }

    internal void SetControlledHalf(bool right)
    {
        if (RightHalf is not { } other || ControlsRightHalf == right)
            return;

        var next = right ? other : this;
        var rippleTexture = next._spriteTexture;
        ActiveHalf.GrazeAppear.Reset();
        ControlsRightHalf = right;
        if (SpinFrame != null && _networkDisplayEnabled && _hasNetworkTarget)
            _networkDisplayPosition = PositionForNetwork();
        SetHalfOutline(right);
        other.SetHalfOutline(!right);

        if (IsBoundToLocalPlayer())
            DanmakuTutorialSounds.PlayNoise();
        if (GodotObject.IsInstanceValid(next.Node) && next.Node.IsVisibleInTree()
            && next.Node.GetParent() is Control parent)
        {
            _ = TaskHelper.RunSafely(DanmakuHeartOutlineBurst.PlayAsync(
                parent, next.GetGlobalHitboxCenter(), next.Node.ZIndex, rippleTexture, next.Node.Rotation));
        }
    }

    internal void LatchSplitSwitchKey() => _splitSwitchWasDown = DanmakuInput.IsSplitSwitchHeld();

    internal bool PollSplitSwitch(bool enabled = true)
    {
        var down = DanmakuInput.IsSplitSwitchHeld();
        var tapped = down && !_splitSwitchWasDown;
        _splitSwitchWasDown = down;
        if (!enabled || !tapped || RightHalf == null)
            return false;

        SetControlledHalf(!ControlsRightHalf);
        return true;
    }

    private void SetHalfOutline(bool outline)
    {
        if (_showHalfOutline == outline)
            return;

        _showHalfOutline = outline;
        ApplyHorizontalHalfTexture();
    }

    private static void MirrorHalfPosition(DanmakuSoul active, DanmakuSoul other)
    {
        if (active.SpinFrame is { } spin)
        {
            var bounds = other.GetPlayableClampBoundsInNode();
            var mirrored = spin.Mirror(active.GetPlayableClampWorldRect().GetCenter());
            other.Node.Position = spin.ClampHeart(mirrored, bounds.Size, mirrored.X) - bounds.GetCenter();
            return;
        }

        var activeCenter = active._circlePlayableCenter ?? active._playableBounds.GetCenter();
        var otherCenter = other._circlePlayableCenter ?? other._playableBounds.GetCenter();
        var offset = active.GetHitbox().GetCenter() - activeCenter;
        var center = otherCenter + new Vector2(-offset.X, offset.Y);
        other.Node.Position = center - other.GetHitboxOffsetInNode() - other.GetEffectiveHitboxSize() * 0.5f;
    }

    internal Vector2 PositionForNetwork() => SpinFrame is { } spin
        ? spin.ClosedPoint(ActiveHalf.GetPlayableClampWorldRect().GetCenter())
        : Node.Position - NetworkFrameOrigin;

    // 甩动时双方按自己的帧时钟移动框，只同步魂在框内的偏移。
    private Vector2 NetworkFrameOrigin => _movingSplitNetworkSpace ? _playableBounds.Position : Vector2.Zero;

    internal void ConstrainSpinPair()
    {
        var active = ActiveHalf;
        active.ClampPlayableAxes();
        if (RightHalf is { } right)
            MirrorHalfPosition(active, ControlsRightHalf ? this : right);
    }

    /// <summary>沿中线裁成左 / 右半颗心；null 恢复整颗。半魂伤害判定宽度也减半。</summary>
    internal void SetHorizontalHalf(DanmakuSoulHalf? half)
    {
        if (_horizontalHalf == half)
            return;

        var previousHalf = _horizontalHalf;
        _horizontalHalf = half;
        if (!previousHalf.HasValue)
            _wholeSoulTexture = _spriteTexture;
        if (_sprite != null && GodotObject.IsInstanceValid(_sprite))
        {
            ApplyHorizontalHalfTexture();
        }
        else if (Node.GetNodeOrNull<Control>("FallbackHeart") is { } fallback)
        {
            // 无贴图时仍裁出两半；只移动绘制像素，不移动判定点。
            const float halfWidth = 7f;
            var oldOffset = previousHalf == DanmakuSoulHalf.Right ? halfWidth : 0f;
            var newOffset = half == DanmakuSoulHalf.Right ? halfWidth : 0f;
            foreach (var child in fallback.GetChildren().OfType<Control>())
                child.Position += new Vector2(oldOffset - newOffset, 0f);

            _visualSize = new Vector2(half.HasValue ? halfWidth : halfWidth * 2f, 12f);
            _visualOffset = (HitboxSize - _visualSize) * 0.5f;
            fallback.Position = _visualOffset;
            fallback.Size = _visualSize;
            fallback.ClipContents = half.HasValue;
        }

        ClampToPlayable();
    }

    private void ApplyHorizontalHalfTexture()
    {
        if (_sprite == null || _wholeSoulTexture == null)
            return;

        Texture2D texture = _wholeSoulTexture;
        if (_horizontalHalf is { } half)
        {
            if (_showHalfOutline)
                texture = DanmakuSoulTexture.GetForPlayer(null, DanmakuHeartOutlineBurst.TexturePath) ?? texture;

            var size = texture.GetSize();
            var width = size.X * 0.5f;
            texture = new AtlasTexture
            {
                Atlas = texture,
                Region = new Rect2(half == DanmakuSoulHalf.Right ? width : 0f, 0f, width, size.Y),
                FilterClip = true,
            };
        }

        _spriteTexture = texture;
        _sprite.Texture = texture;
        _sprite.StretchMode = TextureRect.StretchModeEnum.Keep;
        _sprite.TextureFilter = CanvasItem.TextureFilterEnum.ParentNode;
        var textureSize = texture.GetSize();
        var pivot = textureSize * 0.5f;
        _sprite.Size = textureSize;
        _sprite.PivotOffset = pivot;
        _sprite.Position = HitboxSize * 0.5f - pivot;
        _visualOffset = _sprite.Position;
        _visualSize = textureSize;
        ApplySpriteLayout();
    }

    /// <summary>
    /// 绕心形中心旋转。黄魂贴图朝右，朝上为 <c>-PI/2</c>。
    /// 之后换帧仍保持这个角度。
    /// </summary>
    internal void SetSpriteRotation(float radians)
    {
        _lockSpriteCenter = true;
        _spriteRotation = radians;
        ApplySpriteLayout();
    }

    /// <summary>俯冲锁高的入场：内置心图先转到朝下，橙魂绘制接上之前不再闪一帧朝右。</summary>
    internal void ApplyDiveAppearFacing()
    {
        if (!DanmakuOrangeSoulGameplay.Dive)
            return;

        SetSpriteRotation(DanmakuOrangeSoulGameplay.FacingRadians);
    }

    /// <summary>橙魂自己的心接上之后收回入场转角，退出时内置图不再侧着。</summary>
    internal void ReleaseLockedSpriteRotation()
    {
        if (!_lockSpriteCenter)
            return;

        ClearSpriteRotation();
    }

    /// <summary>演出转完心形后收回脚底对齐，避免之后一直绕中心画。</summary>
    internal void ClearSpriteRotation()
    {
        _lockSpriteCenter = false;
        _spriteRotation = 0f;
        ApplySpriteLayout();
    }

    internal bool TryGetSpriteTexture(out Texture2D? texture)
    {
        texture = _spriteTexture;
        return texture != null && GodotObject.IsInstanceValid(texture);
    }

    internal Texture2D? WholeSpriteTexture => _horizontalHalf.HasValue ? _wholeSoulTexture : _spriteTexture;

    internal void SetSpriteSelfModulate(Color color)
    {
        if (_sprite != null && GodotObject.IsInstanceValid(_sprite))
            _sprite.SelfModulate = color;
    }

    internal ulong? BoundPlayerNetId => _boundPlayerNetId;

    internal bool IsBoundToLocalPlayer() =>
        SoulSimulation.Practice is { } preview ? ReferenceEquals(this, preview.Soul) :
            _boundPlayerNetId is ulong netId && LocalContext.NetId == netId;

    internal Rect2 GetHitbox()
    {
        Rect2 local;
        if (!_horizontalHalf.HasValue && (DanmakuBlueSoulGameplay.IsActive || _physicsDucking))
            local = GetHurtboxInNode();
        else
        {
            var size = GetEffectiveHitboxSize();
            local = new Rect2(GetHitboxOffsetInNode(), size);
        }

        return new Rect2(Node.Position + local.Position, local.Size);
    }

    /// <summary>当前心形的位置和缩放，冲刺残影用来复刻下蹲时的扁形。</summary>
    internal bool TryGetSpritePose(out Vector2 globalPosition, out Vector2 scale, out Vector2 size)
    {
        globalPosition = default;
        scale = Vector2.One;
        size = default;
        if (_sprite == null || !GodotObject.IsInstanceValid(_sprite))
            return false;

        globalPosition = _sprite.GlobalPosition;
        scale = _sprite.Scale;
        size = _sprite.Size;
        return size.X > 0.01f && size.Y > 0.01f;
    }

    internal Vector2 GetGlobalHitboxCenter() => GetGlobalHitboxCenterInternal();

    internal void SetGlobalHitboxCenter(Vector2 center) => SetGlobalHitboxCenterInternal(center);

    internal bool IsTransitioning => _isTransitioning;

    internal void SetInputEnabled(bool enabled)
    {
        if (!GodotObject.IsInstanceValid(Node))
            return;

        _inputEnabled = enabled && IsBoundToLocalPlayer();
        SetFrameSignalConnected(_inputEnabled);
        _lastSignalTickMsec = 0;
        _debugHitKeyWasDown = false;
        LatchSplitSwitchKey();

        if (!enabled)
        {
            ApplySoulModulate(Time.GetTicksMsec());
            _grazeAppear.Reset();
            RightHalf?.GrazeAppear.Reset();
        }
    }

    internal void SetSoulVisible(bool visible)
    {
        if (!GodotObject.IsInstanceValid(Node))
            return;

        Node.Visible = visible;
        RightHalf?.SetSoulVisible(visible);
    }

    internal bool IsScriptHidden => _scriptHidden;

    /// <summary>见 <see cref="_scriptHidden"/>。调用方负责在每条退出路径上设回 false。</summary>
    internal void SetScriptHidden(bool hidden)
    {
        if (_scriptHidden == hidden)
            return;

        _scriptHidden = hidden;
        if (GodotObject.IsInstanceValid(Node))
            ApplySoulModulate(Time.GetTicksMsec());
    }

    /// <summary>显示透明度（联机其他灵魂）；不影响可见性开关，与无敌闪烁共存。</summary>
    internal void SetDisplayOpacity(float alpha)
    {
        _displayOpacity = Mathf.Clamp(alpha, 0f, 1f);
        if (GodotObject.IsInstanceValid(Node))
            ApplySoulModulate(Time.GetTicksMsec());
    }

    /// <summary>从全局锚点飞入框内中心；动画期间挂在 <paramref name="animationParent"/> 上以免被裁剪。</summary>
    internal Task PlayAppearAsync(
        Control animationParent, Vector2 startGlobal, Func<Vector2> endGlobalProvider, Func<Task<float>> nextFrame) =>
        PlayTransitionAsync(animationParent, startGlobal, endGlobalProvider, nextFrame);

    /// <summary>从当前位置飞回玩家锚点。</summary>
    internal async Task PlayDisappearAsync(
        Control animationParent,
        Vector2 endGlobal,
        Func<Task<float>> nextFrame,
        Action? onArrivedAtEnd = null)
    {
        var startGlobal = GetGlobalHitboxCenterInternal();
        await PlayTransitionAsync(animationParent, startGlobal, () => endGlobal, nextFrame);
        if (!GodotObject.IsInstanceValid(Node) || Node.IsQueuedForDeletion())
            return;

        onArrivedAtEnd?.Invoke();
        SetSoulVisible(false);
    }

    internal void FinishAppearInInterior(Control interior)
    {
        var center = _playableBounds.GetCenter();
        ReparentTo(interior);
        ApplyInteriorZIndex();
        if (DanmakuOrangeSoulGameplay.IsActive)
            DanmakuOrangeSoulGameplay.PlaceLogicPosition(this);
        else
            Node.Position = center - HitboxSize * 0.5f;
        ClampToPlayable();
        _grazeAppear.Reset();
    }

    internal void ReturnToInteriorHidden(Control interior)
    {
        ReparentTo(interior);
        ApplyInteriorZIndex();
        ResetToCenter();
        SetSoulVisible(false);
    }

    /// <summary>把灵魂提到世界空间大激光之上，避免误入光束后看不见位置。</summary>
    internal void SetDrawAboveWorldVfx(bool enabled)
    {
        if (!GodotObject.IsInstanceValid(Node))
            return;

        if (enabled)
        {
            if (!_drawAboveWorldVfx)
            {
                _savedZIndex = Node.ZIndex;
                _savedZAsRelative = Node.ZAsRelative;
                _drawAboveWorldVfx = true;
            }

            Node.ZAsRelative = false;
            Node.ZIndex = WorldVfxOverlayZIndex;
            return;
        }

        if (!_drawAboveWorldVfx)
            return;

        Node.ZAsRelative = _savedZAsRelative;
        Node.ZIndex = _savedZIndex;
        _drawAboveWorldVfx = false;
    }

    private void ApplyInteriorZIndex()
    {
        if (_drawAboveWorldVfx)
        {
            Node.ZAsRelative = false;
            Node.ZIndex = WorldVfxOverlayZIndex;
            return;
        }

        Node.ZIndex = 2;
    }

    internal void PrepareForDisappear(Control animationParent)
    {
        var currentGlobal = GetGlobalHitboxCenterInternal();
        ReparentForTransition(animationParent, currentGlobal);
        Node.ZIndex = 3;
    }

    private async Task PlayTransitionAsync(
        Control animationParent, Vector2 startGlobal, Func<Vector2> endGlobalProvider, Func<Task<float>> nextFrame)
    {
        _isTransitioning = true;
        try
        {
            await AnimateTransitionAsync(animationParent, startGlobal, endGlobalProvider, nextFrame);
        }
        finally
        {
            ClearAfterimages();
            _isTransitioning = false;
        }
    }

    private async Task AnimateTransitionAsync(
        Control animationParent, Vector2 startGlobal, Func<Vector2> endGlobalProvider, Func<Task<float>> nextFrame)
    {
        SetScriptHidden(false);
        SetInputEnabled(false);
        // 俯冲锁高在开框前就定了朝下。内置心图默认朝右，不在飞入前转过去的话，落地那一帧才会被橙魂绘制接走。
        ApplyDiveAppearFacing();
        SetSoulVisible(true);
        ClearAfterimages();

        ReparentForTransition(animationParent, startGlobal);
        Node.ZIndex = animationParent.Name == "NDanmakuArena" ? 3 : TransitionZIndex;
        _afterimageSpawnCooldown = 0f;

        var elapsed = 0f;
        while (elapsed < TransitionDurationSeconds)
        {
            var delta = await nextFrame();
            if (!GodotObject.IsInstanceValid(Node) || Node.IsQueuedForDeletion())
                return;
            elapsed += delta;
            var t = EaseOutCubic(Mathf.Clamp(elapsed / TransitionDurationSeconds, 0f, 1f));
            var targetGlobal = startGlobal.Lerp(endGlobalProvider(), t);
            SetGlobalHitboxCenter(targetGlobal);

            _afterimageSpawnCooldown -= delta;
            if (_afterimageSpawnCooldown <= 0f)
            {
                SpawnAfterimage(animationParent);
                _afterimageSpawnCooldown = AfterimageSpawnIntervalSeconds;
            }

            TickAfterimages(delta);
        }

        SetGlobalHitboxCenter(endGlobalProvider());
        while (_afterimages.Count > 0)
        {
            var delta = await nextFrame();
            if (!GodotObject.IsInstanceValid(Node) || Node.IsQueuedForDeletion())
                return;
            TickAfterimages(delta);
        }
    }

    private void ReparentForTransition(Control newParent, Vector2 globalHitboxCenter)
    {
        ReparentTo(newParent);
        SetGlobalHitboxCenter(globalHitboxCenter);
    }

    internal void ReparentTo(Control newParent)
    {
        var currentParent = Node.GetParent();
        if (currentParent == newParent)
            return;

        currentParent?.RemoveChildSafely(Node);
        newParent.AddChildSafely(Node);
    }

    private Vector2 GetGlobalHitboxCenterInternal()
    {
        var local = GetHitbox();
        return (_groundPose ?? (CanvasItem)Node).GetGlobalTransformWithCanvas() * (local.GetCenter() - Node.Position);
    }

    private void SetGlobalHitboxCenterInternal(Vector2 center)
    {
        var offset = GetHitboxOffsetInNode();
        var size = GetEffectiveHitboxSize();
        Node.GlobalPosition = center - offset - size * 0.5f;
    }

    private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);

    private void SpawnAfterimage(Control parent)
    {
        var ghostNode = new Control
        {
            Modulate = Node.Modulate with { A = 0.55f },
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = Node.ZIndex - 1,
        };

        if (_spriteTexture != null)
        {
            // Copy SelfModulate so orange (HeartWhite + GmOrange) afterimages stay orange, not white/red.
            var selfMod = _sprite != null && GodotObject.IsInstanceValid(_sprite)
                ? _sprite.SelfModulate
                : Colors.White;
            var ghost = new TextureRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = _spriteTexture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = _sprite?.StretchMode ?? TextureRect.StretchModeEnum.Keep,
                Size = _visualSize,
                Position = _visualOffset,
                SelfModulate = selfMod,
                TextureFilter = _sprite?.TextureFilter ?? CanvasItem.TextureFilterEnum.ParentNode,
            };
            if (_sprite != null && GodotObject.IsInstanceValid(_sprite))
            {
                ghost.PivotOffset = _sprite.PivotOffset;
                ghost.Rotation = _sprite.Rotation;
                ghost.Scale = _sprite.Scale;
            }

            ghostNode.AddChildSafely(ghost);
        }

        parent.AddChildSafely(ghostNode);
        ghostNode.GlobalPosition = Node.GlobalPosition;
        _afterimages.Add(new AfterimageGhostFade(ghostNode));
    }

    private void TickAfterimages(double delta)
    {
        for (var i = _afterimages.Count - 1; i >= 0; i--)
        {
            if (_afterimages[i].TickFade((float)delta))
                _afterimages.RemoveAt(i);
        }
    }

    private void ClearAfterimages()
    {
        foreach (var ghost in _afterimages)
        {
            if (GodotObject.IsInstanceValid(ghost.Node))
                ghost.Node.QueueFree();
        }

        _afterimages.Clear();
        _afterimageSpawnCooldown = 0f;
    }

    private static void AddFallbackHeartVisual(Control parent, Vector2 offset)
    {
        const int pixel = 2;
        ReadOnlySpan<Vector2I> heart =
        [
            new(1, 0), new(2, 0), new(4, 0), new(5, 0),
            new(0, 1), new(1, 1), new(2, 1), new(3, 1), new(4, 1), new(5, 1), new(6, 1),
            new(0, 2), new(1, 2), new(2, 2), new(3, 2), new(4, 2), new(5, 2), new(6, 2),
            new(1, 3), new(2, 3), new(3, 3), new(4, 3), new(5, 3),
            new(2, 4), new(3, 4), new(4, 4),
            new(3, 5),
        ];

        var container = new Control
        {
            Name = "FallbackHeart",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = offset,
        };

        foreach (var cell in heart)
        {
            container.AddChildSafely(new ColorRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Position = new Vector2(cell.X * pixel, cell.Y * pixel),
                Size = new Vector2(pixel, pixel),
                Color = Colors.Red,
            });
        }

        parent.AddChildSafely(container);
    }

    private sealed class AfterimageGhostFade
    {
        internal readonly Control Node;

        private float _fadeElapsed;

        internal AfterimageGhostFade(Control node) => Node = node;

        internal bool TickFade(float delta)
        {
            _fadeElapsed += delta;
            var t = Mathf.Clamp(_fadeElapsed / AfterimageFadeSeconds, 0f, 1f);
            Node.Modulate = Node.Modulate with { A = (1f - t) * 0.55f };

            if (t >= 1f)
            {
                Node.QueueFree();
                return true;
            }

            return false;
        }
    }

    private void OnProcessFrameSignal()
    {
        if (!GodotObject.IsInstanceValid(Node))
        {
            _inputEnabled = false;
            DisconnectProcessFrame();
            return;
        }

        if (!_inputEnabled)
            return;

        var now = Time.GetTicksMsec();
        var delta = _lastSignalTickMsec == 0 ? 1.0 / 60.0 : Math.Min(0.1, (now - _lastSignalTickMsec) / 1000.0);
        _lastSignalTickMsec = now;
        if (StrControlsPanel.IsOpen) return;
        var impactScale = DanmakuCyanSoulGameplay.ImpactScale(forSoul: true);
        if (impactScale == 0) return;
        delta *= impactScale;
        TickInvulnerabilityFlash(now);
        TickLocalControls(delta, now);
        TryDebugSimulateBulletHit();
    }

    internal void TickLocalControls(double delta, ulong now)
    {
        if (!DanmakuTimeStopController.IsActive)
        {
            if (RightHalf != null)
                TickMovement(delta);
            else if (!SoulSimulation.IsPractice && DanmakuRubyRaiderSoulStun.TryMove(this, delta))
            {
                // 拳头僵直期间不吃方向键。
            }
            else if (DanmakuGreenSoulGameplay.IsActive)
                SnapToPlayableCenter();
            else if (DanmakuBlueSoulGameplay.IsActive)
            {
                DanmakuBlueSoulGameplay.Tick(this, delta);
                if (!SoulSimulation.IsPractice)
                    DanmakuCelesteRoomHost.Active?.FollowAfterSoulMove(this, (float)delta);
            }
            else if (DanmakuCyanSoulGameplay.IsActive)
                DanmakuCyanSoulGameplay.Tick(this, delta);
            else if (DanmakuOrangeSoulGameplay.IsActive)
                DanmakuOrangeSoulGameplay.Tick(this, delta);
            else if (DanmakuPurpleSoulGameplay.IsActive)
                DanmakuPurpleSoulGameplay.Tick(this, delta);
            else
                TickMovement(delta);
        }

        if (!ScriptedMotion && HasPolygonPlayable
            && !DanmakuBlueSoulGameplay.IsActive
            && !DanmakuOrangeSoulGameplay.IsActive
            && !DanmakuPurpleSoulGameplay.IsActive)
            ClampPolygonPlayable();

        TickDuckVisual(delta);
        RecordCenterHistory(now);
        _grazeAppear.TickFade(delta);
        if (RightHalf is { } right)
        {
            right.RecordCenterHistory(now);
            right.GrazeAppear.TickFade(delta);
        }
        DanmakuYellowSoulGameplay.Tick(this, delta);
        DanmakuPurpleSoulGameplay.Maintain();
    }

    private void RecordCenterHistory(ulong nowMsec)
    {
        if (!GodotObject.IsInstanceValid(Node))
            return;

        _centerHistory.Add((nowMsec, GetTrailSampleCenter()));
        var cutoff = nowMsec > CenterHistoryWindowMs ? nowMsec - (ulong)CenterHistoryWindowMs : 0uL;
        while (_centerHistory.Count > 0 && _centerHistory[0].Msec < cutoff)
            _centerHistory.RemoveAt(0);
    }

    private static ulong AbsDelta(ulong a, ulong b) => a >= b ? a - b : b - a;

    private void TickInvulnerabilityFlash(ulong nowMsec) => ApplySoulModulate(nowMsec);

    /// <summary>
    /// 退场后不再逐帧刷新无敌闪烁。若刚好停在变暗帧，头顶小框里会一直发黑。
    /// </summary>
    internal void ClearHitFlashVisual()
    {
        if (!GodotObject.IsInstanceValid(Node))
            return;

        Node.Modulate = Colors.White with { A = Node.Modulate.A };
    }

    private void ApplySoulModulate(ulong nowMsec)
    {
        if (!GodotObject.IsInstanceValid(Node))
            return;

        Color baseColor;
        if (_boundPlayerNetId is ulong netId
            && !DanmakuInvulnerability.ShouldShowNormalSoul(netId, nowMsec))
            baseColor = FlashDimModulate;
        else
            baseColor = Colors.White;

        Node.Modulate = baseColor with { A = _scriptHidden ? 0f : baseColor.A * _displayOpacity };
        if (RightHalf is { } right && GodotObject.IsInstanceValid(right.Node))
            right.Node.Modulate = Node.Modulate;
    }

    private void TryDebugSimulateBulletHit()
    {
        var down = DanmakuInput.IsAnyHeld(DanmakuInput.GetSettings().DebugHit);
        if (!down)
        {
            _debugHitKeyWasDown = false;
            return;
        }

        if (_debugHitKeyWasDown)
            return;

        _debugHitKeyWasDown = true;

        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        var localPlayer = LocalContext.GetMe(combatState);
        var creature = localPlayer?.Creature;
        if (creature == null || creature.IsDead)
            return;

        MonsterModel? attacker = null;
        if (combatState != null)
        {
            foreach (var enemy in combatState.HittableEnemies)
            {
                if (DanmakuMonsterKinds.IsDanmakuMonster(enemy.Monster))
                {
                    attacker = enemy.Monster;
                    break;
                }
            }
        }

        if (attacker == null)
            return;

        TaskHelper.RunSafely(DanmakuBulletHit.TryApplyHitAsync(creature, attacker, 1));
    }

    private void TickMovement(double delta)
    {
        if (RightHalf is { } right)
        {
            PollSplitSwitch();

            var active = ActiveHalf;
            active.TranslateBy(ReadMoveDirection().Normalized() * GetCurrentMoveSpeedPxPerSec() * (float)delta);
            if (!SoulSimulation.IsPractice) Patterns.DanmakuMyteProjectiles.Nudge(active, (float)delta);
            MirrorHalfPosition(active, ControlsRightHalf ? this : right);
            return;
        }

        var slipped = !SoulSimulation.IsPractice && DanmakuInkletSlip.TryMove(this, GetCurrentMoveSpeedPxPerSec(), (float)delta);
        var direction = slipped ? Vector2.Zero : ReadMoveDirection();
        if (!slipped && direction != Vector2.Zero)
            Node.Position += direction.Normalized() * GetCurrentMoveSpeedPxPerSec() * (float)delta;
        if ((SoulSimulation.IsPractice || !Patterns.DanmakuMyteProjectiles.Nudge(this, (float)delta)) && !slipped && direction != Vector2.Zero)
            ClampToPlayable();
    }

    /// <summary>青魂在正常时间沿用红魂的移动、慢走和场地作用。</summary>
    internal void TickRedMovement(double delta)
    {
        if (!ScriptedMotion)
            TickMovement(delta);
    }

    private float GetCurrentMoveSpeedPxPerSec()
    {
        var speed = MoveSpeedPxPerSec * _stackedSpeedMultiplier;
        if (!SoulSimulation.IsPractice)
        {
            speed *= Patterns.DanmakuBowlbugHoneyGround.MovementFactor(this);
            speed *= Patterns.DanmakuLouseWebGround.MovementFactor(this);
        }
        if (DanmakuInput.IsSlowMoveHeld())
            speed *= SlowMoveSpeedMultiplier;
        return speed;
    }

    /// <summary>彩色魂移速：在红魂基础上乘 <paramref name="colorMultiplier"/>（含酸液叠乘与 X 慢走）。</summary>
    internal float GetColorScaledMoveSpeedPxPerSec(float colorMultiplier) =>
        GetCurrentMoveSpeedPxPerSec() * colorMultiplier;

    private void SetFrameSignalConnected(bool connected)
    {
        if (!connected)
        {
            DisconnectProcessFrame();
            return;
        }

        if (!GodotObject.IsInstanceValid(Node) || !Node.IsInsideTree())
            return;

        var tree = Node.GetTree();
        if (tree == null)
            return;

        _processFrameTree = tree;
        _processFrameCallable ??= Callable.From(OnProcessFrameSignal);

        if (!tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
            tree.Connect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
    }

    private void DisconnectProcessFrame()
    {
        var disconnectTree = _processFrameTree;
        _processFrameTree = null;
        if (disconnectTree == null || !_processFrameCallable.HasValue)
            return;

        if (disconnectTree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
            disconnectTree.Disconnect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
    }

    private static Vector2 ReadMoveDirection() => DanmakuInput.ReadMoveDirection();

    private void ClampToPlayable()
    {
        if (ScriptedMotion)
            return;

        ClampPlayableAxes();
        if (!SoulSimulation.IsPractice) DanmakuSoulPushSolids.Resolve(this);
        ClampPlayableAxes();
    }

    /// <summary>盾等动态实心移动后把灵魂推出去，再夹回可玩区。</summary>
    internal void ResolvePushSolids()
    {
        if (!DanmakuSoulPushSolids.HasSolid)
            return;

        if (!SoulSimulation.IsPractice) DanmakuSoulPushSolids.Resolve(this);
        ClampPlayableAxes();
    }

    private void ClampPlayableAxes()
    {
        if (SpinFrame is { } spin)
        {
            var rect = GetPlayableClampWorldRect();
            var center = rect.GetCenter();
            Node.Position += spin.ClampHeart(center, rect.Size, center.X) - center;
            return;
        }

        if (_polygonPlayable is { Length: >= 3 })
        {
            ClampPolygonPlayable();
            return;
        }

        var bounds = GetPlayableClampBoundsInNode();
        if (_hasRotatedPlayable)
        {
            ClampToRotatedRect(bounds);
            ClampAxisLimitX(bounds);
            return;
        }

        if (_circlePlayableCenter is Vector2 circleCenter && _circlePlayableRadius > 0f)
        {
            var visualCenter = Node.Position + bounds.GetCenter();
            var halfDiag = bounds.Size.Length() * 0.5f;
            var maxDist = Mathf.Max(0f, _circlePlayableRadius - halfDiag);
            var offset = visualCenter - circleCenter;
            var dist = offset.Length();
            if (dist <= maxDist)
                return;

            var dir = dist > 0.001f ? offset / dist : Vector2.Zero;
            Node.Position += circleCenter + dir * maxDist - visualCenter;
            return;
        }

        Node.Position = new Vector2(
            Mathf.Clamp(
                Node.Position.X,
                _playableBounds.Position.X - bounds.Position.X,
                _playableBounds.End.X - bounds.End.X),
            Mathf.Clamp(
                Node.Position.Y,
                _playableBounds.Position.Y - bounds.Position.Y,
                _playableBounds.End.Y - bounds.End.Y));
        ClampAxisLimitX(bounds);
    }

    private void ClampToRotatedRect(Rect2 movementBounds)
    {
        var visualCenter = Node.Position + movementBounds.GetCenter();
        var half = _rotatedHalfExtents - movementBounds.Size * 0.5f;
        half = new Vector2(Mathf.Max(0f, half.X), Mathf.Max(0f, half.Y));
        var local = (visualCenter - _rotatedCenter).Rotated(-_rotatedAngleRadians);
        local = new Vector2(
            Mathf.Clamp(local.X, -half.X, half.X),
            Mathf.Clamp(local.Y, -half.Y, half.Y));
        var world = _rotatedCenter + local.Rotated(_rotatedAngleRadians);
        Node.Position += world - visualCenter;
    }

    private void ClampAxisLimitX(Rect2 movementBounds)
    {
        if (_axisMinCenterX == null && _axisMaxCenterX == null)
            return;

        var visualCenter = Node.Position + movementBounds.GetCenter();
        var x = visualCenter.X;
        if (_axisMinCenterX is float min)
            x = Mathf.Max(x, min);
        if (_axisMaxCenterX is float max)
            x = Mathf.Min(x, max);
        Node.Position += new Vector2(x - visualCenter.X, 0f);
    }

    /// <summary>战斗框位移后抵消灵魂随父节点平移，再按新边界夹紧（贴边挤压）。</summary>
    internal void CompensateArenaShift(Vector2 deltaGlobal)
    {
        if (deltaGlobal == Vector2.Zero)
            return;

        Node.GlobalPosition += deltaGlobal;
        ClampToPlayable();
    }
}
