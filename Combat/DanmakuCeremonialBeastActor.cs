using System.Reflection;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.TestSupport;

namespace BBT_STR.Combat;

/// <summary>
/// 把仪式兽的 Spine 抬到战斗框上面。蓝雾、白闪、冲刺位移都写在这只身上，回合结束送回原位。
/// </summary>
internal sealed class DanmakuCeremonialBeastActor
{
    internal const int BodyZ = 50;

    private static readonly Color FogBlue = new(0f, 0x49 / 255f, 0x99 / 255f, 1f);

    private const int BoneAttempts = 20;

    /// <summary>
    /// 意图框经常贴在脚底，不含鹿头。骨骼还没展开时，从前缘再往左留出的屏幕像素。
    /// </summary>
    private const float FallbackHeadReachPx = 460f;

    private readonly Node _visuals;

    private readonly Vector2 _boundsOffset;

    private readonly Vector2 _boundsSize;

    private ShaderMaterial? _fogMaterial;

    private Material? _savedSpineMaterial;

    private CanvasItem? _fogTarget;

    private Node? _spine;

    private GodotObject? _skeleton;

    private Godot.Collections.Array? _bones;

    private GodotObject? _animState;

    private int _boneAttempts;

    private Node? _windupLines;

    private ulong _sampleFrame = ulong.MaxValue;

    private DeerSample _sample;

    private DanmakuCeremonialBeastActor(
        MonsterModel monster,
        Node2D body,
        Node visuals,
        Vector2 homeGlobal,
        Vector2 homeScale,
        float homeRotation,
        Color homeModulate,
        int homeZ,
        bool homeZRelative,
        Vector2 boundsOffset,
        Vector2 boundsSize)
    {
        Monster = monster;
        Body = body;
        _visuals = visuals;
        HomeGlobal = homeGlobal;
        HomeScale = homeScale;
        HomeRotation = homeRotation;
        HomeModulate = homeModulate;
        HomeZ = homeZ;
        HomeZRelative = homeZRelative;
        _boundsOffset = boundsOffset;
        _boundsSize = boundsSize;
    }

    internal MonsterModel Monster { get; }

    internal Node2D Body { get; }

    internal Vector2 HomeGlobal { get; }

    internal Vector2 HomeScale { get; }

    internal float HomeRotation { get; }

    internal Color HomeModulate { get; }

    internal int HomeZ { get; }

    internal bool HomeZRelative { get; }

    internal static DanmakuCeremonialBeastActor? TryCapture(MonsterModel monster)
    {
        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(monster.Creature);
        var visuals = creatureNode?.Visuals;
        var body = visuals?.GetCurrentBody();
        if (body == null || !GodotObject.IsInstanceValid(body))
            return null;

        var canvasOrigin = body.GetGlobalTransformWithCanvas().Origin;
        var bounds = visuals!.Bounds;
        Rect2 rect;
        if (bounds is Control control && GodotObject.IsInstanceValid(control))
            rect = control.GetGlobalRect();
        else
            rect = new Rect2(canvasOrigin - new Vector2(90f, 140f), new Vector2(180f, 180f));

        return new DanmakuCeremonialBeastActor(
            monster,
            body,
            visuals,
            body.GlobalPosition,
            body.Scale,
            body.Rotation,
            body.Modulate,
            body.ZIndex,
            body.ZAsRelative,
            rect.Position - canvasOrigin,
            rect.Size);
    }

    internal void Lift()
    {
        if (!GodotObject.IsInstanceValid(Body))
            return;

        Body.ZAsRelative = false;
        Body.ZIndex = BodyZ;
        Body.Visible = true;
    }

    internal Rect2 BodyGlobalRect
    {
        get
        {
            if (!GodotObject.IsInstanceValid(Body))
                return new Rect2(HomeGlobal, _boundsSize);

            return new Rect2(CanvasOrigin() + _boundsOffset, _boundsSize);
        }
    }

    /// <summary>骨骼前缘还没量到。多等几帧，避免把脚底当成鹿头锁死。</summary>
    internal bool BonesPending => _bones == null && _boneAttempts < BoneAttempts;

    /// <summary>骨骼或挂点在屏幕上的横向跨度。回退距离不算。</summary>
    internal float LeadSpread => Sample().SkeletonSpread;

