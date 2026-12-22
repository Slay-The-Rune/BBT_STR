using System.Collections.Generic;
using System.Linq;
using BBT_STR.Combat.Patterns;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// Deltarune 式战斗框：居中悬浮于战斗场景，<see cref="Control.MouseFilterEnum.Ignore"/> 不挡手牌点击。
/// </summary>
internal sealed partial class DanmakuArena
{
    internal const string NodeName = "NDanmakuArena";

    internal const string ScenePath = "res://BBT_STR/scenes/NDanmakuArena.tscn";

    /// <summary>默认框体边长（像素）。</summary>
    internal const float ArenaSize = 360f;

    /// <summary><c>SlimesWeak</c> / <c>SlimesNormal</c>：外框在加宽 33% 后再加宽 20%，加高 15%。</summary>
    internal const float SlimeEncounterWidthScale = 1.33f * 1.2f;

    internal const float SlimeEncounterHeightScale = 1.15f;

    internal static Vector2 SlimeEncounterOuterSize =>
        new(ArenaSize * SlimeEncounterWidthScale, ArenaSize * SlimeEncounterHeightScale);

    /// <summary>
    /// 加高后会被当成大框，自动下移从 <see cref="VerticalOffsetPx"/> 降到 <see cref="LargeArenaVerticalOffsetPx"/>。
    /// 补回这个差值，框仍坐在原来的高度，只是上下各长出一半。
    /// </summary>
    internal static Vector2 SlimeEncounterLayoutOffset =>
        new(0f, VerticalOffsetPx - LargeArenaVerticalOffsetPx);

    /// <summary>底部预留给手牌 / 能量球区域的高度。</summary>
    internal const float HandReservedBottomPx = 300f;

    /// <summary>在自动居中结果上额外下移（像素）；增大 = 框更低。</summary>
    internal const float VerticalOffsetPx = 120f;

    /// <summary>大框时减少下移，避免底部顶到手牌区。</summary>
    internal const float LargeArenaVerticalOffsetPx = 36f;

    /// <summary>
    /// 橙魂扁框在自动布局之外再下移的像素。扁框比 360 高，会被当成大框，只加
    /// <see cref="LargeArenaVerticalOffsetPx"/>，结果偏上。这里再往下挪，给上方敌人和文字留空。
    /// 加大 = 更靠下；超出手牌区的部分会夹回去。
    /// </summary>
    internal const float OrangeSoulExtraDownPx = 120f;

    /// <summary>框内底色 alpha。DR growtangle 为不透明黑；半透明会透过火焰/半框露场景。</summary>
    internal const float InteriorAlpha = 1f;

    private const float BorderWidth = 12f;

    /// <summary>橙魂扁框的上下绿边。左右绿边藏到屏幕外，线本身要比默认方框细。</summary>
    private const float OrangeBorderThickness = 6f;

    /// <summary>
    /// 橙魂战斗区竖向高度，DR 像素。原作控制器约 180，上下间距再拉大 33%（×1.33 → 239.4）。
    /// 屏幕像素再乘 <see cref="DanmakuOrangeSoulAssets.PixelScale"/>（2）：内高 360 → 478.8。
    /// 上下边宽不乘这系数。左右宽度另算，也不乘。
    /// </summary>
    private const float OrangeInteriorHeightDr = 180f * 1.33f;

    private const float MinOuterSize = BorderWidth * 2f + 64f;

    private static readonly Color GreenBorder = new("00ff00");

    private static readonly Color InteriorFill = new(0f, 0f, 0f, InteriorAlpha);

    private Control _interior = null!;

    private float _outerWidth = ArenaSize;

    private float _outerHeight = ArenaSize;

    /// <summary>橙魂：屏宽扁框，只留上下绿边，左右绿边不画。</summary>
    private bool _orangeFrame;

    private bool _orangeFrameApplied;

    /// <summary>补间时临时指定的边框粗细（方框 12 → 橙魂 6）；null 时按框型。</summary>
    private float? _thicknessOverride;

    /// <summary>右边绿边打开的程度：0 完整，1 全开。中间时从中点往上下两端缩回。</summary>
    private float _rightOpen;

    /// <summary>补间时左边绿边的透明度。</summary>
    private float _leftAlpha = 1f;

    private ColorRect? _splitTop;

    private ColorRect? _splitBottom;

    private float FrameThickness => _thicknessOverride ?? (_orangeFrame ? OrangeBorderThickness : BorderWidth);

    internal Control Node { get; }

    /// <summary>当前外框尺寸（宽×高）。</summary>
    internal Vector2 OuterSize => new(_outerWidth, _outerHeight);

    private DanmakuArena(Control node) => Node = node;


    private readonly Dictionary<ulong, DanmakuSoul> _souls = new();

    private DanmakuBulletField _bulletField = null!;

    /// <summary>相对默认居中布局的累积位移；整场战斗内跨弹幕阶段保留。</summary>
    internal Vector2 LayoutOffset { get; private set; }

    internal Control Interior => _interior;

    /// <summary>本地玩家判定点；碰撞与输入均以此为准。</summary>
    internal DanmakuSoul? LocalSoul => TryGetSoulForPlayer(LocalContext.GetMe(CombatManager.Instance?.DebugOnlyGetState()));

    /// <summary>兼容旧调用；等同 <see cref="LocalSoul"/>。</summary>
    internal DanmakuSoul Soul => LocalSoul!;

    internal IReadOnlyCollection<DanmakuSoul> Souls => _souls.Values;

    internal DanmakuBulletField BulletField => _bulletField;

    internal DanmakuSplitSoulSession? SplitSouls { get; set; }

