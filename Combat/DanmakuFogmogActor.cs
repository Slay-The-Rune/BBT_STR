using Godot;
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
    private ShaderMaterial? _whiteMaterial;
    private float _factor = 1f;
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
        _body.Scale = _homeScale * _factor;
        _body.Modulate = new Color(1f, 1f, 1f, opacity);
    }

    internal void Place(Vector2 fieldCenter, float rotation = 0f)
    {
        if (!IsValid || DanmakuCoordBridge.TryBulletFieldToGlobal(fieldCenter) is not { } global)
            return;
        _body.Rotation = _homeRotation + rotation;
        _body.GlobalPosition = global - (_centerOffset * _factor).Rotated(rotation);
    }

    internal void Flash(float amount)
    {
        if (!IsValid)
            return;
        if (_whiteMaterial == null)
        {
            _whiteMaterial = new ShaderMaterial
            {
                Shader = new Shader
                {
                    Code = """
                        shader_type canvas_item;
                        uniform float white_amount = 0.0;
                        varying vec4 body_tint;
                        void vertex() {
                            body_tint = COLOR;
                        }
                        void fragment() {
                            vec4 tex = texture(TEXTURE, UV);
                            COLOR = vec4(mix(tex.rgb * body_tint.rgb, vec3(1.0), white_amount), tex.a * body_tint.a);
                        }
                        """,
                },
            };
            ApplyWhiteMaterial(_body);
        }
        _whiteMaterial.SetShaderParameter("white_amount", amount);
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

    private void ApplyWhiteMaterial(Node node)
    {
        if (node is CanvasItem canvas
            && (node.IsClass("SpineSprite") || node is Sprite2D or MeshInstance2D))
        {
            _materials.Add((canvas, canvas.Material, canvas.UseParentMaterial));
            canvas.Material = _whiteMaterial;
            canvas.UseParentMaterial = false;
        }
        foreach (var child in node.GetChildren())
            ApplyWhiteMaterial(child);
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