    /// <summary>朝左的鹿头，40×40 DR px。左缘贴骨骼最前端，不是脚底原点。</summary>
    internal Rect2 HitboxGlobal
    {
        get
        {
            var lead = Sample().Lead;
            var size = 40f * DanmakuOrangeSoulAssets.PixelScale;
            return new Rect2(new Vector2(lead.X, lead.Y - size * 0.5f), new Vector2(size, size));
        }
    }

    /// <summary>蓝雾用的本体包围盒，含鹿头，不单用意图框。</summary>
    internal Rect2 VisualGlobalRect => Sample().Visual;

    internal void MoveBy(Vector2 canvasDelta)
    {
        if (!GodotObject.IsInstanceValid(Body) || canvasDelta == Vector2.Zero)
            return;

        if (Body.GetParent() is CanvasItem parent && parent.IsInsideTree())
        {
            var parentXf = parent.GetGlobalTransformWithCanvas();
            var origin = Body.GetGlobalTransformWithCanvas().Origin;
            Body.Position = parentXf.AffineInverse() * (origin + canvasDelta);
        }
        else
        {
            Body.GlobalPosition += canvasDelta;
        }

        _sampleFrame = ulong.MaxValue;
    }

    internal void MoveHitboxLeftTo(float canvasX)
    {
        var hit = HitboxGlobal;
        MoveBy(new Vector2(canvasX - hit.Position.X, 0f));
    }

    internal void MoveHitboxCenterYTo(float globalY)
    {
        var hit = HitboxGlobal;
        MoveBy(new Vector2(0f, globalY - hit.GetCenter().Y));
    }

    internal void SetWorldTimeScale(float scale)
    {
        scale = Mathf.Max(0f, scale);
        try
        {
            var state = NCombatRoom.Instance?.GetCreatureNode(Monster.Creature)?.SpineAnimation.GetAnimationState();
            if (state != null)
            {
                var stateType = state.GetType();
                var stateScale = stateType.GetProperty("TimeScale", BindingFlags.Instance | BindingFlags.Public);
                WriteScale(stateScale, state, scale);
                var current = stateType.GetMethod("GetCurrent", BindingFlags.Instance | BindingFlags.Public);
                var track = current?.Invoke(state, [0]);
                if (track != null)
                    WriteScale(track.GetType().GetProperty("TimeScale", BindingFlags.Instance | BindingFlags.Public), track, scale);
            }
        }
        catch (Exception)
        {
            // 取不到轨道时鹿仍按位移走。
        }

        try
        {
            var spine = _spine ?? FindSpine(Body);
            _spine = spine;
            if (spine == null || !spine.HasMethod("get_animation_state"))
                return;

            if (_animState == null || !GodotObject.IsInstanceValid(_animState))
                _animState = spine.Call("get_animation_state").AsGodotObject();

            _animState?.Set("time_scale", scale);
            if (_animState != null && _animState.HasMethod("get_current"))
            {
                var track = _animState.Call("get_current", 0).AsGodotObject();
                track?.Set("time_scale", scale);
            }
        }
        catch (Exception)
        {
            _animState = null;
        }
    }

    internal void Trigger(string animation)
    {
        if (Monster.Creature == null)
            return;

        try
        {
            _ = CreatureCmd.TriggerAnim(Monster.Creature, animation, 0f);
        }
        catch (Exception)
        {
            // 动画名对不上时不打断冲撞。
        }
    }

    internal void SetFog(Color color, float alpha)
    {
        if (alpha <= 0.001f)
        {
            ClearFog();
            return;
        }

        var target = FogTarget();
        if (target == null)
            return;

        _fogMaterial ??= new ShaderMaterial { Shader = FogShader };
        if (_savedSpineMaterial == null)
            _savedSpineMaterial = target.Material;
        _fogMaterial.SetShaderParameter("fog_color", color);
        _fogMaterial.SetShaderParameter("fog_alpha", alpha);
        target.Material = _fogMaterial;
    }

    internal void SetBlueFog() => SetFog(FogBlue, 0.8f);

    internal void ClearFog()
    {
        if (_fogTarget != null && GodotObject.IsInstanceValid(_fogTarget))
            _fogTarget.Material = _savedSpineMaterial;

        _savedSpineMaterial = null;
    }

    internal void SpawnWindupLines()
    {
        FreeWindupLines();
        _windupLines = DanmakuCeremonialBeastPresentation.SpawnWindupLines();
    }

    internal void FreeWindupLines()
    {
        if (_windupLines != null && GodotObject.IsInstanceValid(_windupLines))
        {
            if (_windupLines is CanvasItem item)
                item.Visible = false;

            _windupLines.QueueFree();
        }

        _windupLines = null;
    }

