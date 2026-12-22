using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 紫魂：心锁在轨道上。横轨左右滑行、上下换轨；格子一次跳一格。
/// <c>sc purple</c> 用横轨。<c>dm 1002 0</c> 练横轨，<c>dm 1003 0</c> 练格子。
/// </summary>
internal static class DanmakuPurpleSoulGameplay
{
    private static Session Data => SoulSimulation.State<Session>();

    private sealed class Session
    {
        internal readonly DanmakuPurpleSoulMotion Motion = new();
        internal Control? Tracks;
        internal TextureRect? Box;
        internal Node2D? HopPulse;
        internal void Draw() => DrawHopPulse(this);
        internal Vector2 HopPulseCenter;
        internal float HopPulseRemaining;
        internal float BgY = -27f;
        internal DanmakuPurpleSoulMode Mode = DanmakuPurpleSoulMode.Rails;
        internal bool ModeLatched;
        internal bool Ready;
        internal Rect2 Travel;
        internal Rect2 Full;
    }

    internal const int RailsPatternId = 1002;

    internal const int GridPatternId = 1003;

    private const float HopPulseSeconds = 0.16f;

    private static readonly Color HopPulseColor = new("d378f0");

    internal static bool IsActive =>
        DanmakuSoulColorOverride.TryGetActive(out var color) && color == DanmakuSoulColor.Purple;

    internal static DanmakuPurpleSoulMode Mode => Data.Mode;

    internal static void SetMode(DanmakuPurpleSoulMode mode)
    {
        if (Data.ModeLatched && Data.Mode == mode)
            return;

        Data.Mode = mode;
        Data.ModeLatched = true;
        Data.Ready = false;
    }

    internal static void OnPhaseEntered()
    {
        if (!IsActive)
        {
            Reset();
            return;
        }

        if (Data.Ready || Data.ModeLatched)
            return;

        Data.Mode = ResolveMode();
        Data.ModeLatched = true;
    }

    internal static void Reset()
    {
        Data.Ready = false;
        Data.ModeLatched = false;
        Data.Mode = DanmakuPurpleSoulMode.Rails;
        Data.BgY = -27f;
        ClearVisuals();
    }

    /// <summary>魂色离开紫色后清掉轨道。仍是紫魂时什么也不做。</summary>
    internal static void Maintain()
    {
        if (IsActive)
            return;

        if (Data.Tracks != null)
            ClearVisuals();
    }

    internal static bool TryGetPoint(DanmakuSoul soul, DanmakuPurpleSoulMode mode, int column, int row, out Vector2 point)
    {
        point = default;
        if (!GodotObject.IsInstanceValid(soul.Node) || !TryLayout(soul, mode, out var travel, out _, out _))
            return false;

        point = DanmakuPurpleSoulMotion.Point(mode, travel, column, row);
        return true;
    }

    internal static Vector2 PointInBounds(Rect2 bounds, DanmakuPurpleSoulMode mode, int column, int row) =>
        DanmakuPurpleSoulMotion.Point(mode, TravelFor(mode, bounds), column, row);

    internal static void Tick(DanmakuSoul soul, double delta)
    {
        if (!IsActive || soul.ScriptedMotion || !soul.ParticipatesInDanmaku || !soul.IsBoundToLocalPlayer())
            return;

        if (!GodotObject.IsInstanceValid(soul.Node) || !TryLayout(soul, Data.Mode, out var travel, out var full, out var scale))
            return;

        var dt = (float)delta;
        if (!Data.Ready)
            Begin(soul, travel, full);
        else if (!SameRect(travel, Data.Travel) || !SameRect(full, Data.Full))
        {
            ClearHopPulse();
            Data.Motion.Conform(travel);
            Data.Travel = travel;
            Data.Full = full;
            Rebuild(soul.Node.GetParent(), full);
            Place(soul);
        }

        var hopped = Data.Motion.Tick(travel, dt, ReadInput(), soul.GetColorScaledMoveSpeedPxPerSec(1f), scale.X, scale.Y);
        Place(soul);
        TickHopPulse(travel, dt, hopped);

        if (Data.Mode == DanmakuPurpleSoulMode.Rails)
        {
            Data.BgY += 1.5f * dt * 30f;
            while (Data.BgY >= 78f)
                Data.BgY -= 24f;
        }

        var parent = soul.Node.GetParent();
        if (parent != null && Data.Tracks != null && GodotObject.IsInstanceValid(Data.Tracks) && Data.Tracks.GetParent() == parent
            && parent.GetChildCount() > 0 && parent.GetChild(0) != Data.Tracks)
            parent.MoveChild(Data.Tracks, 0);

        DanmakuPurpleSoulSurface.Paint(Data.Mode, Data.BgY);
    }

