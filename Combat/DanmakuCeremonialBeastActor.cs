using System.Reflection;
using Godot;
using MegaCrit.Sts2.Core.Commands;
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

    private readonly Vector2 _boundsOffset;

    private readonly Vector2 _boundsSize;

    private ShaderMaterial? _fogMaterial;

    private Material? _savedSpineMaterial;

    private CanvasItem? _fogTarget;

    private DanmakuCeremonialBeastActor(
        MonsterModel monster,
        Node2D body,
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

        var bounds = visuals!.Bounds;
        Rect2 rect;
        if (bounds is Control control && GodotObject.IsInstanceValid(control))
            rect = control.GetGlobalRect();
        else
            rect = new Rect2(body.GlobalPosition - new Vector2(90f, 140f), new Vector2(180f, 180f));

        return new DanmakuCeremonialBeastActor(
            monster,
            body,
            body.GlobalPosition,
            body.Scale,
            body.Rotation,
            body.Modulate,
            body.ZIndex,
            body.ZAsRelative,
            rect.Position - body.GlobalPosition,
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

            return new Rect2(Body.GlobalPosition + _boundsOffset, _boundsSize);
        }
    }

    /// <summary>朝左的鹿头，40×40 DR px。贴在包围盒左缘、靠上的位置。</summary>
    internal Rect2 HitboxGlobal
    {
        get
        {
            var body = BodyGlobalRect;
            var size = 40f * DanmakuOrangeSoulAssets.PixelScale;
            var left = body.Position.X;
            var centerY = body.Position.Y + body.Size.Y * 0.32f;
            return new Rect2(new Vector2(left, centerY - size * 0.5f), new Vector2(size, size));
        }
    }

    internal void MoveBy(Vector2 globalDelta)
    {
        if (!GodotObject.IsInstanceValid(Body))
            return;

        Body.GlobalPosition += globalDelta;
    }

    internal void MoveHitboxLeftTo(float globalX)
    {
        var hit = HitboxGlobal;
        MoveBy(new Vector2(globalX - hit.Position.X, 0f));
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
            if (state == null)
                return;

            var stateType = state.GetType();
            var stateScale = stateType.GetProperty("TimeScale", BindingFlags.Instance | BindingFlags.Public);
            WriteScale(stateScale, state, scale);
            var current = stateType.GetMethod("GetCurrent", BindingFlags.Instance | BindingFlags.Public);
            var track = current?.Invoke(state, [0]);
            if (track != null)
                WriteScale(track.GetType().GetProperty("TimeScale", BindingFlags.Instance | BindingFlags.Public), track, scale);
        }
        catch (Exception)
        {
            // 取不到轨道时鹿仍按位移走。
        }

        try
        {
            var spine = FindSpine(Body);
            if (spine == null || !spine.HasMethod("get_animation_state"))
                return;

            var godotState = spine.Call("get_animation_state").AsGodotObject();
            godotState?.Set("time_scale", scale);
        }
        catch (Exception)
        {
            // Godot Spine 与 MegaSpine 二选一即可。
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

    internal void RestoreImmediate()
    {
        ClearFog();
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

    internal static void SpawnWindupLines(Node parent)
    {
        try
        {
            var lines = NHorizontalLinesVfx.Create(new Color("BFFFC880"), 1.2, movingRightwards: false);
            if (lines != null && GodotObject.IsInstanceValid(lines) && lines.GetParent() == null)
                parent.AddChild(lines);
        }
        catch (Exception)
        {
            // 横线特效挂不上时冲撞照常开始。
        }
    }
}