    /// <summary>
    /// 弹幕逻辑坐标系：原点在可玩区左上，尺寸同 <see cref="Interior"/>。
    /// 坐标可小于 0 或大于 Size，表示战斗框（可玩区）外；渲染不裁剪。
    /// </summary>
    internal Rect2 BulletCoordinateBounds => new(Vector2.Zero, _interior.Size);

    /// <summary>
    /// 按当前外框算出的可玩区。不读 <see cref="Interior"/> 的控件尺寸，避免场景里打包的 360 方框偏移没被改掉时还拿旧宽度贴墙。
    /// </summary>
    internal Rect2 PlayableBounds
    {
        get
        {
            var thickness = FrameThickness;
            var insetX = _orangeFrame ? 0f : thickness;
            return new Rect2(
                Vector2.Zero,
                new Vector2(
                    Mathf.Max(1f, _outerWidth - insetX * 2f),
                    Mathf.Max(1f, _outerHeight - thickness * 2f)));
        }
    }

    internal static DanmakuArena Create()
    {
        var arena = CreateFrame();
        arena.EnsureBulletField();
        arena.EnsureSouls();
        arena.SetMouseFilterRecursive(arena.Node, Control.MouseFilterEnum.Ignore);
        return arena;
    }

    // The touch editor uses this frame without binding players or starting combat services.
    internal static DanmakuArena CreateFrame() => TryCreateFromScene() ?? CreateProgrammatic();

    private static DanmakuArena? TryCreateFromScene()
    {
        if (!ResourceLoader.Exists(ScenePath))
            return null;

        var template = GD.Load<PackedScene>(ScenePath).Instantiate<Control>(PackedScene.GenEditState.Disabled);
        if (template.GetNodeOrNull("%Interior") is not Control interior)
        {
            template.QueueFree();
            return null;
        }

        var root = new Control
        {
            Name = NodeName,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = template.CustomMinimumSize,
        };

        foreach (var child in template.GetChildren())
        {
            template.RemoveChild(child);
            root.AddChildSafely(child);
        }

        template.QueueFree();
        var arena = new DanmakuArena(root);
        arena.WireInterior(interior);
        return arena;
    }

    private static DanmakuArena CreateProgrammatic()
    {
        var root = new Control
        {
            Name = NodeName,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(ArenaSize, ArenaSize),
        };
        var arena = new DanmakuArena(root);

        var border = new Control
        {
            Name = "Border",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(ArenaSize, ArenaSize),
        };
        border.AddChildSafely(CreateBorderRect(0f, 0f, ArenaSize, BorderWidth));
        border.AddChildSafely(CreateBorderRect(0f, ArenaSize - BorderWidth, ArenaSize, BorderWidth));
        border.AddChildSafely(CreateBorderRect(0f, 0f, BorderWidth, ArenaSize));
        border.AddChildSafely(CreateBorderRect(ArenaSize - BorderWidth, 0f, BorderWidth, ArenaSize));

        var interior = new ColorRect
        {
            Name = "Interior",
            UniqueNameInOwner = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = false,
            Color = InteriorFill,
            Position = new Vector2(BorderWidth, BorderWidth),
            Size = new Vector2(ArenaSize - BorderWidth * 2f, ArenaSize - BorderWidth * 2f),
        };

        root.AddChildSafely(border);
        root.AddChildSafely(interior);
        arena.WireInterior(interior);
        return arena;
    }

    private void WireInterior(Control interior)
    {
        _interior = interior;
        // 可玩区背景不裁剪子节点：弹幕 / 预警需绘制在框外（绽放、掠过等）。
        _interior.ClipContents = false;
        if (_interior is ColorRect colorRect)
            colorRect.Color = InteriorFill;
    }

    private void EnsureBulletField()
    {
        if (_bulletField != null && GodotObject.IsInstanceValid(_bulletField.Node))
            return;

        _bulletField = DanmakuBulletField.Create();
        _interior.AddChildSafely(_bulletField.Node);
        _bulletField.ConfigureBounds(BulletCoordinateBounds);
    }

    // No Player, combat listener, simulation lease or network identity in the settings UI.
    internal void AttachPracticeSoul(DanmakuSoul soul)
    {
        EnsureBulletField();
        _souls.Add(0, soul);
        soul.Node.ZIndex = 2;
        _interior.AddChild(soul.Node);
        soul.ConfigurePlayableBounds(PlayableBounds);
        soul.ResetToCenter();
        soul.StampActiveSoulColor();
    }

    private void EnsureSouls()
    {
        var playableBounds = new Rect2(Vector2.Zero, _interior.Size);
        var aliveNetIds = new HashSet<ulong>();

        foreach (var player in GetAliveCombatPlayers())
        {
            aliveNetIds.Add(player.NetId);

            if (!_souls.TryGetValue(player.NetId, out var soul) || !GodotObject.IsInstanceValid(soul.Node))
            {
                soul = DanmakuSoul.Create();
                soul.Node.Name = $"Soul_{player.NetId}";
                soul.Node.ZIndex = 2;
                _interior.AddChildSafely(soul.Node);
                soul.ConfigurePlayableBounds(playableBounds);
                soul.ResetToCenter();
                soul.SetInputEnabled(false);
                soul.SetSoulVisible(false);
                _souls[player.NetId] = soul;
            }
            else
            {
                soul.ConfigurePlayableBounds(playableBounds);
            }

            soul.BindPlayer(player);
        }

        foreach (var netId in _souls.Keys.ToList())
        {
            if (aliveNetIds.Contains(netId))
                continue;

            RemoveSoul(netId);
        }
    }

    internal DanmakuSoul? TryGetSoulForPlayer(Player? player) =>
        player == null ? null : _souls.GetValueOrDefault(player.NetId);

    internal DanmakuSoul? TryGetSoulForNetId(ulong playerNetId) =>
        _souls.GetValueOrDefault(playerNetId);