    internal void RestoreImmediate()
    {
        ClearFog();
        FreeWindupLines();
        SetWorldTimeScale(1f);
        if (!GodotObject.IsInstanceValid(Body))
            return;

        Body.Visible = true;
        Body.GlobalPosition = HomeGlobal;
        Body.Scale = HomeScale;
        Body.Rotation = HomeRotation;
        Body.Modulate = HomeModulate;
        Body.ZIndex = HomeZ;
        Body.ZAsRelative = HomeZRelative;
    }

    private Vector2 CanvasOrigin() =>
        GodotObject.IsInstanceValid(Body)
            ? Body.GetGlobalTransformWithCanvas().Origin
            : HomeGlobal;

    private DeerSample Sample()
    {
        var frame = Engine.GetProcessFrames();
        if (_sampleFrame == frame)
            return _sample;

        _sampleFrame = frame;
        _sample = ComputeSample();
        return _sample;
    }

    private DeerSample ComputeSample()
    {
        var origin = CanvasOrigin();
        var bounds = new Rect2(origin + _boundsOffset, _boundsSize);
        var points = new List<Vector2>(48);
        CollectBonePoints(points);
        CollectVisualPoints(points, origin);

        var minX = float.MaxValue;
        var maxX = float.MinValue;
        var minY = float.MaxValue;
        var maxY = float.MinValue;
        var count = 0;
        var near = bounds.Grow(700f);
        foreach (var point in points)
        {
            if (!near.HasPoint(point))
                continue;

            count++;
            minX = Mathf.Min(minX, point.X);
            maxX = Mathf.Max(maxX, point.X);
            minY = Mathf.Min(minY, point.Y);
            maxY = Mathf.Max(maxY, point.Y);
        }

        var skeletonSpread = count >= 2 ? maxX - minX : 0f;
        if (count == 0)
        {
            minX = bounds.Position.X;
            maxX = bounds.End.X;
            minY = bounds.Position.Y;
            maxY = bounds.End.Y;
        }

        // 意图框贴在原点上时，鹿头还在更左边。骨骼跨度够了就用骨骼，不再加这段。
        if (origin.X - minX < 100f && skeletonSpread < 80f)
            minX = origin.X - Mathf.Max(FallbackHeadReachPx, _boundsSize.X * 0.65f);

        var front = minX + 64f;
        var ySum = 0f;
        var yCount = 0;
        foreach (var point in points)
        {
            if (point.X < minX - 1f || point.X > front || !near.HasPoint(point))
                continue;

            ySum += point.Y;
            yCount++;
        }

        var leadY = yCount > 0 ? ySum / yCount : bounds.GetCenter().Y;
        if (yCount <= 1)
            leadY = Mathf.Lerp(leadY, bounds.GetCenter().Y, 0.35f);

        var visualMin = new Vector2(Mathf.Min(minX, bounds.Position.X), Mathf.Min(minY, bounds.Position.Y));
        var visualMax = new Vector2(Mathf.Max(maxX, bounds.End.X), Mathf.Max(maxY, bounds.End.Y));
        return new DeerSample
        {
            Lead = new Vector2(minX, leadY),
            SkeletonSpread = skeletonSpread,
            Visual = new Rect2(visualMin, visualMax - visualMin),
        };
    }

    private void CollectBonePoints(List<Vector2> points)
    {
        var spine = _spine ?? FindSpine(Body);
        _spine = spine;
        if (spine is not Node2D sprite || !GodotObject.IsInstanceValid(sprite) || !sprite.IsInsideTree())
            return;

        if (_bones == null && _boneAttempts < BoneAttempts)
        {
            _boneAttempts++;
            try
            {
                if (_skeleton == null || !GodotObject.IsInstanceValid(_skeleton))
                {
                    if (!spine.HasMethod("get_skeleton"))
                        return;

                    _skeleton = spine.Call("get_skeleton").AsGodotObject();
                }

                if (_skeleton != null && _skeleton.HasMethod("get_bones"))
                    _bones = _skeleton.Call("get_bones").AsGodotArray();
            }
            catch (Exception)
            {
                _skeleton = null;
                _bones = null;
            }
        }

        if (_bones == null)
            return;

        var xf = sprite.GetGlobalTransformWithCanvas();
        foreach (var item in _bones)
        {
            var bone = item.AsGodotObject();
            if (bone == null || !bone.HasMethod("get_world_x") || !bone.HasMethod("get_world_y"))
                continue;

            try
            {
                var local = new Vector2(
                    bone.Call("get_world_x").AsSingle(),
                    bone.Call("get_world_y").AsSingle());
                points.Add(xf * local);
            }
            catch (Exception)
            {
                // 这根骨骼失效就跳过，下一帧再试别的。
            }
        }
    }

