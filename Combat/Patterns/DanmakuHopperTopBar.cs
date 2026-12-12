using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuHopperTopBar : IDisposable
{
    internal const int Health = 1;
    internal const int SlotCount = 10;

    private static readonly Vector2[] Sizes =
    [
        new(48, 48), new(114, 56), new(76, 42), new(88, 42), new(47, 48),
        new(66, 42), new(51, 50), new(52, 48), new(51, 48), new(55, 48),
    ];

    private readonly Control?[] _slots;
    private readonly DanmakuHopperStage _stage;
    private readonly List<HiddenSlot> _hidden = [];

    internal DanmakuHopperTopBar(DanmakuHopperStage stage)
    {
        _stage = stage;
        var bar = NRun.Instance?.GlobalUi?.TopBar;
        _slots = [bar?.PortraitTip, bar?.Hp, bar?.Gold, bar?.PotionContainer, bar?.RoomIcon,
            bar?.FloorIcon, bar?.BossIcon, bar?.Map, bar?.Deck, bar?.Pause];
    }

    internal static Vector2 SizeOf(int slot) => Sizes[slot];

    private Control? VisibleSlot(int slot)
    {
        var source = _slots[slot];
        return GodotObject.IsInstanceValid(source) && source!.IsVisibleInTree() && source.Modulate.A > 0.02f
            ? source : null;
    }

    internal Vector2 PositionOf(int slot)
    {
        if (VisibleSlot(slot) is { } source)
            return _stage.FromCanvas(source.GetGlobalTransformWithCanvas() * (source.Size * 0.5f));

        var screen = _stage.Layer.GetViewportRect();
        return _stage.FromCanvas(new Vector2(screen.Size.X * (0.08f + slot * 0.09f), 44f));
    }

    internal DanmakuHopperUiFragment Take(int slot)
    {
        var source = VisibleSlot(slot);
        var fragment = new DanmakuHopperUiFragment();
        fragment.Capture(source, SizeOf(slot), slot == Health);
        _stage.Layer.AddChild(fragment.Root);
        if (source != null)
        {
            var entry = new HiddenSlot(source);
            _hidden.Add(entry);
            entry.Hide();
        }

        return fragment;
    }

    internal void RestoreAlpha(float progress)
    {
        foreach (var slot in _hidden)
            slot.RestoreAlpha(progress);
    }

    public void Dispose()
    {
        foreach (var slot in _hidden)
            slot.Restore();
    }

    private sealed class HiddenSlot(Control root)
    {
        private readonly Color _modulate = root.Modulate;
        private readonly (Control Node, Control.MouseFilterEnum Mouse, Control.FocusModeEnum Focus, bool Enabled, bool Disabled)[] _input =
            Descendants(root).OfType<Control>().Select(node => (node, node.MouseFilter, node.FocusMode,
                node is NClickableControl { IsEnabled: true }, node is BaseButton { Disabled: true })).ToArray();

        internal void Hide()
        {
            RestoreAlpha(0f);
            foreach (var (node, _, _, enabled, _) in _input)
            {
                if (enabled && node is NClickableControl clickable)
                    clickable.Disable();
                if (node is BaseButton button)
                    button.Disabled = true;
                node.MouseFilter = Control.MouseFilterEnum.Ignore;
                node.FocusMode = Control.FocusModeEnum.None;
            }
        }

        internal void RestoreAlpha(float progress)
        {
            if (GodotObject.IsInstanceValid(root))
                root.Modulate = new Color(_modulate.R, _modulate.G, _modulate.B, _modulate.A * progress);
        }

        internal void Restore()
        {
            RestoreAlpha(1f);
            foreach (var (node, mouse, focus, enabled, disabled) in _input)
            {
                if (!GodotObject.IsInstanceValid(node))
                    continue;

                if (enabled && node is NClickableControl clickable)
                    clickable.Enable();
                if (node is BaseButton button)
                    button.Disabled = disabled;
                node.MouseFilter = mouse;
                node.FocusMode = focus;
            }
        }
    }

    internal static IEnumerable<Node> Descendants(Node node)
    {
        yield return node;
        foreach (var child in node.GetChildren())
            foreach (var descendant in Descendants(child))
                yield return descendant;
    }
}
