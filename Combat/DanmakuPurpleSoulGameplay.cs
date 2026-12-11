using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 紫魂：心锁在轨道上。横轨左右滑行、上下换轨；格子一次跳一格。
/// <c>sc purple</c> 用横轨。<c>dm 1002 0</c> 练横轨，<c>dm 1003 0</c> 练格子。
/// </summary>
internal static class DanmakuPurpleSoulGameplay
{
    internal const int RailsPatternId = 1002;

    internal const int GridPatternId = 1003;

    private const float HopPulseSeconds = 0.16f;

    private static readonly DanmakuPurpleSoulMotion Motion = new();

    private static readonly Color HopPulseColor = new("d378f0");

    private static Control? _tracks;

    private static TextureRect? _box;

    private static Node2D? _hopPulse;

    private static Vector2 _hopPulseCenter;

    private static float _hopPulseRemaining;

    private static float _bgY = -27f;

    private static DanmakuPurpleSoulMode _mode = DanmakuPurpleSoulMode.Rails;

    private static bool _modeLatched;

    private static bool _ready;

    private static Rect2 _travel;

    private static Rect2 _full;

    internal static bool IsActive =>
        DanmakuSoulColorOverride.TryGetActive(out var color) && color == DanmakuSoulColor.Purple;

    internal static DanmakuPurpleSoulMode Mode => _mode;

    internal static void SetMode(DanmakuPurpleSoulMode mode)
    {
        if (_modeLatched && _mode == mode)
            return;

        _mode = mode;
        _modeLatched = true;
        _ready = false;
    }

    internal static void OnPhaseEntered()
    {
        if (!IsActive)
        {
            Reset();
            return;
        }

        if (_ready || _modeLatched)
            return;

        _mode = ResolveMode();
        _modeLatched = true;
    }

    internal static void Reset()
    {
        _ready = false;
        _modeLatched = false;
        _mode = DanmakuPurpleSoulMode.Rails;
        _bgY = -27f;
        ClearVisuals();
    }

    /// <summary>魂色离开紫色后清掉轨道。仍是紫魂时什么也不做。</summary>
    internal static void Maintain()
    {
        if (IsActive)
            return;

        if (_tracks != null)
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

        if (!GodotObject.IsInstanceValid(soul.Node) || !TryLayout(soul, _mode, out var travel, out var full, out var scale))
            return;

        var dt = (float)delta;
        if (!_ready)
            Begin(soul, travel, full);
        else if (!SameRect(travel, _travel) || !SameRect(full, _full))
        {
            ClearHopPulse();
            Motion.Conform(travel);
            _travel = travel;
            _full = full;
            Rebuild(soul.Node.GetParent(), full);
            Place(soul);
        }

        var hopped = Motion.Tick(travel, dt, ReadInput(), soul.GetColorScaledMoveSpeedPxPerSec(1f), scale.X, scale.Y);
        Place(soul);
        TickHopPulse(travel, dt, hopped);

        if (_mode == DanmakuPurpleSoulMode.Rails)
        {
            _bgY += 1.5f * dt * 30f;
            while (_bgY >= 78f)
                _bgY -= 24f;
        }

        var parent = soul.Node.GetParent();
        if (parent != null && _tracks != null && GodotObject.IsInstanceValid(_tracks) && _tracks.GetParent() == parent
            && parent.GetChildCount() > 0 && parent.GetChild(0) != _tracks)
            parent.MoveChild(_tracks, 0);

        DanmakuPurpleSoulSurface.Paint(_mode, _bgY);
    }

    private static void Begin(DanmakuSoul soul, Rect2 travel, Rect2 full)
    {
        if (!_modeLatched)
        {
            _mode = ResolveMode();
            _modeLatched = true;
        }

        ClearHopPulse();
        Motion.Reset(_mode, travel, soul.GetPlayableClampCenter());
        _travel = travel;
        _full = full;
        _ready = true;
        Rebuild(soul.Node.GetParent(), full);
        DanmakuPurpleSoulSurface.Paint(_mode, _bgY);
        Place(soul);
    }

    private static void Place(DanmakuSoul soul) =>
        soul.PlacePlayableClampCenter(new Vector2(Motion.X, Motion.Y));

    private static DanmakuPurpleSoulMode ResolveMode()
    {
        if (DanmakuDebugOverride.TryPeekConsumed(out var patternId, out _) && patternId == GridPatternId)
            return DanmakuPurpleSoulMode.Grid;

        return DanmakuPurpleSoulMode.Rails;
    }

