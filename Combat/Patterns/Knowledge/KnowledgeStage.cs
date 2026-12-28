using Godot;
using BBT_STR.Patches;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

/// <summary>The camera owns the room transform. No attack changes the monster's
/// position, the SOUL hitbox, border or interior fill.</summary>
internal sealed partial class KnowledgeStage : IDisposable
{
    internal const int GiftId = 154, WhipId = 155, OverloadId = 156, PonderId = 157;
    private static readonly string Sounds = Path.Combine(
        Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");
    internal static void Register()
    {
        DanmakuBulletResolveAction.KnowledgeRecovery = AcceptRecovery;
        foreach (var id in new[] { GiftId, WhipId, OverloadId, PonderId })
            DanmakuPatternRegistry.Register(id, 0, (monster, _) =>
                KnowledgeOpening.For(monster)?.Current is { } stage && stage._move == id
                ? stage.Perform() : Task.CompletedTask);
    }

    private readonly KnowledgeOpening _cycle;
    private readonly KnowledgeDemon _enemy;
    private readonly Player? _me;
    private readonly int _move, _damage;
    private DanmakuArena _arena = null!;
    private NCombatRoom _room = null!;
    private SceneTree? _tree;
    private Control _scene = null!;
    private Vector2 _cameraOrigin, _cameraScale, _focus, _default, _held;
    private int _oldZ, _insideZ;
    private bool _disposed, _opened, _simulation;
    private int _generation;
    private KnowledgeRig? _rig;
    private readonly Node2D _ink = new() { Name = "Reading", ZAsRelative = false, ZIndex = 6 };
    private readonly Node2D _front = new() { Name = "InFrontOfSoul", ZAsRelative = false, ZIndex = 75 };
    private float _clock, _dt, _t, _elapsed;
    private DanmakuBulletField Field => _arena.BulletField;
    private Vector2 Size => _arena.PlayableBounds.Size;
    private Vector2 Mid => Size / 2;
    private Vector2 Screen => _room.Size;
    private Vector2 Center => _arena.Node.Position + _arena.OuterSize / 2;
    private Vector2 Corner => Center - Mid;
    private DanmakuSoul? Soul => _arena.LocalSoul is { ParticipatesInDanmaku: true } s &&
        GodotObject.IsInstanceValid(s.Node) ? s : null;
    private Rect2 Box => Soul is { } s ? Field.SoulRectInField(s) : new Rect2(Mid - Vector2.One * 8, Vector2.One * 16);
    private Vector2 P => Box.GetCenter();
    internal bool Waiting { get; private set; }
    internal bool WaitingOrPaused => Waiting || Paused;
    private bool Live => _opened && !_disposed && _enemy.Creature.IsAlive &&
        DanmakuPhase.IsCurrentCombat(_enemy.CombatState) && DanmakuArenaHost.IsCurrentArena(_arena)
        && GodotObject.IsInstanceValid(_scene) && ReferenceEquals(_room, NCombatRoom.Instance);
    internal static bool Paused => DanmakuArenaHost.IsOverlayBlocking() || RunManager.Instance?.IsPaused == true ||
        StrControlsPanel.IsOpen || DanmakuDeathPresentationGate.IsBlocking;

    internal KnowledgeStage(KnowledgeOpening cycle, KnowledgeDemon enemy, int move, int damage)
    {
        _cycle = cycle;
        _enemy = enemy;
        _move = move;
        _damage = damage;
        _me = LocalContext.GetMe(enemy.CombatState!);
    }

    internal async Task Open(DanmakuArena arena)
    {
        if (NCombatRoom.Instance is not { } room) return;
        _arena = arena;
        _room = room;
        _scene = room.SceneContainer;
        _cameraOrigin = _scene.Position;
        _cameraScale = _scene.Scale;
        _oldZ = arena.Node.ZIndex;
        _default = Center;
        _opened = true;
        _tree = _room.GetTree();
        _tree.ProcessFrame += WatchOverlays;
        _rig = KnowledgeRig.Bind(room.GetCreatureNode(_enemy.Creature)?.Visuals.GetCurrentBody(), room);
        if (_rig != null) _rig.Offering = _move == GiftId;
        _focus = _rig?.Chest ?? new Vector2(Screen.X * .75f, Screen.Y * .48f);
        _held = Screen * new Vector2(.55f, .523f);
        if (_move == PonderId)
        {
            // A Control scissor only covers the axis-aligned bounding box.
            // Use the glass itself as a rotating alpha mask for the fire.
            _glass = new ColorRect
            {
                Name = "WildfireGlass", Size = Size, Color = Colors.White,
                ClipChildren = CanvasItem.ClipChildrenMode.Only,
                MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = 1
            };
            // Leave the rail behind the fingertips and the opaque playfield in front.
            _insideZ = arena.Interior.ZIndex;
            arena.Interior.ZIndex = 2;
            _arena.Interior.AddChild(_glass);
            _glass.AddChild(_ink);
            _ink.ZAsRelative = true;
            _ink.ZIndex = 0;
            _ink.Position = Mid;
        }
        else _arena.Interior.AddChild(_ink);
        _arena.Interior.AddChild(_front);
        _ink.Draw += DrawInk;
        _front.Draw += DrawFront;
        _arena.Node.PivotOffset = _arena.OuterSize / 2;
        _arena.Node.Rotation = 0;
        _arena.Node.Scale = Vector2.One * .001f;
        _arena.Node.Modulate = Colors.Transparent;
        if (_move == PonderId)
        {
            await UnfoldWildfire();
            return;
        }
        if (_move == OverloadId)
        {
            await EnterBrain();
            return;
        }
        Fx("paper_rise", .34f, .76f);
        await Act(1.28f, () =>
        {
            var pan = Ease(_t / .85f);
            var gather = Ease(_t / .36f);
            var spread = Ease((_t - .34f) / .58f);
            var at = Camera(pan);
            SetCenter(at);
            _arena.Node.Modulate = new Color(1, 1, 1, Sat(spread * 7));
            _arena.Node.Scale = new Vector2(Mathf.Max(.001f, spread), Mathf.Max(.001f, Ease((spread - .06f) / .94f)));
            _rig?.Cradle(at, gather, spread, 0);
        });
        if (!Live) return;
        _arena.ResetFrameVisualState();
        _rig?.Cradle(Center, 1, 1, 0);
    }

    private async Task Perform()
    {
        if (!Live) return;
        Field.BeginSimulation(_enemy, _arena.LocalSoul);
        _simulation = true;
        Field.BlockSimulation = static () => Paused;
        _generation = Field.SimulationGeneration;
        try
        {
            switch (_move)
            {
                case GiftId: await Gift(); break;
                case WhipId: await Whip(); break;
                case OverloadId: await Overload(); break;
                case PonderId: await Ponder(); break;
            }
        }
        finally
        {
            Waiting = false;
            if (_generation == Field.SimulationGeneration) Field.EndSimulation();
            _simulation = false;
        }
    }

    internal async Task Close(DanmakuArena arena)
    {
        if (!Live || _arena != arena) return;
        if (_move == PonderId)
        {
            await FoldWildfire();
            return;
        }
        var origin = Center;
        arena.Node.PivotOffset = arena.OuterSize / 2;
        await Act(.68f, () =>
        {
            var spread = 1 - Ease(_t * 1.55f);
            var gather = 1 - Ease((_t - .51f) / .49f);
            var at = _move == OverloadId ? origin : Camera(1 - Ease(_t));
            SetCenter(at);
            arena.Node.Scale = Vector2.One * Mathf.Max(.001f, spread);
            arena.Node.Modulate = new Color(1, 1, 1, Sat(spread * 5));
            if (_move != OverloadId) _rig?.Cradle(at, gather, spread, _move == GiftId ? 1 : 0);
        });
        if (!Live) return;
        arena.Node.Hide();
        arena.ResetFrameVisualState();
    }

    private async Task Step()
    {
        do
        {
            _dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            if (!Live) return;
        } while (Paused);
        _clock += _dt;
        _elapsed += _dt;
    }

    private bool _covered;
    private void WatchOverlays()
    {
        if (_disposed || !Live || Paused == _covered) return;
        _covered = Paused;
        _rig?.Cover(_covered);
        if (GodotObject.IsInstanceValid(_cords)) _cords!.Visible = !_covered;
        if (GodotObject.IsInstanceValid(_embers)) _embers!.Visible = !_covered;
        if (GodotObject.IsInstanceValid(_damageLayer)) _damageLayer!.Visible = !_covered;
        if (_sky != null && GodotObject.IsInstanceValid(_sky))
        {
            _sky.Visible = !_covered;
            if (GodotObject.IsInstanceValid(_leafClip))
                _leafClip!.Visible = !_covered && _prayer != null && _world >= Inhale && _vision != Vision.Entry;
            if (_lens != null) _lens.Visible = !_covered && _vision == Vision.Pull;
            _grasp?.Cover(_covered);
            _lesson?.CoverWithdrawal(_covered);
        }
    }

    private async Task Act(float time, Action update)
    {
        _elapsed = 0;
        _dt = 0;
        while (Live)
        {
            _t = Sat(_elapsed / time);
            update();
            Paint();
            if (_t >= 1) return;
            await Step();
        }
    }

    private Vector2 Camera(float t)
    {
        // Zoom/pan the common combat scene, not the boss. Work in the room's
        // logical coordinates even if the viewport is letterboxed.
        var zoom = Mathf.Lerp(1, _move == PonderId ? 1.24f : 1.49f, t);
        var focus = _focus.Lerp(_held, t);
        var pivot = _cameraOrigin + _scene.PivotOffset;
        _scene.Scale = _cameraScale * zoom;
        _scene.Position = _cameraOrigin + focus - (pivot + (_focus - pivot) * zoom);
        RefreshCamera();
        return focus;
    }

    // NScreenShake restores its target position every process tick. Give it
    // the new baseline so impulses still apply on top of the camera.
    private void RefreshCamera()
    {
        if (NGame.Instance is { } game && game.ScreenshakeTarget == _scene)
            game.SetScreenShakeTarget(_scene);
    }

    private void SetCenter(Vector2 p) => _arena.ApplyLayoutOffset(p - _default);
    internal static void Fx(string name, float level = .65f, float pitch = 1) =>
        DanmakuCombatSounds.PlaySound(Path.Combine(Sounds, name + ".wav"), pitch, level);

    private void Paint()
    {
        if (!Live) return;
        _ink.QueueRedraw();
        _front.QueueRedraw();
        _sky?.QueueRedraw();
        _embers?.QueueRedraw();
        _cords?.QueueRedraw();
        _gripShade?.QueueRedraw();
        if (_sky != null) DrawOrnaments();
        _damageLayer?.QueueRedraw();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var run in _typeset) run.Dispose();
        _lesson?.Dispose();
        _grasp?.Remove();
        if (_move == PonderId)
        {
            _rig?.EndMending();
            if (GodotObject.IsInstanceValid(_health)) _health!.Position = _restingBar;
        }
        _rig?.Dispose();
        if (!_opened) return;
        if (GodotObject.IsInstanceValid(_tree)) _tree!.ProcessFrame -= WatchOverlays;
        if (_simulation && Field.SimulationGeneration == _generation) Field.EndSimulation();
        if (GodotObject.IsInstanceValid(_scene))
        {
            _scene.Scale = _cameraScale;
            _scene.Position = _cameraOrigin;
            RefreshCamera();
        }
        if (GodotObject.IsInstanceValid(_arena.Node) && DanmakuArenaHost.Arena == _arena)
        {
            _arena.Node.ZIndex = _oldZ;
            if (_glass != null) _arena.Interior.ZIndex = _insideZ;
            if (_recess) _arena.SetDefaultChromeVisible(true);
            _arena.ResetFrameVisualState();
            _arena.ResetLayoutOffset();
            foreach (var soul in _arena.Souls) soul.SetDrawAboveWorldVfx(false);
        }
        foreach (var layer in new CanvasItem?[] { _ink, _front, _leafClip, _sky, _lens, _strikes, _damageLayer, _glass, _embers, _cords, _gripShade })
        {
            if (!GodotObject.IsInstanceValid(layer)) continue;
            layer!.Hide();
            layer.QueueFree();
        }
    }
}