    /// <summary>从判定点容器移除并释放 soul（死亡演出结束后调用）。</summary>
    internal void RemoveSoul(ulong playerNetId)
    {
        if (!_souls.Remove(playerNetId, out var soul))
            return;

        SplitSouls?.RemovePlayer(soul);
        _bulletField?.DetachSoulIfMatches(soul);

        if (!GodotObject.IsInstanceValid(soul.Node))
            return;

        soul.SetDanmakuParticipation(false);
        soul.SetInputEnabled(false);
        soul.Node.QueueFree();
    }

    internal Vector2 GetPlayableCenterGlobal()
    {
        var center = DanmakuOrangeSoulGameplay.IsActive
            ? DanmakuOrangeSoulGameplay.GetAppearCenterLocal(_interior.Size)
            : DanmakuBowlbugBiteBox.TryGetActivePolygon(CombatManager.Instance?.DebugOnlyGetState()) is { Length: >= 3 } chewed
                ? DanmakuVineShamblerChompGeometry.SafeInteriorPoint(chewed, _interior.Size * 0.5f)
                : _interior.Size * 0.5f;
        return _interior.GetGlobalTransformWithCanvas() * center;
    }

    /// <summary>判定点过渡动画的父节点：使用不旋转的战斗场景，避免随战斗框旋转。</summary>
    internal Control GetSoulTransitionParent() => Node.GetParent() as Control ?? Node;

    /// <summary>等本场地退场后清理招式留下的框形。</summary>
    internal event Action? FrameHidden;

    internal void FlushFrameHiddenCallbacks()
    {
        var callbacks = FrameHidden;
        FrameHidden = null;
        if (callbacks == null)
            return;

        foreach (Action callback in callbacks.GetInvocationList())
        {
            try
            {
                callback();
            }
            catch (Exception ex)
            {
                MainFile.Logger.Error($"Arena after-frame cleanup failed: {ex}");
            }
        }
    }

    internal void FreeTransitionSouls()
    {
        foreach (var soul in _souls.Values)
        {
            var node = soul.Node;
            if (GodotObject.IsInstanceValid(node) && node.GetParent() != _interior && !node.IsQueuedForDeletion())
                node.QueueFree();
        }
    }

    internal async Task PlaySoulAppearAsync()
    {
        BindSoulsToPlayers();
        DanmakuGreenSoulTurn.OnArenaSoulsReady();
        if (DanmakuCelesteRoomHost.Active != null)
        {
            DanmakuSoulVisibility.ApplyToArena(this);
            return;
        }

        var transitionParent = GetSoulTransitionParent();
        var appearTasks = new List<Task>();

        foreach (var soul in _souls.Values)
        {
            soul.SetInputEnabled(false);
            soul.SetSoulVisible(false);

            if (!DanmakuGreenSoulTurn.ShouldAppear(soul))
                continue;

            if (DanmakuCelesteMapPattern.InstantSpawn)
            {
                soul.FinishAppearInInterior(_interior);
                soul.SetSoulVisible(false);
                continue;
            }

            var startGlobal = TryGetSoulAnchorGlobal(soul);
            if (startGlobal == null)
            {
                soul.ApplyDiveAppearFacing();
                soul.FinishAppearInInterior(_interior);
                soul.SetSoulVisible(true);
                continue;
            }

            _ = TaskHelper.RunSafely(DanmakuHeartOutlineBurst.PlayAsync(transitionParent, startGlobal.Value, DanmakuSoul.TransitionZIndex));
            appearTasks.Add(PlaySoulAppearFromAnchorAsync(soul, transitionParent, startGlobal.Value));
        }

        await Task.WhenAll(appearTasks);

        if (DanmakuArenaHost.IsCurrentArena(this))
            DanmakuSoulVisibility.ApplyToArena(this);
    }

    internal async Task PlaySoulDisappearAsync()
    {
        var transitionParent = GetSoulTransitionParent();
        var disappearTasks = new List<Task>();

        foreach (var soul in _souls.Values)
        {
            soul.SetInputEnabled(false);

            if (!soul.Node.Visible && !soul.ParticipatesInDanmaku)
            {
                soul.ResetToCenter();
                continue;
            }

            var endGlobal = TryGetSoulAnchorGlobal(soul);
            if (endGlobal == null)
            {
                soul.SetSoulVisible(false);
                soul.ResetToCenter();
                continue;
            }

            soul.PrepareForDisappear(transitionParent);
            disappearTasks.Add(PlaySoulDisappearToAnchorAsync(soul, transitionParent, endGlobal.Value));
        }

        if (disappearTasks.Count > 0)
            await Task.WhenAll(disappearTasks);
    }

    private Vector2? TryGetSoulAnchorGlobal(DanmakuSoul soul) =>
        soul.BoundPlayerNetId is ulong netId
            ? DanmakuPlayerAnchor.TryGetCenterGlobalForNetId(netId)
            : DanmakuPlayerAnchor.TryGetLocalPlayerCenterGlobal();

    private async Task PlaySoulAppearFromAnchorAsync(DanmakuSoul soul, Control transitionParent, Vector2 startGlobal)
    {
        var offset = soul.BoundPlayerNetId is ulong id
            ? DanmakuPhase.WorkOpenConfig?.SoulArrivals?.GetValueOrDefault(id) ?? Vector2.Zero
            : Vector2.Zero;
        Vector2 Destination() => GetPlayableCenterGlobal()
            + _interior.GetGlobalTransformWithCanvas().BasisXform(offset);
        await soul.PlayAppearAsync(transitionParent, startGlobal, Destination, AwaitTransitionFrameAsync);
        if (!GodotObject.IsInstanceValid(soul.Node) || soul.Node.IsQueuedForDeletion())
            return;
        soul.FinishAppearInInterior(_interior);
        if (offset != Vector2.Zero)
        {
            soul.Node.Position += offset;
            soul.ClampIntoPlayable();
        }
        soul.SetSoulVisible(true);
    }

