using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>把场上墨宝的骨骼临时搬进战斗框，结束时送回原位。</summary>
internal sealed class DanmakuInkletActor
{
    private Tween? _tween;

    private Sprite2D? _diveGlow;

    private Sprite2D? _diveRing;

    private DanmakuInkletActor(
        MonsterModel monster,
        Node2D body,
        Vector2 homeGlobal,
        Vector2 homeScale,
        float homeRotation,
        Color homeModulate,
        int homeZ,
        bool homeZRelative,
        Vector2 boundsSize)
    {
        Monster = monster;
        Body = body;
        HomeGlobal = homeGlobal;
        HomeScale = homeScale;
        HomeRotation = homeRotation;
        HomeModulate = homeModulate;
        HomeZ = homeZ;
        HomeZRelative = homeZRelative;
        BoundsSize = boundsSize;
    }

    internal MonsterModel Monster { get; }

    internal Node2D Body { get; }

    internal Vector2 HomeGlobal { get; }

    internal Vector2 HomeScale { get; }

    internal float HomeRotation { get; }

    internal Color HomeModulate { get; }

    internal int HomeZ { get; }

    internal bool HomeZRelative { get; }

    internal Vector2 BoundsSize { get; }

    internal static List<DanmakuInkletActor> CaptureAlive()
    {
        var actors = new List<DanmakuInkletActor>();
        var combat = CombatManager.Instance?.DebugOnlyGetState();
        if (combat == null)
            return actors;

        foreach (var enemy in combat.Enemies)
        {
            if (!enemy.IsAlive || !DanmakuMonsterKinds.IsInklet(enemy.Monster))
                continue;

            var actor = TryCapture(enemy.Monster!);
            if (actor != null)
                actors.Add(actor);
        }

        actors.Sort(static (a, b) => a.HomeGlobal.X.CompareTo(b.HomeGlobal.X));
        return actors;
    }

    internal Vector2 ScaleFor(float pixels)
    {
        var span = Mathf.Max(BoundsSize.X, BoundsSize.Y);
        if (span < 1f)
            span = 180f;

        var factor = pixels / span;
        return new Vector2(HomeScale.X * factor, HomeScale.Y * factor);
    }

    internal void Lift()
    {
        if (!GodotObject.IsInstanceValid(Body))
            return;

        Body.ZAsRelative = false;
        Body.ZIndex = 80;
        Body.Visible = true;
    }

    internal void Place(Vector2 fieldCenter, float rotation, Vector2 scale)
    {
        if (!GodotObject.IsInstanceValid(Body))
            return;

        var global = DanmakuCoordBridge.TryBulletFieldToGlobal(fieldCenter);
        if (global is not { } destination)
            return;

        KillMotion();
        Body.Visible = true;
        Body.GlobalPosition = destination;
        Body.Rotation = rotation;
        Body.Scale = scale;
    }

    internal async Task TweenTo(
        Vector2 globalPosition,
        Vector2 scale,
        float rotation,
        float seconds,
        Tween.EaseType ease,
        Tween.TransitionType trans)
    {
        if (!GodotObject.IsInstanceValid(Body))
            return;

        KillMotion();
        if (seconds <= 0f)
        {
            Body.GlobalPosition = globalPosition;
            Body.Scale = scale;
            Body.Rotation = rotation;
            return;
        }

        var tween = Body.CreateTween();
        _tween = tween;
        tween.SetIgnoreTimeScale(true);
        tween.SetEase(ease);
        tween.SetTrans(trans);
        tween.TweenProperty(Body, "global_position", globalPosition, seconds);
        tween.Parallel().TweenProperty(Body, "scale", scale, seconds);
        tween.Parallel().TweenProperty(Body, "rotation", rotation, seconds);
        await DanmakuFrameWait.WaitSecondsAsync(seconds);
        if (GodotObject.IsInstanceValid(tween) && tween.IsRunning())
            tween.Kill();
        if (_tween == tween)
            _tween = null;

        if (!GodotObject.IsInstanceValid(Body))
            return;

        Body.GlobalPosition = globalPosition;
        Body.Scale = scale;
        Body.Rotation = rotation;
    }

    internal void PlayJab(float timeScale, bool restart)
    {
        if (restart)
            TryTrigger("Attack");

        TrySetAnimation(loop: false, timeScale, restart, "attack", "Attack");
    }

    internal void PlayHurt()
    {
        TryTrigger("Hurt");
        TrySetAnimation(loop: false, 1f, restart: true, "hurt", "Hit", "hit");
    }

    internal void PlayIdleLoop() =>
        TrySetAnimation(loop: true, 1f, restart: true, "idle", "Idle", "idle_loop");

    private void TryTrigger(string animation)
    {
        if (Monster.Creature == null)
            return;

        try
        {
            _ = CreatureCmd.TriggerAnim(Monster.Creature, animation, 0f);
        }
        catch (Exception)
        {
            // 触发名对不上时仍尝试直接设骨骼动画。
        }
    }