    private void CollectVisualPoints(List<Vector2> points, Vector2 origin)
    {
        if (!GodotObject.IsInstanceValid(_visuals))
            return;

        foreach (var child in _visuals.GetChildren())
        {
            if (child is not Node2D node || node == Body || !GodotObject.IsInstanceValid(node))
                continue;

            if (IsUtilityName(node.Name))
                continue;

            var point = node.GetGlobalTransformWithCanvas().Origin;
            if (point.DistanceSquaredTo(origin) > 1400f * 1400f)
                continue;

            points.Add(point);
        }
    }

    private static bool IsUtilityName(string name)
    {
        var n = name.ToLowerInvariant();
        return n.Contains("bound")
            || n.Contains("health")
            || n.Contains("intent")
            || n.Contains("shadow")
            || n.Contains("label")
            || n.Contains("hp");
    }

    private CanvasItem? FogTarget()
    {
        if (_fogTarget != null && GodotObject.IsInstanceValid(_fogTarget))
            return _fogTarget;

        var spine = FindSpine(Body);
        _fogTarget = spine as CanvasItem ?? Body;
        return _fogTarget;
    }

    private static void WriteScale(PropertyInfo? property, object target, float scale)
    {
        if (property is not { CanWrite: true })
            return;

        if (property.PropertyType == typeof(float))
            property.SetValue(target, scale);
        else if (property.PropertyType == typeof(double))
            property.SetValue(target, (double)scale);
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

    private static Shader FogShader { get; } = new()
    {
        Code =
            """
            shader_type canvas_item;
            render_mode unshaded;
            uniform vec4 fog_color : source_color = vec4(0.0, 0.286, 0.6, 1.0);
            uniform float fog_alpha = 0.8;
            void fragment() {
                vec4 tex = texture(TEXTURE, UV);
                float a = clamp(fog_alpha, 0.0, 1.0);
                vec3 fog = fog_color.rgb;
                vec3 col = mix(tex.rgb, fog, a);
                col += fog * a;
                COLOR = vec4(col, tex.a * COLOR.a);
            }
            """,
    };
}

/// <summary>原版犁地起手 / 收招。弹幕只替换中间的伤害和震屏。</summary>
internal static class DanmakuCeremonialBeastPresentation
{
    internal const string PlowSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_plow";

    internal const string PlowEndSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_plow_end";

    internal static void SetInMidCharge(MonsterModel monster, bool value)
    {
        var property = monster.GetType().GetProperty(
            "InMidCharge",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (property is { CanWrite: true } && property.PropertyType == typeof(bool))
            property.SetValue(monster, value);
    }

    internal static void PlayPlowSfx()
    {
        if (TestMode.IsOff)
            SfxCmd.Play(PlowSfx);
    }

    internal static void PlayPlowEnd()
    {
        if (TestMode.IsOff)
            SfxCmd.Play(PlowEndSfx);
    }

    /// <summary>
    /// 挂到战斗特效层，不挂到会翻转、放大的 Spine 上。
    /// 挂在身上时负缩放会把横线甩到屏幕右下，拉成绿色长条。
    /// </summary>
    internal static Node? SpawnWindupLines()
    {
        Node? lines;
        try
        {
            lines = NHorizontalLinesVfx.Create(new Color("BFFFC880"), 1.2, movingRightwards: false);
        }
        catch (Exception)
        {
            return null;
        }

        if (lines == null || !GodotObject.IsInstanceValid(lines))
            return null;

        var parent = NCombatRoom.Instance?.CombatVfxContainer;
        if (parent == null || !GodotObject.IsInstanceValid(parent))
        {
            lines.QueueFree();
            return null;
        }

        var current = lines.GetParent();
        if (current != parent)
        {
            current?.RemoveChild(lines);
            parent.AddChildSafely(lines);
            if (lines is Node2D node)
            {
                node.TopLevel = false;
                node.Scale = Vector2.One;
                node.Rotation = 0f;
                if (current != null)
                    node.Position = Vector2.Zero;
            }
        }

        return lines;
    }
}

internal readonly struct DeerSample
{
    internal Vector2 Lead { get; init; }

    internal float SkeletonSpread { get; init; }

    internal Rect2 Visual { get; init; }
}
