using Godot;
using BBT_STR.Combat.Patterns;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>雾菇演出身体。沿用场上骨骼搬移及独立假身骨架的先例，退出时完整还原。</summary>
internal sealed class DanmakuFogmogActor : IDisposable
{
    private readonly Node2D _body;
    private readonly bool _copy;
    private readonly Vector2 _homePosition;
    private readonly Vector2 _homeScale;
    private readonly float _homeRotation;
    private readonly Color _homeModulate;
    private readonly bool _homeVisible;
    private readonly int _homeZ;
    private readonly bool _homeZRelative;
    private readonly Vector2 _centerOffset;
    private readonly Vector2 _size;
    private readonly List<(CanvasItem Item, Material? Material, bool UseParent)> _materials = [];
    private ShaderMaterial? _fogMaterial;
    private readonly HashSet<ulong> _painted = [];
    private float _opacity = 1f;
    private float _factor = 1f;
    private float _flashAlpha;
    private Color _flashColor = Colors.White;
    private bool _charging;
    private bool _mirrored;
    private bool _fogHooked;
    private bool _disposed;
    private Func<bool>? _ownerAlive;

    private DanmakuFogmogActor(Node2D body, Vector2 centerOffset, Vector2 size, bool copy)
    {
        _body = body;
        _copy = copy;
        _homePosition = body.GlobalPosition;
        _homeScale = body.Scale;
        _homeRotation = body.Rotation;
        _homeModulate = body.Modulate;
        _homeVisible = body.Visible;
        _homeZ = body.ZIndex;
        _homeZRelative = body.ZAsRelative;
        _centerOffset = centerOffset;
        _size = size;
        body.ZAsRelative = false;
        body.ZIndex = 80;
        body.Visible = true;
    }

    internal bool IsValid => !_disposed && GodotObject.IsInstanceValid(_body);

    internal static DanmakuFogmogActor? Capture(MonsterModel monster)
    {
        var visuals = NCombatRoom.Instance?.GetCreatureNode(monster.Creature)?.Visuals;
        var body = visuals?.GetCurrentBody();
        var bounds = visuals?.Bounds;
        if (body == null || bounds == null || !GodotObject.IsInstanceValid(body))
            return null;

        var center = bounds.GetGlobalTransformWithCanvas() * (bounds.Size * 0.5f);
        var size = bounds.Size * bounds.GetGlobalTransform().Scale.Abs();
        return new DanmakuFogmogActor(body, center - body.GlobalPosition, size, copy: false)
        {
            _ownerAlive = () => monster.Creature.IsAlive,
        };
    }

    internal DanmakuFogmogActor? Clone()
    {
        if (!IsValid || _body.GetParent() is not { } parent)
            return null;
        if (_body.Duplicate((int)Node.DuplicateFlags.UseInstantiation) is not Node2D copy)
            return null;

        try
        {
            copy.Name = "FogmogIllusion";
            parent.AddChildSafely(copy);
            // 假身不得继承真身的闪白材质或共享动画状态。
            foreach (var (item, material, useParent) in _materials)
            {
                var target = copy.GetNodeOrNull<CanvasItem>(_body.GetPathTo(item));
                if (target == null)
                    continue;
                target.Material = material;
                target.UseParentMaterial = useParent;
            }
            PrepareCopy(copy);
            copy.Scale = _homeScale;
            copy.Rotation = _homeRotation;
            var actor = new DanmakuFogmogActor(copy, _centerOffset, _size, copy: true);
            actor.PlayIdle();
            return actor;
        }
        catch
        {
            copy.QueueFree();
            throw;
        }
    }

    internal void SetSize(float pixels, float opacity)
    {
        if (!IsValid)
            return;
        _factor = pixels / Mathf.Max(1f, Mathf.Max(_size.X, _size.Y));
        _body.Scale = _homeScale * _factor * MirrorScale;
        _opacity = opacity;
        _body.Modulate = new Color(1f, 1f, 1f, opacity);
    }

    /// <summary>原版身体朝左；从左侧冲向右边时水平翻转，让头槌朝着前进方向。</summary>
    internal void SetMirrored(bool mirrored)
    {
        if (!IsValid || _mirrored == mirrored)
            return;
        _mirrored = mirrored;
        _body.Scale = _homeScale * _factor * MirrorScale;
    }

    private Vector2 MirrorScale => new(_mirrored ? -1f : 1f, 1f);

    /// <summary>沿冲撞方向取缩放后身体椭圆的前沿，把小判定盒放在前沿而非身体中心。</summary>
    internal Vector2 ChargeContactOffset(Vector2 from, float colliderHalfSize)
    {
        var half = _size * (_factor * 0.5f);
        var normalized = from / new Vector2(Mathf.Max(1f, half.X), Mathf.Max(1f, half.Y));
        var reach = 1f / Mathf.Max(0.0001f, normalized.Length());
        return from * Mathf.Max(0f, reach - colliderHalfSize);
    }

