using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace BBT_STR.Combat.Patterns;

/// <summary>把当前石虫皮肤单独绘制一次。所有白影共享同一张透明轮廓，不包含血条、意图或场景背景。</summary>
internal sealed class DanmakuBowlbugSilhouette
{
    private const int Size = 256;
    private readonly Node2D _body;
    private readonly Node2D _layer;
    private readonly Vector2 _center;
    private readonly float _scale;
    private readonly Sprite2D[] _echoes = new Sprite2D[3];
    private static Shader? _white;

    internal static DanmakuBowlbugSilhouette? TryCreate(Node2D layer, NCreature? actor)
    {
        if (actor?.Visuals.GetCurrentBody() is not { } body || !body.IsClass(MegaSprite.spineClassName)
            || ClassDB.Instantiate(MegaSprite.spineClassName).AsGodotObject() is not Node2D copy)
            return null;

        var viewport = new SubViewport
        {
            Name = "BowlbugMask", Size = new Vector2I(Size, Size), TransparentBg = true,
            Disable3D = true, GuiDisableInput = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        layer.AddChild(viewport);
        viewport.AddChild(copy);
        using var resource = body.Call("get_skeleton_data_res");
        copy.Call("set_skeleton_data_res", resource).Dispose();
        copy.Call("set_update_mode", 2).Dispose();
        using var spine = new MegaSprite(copy);
        using var skeleton = spine.GetSkeleton();
        using var state = spine.TryGetAnimationState();
        if (skeleton == null || state == null)
            return null;
        skeleton.SetSkinByName("rock");
        skeleton.SetSlotsToSetupPose();
        state.SetAnimation("idle_loop", loop: true);
        // The contact shadow is a separate Spine slot. Keep the white shape airborne.
        using var shadow = skeleton.FindSlot("shadow");
        var stripShadow = Callable.From<GodotObject>(_ =>
            shadow?.BoundObject.Call("set_attachment", default(Variant)).Dispose());
        var hooked = spine.ConnectBeforeWorldTransformsChange(stripShadow) == Error.Ok;
        try { copy.Call("update_skeleton", 0f).Dispose(); }
        finally
        {
            if (hooked) spine.DisconnectBeforeWorldTransformsChange(stripShadow);
        }
        var bounds = skeleton.GetBounds().Abs();
        if (!bounds.HasArea())
            return null;

        var scale = (Size - 8f) / Mathf.Max(bounds.Size.X, bounds.Size.Y);
        copy.Scale = Vector2.One * scale;
        copy.Position = Vector2.One * (Size / 2) - bounds.GetCenter() * scale;
        viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        return new(layer, body, bounds.GetCenter(), 1 / scale, viewport.GetTexture());
    }

    private DanmakuBowlbugSilhouette(Node2D layer, Node2D body, Vector2 center, float scale, Texture2D mask)
    {
        (_layer, _body, _center, _scale) = (layer, body, center, scale);
        _white ??= new Shader
        {
            Code = """
                shader_type canvas_item;
                render_mode unshaded;
                void fragment() {
                    float mask = texture(TEXTURE, UV).a;
                    COLOR = vec4(vec3(1.0), COLOR.a * smoothstep(0.32, 0.69, mask));
                }
                """
        };
        var material = new ShaderMaterial { Shader = _white };
        for (var i = 0; i < _echoes.Length; i++)
        {
            var echo = _echoes[i] = new Sprite2D
            {
                Name = $"BowlbugChargeEcho{i}", Texture = mask, Material = material,
                Visible = false, ZIndex = 1, TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            layer.AddChild(echo);
        }
    }

    internal void Pulse(float t, bool final)
    {
        if (!GodotObject.IsInstanceValid(_body))
            return;
        var pose = _layer.GetGlobalTransformWithCanvas().AffineInverse() * _body.GetGlobalTransformWithCanvas();
        var pivot = pose * _center;
        var waves = final ? 6 : 3;
        const float overlap = 1.7f;
        var time = (waves - 1 + overlap) * t;
        for (var i = 0; i < _echoes.Length; i++)
        {
            var echo = _echoes[i];
            var pulse = Mathf.FloorToInt(time) - i;
            var u = (time - pulse) / overlap;
            echo.Visible = pulse >= 0 && pulse < waves && u < 1;
            if (!echo.Visible)
                continue;
            var zoom = _scale * (1 + (final ? 1.55f : 1.04f) * (1 - u * u));
            echo.Transform = new Transform2D(pose.X * zoom, pose.Y * zoom, pivot);
            var alpha = (0.36f + 0.47f * t) * Mathf.SmoothStep(0f, 0.18f, u);
            echo.Modulate = new Color(Colors.White, alpha * (1f - Mathf.SmoothStep(0.77f, 1f, u)));
        }
    }

    internal void Hide()
    {
        foreach (var echo in _echoes)
            if (GodotObject.IsInstanceValid(echo)) echo.Hide();
    }
}