    private async Task PlaySoulDisappearToAnchorAsync(DanmakuSoul soul, Control transitionParent, Vector2 endGlobal)
    {
        await soul.PlayDisappearAsync(
            transitionParent,
            endGlobal,
            AwaitTransitionFrameAsync,
            () => TaskHelper.RunSafely(DanmakuHeartOutlineBurst.PlayAsync(transitionParent, endGlobal, DanmakuSoul.TransitionZIndex)));

        if (!GodotObject.IsInstanceValid(soul.Node) || soul.Node.IsQueuedForDeletion())
            return;

        soul.ReturnToInteriorHidden(_interior);
    }

    internal Rect2 GetPlayableBounds() =>
        new(BorderWidth, BorderWidth, _outerWidth - BorderWidth * 2f, _outerHeight - BorderWidth * 2f);

    /// <summary>绿框边宽（半框切开时与默认框一致）。</summary>
    internal static float FrameBorderWidth => BorderWidth;

    /// <summary>当前框边厚度（含补间覆盖和橙框）。</summary>
    internal float CurrentFrameThickness => FrameThickness;

    /// <summary>当前框边颜色，取框节点下第一块色块；没有就按默认绿框。</summary>
    internal Color CurrentFrameColor
    {
        get
        {
            if (Node.GetNodeOrNull<Control>("Border") is { } border)
            {
                foreach (var child in border.GetChildren())
                {
                    if (child is ColorRect rect && rect.Visible)
                        return rect.Color;
                }
            }

            return GreenBorder;
        }
    }

    internal static float OrangeFrameBorderWidth => OrangeBorderThickness;

    internal static Color FrameGreen => GreenBorder;

    internal static Color FrameInteriorFill => InteriorFill;

    internal void ConstrainVantomSpinSouls()
    {
        foreach (var soul in Souls)
            if (soul.SpinFrame != null && soul.ParticipatesInDanmaku)
                soul.ConstrainSpinPair();
    }

    /// <summary>隐藏或恢复默认绿框与可玩区底色（切开半框自行绘制时用）。</summary>
    internal void SetDefaultChromeVisible(bool visible)
    {
        if (Node.GetNodeOrNull<Control>("Border") is { } border)
            border.Visible = visible;

        if (_interior is ColorRect fill)
            fill.Color = visible ? InteriorFill : new Color(0f, 0f, 0f, 0f);
    }

    internal void SetInteriorFill(Color color)
    {
        if (_interior is ColorRect fill)
            fill.Color = color;
    }

    internal void SetInteriorClip(bool clip)
    {
        if (GodotObject.IsInstanceValid(_interior))
            _interior.ClipContents = clip;
    }

    /// <summary>恢复默认 360 方框，四边绿框都画。</summary>
    internal void ResetOuterSize()
    {
        _orangeFrame = false;
        SetOuterSize(ArenaSize, ArenaSize);
    }

    /// <summary>
    /// 橙魂战斗框：宽等于视口（原作 <c>image_xscale = camerawidth / 75</c>，左右绿边落到屏幕外），
    /// 高是 <see cref="OrangeInteriorHeightDr"/> 乘心的 2 倍像素，再加上两条橙框边。
    /// </summary>
    internal Vector2 ComputeOrangeSoulOuterSize()
    {
        var viewport = ResolveViewportSize();
        var width = Mathf.Max(viewport.X, MinOuterSize);
        var interiorH = OrangeInteriorHeightDr * DanmakuOrangeSoulAssets.PixelScale;
        var height = interiorH + OrangeBorderThickness * 2f;
        var maxH = Mathf.Max(OrangeBorderThickness * 2f + 120f, viewport.Y - HandReservedBottomPx - 16f);
        height = Mathf.Clamp(height, OrangeBorderThickness * 2f + 120f, maxH);
        return new Vector2(width, height);
    }

    /// <summary>开橙魂扁框或恢复四边方框。尺寸变化时由 <see cref="SetOuterSize"/> 套用。</summary>
    internal void SetOrangeFrame(bool enabled) => _orangeFrame = enabled;

    /// <summary>橙魂扁框下移 <see cref="OrangeSoulExtraDownPx"/>，底部停在手牌区之上。</summary>
    internal void ApplyOrangeSoulDownOffset() => ApplyDownOffset(OrangeSoulExtraDownPx);

    /// <summary>在默认居中位置上再下移，底部停在手牌区之上。放不下时收到贴着手牌区。</summary>
    internal void ApplyDownOffset(float desiredDownPx)
    {
        var viewport = ResolveViewportSize();
        var defaultPos = ComputeDefaultLayoutPosition(viewport, _outerWidth, _outerHeight);
        var maxDown = viewport.Y - HandReservedBottomPx - 8f - defaultPos.Y - _outerHeight;
        var down = Mathf.Clamp(desiredDownPx, 0f, Mathf.Max(0f, maxDown));
        ApplyLayoutOffset(new Vector2(0f, down));
    }

    /// <summary>
    /// 只改外框高度，底边钉在屏幕上原处（id=64 鹿把框顶往下压）。
    /// 返回框顶下移了多少：变矮为正。框内坐标的原点跟着框顶走，屏幕上不动的东西要减去这个值。
    /// </summary>
    internal float SetOuterHeightKeepBottom(float height)
    {
        // 用实际画出来的底边。只改 Position 时 Godot 会留着旧的底边偏移，增高就变成底边往下长。
        var bottom = Node.Position.Y + Node.Size.Y;
        var before = _outerHeight;
        SetOuterSize(_outerWidth, height, allowThinHeight: true);
        if (Node.IsInsideTree())
            PinTopLeft(new Vector2(Node.Position.X, bottom - _outerHeight));

        return before - _outerHeight;
    }