    internal void Place(Vector2 fieldCenter, float rotation = 0f)
    {
        if (!IsValid || DanmakuCoordBridge.TryBulletFieldToGlobal(fieldCenter) is not { } global)
            return;
        _body.Rotation = _homeRotation + rotation;
        _body.GlobalPosition = global - (_centerOffset * _factor * MirrorScale).Rotated(rotation);
        RefreshFog();
    }

    internal void Flash(float amount) => Flash(amount, Colors.White);

    internal void Flash(float amount, Color color)
    {
        _flashColor = color;
        _flashAlpha = Mathf.Clamp(amount, 0f, 1f);
        RefreshFog();
    }

    internal void SetCharging(bool charging)
    {
        _charging = charging;
        RefreshFog();
    }

    private void RefreshFog()
    {
        if (!IsValid)
            return;
        if (_fogMaterial == null && !_charging && _flashAlpha <= 0f)
            return;
        // 直接复用仪式兽的 mix + 加色材质。每次明确指定颜色，白色预告不会沿用蓝色状态。
        _fogMaterial ??= DanmakuCeremonialBeastRig.CreateDashableFogMaterial();
        if (!_fogHooked)
        {
            RenderingServer.FramePreDraw += RefreshFog;
            _fogHooked = true;
        }
        var flashing = _flashAlpha > 0f;
        _fogMaterial.SetShaderParameter("fog_color", flashing ? _flashColor : new Color(0f, 0x49 / 255f, 0x99 / 255f));
        _fogMaterial.SetShaderParameter("fog_alpha", flashing ? _flashAlpha : _charging ? 0.8f : 0f);
        ApplyFogMaterial(_body);
        _body.Modulate = new Color(1f, 1f, 1f, Mathf.Lerp(_opacity, 1f, _flashAlpha));
    }

    internal void PlayIdle()
    {
        var spine = FindSpine(_body);
        if (spine?.HasMethod("get_animation_state") != true)
            return;
        var state = spine.Call("get_animation_state").AsGodotObject();
        if (state == null)
            return;
        state.Callv("set_animation", ["idle_loop", true, 0]);
        state.Set("time_scale", 1f);
    }

    internal void SetAnimationSpeed(float speed)
    {
        var spine = IsValid ? FindSpine(_body) : null;
        if (spine?.HasMethod("get_animation_state") != true)
            return;
        spine.Call("get_animation_state").AsGodotObject()?.Set("time_scale", speed);
    }

    private void ApplyFogMaterial(Node node)
    {
        if (node is CanvasItem canvas
            && (node == _body || node.IsClass("SpineSprite") || node.IsClass("SpineMesh2D") || node is Sprite2D or MeshInstance2D))
        {
            if (_painted.Add(canvas.GetInstanceId()))
                _materials.Add((canvas, canvas.Material, canvas.UseParentMaterial));
            canvas.Material = _fogMaterial;
            canvas.UseParentMaterial = false;
        }
        foreach (var child in node.GetChildren())
            ApplyFogMaterial(child);
    }

    private static Node? FindSpine(Node node)
    {
        if (node.IsClass("SpineSprite"))
            return node;
        foreach (var child in node.GetChildren())
        {
            if (FindSpine(child) is { } spine)
                return spine;
        }
        return null;
    }

    private static void PrepareCopy(Node node)
    {
        if (node.IsClass("SpineSprite"))
        {
            var resource = node.Call("get_skeleton_data_res");
            node.Call("set_skeleton_data_res", resource);
        }
        if (node is AnimationPlayer player)
        {
            player.Stop();
            player.ProcessMode = Node.ProcessModeEnum.Disabled;
        }
        if (node is AnimationTree tree)
            tree.Active = false;
        foreach (var child in node.GetChildren())
            PrepareCopy(child);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        if (_fogHooked)
        {
            RenderingServer.FramePreDraw -= RefreshFog;
            _fogHooked = false;
        }
        if (IsValid)
        {
            if (_copy)
                _body.QueueFree();
            else
            {
                foreach (var (item, material, useParent) in _materials)
                {
                    if (!GodotObject.IsInstanceValid(item))
                        continue;
                    item.Material = material;
                    item.UseParentMaterial = useParent;
                }
                _body.GlobalPosition = _homePosition;
                _body.Scale = _homeScale;
                _body.Rotation = _homeRotation;
                _body.Modulate = _homeModulate;
                // 死亡流程可能已把身体隐藏；撤回演出不能把死亡的眼睛重新显示出来。
                if (_ownerAlive?.Invoke() != false)
                    _body.Visible = _homeVisible;
                _body.ZIndex = _homeZ;
                _body.ZAsRelative = _homeZRelative;
            }
        }
        _disposed = true;
    }
}
