using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using static BBT_STR.Combat.Patterns.KinArt;
using static BBT_STR.Combat.Patterns.KinMotion;
using Pose = BBT_STR.Combat.Patterns.KinRig.Pose;

namespace BBT_STR.Combat.Patterns;

/// <summary>Runs under the native victory transition. It owns no combat task, target, hit or reward.</summary>
internal sealed class KinFarewell
{
    private readonly record struct Runner(KinRole Role, KinRig Rig, Pose Start, Pose Home);
    private readonly List<Runner> _runners = [];
    private readonly Node2D _layer = new() { Name = "KinFarewell" };
    private bool _answered, _extra;
    private Vector2 _head, _landing;
    private float _frame, _scale;
    private Vector2 _mask;
    private float _tilt, _width, _flip;

    internal static void Play(NCreature actor, KinPriest priest, KinMemory? memory)
    {
        if (NCombatRoom.Instance is { } room && actor.Visuals.SpineBody is { } sprite)
            TaskHelper.RunSafely(new KinFarewell().RunAsync(room, actor, priest, sprite, memory));
    }

    private async Task RunAsync(NCombatRoom room, NCreature actor, KinPriest priest, MegaSprite sprite, KinMemory? memory)
    {
        var parent = room.CombatVfxContainer;
        if (!GodotObject.IsInstanceValid(parent) || !parent.IsInsideTree()) return;
        var tree = parent.GetTree();
        parent.AddChild(_layer);
        _layer.Draw += Draw;
        var body = actor.Body;
        var originalCanvas = body.GetGlobalTransformWithCanvas();
        var space = _layer.GetGlobalTransformWithCanvas().AffineInverse() * originalCanvas;
        _scale = space.X.Length() / 0.30f;
        _head = space * new Vector2(-175, -369);
        _landing = new Vector2(space.Origin.X - 104 * _scale, space.Origin.Y - 45 * _scale);
        var convert = space * body.GlobalTransform.AffineInverse();
        _answered = memory?.Answered == true;
        using var skeleton = sprite.GetSkeleton();
        using var skull = skeleton?.FindSlot("skull");
        var detach = Callable.From<GodotObject>(_ =>
        {
            if (_frame >= 5) skull?.BoundObject.Call("set_attachment", default(Variant)).Dispose();
        });
        var attached = false;
        try
        {
            if (skull != null) attached = sprite.ConnectBeforeWorldTransformsChange(detach) == Error.Ok;
            foreach (var enemy in priest.CombatState.Enemies)
            {
                if (!enemy.IsAlive || enemy.Monster is not KinFollower follower) continue;
                var role = DanmakuKinTurn.RoleOf(follower);
                var rig = memory?.Stage?.TakeRunner(role) ?? KinRig.Create(_layer, role, new KinSource(follower, 0));
                if (rig != null) _runners.Add(new(role, rig, rig.StartRetreat(_layer), rig.Home));
            }
            _extra = _runners.Any(r => r.Role == KinRole.C);
            _runners.Sort((a, b) => _extra
                ? a.Start.Center.DistanceSquaredTo(_head).CompareTo(b.Start.Center.DistanceSquaredTo(_head))
                : a.Role.CompareTo(b.Role));
            if (_runners.Count > 0)
            {
                var from = _runners[0].Home.Center;
                _landing = from.Lerp(_landing, 0.42f);
                // In Dread the nearest one is already on the right. Let the
                // others catch up from the left without crossing through it.
                if (_extra && _runners.Count > 1) _landing.X = from.X - 72 * _scale;
            }
            var start = Time.GetTicksMsec();
            var elapsed = 0f;
            while (GodotObject.IsInstanceValid(_layer) && _layer.IsInsideTree()
                && NCombatRoom.Instance == room && NOverlayStack.Instance?.Peek() is not NRewardsScreen)
            {
                _frame = (Time.GetTicksMsec() - start) * 0.03f;
                if (_frame >= 36) break;
                if (_frame < 5 && GodotObject.IsInstanceValid(body) && sprite.GetGlobalBoneTransform("face") is { } head)
                    _head = convert * head.Origin;
                for (var i = 0; i < _runners.Count; ++i)
                    _runners[i].Rig.Set(Run(_runners[i], i), elapsed: (_frame - elapsed) / 30);
                elapsed = _frame;
                Toss();
                _layer.QueueRedraw();
                await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            }
        }
        finally
        {
            if (attached && GodotObject.IsInstanceValid(body)) sprite.DisconnectBeforeWorldTransformsChange(detach);
            foreach (var runner in _runners) runner.Rig.Dispose();
            if (GodotObject.IsInstanceValid(_layer))
            {
                _layer.Draw -= Draw;
                _layer.QueueFree();
            }
        }
    }

