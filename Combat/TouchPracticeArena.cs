using Godot;

namespace BBT_STR.Combat;

/// <summary>Real frame and SOUL nodes, with local practice state. Never register the editor
/// with the running arena, damage pipeline, global SOUL mode or network services.</summary>
internal sealed class TouchPracticeArena
{
    private readonly DanmakuArena _frame = DanmakuArena.CreateFrame();
    private readonly DanmakuSoul _soul = DanmakuSoul.Create(), _other = DanmakuSoul.Create();
    private readonly DanmakuPurpleSoulMotion _rails = new();
    private readonly Node2D _effects = new();
    private readonly List<(Vector2 Position, bool Big)> _shots = [];
    private TouchMode _mode;
    private TouchAction _previous;
    private bool _right;
    private Vector2 _velocity, _aim;
    private float _dash, _charge, _freeze, _jump, _jumpBuffer;
    private Rect2 _track;
    internal Control Node => _frame.Node;

    internal TouchPracticeArena()
    {
        Node.MouseBehaviorRecursive = Control.MouseBehaviorRecursiveEnum.Disabled;
        Node.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
        _frame.Interior.ClipContents = true;
        _frame.Interior.AddChild(_effects);
        _effects.Draw += DrawEffects;
        _other.Node.Name = "SecondSoul";
        foreach (var soul in new[] { _soul, _other })
        {
            _frame.Interior.AddChild(soul.Node);
            soul.ConfigurePlayableBounds(_frame.PlayableBounds);
        }
    }

    internal void Reset(TouchLayout layout)
    {
        Node.Scale = Vector2.One * layout.Scale;
        Node.Position = (layout.Area.GetCenter() - (Node.Size / 2 + new Vector2(0, 30)) * layout.Scale).Round();
        _mode = layout.Scheme.Mode;
        _shots.Clear();
        _previous = TouchAction.None;
        _right = false;
        _aim = Vector2.Right;
        _velocity = Vector2.Zero;
        _dash = _charge = _freeze = _jump = _jumpBuffer = 0;
        var texture = _mode switch
        {
            TouchMode.Blue => DanmakuBlueSoulAssets.HeartForDashes(1),
            TouchMode.Yellow => DanmakuYellowSoulAssets.HeartFrame(0),
            TouchMode.Green => DanmakuGreenSoulAssets.Heart,
            TouchMode.Orange => DanmakuOrangeSoulAssets.HeartWhite(0),
            TouchMode.Cyan => DanmakuCyanSoulAssets.HeartForCharges(1),
            TouchMode.Purple => DanmakuPurpleSoulAssets.Heart,
            _ => DanmakuSoulTexture.GetBaseSoulTexture(),
        };
        var split = _mode == TouchMode.Split;
        _soul.SetHorizontalHalf(split ? DanmakuSoulHalf.Left : null);
        _other.SetHorizontalHalf(split ? DanmakuSoulHalf.Right : null);
        _other.Node.Visible = split;
        if (texture != null) _soul.ApplyExternalSoulTexture(texture);
        _soul.SetSpriteSelfModulate(_mode == TouchMode.Orange ? DanmakuOrangeSoulAssets.GmOrange : Colors.White);
        _soul.Node.Modulate = Colors.White;
        _other.Node.Modulate = new Color(1, 1, 1, 0.45f);
        var center = _frame.PlayableBounds.GetCenter();
        _soul.PlacePlayableClampCenter(center + Vector2.Left * (split ? 72 : 0));
        _other.PlacePlayableClampCenter(center + Vector2.Right * 72);
        _track = _frame.PlayableBounds.Grow(-48);
        _rails.Reset(DanmakuPurpleSoulMode.Rails, _track, center);
        _effects.QueueRedraw();
    }

