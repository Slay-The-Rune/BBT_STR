using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>A suspended timepiece behind the combatants. The dial is rendered in
/// its own plane so the hands, train and engraving pass through the same crystal.</summary>
internal sealed partial class CyanPocketWatch
{
    private static readonly Color Ink = new("080e17"), Blue = new("102938"), Steel = new("506475"),
        Bronze = new("86593f"), Gold = new("bb9467"), Pale = new("c3ced0"),
        Ivory = new("f4f4e7"), Mint = new("60ffff"), Shadow = new("030710");

    private readonly Node2D _hinge = new() { Name = "CyanPendulum", Visible = false };
    private readonly Control _scene;
    private readonly Node2D _links = new() { Name = "FobChain" };
    private readonly Node2D _shell, _chapter, _works, _serpent, _hands, _knife, _jewel;
    private readonly Node2D _body = new() { Name = "PocketWatch" };
    private readonly ShaderMaterial _glass = new() { Shader = Crystal.Value };
    private readonly SubViewport _dial;
    private readonly List<Control> _figures = [];
    private readonly Vector4[] _shadowBoxes = new Vector4[8];
    private CyanPendulum _motion = null!;
    private Vector2 _size;
    private float _teeth, _pulse;
    private const float WithdrawalSeconds = .58f;
    private float _swingAtRelease, _withdrawal;
    private bool _covered, _disposed;
    internal Vector3 Mask { get; private set; }

    internal bool Suspended { get; private init; }

    internal static CyanPocketWatch? Create(bool suspended = false)
    {
        // Practice has a small viewport for bullets. The pendulum swings in the
        // parent canvas, underneath both that preview and the touch buttons.
        if (SoulSimulation.Practice is { PracticeView: var view })
            return view.GetParent() is Control canvas ? new CyanPocketWatch(canvas,view.GetIndex()) : null;

        var room = NCombatRoom.Instance;
        if (suspended && room != null)
        {
            // The teaching gesture is in the void above the combat scene.
            // Keep the watch behind the arena and away from the screen pass.
            var background = new CyanPocketWatch(room, room.GetChildCount()) { Suspended = true };
            background._hinge.ZAsRelative = false;
            background._hinge.ZIndex = 34;
            background._hinge.Modulate = new Color(1, 1, 1, .71f);
            return background;
        }
        if (room?.SceneContainer is not { } scene ||
            room.GetNodeOrNull<Control>("%AllyContainer") is not { } front || front.GetParent()!=scene)
            return null;

        var watch = new CyanPocketWatch(scene,front.GetIndex());
        if (DanmakuTpBarHost.TpBar?.Node is { } tp) watch._figures.Add(tp);
        if (CombatManager.Instance?.DebugOnlyGetState() is { } state)
        {
            foreach (var creature in state.Players.Select(p => p.Creature).Concat(state.Enemies))
            {
                if (room.GetCreatureNode(creature)?.Hitbox is { } box && GodotObject.IsInstanceValid(box))
                    watch._figures.Add(box);
            }
        }
        return watch;
    }

    private CyanPocketWatch(Control scene, int index)
    {
        _scene = scene;
        scene.AddChild(_hinge);
        scene.MoveChild(_hinge,index);
        _hinge.AddChild(_links);
        BuildChain(_links);

        // Transparent, unlit, fixed-size canvas. No screen grab or recursive
        // sampling of the room, even when the practice view is already nested.
        _dial = new SubViewport
        {
            Name = "WatchPlane", Size = new Vector2I(930, 1020),
            Disable3D = true, TransparentBg = true, GuiDisableInput = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible,
            ProcessMode = Node.ProcessModeEnum.Always,
        };
        _hinge.AddChild(_dial);
        var art = new Node2D { Position = new(465,567), Scale = Vector2.One * 1.5f };
        _dial.AddChild(art);
        _shell = Part(art, "Case", DrawCase);
        _works = new Node2D { Name = "Movement" };
        art.AddChild(_works);
        BuildMovement(_works);
        _chapter = Part(art, "ChapterRing", DrawFace);
        _serpent = Part(art, "Ouroboros", DrawSerpent);
        _hands = Part(art, "Hands", DrawHands);
        _knife = Part(art, "CounterclockwiseBlade", DrawBlade);
        _jewel = Part(art, "SoulJewel", DrawHeart);

        _hinge.AddChild(_body);
        _body.AddChild(new Sprite2D
        {
            Name = "Crystal", Texture = _dial.GetTexture(), Material = _glass,
            Centered = false, Position = new(-310,-378), Scale = Vector2.One / 1.5f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        });
        _glass.SetShaderParameter("focal", CyanWatchPose.Focal);
        _glass.SetShaderParameter("practice", SoulSimulation.IsPractice);
        BuildTransfer();
    }