    private static DanmakuPurpleSoulInput ReadInput()
    {
        var settings = DanmakuInput.GetSettings();
        return new DanmakuPurpleSoulInput
        {
            Left = DanmakuInput.IsAnyHeld(settings.MoveLeft),
            Right = DanmakuInput.IsAnyHeld(settings.MoveRight),
            Up = DanmakuInput.IsAnyHeld(settings.MoveUp),
            Down = DanmakuInput.IsAnyHeld(settings.MoveDown),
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
        if (_tracks == null)
            return;

        if (_box == null || !GodotObject.IsInstanceValid(_box))
        {
            _box = new TextureRect
            {
                Name = "PurpleSoulBox",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = DanmakuPurpleSoulSurface.BoxTexture,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
            };
            _tracks.AddChild(_box);
            _hopPulse = new Node2D { Name = "PurpleSoulHopPulse" };
            _hopPulse.Draw += DrawHopPulse;
            _tracks.AddChild(_hopPulse);
        }

        _tracks.Position = full.Position;
        _tracks.Size = full.Size;
        _box.Position = Vector2.Zero;
        _box.Size = full.Size;
    }

    private static void EnsureTracks(Node parent)
    {
        if (_tracks != null && GodotObject.IsInstanceValid(_tracks))
        {
            if (_tracks.GetParent() != parent)
            {
                _tracks.GetParent()?.RemoveChild(_tracks);
                parent.AddChild(_tracks);
            }
        }
        else
        {
            _tracks = new Control
            {
                Name = "PurpleSoulTracks",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ClipContents = true,
                ZIndex = 0,
            };
            parent.AddChildSafely(_tracks);
            _box = null;
        }

        if (_tracks.GetParent() == parent)
            parent.MoveChild(_tracks, 0);
    }

    private static void TickHopPulse(Rect2 travel, float dt, bool hopped)
    {
        if (hopped)
        {
            DanmakuCombatSounds.PlayShieldTurn();
            var target = DanmakuPurpleSoulMotion.Point(_mode, travel, Motion.LaneX, Motion.LaneY);
            if (_mode == DanmakuPurpleSoulMode.Rails)
                target.X = Motion.X;

            _hopPulseCenter = target - _full.Position;
            _hopPulseRemaining = HopPulseSeconds;
        }
        else if (_hopPulseRemaining > 0f)
        {
            _hopPulseRemaining = Mathf.Max(0f, _hopPulseRemaining - dt);
        }
        else
        {
            return;
        }

        if (_hopPulse != null && GodotObject.IsInstanceValid(_hopPulse))
            _hopPulse.QueueRedraw();
    }

    private static void DrawHopPulse()
    {
        if (_hopPulse == null || _hopPulseRemaining <= 0f)
            return;

        var strength = _hopPulseRemaining / HopPulseSeconds;
        var unit = Mathf.Min(_full.Size.X, _full.Size.Y) / DanmakuPurpleSoulSurface.Surface;
        var color = HopPulseColor with { A = 0.75f * strength * strength };
        if (_mode == DanmakuPurpleSoulMode.Rails)
        {
            var extent = Vector2.Right * (Mathf.Lerp(14f, 8f, strength) * unit);
            var left = _hopPulseCenter - extent;
            var right = _hopPulseCenter + extent;
            _hopPulse.DrawLine(left, right, color with { A = color.A * 0.3f }, 4f * unit, true);
            _hopPulse.DrawLine(left, right, color, 1.25f * unit, true);
        }
        else
        {
            var radius = Mathf.Lerp(9f, 4.5f, strength) * unit;
            _hopPulse.DrawCircle(_hopPulseCenter, radius, color, false, 1.25f * unit, true);
        }
    }

    private static void ClearHopPulse()
    {
        _hopPulseRemaining = 0f;
        if (_hopPulse != null && GodotObject.IsInstanceValid(_hopPulse))
            _hopPulse.QueueRedraw();
    }

    private static void ClearVisuals()
    {
        if (_hopPulse != null && GodotObject.IsInstanceValid(_hopPulse))
            _hopPulse.Draw -= DrawHopPulse;

        if (_tracks != null && GodotObject.IsInstanceValid(_tracks))
            _tracks.QueueFree();

        _tracks = null;
        _box = null;
        _hopPulse = null;
        _hopPulseRemaining = 0f;
    }

    private static bool SameRect(Rect2 a, Rect2 b) =>
        a.Position.IsEqualApprox(b.Position) && a.Size.IsEqualApprox(b.Size);
}