    private static void Begin(DanmakuSoul soul, Rect2 travel, Rect2 full)
    {
        if (!Data.ModeLatched)
        {
            Data.Mode = ResolveMode();
            Data.ModeLatched = true;
        }

        ClearHopPulse();
        Data.Motion.Reset(Data.Mode, travel, soul.GetPlayableClampCenter());
        Data.Travel = travel;
        Data.Full = full;
        Data.Ready = true;
        Rebuild(soul.Node.GetParent(), full);
        DanmakuPurpleSoulSurface.Paint(Data.Mode, Data.BgY);
        Place(soul);
    }

    private static void Place(DanmakuSoul soul) =>
        soul.PlacePlayableClampCenter(new Vector2(Data.Motion.X, Data.Motion.Y));

    private static DanmakuPurpleSoulMode ResolveMode()
    {
        if (DanmakuDebugOverride.TryPeekConsumed(out var patternId, out _) && patternId == GridPatternId)
            return DanmakuPurpleSoulMode.Grid;

        return DanmakuPurpleSoulMode.Rails;
    }

    private static DanmakuPurpleSoulInput ReadInput()
    {
        var keys = DanmakuInput.ReadMoveKeys();
        return new DanmakuPurpleSoulInput
        {
            Left = keys.Left,
            Right = keys.Right,
            Up = keys.Up,
            Down = keys.Down,
        };
    }

    private static bool TryLayout(DanmakuSoul soul, DanmakuPurpleSoulMode mode, out Rect2 travel, out Rect2 full, out Vector2 scale)
    {
        full = soul.PlayableBounds;
        scale = full.Size / DanmakuPurpleSoulSurface.Surface;
        travel = TravelFor(mode, full);
        return full.Size.X > 1f && full.Size.Y > 1f;
    }

    /// <summary>
    /// 原作把 142 的 surface 铺满 growtangle。横轨心在中心 ±63，三道线在 14 / 70 / 126。
    /// 格子四条线距 40，交点从 10 排到 130。
    /// </summary>
    private static Rect2 TravelFor(DanmakuPurpleSoulMode mode, Rect2 full)
    {
        if (mode == DanmakuPurpleSoulMode.Rails)
        {
            var min = Map(full, 7f, 14f);
            var max = Map(full, 133f, 126f);
            return new Rect2(min, max - min);
        }

        var origin = Map(full, 10f, 10f);
        var end = Map(full, 130f, 130f);
        return new Rect2(origin, end - origin);
    }

    private static Vector2 Map(Rect2 full, float x, float y) =>
        full.Position + new Vector2(x, y) * (full.Size / DanmakuPurpleSoulSurface.Surface);

    private static void Rebuild(Node? parent, Rect2 full)
    {
        if (parent == null)
            return;

        EnsureTracks(parent);
        if (Data.Tracks == null)
            return;

        if (Data.Box == null || !GodotObject.IsInstanceValid(Data.Box))
        {
            Data.Box = new TextureRect
            {
                Name = "PurpleSoulBox",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = DanmakuPurpleSoulSurface.BoxTexture,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
            };
            Data.Tracks.AddChild(Data.Box);
            Data.HopPulse = new Node2D { Name = "PurpleSoulHopPulse" };
            Data.HopPulse.Draw += Data.Draw;
            Data.Tracks.AddChild(Data.HopPulse);
        }

        Data.Tracks.Position = full.Position;
        Data.Tracks.Size = full.Size;
        Data.Box.Position = Vector2.Zero;
        Data.Box.Size = full.Size;
    }

