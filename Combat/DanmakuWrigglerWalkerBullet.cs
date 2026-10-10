using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace BBT_STR.Combat;

/// <summary>
/// 污秽啃咬缩小扭动虫：上下两行对向平移，循环入场；不可消弹。
/// </summary>
internal static class DanmakuWrigglerWalkerBullet
{
    internal const string TypeId = "phrog_wriggler_walker";

    internal const string VisualsScenePath = "res://scenes/creature_visuals/wriggler.tscn";

    internal const float GrazePoints = 2f;

    /// <summary>原版 <c>wriggler.tscn</c> Bounds 高度。</summary>
    internal const float NativeBoundsHeight = 148f;

    /// <summary>原版 Bounds 宽度。</summary>
    internal const float NativeBoundsWidth = 180f;

    /// <summary>原版 <c>CenterPos</c> 距脚底，用来把判定对准虫身而不是整块 Bounds 空白。</summary>
    internal const float NativeBodyCenterYFromFeet = 64f;

    /// <summary>相对缩小后 Bounds：原版框比虫身宽很多，宽度贴虫身；高度由 pattern 封住两行夹缝。</summary>
    internal const float HitboxWidthScale = 0.4f;

    internal const string VisualChildName = "WrigglerVisual";

    internal static DanmakuBullet Create(
        Vector2 position,
        Vector2 visualSize,
        Vector2 hitboxSize,
        float speedPxPerSec,
        float laneLeft,
        float laneRight,
        bool faceRight,
        int damage)
    {
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = position,
            Velocity = new Vector2(speedPxPerSec, 0f),
            VisualSize = visualSize,
            HitboxSize = hitboxSize,
            TexturePath = string.Empty,
            FlipHorizontal = faceRight,
            GrazePoints = GrazePoints,
            Indestructible = true,
            Damage = damage,
            WrigglerWalkerRuntime = new DanmakuWrigglerWalkerRuntime
            {
                LaneLeft = laneLeft,
                LaneRight = laneRight,
                Period = laneRight - laneLeft + visualSize.X,
            },
        };
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var centerFromFeet = NativeBodyCenterYFromFeet / NativeBoundsHeight;
        var center = new Vector2(
            bullet.Position.X + bullet.VisualSize.X * 0.5f,
            bullet.Position.Y + bullet.VisualSize.Y * (1f - centerFromFeet));
        return new Rect2(center - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        var rt = bullet.WrigglerWalkerRuntime;
        if (rt == null)
            return;

        var period = rt.Period > 0.01f
            ? rt.Period
            : rt.LaneRight - rt.LaneLeft + bullet.VisualSize.X;
        bullet.Position += new Vector2(bullet.Velocity.X * delta, 0f);
        var wrapped = false;
        while (bullet.Velocity.X > 0f && bullet.Position.X > rt.LaneRight)
        {
            bullet.Position = new Vector2(bullet.Position.X - period, bullet.Position.Y);
            wrapped = true;
        }

        while (bullet.Velocity.X < 0f && bullet.Position.X + bullet.VisualSize.X < rt.LaneLeft)
        {
            bullet.Position = new Vector2(bullet.Position.X + period, bullet.Position.Y);
            wrapped = true;
        }

        if (wrapped)
            bullet.HitPlayerNetIds.Clear();
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        node.Position = data.Position;
        node.Size = data.VisualSize;
        node.CustomMinimumSize = data.VisualSize;

        var visuals = node.GetNodeOrNull<NCreatureVisuals>(VisualChildName);
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
            return;

        var rt = data.WrigglerWalkerRuntime;
        if (rt is { IdleStarted: false })
            rt.IdleStarted = TryStartIdle(visuals);
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            Position = data.Position,
            ClipContents = false,
        };

        if (!ResourceLoader.Exists(VisualsScenePath))
            return node;

        var scene = GD.Load<PackedScene>(VisualsScenePath);
        var visuals = scene?.Instantiate<NCreatureVisuals>(PackedScene.GenEditState.Disabled);
        if (visuals == null)
            return node;

        visuals.Name = VisualChildName;
        var scale = data.VisualSize.Y / NativeBoundsHeight;
        var sign = data.FlipHorizontal ? -1f : 1f;
        visuals.Scale = new Vector2(sign * scale, scale);
        visuals.Position = new Vector2(data.VisualSize.X * 0.5f, data.VisualSize.Y);
        visuals.Ready += () => TryStartIdle(visuals);
        node.AddChildSafely(visuals);
        return node;
    }

    private static bool TryStartIdle(NCreatureVisuals visuals)
    {
        try
        {
            if (!GodotObject.IsInstanceValid(visuals) || !visuals.IsNodeReady())
                return false;

            var spineNode = GetSpineSpriteNode(visuals);
            if (spineNode == null)
                return false;

            var state = spineNode.Call("get_animation_state").AsGodotObject();
            if (state == null)
                return false;

            // MegaSpine Binding.Call(method, Variant[]) 会让 GDExtension 收到 0 个参数。
            state.Callv("set_animation", ["idle_loop", true, 0]);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static Node? GetSpineSpriteNode(NCreatureVisuals visuals)
    {
        var body = visuals.GetNodeOrNull<Node>("%Visuals");
        if (body != null && body.GetClass() == "SpineSprite")
            return body;
        return null;
    }
}

internal sealed class DanmakuWrigglerWalkerRuntime
{
    internal float LaneLeft { get; init; }

    internal float LaneRight { get; init; }

    internal float Period { get; init; }

    internal bool IdleStarted { get; set; }
}
