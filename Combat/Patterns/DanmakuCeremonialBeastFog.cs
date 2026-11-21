using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>持有仪式兽雾材质和原节点状态。清理时先归还材质，再释放本轮创建的材质。</summary>
internal sealed class DanmakuCeremonialBeastFog
{
    private static readonly Color BoxFogBlue = new(0f, 0x49 / 255f, 0x99 / 255f, 1f);
    private const float BoxFogAlpha = 0.8f;
    private static Shader? _sharedFogShader;
    private readonly Dictionary<ulong, FogHome> _fogHomes = [];
    private ShaderMaterial? _fogMaterial;
    private float _fogAlpha = -1f;
    private bool _boxFog;

    internal bool HasMaterial => _fogMaterial != null;
    internal bool IsBlue => _boxFog;

    internal static ShaderMaterial CreateBlueMaterial()
    {
        var material = new ShaderMaterial { Shader = SharedFogShader() };
        SetBlueParameters(material);
        return material;
    }

    private static void SetBlueParameters(ShaderMaterial material)
    {
        material.SetShaderParameter("fog_color", BoxFogBlue);
        material.SetShaderParameter("fog_alpha", BoxFogAlpha);
    }

    internal void SetWhite(Node? sprite, CanvasItem? fallback, float alpha)
    {
        var created = _fogMaterial == null || !GodotObject.IsInstanceValid(_fogMaterial);
        if (created)
            _fogMaterial = new ShaderMaterial { Shader = SharedFogShader() };

        if (created || _fogHomes.Count == 0)
            PaintFog(sprite, fallback);

        if (!created && _fogHomes.Count > 0 && Mathf.Abs(_fogAlpha - alpha) < 0.0008f && !_boxFog)
            return;

        // 白雾路径。蓝雾若还挂着，这里改回白色，避免闪白吃到上一拍的蓝色。
        _boxFog = false;
        _fogMaterial?.SetShaderParameter("fog_color", Colors.White);
        _fogMaterial?.SetShaderParameter("fog_alpha", alpha);
        _fogAlpha = alpha;
    }

    internal void SetBlue(Node? sprite, CanvasItem? fallback)
    {
        if (_fogMaterial == null || !GodotObject.IsInstanceValid(_fogMaterial))
            _fogMaterial = CreateBlueMaterial();
        else if (_boxFog && _fogHomes.Count > 0)
            return;
        else
            SetBlueParameters(_fogMaterial);

        _boxFog = true;
        _fogAlpha = BoxFogAlpha;
        PaintFog(sprite, fallback);
    }

    internal void RefreshBlue(Node? sprite, CanvasItem? fallback)
    {
        if (_boxFog && _fogMaterial != null && GodotObject.IsInstanceValid(_fogMaterial))
            PaintFog(sprite, fallback);
    }

    internal void Clear()
    {
        _boxFog = false;
        // 假身是 Duplicate 出来的，可能还握着真身雾材质的引用。
        // 先全部摘掉雾材质再 Dispose，恢复 home 时也要 IsInstanceValid，否则会抛 ObjectDisposedException 软锁整场战斗。
        foreach (var (id, home) in _fogHomes)
        {
            var obj = GodotObject.InstanceFromId(id);
            if (obj is not CanvasItem item || !GodotObject.IsInstanceValid(item))
                continue;

            if (_fogMaterial != null && item.Material == _fogMaterial)
                item.Material = null;

            var homeMat = home.Material;
            if (homeMat != null && GodotObject.IsInstanceValid(homeMat) && homeMat != _fogMaterial)
                item.Material = homeMat;
            else if (item.Material == _fogMaterial)
                item.Material = null;

            item.UseParentMaterial = home.UseParent;
        }

        _fogHomes.Clear();
        if (_fogMaterial != null)
        {
            if (GodotObject.IsInstanceValid(_fogMaterial))
                _fogMaterial.Dispose();
            _fogMaterial = null;
        }

        _fogAlpha = -1f;
    }

    private void PaintFog(Node? sprite, CanvasItem? fallback)
    {
        if (_fogMaterial == null)
            return;

        if (sprite is CanvasItem canvas)
            AssignFog(canvas);
        if (sprite != null)
            PaintFogChildren(sprite, 0);
        else if (fallback != null)
            AssignFog(fallback);
    }

    private void PaintFogChildren(Node node, int depth)
    {
        if (depth > 6 || !GodotObject.IsInstanceValid(node))
            return;

        foreach (var child in node.GetChildren())
        {
            if (!GodotObject.IsInstanceValid(child))
                continue;

            if (child is CanvasItem canvas && IsFogTarget(child))
                AssignFog(canvas);
            PaintFogChildren(child, depth + 1);
        }
    }

    internal static bool IsFogTarget(Node node)
    {
        var cls = node.GetClass();
        return cls is "SpineSprite" or "MeshInstance2D" or "Sprite2D"
            || node.IsClass("SpineSprite")
            || node.IsClass("MeshInstance2D");
    }

    private void AssignFog(CanvasItem item)
    {
        if (!GodotObject.IsInstanceValid(item) || _fogMaterial == null)
            return;

        var id = item.GetInstanceId();
        if (!_fogHomes.ContainsKey(id))
        {
            // 不要把已挂上的雾材质记成原材质，清理时该雾材质会被释放。
            var current = item.Material;
            if (current == _fogMaterial || (current != null && !GodotObject.IsInstanceValid(current)))
                current = null;

            _fogHomes[id] = new FogHome
            {
                Material = current,
                UseParent = item.UseParentMaterial,
            };
        }

        item.UseParentMaterial = false;
        if (item.Material != _fogMaterial)
            item.Material = _fogMaterial;
    }

    private static Shader SharedFogShader()
    {
        if (_sharedFogShader != null && GodotObject.IsInstanceValid(_sharedFogShader))
            return _sharedFogShader;

        _sharedFogShader = new Shader
        {
            Code = """
                shader_type canvas_item;
                uniform vec4 fog_color : source_color = vec4(1.0);
                uniform float fog_alpha = 0.0;
                void fragment() {
                    vec4 tex = texture(TEXTURE, UV);
                    float a = clamp(fog_alpha, 0.0, 1.0);
                    vec3 fog = fog_color.rgb;
                    vec3 c = mix(tex.rgb, fog, a);
                    c += fog * a;
                    COLOR = vec4(c, tex.a * COLOR.a);
                }
                """,
        };
        return _sharedFogShader;
    }

    private readonly struct FogHome
    {
        internal Material? Material { get; init; }

        internal bool UseParent { get; init; }
    }

}