    private Pose Run(Runner actor, int i)
    {
        var alone = _runners.Count == 1;
        var approach = Ease(_frame, i == 0 ? 1 : 5, i == 0 ? 15 : 18 + i);
        var bow = i > 0 ? Pulse(_frame, 18 + i, 5) : 0;
        var receive = i == 0 ? Pulse(_frame, 15, 4) : 0;
        var go = Ramp(_frame, 21 + i, 36);
        var distance = go * go * (1210 + 110 * i);
        var step = _frame * (0.72f + 1.9f * go) + i * 0.8f;
        var turn = alone && _answered ? Ease(_frame, 15, 20) * (1 - Ease(_frame, 23, 28)) : 0;
        var side = (_extra ? -1 : 1) * i * (216 - 34 * Ease(_frame, 17, 22));
        var at = Arc(actor.Start.Center, _landing + new Vector2(side, 0) * _scale,
            approach, (i == 0 ? 104 : 38) * _scale);
        at += new Vector2(distance, 15 * bow - 14 * Mathf.Abs(Mathf.Sin(step)) + 11 * receive) * _scale;
        var glanceBack = alone && (_answered || actor.Role != KinRole.A);
        var right = i == 0 ? !glanceBack || _frame < 16 || _frame > 23 : side < 0 || _frame > 22;
        var ready = Ease(_frame, 0, 4);
        var brace = i == 0 ? 0 : Ease(_frame, 17, 21) * (1 - Ease(_frame, 22, 26));
        var reach = 1.37f * Pulse(_frame, 11, 7) + 0.89f * turn + 0.33f * brace;
        var tilt = 0.14f * Mathf.Sin(step) + (right ? 1 : -1) * bow * 0.49f + 0.39f * go;
        var scale = Mathf.Lerp(actor.Start.Scale, actor.Home.Scale, approach);
        return new Pose(at, scale, Mathf.LerpAngle(actor.Start.Tilt, tilt, ready),
            Mathf.Lerp(actor.Start.Squash, 1 - 0.20f * bow - 0.29f * receive, ready),
            ready < 0.5f ? actor.Start.Right : right, "attack_boomerang", 14 + 1.8f * Mathf.Sin(step),
            Raise: reach, Look: 19 * bow - 12 * turn + (alone && !_answered ? 15 * Pulse(_frame, 20, 5) : 0),
            Stride: Mathf.Sin(step) * 83 * ready, Lift: Mathf.Cos(step) * 49 * ready);
    }

    private void Toss()
    {
        _width = 75;
        _flip = 1;
        var t = Ramp(_frame, 5, 15);
        var land = _landing;
        if (_runners.Count == 0)
        {
            var bounce = Ramp(_frame, 15, 24);
            var settle = Ramp(_frame, 24, 30);
            land += Vector2.Up * _scale * (114 * bounce * (1 - bounce) + 37 * settle * (1 - settle));
            _tilt = -0.22f + t * 1.09f + 0.78f * bounce - 0.28f * settle;
        }
        else
        {
            var leader = _runners[0].Rig.Current;
            var alone = _runners.Count == 1;
            var lift = Ease(_frame, 10, 16);
            var offset = alone ? new Vector2(59, 5) : new Vector2(3, -21);
            land = leader.Center + offset * _scale;
            _width += lift * (alone ? 9 : 65);
            if (!alone) _flip = 1 - 2 * Ease(_frame, 20, 24);
            _tilt = Mathf.Lerp(-0.22f, leader.Tilt - 0.18f + (alone ? -0.51f : 0.31f) * lift, t);
        }
        _mask = Arc(_head, land, t, 61 * _scale);
    }

    private void Draw()
    {
        foreach (var runner in _runners)
        {
            var pose = runner.Rig.Current;
            var shadow = new Vector2(pose.Center.X, _landing.Y + 59 * _scale);
            var spread = Mathf.Clamp(1.14f - (shadow.Y - pose.Center.Y) / (405 * _scale), 0.37f, 1);
            Stamp(_layer, Shadow, shadow, new Vector2(157, 25) * spread * _scale, 0, new Color(Colors.White, spread));
            runner.Rig.Draw(_layer, pose, Colors.White);
        }
        if (_frame < 5) return;
        var age = _frame - 15;
        if (age > 0)
            for (var i = 0; i < 29; ++i)
            {
                var v = new Vector2(Mathf.Sin(87.36f * i) * 10, -4 - i % 7);
                if (_runners.Count == 0 && Mathf.Abs(v.X) < 5) v.X = i % 2 == 0 ? 5 : -5;
                var drift = v * age + Vector2.Down * 0.58f * age * age;
                drift.Y = Mathf.Min(drift.Y, 54 - i % 9);
                var p = _landing + drift * _scale;
                var alpha = 1 - Ease(age, 5, 19);
                Stamp(_layer, i % 6 == 0 ? Leaf : Hay, p, new Vector2(9, 22) * _scale,
                    i + age * 0.31f, new Color(Colors.White, alpha));
            }
        var fade = _runners.Count == 0 ? 1 - Ease(_frame, 31, 36) : 1f;
        Stamp(_layer, Mask, _mask, new Vector2(_flip, 1.51f) * (_width * _scale), _tilt,
            new Color(Colors.White, fade));
    }
}