    internal static void Prepare()
    {
        _ = SerpentCoil.Value;
        _ = LinkMetal.Value;
        _ = Crystal.Value;
    }

    private static Node2D Part(Node2D parent, string name, Action<Node2D> draw)
    {
        var part = new Node2D { Name = name };
        parent.AddChild(part);
        part.Draw += () => draw(part);
        return part;
    }

    internal void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (!GodotObject.IsInstanceValid(_hinge)) return;
        _hinge.Hide();
        _dial.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        _hinge.QueueFree();
    }

    // The watch cannot change the result of a cut. This only advances its escapement.
    internal void Strike()
    {
        _teeth++;
        _pulse = 1;
    }

    private void ShadeBehindActors()
    {
        int n = 0;
        foreach (var box in _figures)
        {
            if (!GodotObject.IsInstanceValid(box) || !box.IsVisibleInTree()) continue;
            var rect = box.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero,box.Size);
            if (!rect.HasArea()) continue;
            var center = rect.GetCenter();
            _shadowBoxes[n++] = new(center.X,center.Y,2 / rect.Size.X,2 / rect.Size.Y);
            if (n == _shadowBoxes.Length) break;
        }
        _glass.SetShaderParameter("figure_count",n);
        if (n > 0) _glass.SetShaderParameter("figures",_shadowBoxes);
    }

    // End() can remove the gray screen one render before the first nonzero
    // tail step. Keep the dial silver on that exact hand-off frame too.
    internal void BeginWithdrawal() => _glass.SetShaderParameter("thaw_silver", 1f);

    internal void CoverWithdrawal(bool covered)
    {
        _covered = covered;
        if (!_disposed && GodotObject.IsInstanceValid(_hinge)) _hinge.Visible = !covered;
    }

    // Advance on the same paused clock as the burning hand. A cancelled
    // lesson still disposes its watch synchronously through the screen pass.
    internal void Withdraw(float dt)
    {
        if (_disposed || _covered || dt <= 0) return;
        _withdrawal += dt;
        if (_withdrawal >= WithdrawalSeconds)
        {
            Dispose();
            return;
        }
        Tick(_swingAtRelease + _withdrawal, dt, false);
    }

    private CyanWatchPose Lift(float age, out Vector2 chainGuide)
    {
        // Free swing through the first impulse, then damp the angular speed
        // as the chain takes up the slack. Never restart at a preset angle.
        float braking = Mathf.Max(0, age - .058f);
        float speed = MathF.Exp(-braking / .165f);
        float clock = _swingAtRelease + age - braking + .165f * (1 - speed);
        float angle = _motion.Angle(clock);
        var pose = CyanWatchPose.At(_motion, clock);
        var up = Vector2.Up.Rotated(angle);
        float advance = Mathf.SmoothStep(.068f, WithdrawalSeconds, age);
        float slack = MathF.Sin(Mathf.Pi * Mathf.SmoothStep(0, .18f, age));
        float pull = (pose.Center.Y + pose.Radius * 1.24f) / -up.Y;
        float tug = Mathf.SmoothStep(.055f, .34f, age);
        var offset = up * (advance * pull - slack * pose.Radius * .061f);
        // On 4:3 displays the swing pivot may lie inside the viewport.
        // Continue its ray when winding up so the fob never overtakes it.
        chainGuide = _motion.Pivot + offset;
        return pose with
        {
            Center = pose.Center + offset,
            Radius = pose.Radius * (1 - .27f * advance),
            Velocity = pose.Velocity * speed,
            Roll = pose.Roll - pose.Velocity * .058f * tug,
            Slope = pose.Slope + new Vector2(.08f * angle, -.25f) * tug
        };
    }

    internal void Tick(float t, float dt, bool blocked)
    {
        if (_disposed || !GodotObject.IsInstanceValid(_hinge)) return;
        _pulse = Mathf.Max(_pulse - dt / 0.15f, 0);
        var size = _scene.GetViewportRect().Size;
        if (blocked || t < -1.46f || size.X < 1 || size.Y < 1)
        {
            _hinge.Hide();
            return;
        }
        if (_size != size)
        {
            _size = size;
            _motion = CyanPendulum.Fit(size);
            ShadeBehindActors();
        }
        const float duration = DanmakuTimeStopController.DefaultDurationSeconds;
        if (Suspended && _withdrawal == 0) _swingAtRelease = t;
        var chainGuide = _motion.Pivot;
        var pose = _withdrawal > 0 ? Lift(_withdrawal, out chainGuide) : CyanWatchPose.At(_motion,t);
        var release = Suspended ? 0 : Mathf.Clamp((t - duration + CyanWatchPose.ReturnSeconds) / CyanWatchPose.ReturnSeconds,0,1);
        var fade = 1 - Mathf.SmoothStep(0.04f,0.89f,release);
        if (_withdrawal > 0)
        {
            fade = 1 - Mathf.SmoothStep(.11f, .56f, _withdrawal);
            _glass.SetShaderParameter("thaw_silver", 1 - Mathf.SmoothStep(0, .16f, _withdrawal));
        }
        var engrave = Mathf.SmoothStep(-1.46f,-0.82f,t);
        var metal = Mathf.SmoothStep(-1.12f,-0.46f,t);
        var power = Mathf.SmoothStep(-0.49f,-0.04f,t);
        _hinge.Show();
        _hinge.Transform = _scene.GetGlobalTransformWithCanvas().AffineInverse();
        _body.Transform = new Transform2D(pose.Roll,pose.Center).ScaledLocal(Vector2.One * (pose.Radius / 250));
        Mask = new(pose.Center.X,pose.Center.Y,pose.Radius);
        _links.Modulate = new Color(1,1,1,fade * metal);
        TickChain(chainGuide,pose.Project(new Vector2(0,-320)),pose.Radius,pose.Roll,pose.Velocity,t);
        _chapter.Modulate = new Color(1,1,1,engrave);
        _shell.Modulate = new Color(1,1,1,metal);
        _serpent.Modulate = new Color(1,1,1,Mathf.SmoothStep(-0.84f,-0.31f,t));
        _works.Modulate = new Color(1,1,1,Mathf.SmoothStep(-0.96f,-0.39f,t));
        _works.Position = pose.Slope * 9;
        _hands.Modulate = new Color(1,1,1,Mathf.SmoothStep(-0.67f,-0.18f,t));
        _hands.Position = pose.Slope * 2;
        _knife.Modulate = _jewel.Modulate = new Color(1,1,1,power);
        _knife.Rotation = (Suspended ? 0 : CyanWatchPose.KnifeAngle(t,duration)) + (1 - power) * 1.5f;
        TickMovement(t,release,_teeth - _pulse * _pulse * _pulse);
        _body.Modulate = new Color(1,1,1,fade);
        _glass.SetShaderParameter("slope",pose.Slope);
        _glass.SetShaderParameter("roll",pose.Roll);
        _glass.SetShaderParameter("reveal",metal);
        _glass.SetShaderParameter("power",power);
        _glass.SetShaderParameter("quarters", Suspended ? Vector4.One : CyanWatchPose.Quarters(t,duration));
        _glass.SetShaderParameter("strike",_pulse);
        _glass.SetShaderParameter("release_phase",release);
        TickTransfer(pose, release);
    }

    private static Vector2 Ray(float angle) => new(Mathf.Sin(angle), -Mathf.Cos(angle));
    private static void Ring(Node2D c, float radius, float width, Color color) =>
        c.DrawArc(Vector2.Zero,radius,0,Mathf.Tau,192,color,width,true);
    private static void Disc(Node2D c, float radius, Color color) => c.DrawCircle(Vector2.Zero,radius,color,true,-1,true);
}