    private void TrySetAnimation(bool loop, float timeScale, bool restart, params string[] names)
    {
        try
        {
            var spine = FindSpine(Body);
            if (spine == null || !spine.HasMethod("get_animation_state"))
                return;

            var state = spine.Call("get_animation_state").AsGodotObject();
            if (state == null)
                return;

            if (!restart)
            {
                state.Set("time_scale", timeScale);
                return;
            }

            foreach (var name in names)
            {
                try
                {
                    var entry = state.Callv("set_animation", [name, loop, 0]);
                    if (entry.VariantType == Variant.Type.Nil || entry.AsGodotObject() == null)
                        continue;

                    state.Set("time_scale", timeScale);
                    return;
                }
                catch (Exception)
                {
                    // 换下一个动画名。
                }
            }
        }
        catch (Exception)
        {
            // 骨骼动画名对不上时不打断弹幕。
        }
    }

    internal void SetDiveAura(float haloDiameterPx)
    {
        if (!GodotObject.IsInstanceValid(Body))
            return;

        var glow = _diveGlow;
        if (glow == null || !GodotObject.IsInstanceValid(glow))
        {
            glow = new Sprite2D
            {
                Name = "InkletDiveGlow",
                Texture = DanmakuInkletBallBullet.GlowTexture(),
                Centered = true,
                Material = DanmakuInkletBallBullet.AdditiveMaterial(),
                ZIndex = -2,
            };
            _diveGlow = glow;
            Body.AddChild(glow);
        }

        var ring = _diveRing;
        if (ring == null || !GodotObject.IsInstanceValid(ring))
        {
            ring = new Sprite2D
            {
                Name = "InkletDiveRing",
                Texture = DanmakuInkletBallBullet.RingTexture(),
                Centered = true,
                ZIndex = -1,
                Modulate = new Color(0.25f, 0.95f, 0.38f, 0.95f),
            };
            _diveRing = ring;
            Body.AddChild(ring);
        }

        var parentScale = Mathf.Max(0.05f, Mathf.Abs(Body.Scale.X));
        const float tex = 64f;
        glow.Scale = Vector2.One * (haloDiameterPx / tex / parentScale);
        glow.Modulate = new Color(0.28f, 1f, 0.42f, 0.8f);
        ring.Scale = Vector2.One * (haloDiameterPx * 0.64f / tex / parentScale);
    }

    internal void ClearDiveAura()
    {
        FreeSprite(_diveGlow);
        FreeSprite(_diveRing);
        _diveGlow = null;
        _diveRing = null;
    }

    internal void RestoreImmediate()
    {
        ClearDiveAura();
        if (!GodotObject.IsInstanceValid(Body))
            return;

        KillMotion();
        Body.Visible = true;
        Body.GlobalPosition = HomeGlobal;
        Body.Scale = HomeScale;
        Body.Rotation = HomeRotation;
        Body.Modulate = HomeModulate;
        Body.ZIndex = HomeZ;
        Body.ZAsRelative = HomeZRelative;
        ResumeHomeIdle();
    }

    /// <summary>刺击会把骨骼停在攻击末帧，并把 time_scale 留在出手速度。回家后回到循环待机。</summary>
    internal void ResumeHomeIdle()
    {
        try
        {
            var spine = FindSpine(Body);
            if (spine != null && spine.HasMethod("get_animation_state"))
            {
                var state = spine.Call("get_animation_state").AsGodotObject();
                state?.Set("time_scale", 1f);
                if (state != null && state.HasMethod("get_current"))
                {
                    var track = state.Call("get_current", 0).AsGodotObject();
                    track?.Set("time_scale", 1f);
                }
            }
        }
        catch (Exception)
        {
            // 取不到轨道时仍尝试切回待机。
        }

        PlayIdleLoop();
    }

    private void KillMotion()
    {
        if (_tween != null && GodotObject.IsInstanceValid(_tween) && _tween.IsRunning())
            _tween.Kill();
        _tween = null;
    }

    private static DanmakuInkletActor? TryCapture(MonsterModel monster)
    {
        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(monster.Creature);
        var visuals = creatureNode?.Visuals;
        var body = visuals?.GetCurrentBody();
        if (body == null || !GodotObject.IsInstanceValid(body))
            return null;

        var bounds = visuals!.Bounds != null && GodotObject.IsInstanceValid(visuals.Bounds)
            ? visuals.Bounds.Size
            : new Vector2(180f, 180f);
        return new DanmakuInkletActor(
            monster,
            body,
            body.GlobalPosition,
            body.Scale,
            body.Rotation,
            body.Modulate,
            body.ZIndex,
            body.ZAsRelative,
            bounds);
    }

    private static void FreeSprite(Sprite2D? sprite)
    {
        if (sprite != null && GodotObject.IsInstanceValid(sprite))
            sprite.QueueFree();
    }

    private static Node? FindSpine(Node node)
    {
        if (!GodotObject.IsInstanceValid(node))
            return null;

        if (node.GetClass() == "SpineSprite")
            return node;

        foreach (var child in node.GetChildren())
        {
            if (child is not Node childNode)
                continue;

            var found = FindSpine(childNode);
            if (found != null)
                return found;
        }

        return null;
    }
}