    /// <summary>
    /// 只改外框高度，框顶钉在屏幕上原处（id=64 灵魂把底边往下踹）。
    /// 底边没有下限，手牌区挡不住，冲撞照样把底边往下移。框内坐标原点不动。
    /// </summary>
    internal void SetOuterHeightKeepTop(float height)
    {
        var top = Node.Position.Y;
        SetOuterSize(_outerWidth, height, allowThinHeight: true);
        if (Node.IsInsideTree())
            PinTopLeft(new Vector2(Node.Position.X, top));
    }

    /// <summary>
    /// 开框用的纵向偏移：底边停在手牌区上方 <paramref name="bottomGapPx"/> 处，给「把底边往下踹」留空。
    /// 顶边不低于屏幕。正值下移，负值上移。
    /// </summary>
    internal static Vector2 ComputeOffsetLeavingBottomGap(Vector2 viewport, Vector2 outerSize, float bottomGapPx)
    {
        var defaultPos = ComputeDefaultLayoutPosition(viewport, outerSize.X, outerSize.Y);
        var maxBottom = viewport.Y - HandReservedBottomPx - 8f;
        var down = maxBottom - bottomGapPx - (defaultPos.Y + outerSize.Y);
        if (defaultPos.Y + down < 8f)
            down = 8f - defaultPos.Y;
        return new Vector2(0f, down);
    }

    /// <summary>纵向挪框。正值下移并停在手牌区之上，负值上移并停在屏幕顶边之下。</summary>
    internal void ApplyVerticalOffset(float dy)
    {
        if (dy >= 0f)
        {
            ApplyDownOffset(dy);
            return;
        }

        var viewport = ResolveViewportSize();
        var defaultPos = ComputeDefaultLayoutPosition(viewport, _outerWidth, _outerHeight);
        var lifted = Mathf.Max(dy, 8f - defaultPos.Y);
        ApplyLayoutOffset(new Vector2(LayoutOffset.X, lifted));
    }

    /// <summary>先把左上角放到 <paramref name="topLeft"/>，再重写尺寸，避免底边偏移被留在旧位置。</summary>
    private void PinTopLeft(Vector2 topLeft)
    {
        Node.Position = topLeft;
        Node.Size = new Vector2(_outerWidth, _outerHeight);
        var drift = Node.Position - topLeft;
        if (drift.LengthSquared() > 0.25f)
        {
            Node.Position = topLeft - drift;
            Node.Size = new Vector2(_outerWidth, _outerHeight);
        }

        var viewport = ResolveViewportSize();
        var defaultPos = ComputeDefaultLayoutPosition(viewport, _outerWidth, _outerHeight);
        LayoutOffset = Node.Position - defaultPos;
    }

    /// <summary>
    /// 蓝魂测试框：高度接近原「近全屏」方框，宽度几乎拉满视口（左右仅留小边距）。
    /// </summary>
    internal Vector2 ComputeBlueSoulTestOuterSize()
    {
        var viewport = ResolveViewportSize();
        const float marginX = 16f;
        const float marginY = 16f;
        var maxW = viewport.X - marginX * 2f;
        var maxH = viewport.Y - HandReservedBottomPx - LargeArenaVerticalOffsetPx - marginY;
        var height = Mathf.Max(ArenaSize, Mathf.Min(maxW, maxH));
        var width = Mathf.Max(height, maxW);
        return new Vector2(width, height);
    }

    internal Vector2 ComputeHunterOuterSize()
    {
        var available = ResolveViewportSize() - new Vector2(48, HandReservedBottomPx + LargeArenaVerticalOffsetPx + 26);
        var size = Celeste.HunterKillerMaze.RoomSize;
        var fit = Mathf.Min(available.X / size.X, available.Y / size.Y);
        var scale = Mathf.Clamp(Mathf.Floor(fit * 2) * 0.5f, 1f, DanmakuBlueSoulGameplay.FeelScale);
        DanmakuBlueSoulGameplay.SetWorldScale(scale);
        return size * scale + Vector2.One * FrameBorderWidth * 2;
    }

    /// <summary>按蔚蓝 320×180 机位与视口选择倍率，并写成蓝魂 <see cref="DanmakuBlueSoulGameplay.WorldScale"/>。</summary>
    internal Vector2 ComputeCelesteMapOuterSize()
    {
        DanmakuCelesteSession.EnsureTestMap();
        var scale = DanmakuCelesteSession.PickWorldScale(ResolveViewportSize());
        DanmakuBlueSoulGameplay.SetWorldScale(scale);
        return DanmakuCelesteSession.ComputeOuterSize(scale);
    }

    /// <summary>
    /// 蛮兽撕扯扁框：高度对齐 <c>strike_*</c>（56px）好让爪痕从上扫到下；
    /// 宽度略长于默认框，至少排下 7 格贴图宽。
    /// </summary>
    internal Vector2 ComputeMawlerCorridorOuterSize() =>
        DanmakuMawlerCorridor.ComputeOuterSize();

    /// <summary>设置正方形外框边长。</summary>
    internal void SetOuterSize(float outerSize) => SetOuterSize(outerSize, outerSize);

