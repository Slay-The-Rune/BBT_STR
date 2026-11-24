using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>记录抬层前的绘制状态，退场时归还每个仍存在的节点。</summary>
internal sealed class DanmakuCeremonialBeastLayers
{
    private readonly Dictionary<ulong, Layer> _originals = [];

    internal Layer Remember(CanvasItem item)
    {
        var id = item.GetInstanceId();
        if (!_originals.TryGetValue(id, out var layer))
        {
            layer = new(item.ZIndex, item.ZAsRelative, item.ShowBehindParent);
            _originals.Add(id, layer);
        }
        return layer;
    }

    internal void Restore()
    {
        foreach (var (id, layer) in _originals)
        {
            if (GodotObject.InstanceFromId(id) is not CanvasItem item || !GodotObject.IsInstanceValid(item))
                continue;

            item.ZIndex = layer.Z;
            item.ZAsRelative = layer.Relative;
            item.ShowBehindParent = layer.Behind;
        }
        _originals.Clear();
    }

    internal readonly record struct Layer(int Z, bool Relative, bool Behind);
}