    private static void EnsureTracks(Node parent)
    {
        if (Data.Tracks != null && GodotObject.IsInstanceValid(Data.Tracks))
        {
            if (Data.Tracks.GetParent() != parent)
            {
                Data.Tracks.GetParent()?.RemoveChild(Data.Tracks);
                parent.AddChild(Data.Tracks);
            }
        }
        else
        {
            Data.Tracks = new Control
            {
                Name = "PurpleSoulTracks",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ClipContents = true,
                ZIndex = 0,
            };
            parent.AddChildSafely(Data.Tracks);
            Data.Box = null;
        }

        if (Data.Tracks.GetParent() == parent)
            parent.MoveChild(Data.Tracks, 0);
    }

    private static void TickHopPulse(Rect2 travel, float dt, bool hopped)
    {
        if (hopped)
        {
            DanmakuCombatSounds.PlayShieldTurn();
            var target = DanmakuPurpleSoulMotion.Point(Data.Mode, travel, Data.Motion.LaneX, Data.Motion.LaneY);
            if (Data.Mode == DanmakuPurpleSoulMode.Rails)
                target.X = Data.Motion.X;

            Data.HopPulseCenter = target - Data.Full.Position;
            Data.HopPulseRemaining = HopPulseSeconds;
        }
        else if (Data.HopPulseRemaining > 0f)
        {
            Data.HopPulseRemaining = Mathf.Max(0f, Data.HopPulseRemaining - dt);
        }
        else
        {
            return;
        }

        if (Data.HopPulse != null && GodotObject.IsInstanceValid(Data.HopPulse))
            Data.HopPulse.QueueRedraw();
    }

    private static void DrawHopPulse(Session state)
    {
        if (state.HopPulse == null || state.HopPulseRemaining <= 0f)
            return;

        var strength = state.HopPulseRemaining / HopPulseSeconds;
        var unit = Mathf.Min(state.Full.Size.X, state.Full.Size.Y) / DanmakuPurpleSoulSurface.Surface;
        var color = HopPulseColor with { A = 0.75f * strength * strength };
        if (state.Mode == DanmakuPurpleSoulMode.Rails)
        {
            var extent = Vector2.Right * (Mathf.Lerp(14f, 8f, strength) * unit);
            var left = state.HopPulseCenter - extent;
            var right = state.HopPulseCenter + extent;
            state.HopPulse.DrawLine(left, right, color with { A = color.A * 0.3f }, 4f * unit, true);
            state.HopPulse.DrawLine(left, right, color, 1.25f * unit, true);
        }
        else
        {
            var radius = Mathf.Lerp(9f, 4.5f, strength) * unit;
            state.HopPulse.DrawCircle(state.HopPulseCenter, radius, color, false, 1.25f * unit, true);
        }
    }

    private static void ClearHopPulse()
    {
        Data.HopPulseRemaining = 0f;
        if (Data.HopPulse != null && GodotObject.IsInstanceValid(Data.HopPulse))
            Data.HopPulse.QueueRedraw();
    }

    private static void ClearVisuals()
    {
        if (Data.HopPulse != null && GodotObject.IsInstanceValid(Data.HopPulse))
            Data.HopPulse.Draw -= Data.Draw;

        if (Data.Tracks != null && GodotObject.IsInstanceValid(Data.Tracks))
            Data.Tracks.QueueFree();

        Data.Tracks = null;
        Data.Box = null;
        Data.HopPulse = null;
        Data.HopPulseRemaining = 0f;
    }

    private static bool SameRect(Rect2 a, Rect2 b) =>
        a.Position.IsEqualApprox(b.Position) && a.Size.IsEqualApprox(b.Size);
}