    internal void Tick(DanmakuTouchPad pad, float dt)
    {
        var pressed = pad.Output & ~_previous;
        _previous = pad.Output;
        var dir = pad.Direction;
        if (pad.IsDown(TouchAction.Left)) dir.X--;
        if (pad.IsDown(TouchAction.Right)) dir.X++;
        if (pad.IsDown(TouchAction.Up)) dir.Y--;
        if (pad.IsDown(TouchAction.Down)) dir.Y++;
        dir = dir.Sign();
        if (dir != Vector2.Zero) _aim = dir.Normalized();
        var speed = DanmakuSoul.MoveSpeedPxPerSec * (pad.IsDown(TouchAction.Slow) ? DanmakuSoul.SlowMoveSpeedMultiplier : 1);
        if ((pressed & TouchAction.Switch) != 0)
        {
            _right = !_right;
            _soul.Node.Modulate = new Color(1, 1, 1, _right ? 0.45f : 1);
            _other.Node.Modulate = new Color(1, 1, 1, _right ? 1 : 0.45f);
        }
        var active = _right ? _other : _soul;
        var bounds = active.GetAllowedNodePositionRectFor(active.GetVisibleHeartBoundsInNode());
        var move = dir.Normalized() * speed;
        switch (_mode)
        {
            case TouchMode.Blue:
                move = Blue(pad, pressed, dir, bounds, dt);
                break;
            case TouchMode.Green:
                move = Vector2.Zero;
                break;
            case TouchMode.Purple:
                _rails.Tick(_track, dt, new DanmakuPurpleSoulInput
                {
                    Left = dir.X < 0, Right = dir.X > 0, Up = dir.Y < 0, Down = dir.Y > 0,
                }, speed);
                active.PlacePlayableClampCenter(new Vector2(_rails.X, _rails.Y));
                return;
            case TouchMode.Cyan:
                _freeze = (pressed & TouchAction.Stop) != 0 ? 1.8f : Mathf.Max(0, _freeze - dt);
                break;
            case TouchMode.Yellow:
                if ((pressed & TouchAction.Shoot) != 0) _shots.Add((active.GetPlayableClampCenter(), false));
                if (!pad.IsDown(TouchAction.Shoot) && _charge >= 1) _shots.Add((active.GetPlayableClampCenter(), true));
                _charge = pad.IsDown(TouchAction.Shoot) ? Mathf.Min(1, _charge + dt) : 0;
                for (int i = _shots.Count - 1; i >= 0; i--)
                {
                    var (pos, big) = _shots[i];
                    pos.X += 480 * dt;
                    if (pos.X > _frame.Interior.Size.X + 60) _shots.RemoveAt(i);
                    else _shots[i] = (pos, big);
                }
                break;
            case TouchMode.Orange:
                if (pad.IsDown(TouchAction.Charge)) _charge = Mathf.Min(1, _charge + dt);
                else if (_charge > 0)
                {
                    _dash = 0.08f + _charge * 0.16f;
                    _velocity = _aim * 800;
                    _charge = 0;
                }
                if (_dash > 0) move = _velocity;
                else if (_charge > 0) move *= 0.5f;
                break;
        }
        _dash = Mathf.Max(0, _dash - dt);
        active.Node.Position = (active.Node.Position + move * dt).Clamp(bounds.Position, bounds.End);
        _effects.QueueRedraw();
    }

    // Exercise jump, wall grab and dash timing without advancing the live Celeste room.
    private Vector2 Blue(DanmakuTouchPad pad, TouchAction pressed, Vector2 dir, Rect2 bounds, float dt)
    {
        const float scale = DanmakuBlueSoulGameplay.FeelScale;
        var p = _soul.Node.Position;
        var ground = p.Y >= bounds.End.Y;
        var wall = p.X <= bounds.Position.X || p.X >= bounds.End.X;
        if ((pressed & TouchAction.Dash) != 0 && _dash <= 0)
        {
            _dash = 0.15f;
            _velocity = _aim * (240 * scale);
        }
        _jumpBuffer = (pressed & TouchAction.Jump) != 0 ? 0.1f : _jumpBuffer - dt;
        if (_jumpBuffer > 0 && (ground || wall))
        {
            _jumpBuffer = 0;
            _dash = 0;
            _jump = 0.2f;
            _velocity.Y = -105 * scale;
            if (wall) _velocity.X = (p.X <= bounds.Position.X ? 130 : -130) * scale;
        }
        if (_dash > 0) return _velocity;
        _velocity.X = Mathf.MoveToward(_velocity.X, dir.X * 90 * scale, dt * 1000 * scale);
        if (p.Y <= bounds.Position.Y || !pad.IsDown(TouchAction.Jump)) _jump = 0;
        if (ground && _velocity.Y > 0 || p.Y <= bounds.Position.Y && _velocity.Y < 0) _velocity.Y = 0;
        if (wall && pad.IsDown(TouchAction.Grab) && _jump <= 0)
            _velocity.Y = dir.Y * (dir.Y < 0 ? 45 : 80) * scale;
        else if (_jump <= 0)
            _velocity.Y = Mathf.Min(160 * scale, _velocity.Y + dt * 900 * scale);
        _jump -= dt;
        return _velocity;
    }

    private void DrawEffects()
    {
        var center = _soul.GetPlayableClampCenter();
        if (_mode == TouchMode.Purple)
            for (int i = 0; i < DanmakuPurpleSoulMotion.RailCount; i++)
            {
                var point = DanmakuPurpleSoulMotion.Point(DanmakuPurpleSoulMode.Rails, _track, 0, i);
                _effects.DrawLine(new Vector2(0, point.Y), new Vector2(_frame.Interior.Size.X, point.Y),
                    new Color("c273ff"), 4);
            }
        if (_mode == TouchMode.Green && DanmakuGreenSoulAssets.Shield is { } shield)
        {
            _effects.DrawSetTransform(center, _aim.Angle(), Vector2.One * 2);
            _effects.DrawTexture(shield, -shield.GetSize() / 2);
        }
        if (_freeze > 0)
            _effects.DrawRect(_frame.PlayableBounds.Grow(-4), Colors.Cyan, false, 6);
        if (_charge > 0)
            _effects.DrawArc(center, 32, -Mathf.Pi / 2, Mathf.Tau * _charge - Mathf.Pi / 2, 32, Colors.Yellow, 4);
        foreach (var (pos, big) in _shots)
            if ((big ? DanmakuYellowSoulAssets.BigShot : DanmakuYellowSoulAssets.Shot) is { } texture)
                _effects.DrawTexture(texture, pos - texture.GetSize() / 2);
    }
}