    /// <summary>
    /// 设置外框宽高，同步边框 / 可玩区 / 灵魂边界 / 弹场坐标，并重新居中布局。
    /// <paramref name="allowTight"/>：宽高都只保证放得下判定框（仪式兽开局那种刚好包住心的小框）。
    /// </summary>
    internal void SetOuterSize(float width, float height, bool allowThinHeight = false, bool allowTight = false)
    {
        var tightMin = BorderWidth * 2f + Mathf.Max(DanmakuSoul.HitboxSize.X, DanmakuSoul.HitboxSize.Y);
        width = Mathf.Max(allowTight ? tightMin : MinOuterSize, width);
        var minHeight = allowTight
            ? tightMin
            : allowThinHeight
                ? BorderWidth * 2f + DanmakuSoul.HitboxSize.Y
                : MinOuterSize;
        height = Mathf.Max(minHeight, height);
        var frameChanged = _orangeFrameApplied != _orangeFrame;
        if (frameChanged
            || !Mathf.IsEqualApprox(_outerWidth, width)
            || !Mathf.IsEqualApprox(_outerHeight, height))
        {
            _outerWidth = width;
            _outerHeight = height;
            ApplyOuterSizeToNodes();
        }

        ConfigureContentBounds();
        _layoutViewportInitialized = false;
        SyncLayoutToViewport();
    }

    private void ConfigureContentBounds()
    {
        var playableBounds = new Rect2(Vector2.Zero, _interior.Size);
        foreach (var soul in _souls.Values)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            soul.ConfigurePlayableBounds(playableBounds);
        }

        if (_bulletField != null && GodotObject.IsInstanceValid(_bulletField.Node))
            _bulletField.ConfigureBounds(BulletCoordinateBounds);
    }

    /// <summary>设置外框尺寸。</summary>
    internal void SetOuterSize(Vector2 size, bool allowThinHeight = false, bool allowTight = false) =>
        SetOuterSize(size.X, size.Y, allowThinHeight, allowTight);

    internal void SetOuterSizeAroundCenter(Vector2 size, Vector2 center)
    {
        var previousOrigin = Node.Position + _interior.Position;
        SetOuterSize(size);
        PinTopLeft(center - OuterSize * 0.5f);
        var shift = previousOrigin - (Node.Position + _interior.Position);
        foreach (var soul in _souls.Values)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            soul.ShiftPlayableBy(shift);
            soul.ClampIntoPlayable();
        }
    }

    private void ApplyOuterSizeToNodes()
    {
        var sizeVec = new Vector2(_outerWidth, _outerHeight);
        Node.CustomMinimumSize = sizeVec;
        Node.Size = sizeVec;

        if (Node.GetNodeOrNull<Control>("Border") is { } border)
        {
            border.CustomMinimumSize = sizeVec;
            border.Size = sizeVec;
            ApplyBorderRectSizes(border, _outerWidth, _outerHeight);
        }

        var thickness = FrameThickness;
        var insetX = _orangeFrame ? 0f : thickness;
        var interiorSize = new Vector2(_outerWidth - insetX * 2f, _outerHeight - thickness * 2f);
        // 锚点钉死在左上，再用偏移写出尺寸。只设 Size 时，场景里打包的 offset 有时会在下一帧把可玩区弹回 360 方框。
        _interior.AnchorLeft = 0f;
        _interior.AnchorTop = 0f;
        _interior.AnchorRight = 0f;
        _interior.AnchorBottom = 0f;
        _interior.OffsetLeft = insetX;
        _interior.OffsetTop = thickness;
        _interior.OffsetRight = insetX + interiorSize.X;
        _interior.OffsetBottom = thickness + interiorSize.Y;
        if (_orangeFrame)
        {
            if (Node.GetNodeOrNull<Control>("Border") is { } chrome)
                chrome.Visible = true;
            if (_interior is ColorRect fill)
                fill.Color = InteriorFill;
            _interior.ClipContents = false;
        }

        SetSideBordersVisible(!_orangeFrame);
        _orangeFrameApplied = _orangeFrame;
        ApplyEdgeOverrides();
    }

    /// <summary>
    /// 打开 / 合上右边绿边（仪式兽开局小框，橙魂冲出去那一下）。0 完整，1 全开；
    /// 中间值时右边分成上下两截，从中点往两端缩回。橙魂扁框本来就没有左右边，不受影响。
    /// </summary>
    internal void SetRightEdgeOpen(float open)
    {
        _rightOpen = Mathf.Clamp(open, 0f, 1f);
        ApplyEdgeOverrides();
    }

    internal float RightEdgeOpen => _rightOpen;

    /// <summary>
    /// 补间里的一帧：外框尺寸、左上角（房间坐标）、边框粗细、左边透明度一次设好，灵魂边界和弹场坐标跟着更新。
    /// 不改框型；补间结束后由调用方切到目标框型并 <see cref="ClearFrameOverrides"/>。
    /// </summary>
    internal void SetTweenFrame(Vector2 size, Vector2 topLeft, float thickness, float leftAlpha)
    {
        _thicknessOverride = thickness;
        _leftAlpha = Mathf.Clamp(leftAlpha, 0f, 1f);
        _outerWidth = Mathf.Max(thickness * 2f + 1f, size.X);
        _outerHeight = Mathf.Max(thickness * 2f + 1f, size.Y);
        ApplyOuterSizeToNodes();
        ConfigureContentBounds();
        LayoutOffset = topLeft - ComputeDefaultLayoutPosition(ResolveViewportSize(), _outerWidth, _outerHeight);
        if (Node.IsInsideTree())
            UpdatePositionFromLayoutOffset(ResolveViewportSize());
    }

    /// <summary>清掉补间和开边留下的临时状态（粗细、左边透明度、右边开口）。</summary>
    internal void ClearFrameOverrides()
    {
        _thicknessOverride = null;
        _leftAlpha = 1f;
        _rightOpen = 0f;
        ApplyEdgeOverrides();
    }

    /// <summary>橙魂扁框按 <paramref name="size"/> 摆好后的左上角（房间坐标），与 <see cref="ApplyOrangeSoulDownOffset"/> 同一套下移。</summary>
    internal Vector2 ComputeOrangeFrameTopLeft(Vector2 size)
    {
        var viewport = ResolveViewportSize();
        var defaultPos = ComputeDefaultLayoutPosition(viewport, size.X, size.Y);
        var maxDown = viewport.Y - HandReservedBottomPx - 8f - defaultPos.Y - size.Y;
        return defaultPos + new Vector2(0f, Mathf.Clamp(OrangeSoulExtraDownPx, 0f, Mathf.Max(0f, maxDown)));
    }

    private void ApplyEdgeOverrides()
    {
        if (Node.GetNodeOrNull<Control>("Border") is not { } border || border.GetChildCount() < 4)
            return;

        var square = !_orangeFrame;
        if (border.GetChild(2) is CanvasItem left)
            left.Modulate = new Color(1f, 1f, 1f, square ? _leftAlpha : 1f);
        if (border.GetChild(3) is CanvasItem right)
            right.Visible = square && _rightOpen <= 0f;

        var split = square && _rightOpen > 0f && _rightOpen < 1f;
        if (!split)
        {
            if (_splitTop != null && GodotObject.IsInstanceValid(_splitTop))
                _splitTop.Visible = false;
            if (_splitBottom != null && GodotObject.IsInstanceValid(_splitBottom))
                _splitBottom.Visible = false;
            return;
        }

        if (_splitTop == null || !GodotObject.IsInstanceValid(_splitTop))
        {
            _splitTop = CreateBorderRect(0f, 0f, 1f, 1f);
            _splitTop.Name = "RightSplitTop";
            border.AddChildSafely(_splitTop);
        }

        if (_splitBottom == null || !GodotObject.IsInstanceValid(_splitBottom))
        {
            _splitBottom = CreateBorderRect(0f, 0f, 1f, 1f);
            _splitBottom.Name = "RightSplitBottom";
            border.AddChildSafely(_splitBottom);
        }

        var t = FrameThickness;
        var half = Mathf.Max(t, _outerHeight * 0.5f * (1f - _rightOpen));
        _splitTop.Visible = true;
        _splitTop.Position = new Vector2(_outerWidth - t, 0f);
        _splitTop.Size = new Vector2(t, half);
        _splitBottom.Visible = true;
        _splitBottom.Position = new Vector2(_outerWidth - t, _outerHeight - half);
        _splitBottom.Size = new Vector2(t, half);
    }

    private void ApplyBorderRectSizes(Control border, float width, float height)
    {
        var thickness = FrameThickness;
        if (border.GetNodeOrNull<Control>("Top") is { } top)
        {
            top.Position = Vector2.Zero;
            top.Size = new Vector2(width, thickness);
        }

        if (border.GetNodeOrNull<Control>("Bottom") is { } bottom)
        {
            bottom.Position = new Vector2(0f, height - thickness);
            bottom.Size = new Vector2(width, thickness);
        }

        if (border.GetNodeOrNull<Control>("Left") is { } left)
        {
            left.Position = Vector2.Zero;
            left.Size = new Vector2(thickness, height);
        }

        if (border.GetNodeOrNull<Control>("Right") is { } right)
        {
            right.Position = new Vector2(width - thickness, 0f);
            right.Size = new Vector2(thickness, height);
        }

        // 程序化创建时子节点无名称：按顺序 Top/Bottom/Left/Right。
        if (border.GetNodeOrNull("Top") != null)
            return;

        var children = border.GetChildren();
        if (children.Count < 4)
            return;

        if (children[0] is Control t)
        {
            t.Position = Vector2.Zero;
            t.Size = new Vector2(width, thickness);
        }

        if (children[1] is Control b)
        {
            b.Position = new Vector2(0f, height - thickness);
            b.Size = new Vector2(width, thickness);
        }

        if (children[2] is Control l)
        {
            l.Position = Vector2.Zero;
            l.Size = new Vector2(thickness, height);
        }

        if (children[3] is Control r)
        {
            r.Position = new Vector2(width - thickness, 0f);
            r.Size = new Vector2(thickness, height);
        }
    }

    private void SetSideBordersVisible(bool visible)
    {
        if (Node.GetNodeOrNull<Control>("Border") is not { } border)
            return;

        if (border.GetNodeOrNull<CanvasItem>("Left") is { } left)
            left.Visible = visible;
        else if (border.GetChildCount() >= 4 && border.GetChild(2) is CanvasItem fallbackLeft)
            fallbackLeft.Visible = visible;

        if (border.GetNodeOrNull<CanvasItem>("Right") is { } right)
            right.Visible = visible;
        else if (border.GetChildCount() >= 4 && border.GetChild(3) is CanvasItem fallbackRight)
            fallbackRight.Visible = visible;
    }

    internal void ResetSouls()
    {
        if (_bulletField != null && GodotObject.IsInstanceValid(_bulletField.Node))
            _bulletField.EndSimulation();

        EnsureSouls();
        foreach (var soul in _souls.Values)
        {
            soul.ResetArenaScale();
            soul.ResetToCenter();
        }
        BindSoulsToPlayers();
    }

    internal void BindSoulsToPlayers()
    {
        EnsureSouls();

        foreach (var player in GetAliveCombatPlayers())
        {
            if (_souls.TryGetValue(player.NetId, out var soul))
                soul.BindPlayer(player);
        }
    }

    internal bool SoulInputLocked { get; set; }

    internal void SetSoulsInputEnabled(bool enabled)
    {
        if (enabled && SoulInputLocked)
            return;

        foreach (var soul in _souls.Values)
        {
            soul.SetInputEnabled(enabled && soul.IsBoundToLocalPlayer() && soul.ParticipatesInDanmaku);
            soul.SetNetworkDisplayEnabled(enabled && !soul.IsBoundToLocalPlayer() && soul.ParticipatesInDanmaku);
        }

        if (enabled)
        {
            DanmakuSoulVisibility.ApplyToArena(this);
            DanmakuSoulPositionSync.Begin(this);
            DanmakuSoulVisibility.Begin(this);
            DanmakuGreenSoulGameplay.OnPhaseEntered();
            DanmakuPurpleSoulGameplay.OnPhaseEntered();
        }
        else
        {
            DanmakuSoulPositionSync.End();
            DanmakuSoulVisibility.End();
        }
    }

    internal void SetAllSoulsVisible(bool visible)
    {
        foreach (var soul in _souls.Values)
            soul.SetSoulVisible(visible);
    }

    internal void PrepareSoulsHidden()
    {
        foreach (var soul in _souls.Values)
        {
            soul.SetInputEnabled(false);
            soul.SetNetworkDisplayEnabled(false);
            soul.SetSoulVisible(false);
        }

        DanmakuSoulPositionSync.End();
        DanmakuSoulVisibility.End();
    }

    internal void SyncLayoutToViewport()
    {
        if (!Node.IsInsideTree())
            return;

        var viewport = ResolveViewportSize();

        if (!_layoutViewportInitialized || _layoutViewportSize != viewport)
        {
            Node.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
            Node.Size = new Vector2(_outerWidth, _outerHeight);
            _layoutViewportSize = viewport;
            _layoutViewportInitialized = true;
        }

        UpdatePositionFromLayoutOffset(viewport);
    }

    internal void AddLayoutOffset(Vector2 delta) => LayoutOffset += delta;

    internal void ApplyLayoutOffset(Vector2 offset)
    {
        LayoutOffset = offset;
        if (!Node.IsInsideTree())
            return;

        UpdatePositionFromLayoutOffset(ResolveViewportSize());
    }

    internal void ResetLayoutOffset()
    {
        LayoutOffset = Vector2.Zero;
        _layoutViewportInitialized = false;
    }

    private Vector2 _layoutViewportSize;

    private bool _layoutViewportInitialized;

    private void UpdatePositionFromLayoutOffset(Vector2 viewport) =>
        Node.Position = ComputeDefaultLayoutPosition(viewport, _outerWidth, _outerHeight) + LayoutOffset;

    private Vector2 ResolveViewportSize()
    {
        if (Node.IsInsideTree())
        {
            var viewport = Node.GetViewportRect().Size;
            if (viewport != Vector2.Zero)
                return viewport;
        }

        return NGame.Instance?.GetViewportRect().Size ?? new Vector2(1920f, 1080f);
    }

    private static Vector2 ComputeDefaultLayoutPosition(Vector2 viewport, float outerWidth, float outerHeight)
    {
        var verticalOffset = outerHeight > ArenaSize + 1f
            ? LargeArenaVerticalOffsetPx
            : VerticalOffsetPx;
        return new(
            (viewport.X - outerWidth) * 0.5f,
            Mathf.Max(0f, (viewport.Y - HandReservedBottomPx - outerHeight) * 0.5f) + verticalOffset);
    }

    /// <summary>把可玩区中心的全局 Y 对齐到目标高度；受手牌区与屏幕顶边夹紧。</summary>
    internal Vector2 ComputeLayoutOffsetToAlignInteriorCenterY(
        float globalY,
        float? handReservedBottomPx = null)
    {
        var viewport = ResolveViewportSize();
        var defaultPos = ComputeDefaultLayoutPosition(viewport, _outerWidth, _outerHeight);
        var interiorCenterY = defaultPos.Y + _interior.Position.Y + _interior.Size.Y * 0.5f;
        var desired = globalY - interiorCenterY;
        var handReserve = handReservedBottomPx ?? HandReservedBottomPx;
        var maxDown = viewport.Y - handReserve - 8f - defaultPos.Y - _outerHeight;
        var maxUp = 8f - defaultPos.Y;
        if (maxDown < maxUp)
            return Vector2.Zero;

        return new Vector2(0f, Mathf.Clamp(desired, maxUp, maxDown));
    }

    /// <summary>
    /// 开框前（框可能还没建）算布局偏移：让外框 <paramref name="outerSize"/> 的中心落到房间坐标 <paramref name="center"/>。
    /// 夹在屏幕内、手牌区之上。仪式兽开局小框用。
    /// </summary>
    internal static Vector2 ComputeLayoutOffsetForCenter(Vector2 viewport, Vector2 outerSize, Vector2 center)
    {
        const float margin = 8f;
        var maxX = Mathf.Max(margin, viewport.X - outerSize.X - margin);
        var maxY = Mathf.Max(margin, viewport.Y - HandReservedBottomPx - margin - outerSize.Y);
        var topLeft = center - outerSize * 0.5f;
        topLeft = new Vector2(Mathf.Clamp(topLeft.X, margin, maxX), Mathf.Clamp(topLeft.Y, margin, maxY));
        return topLeft - ComputeDefaultLayoutPosition(viewport, outerSize.X, outerSize.Y);
    }

    internal void ListenForViewportResize()
    {
        if (!Node.IsInsideTree())
            return;

        var viewport = Node.GetViewport();
        if (viewport == null)
            return;

        viewport.Connect(Viewport.SignalName.SizeChanged, Callable.From(SyncLayoutToViewport));
    }

    private static IEnumerable<Player> GetAliveCombatPlayers()
    {
        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        if (combatState == null)
            yield break;

        foreach (var player in combatState.Players)
        {
            if (player.Creature is { IsDead: false })
                yield return player;
        }
    }

    private static ColorRect CreateBorderRect(float x, float y, float width, float height) =>
        new()
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = GreenBorder,
            Position = new Vector2(x, y),
            Size = new Vector2(width, height),
        };

    private void SetMouseFilterRecursive(Node node, Control.MouseFilterEnum filter)
    {
        if (node is Control control)
            control.MouseFilter = filter;

        foreach (var child in node.GetChildren())
            SetMouseFilterRecursive(child, filter);
    }
}
