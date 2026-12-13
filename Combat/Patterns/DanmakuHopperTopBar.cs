using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuHopperTopBar : IDisposable
{
    internal const int Health = 1;
    internal const int SlotCount = 10;

    private readonly Control?[] _slots;
    private readonly TextureRect?[] _icons;
    private readonly DanmakuHopperStage _stage;
    private readonly List<HiddenSlot> _hidden = [];

    internal DanmakuHopperTopBar(DanmakuHopperStage stage)
    {
        _stage = stage;
        var bar = NRun.Instance?.GlobalUi?.TopBar;
        _slots = [bar?.PortraitTip, bar?.Hp, bar?.Gold, bar?.PotionContainer, bar?.RoomIcon,
            bar?.FloorIcon, bar?.BossIcon, bar?.Map, bar?.Deck, bar?.Pause];
        _icons = _slots.Select(FindIcon).ToArray();
    }

    private static TextureRect? FindIcon(Control? source)
    {
        if (source == null || !source.IsVisibleInTree() || source.Modulate.A <= 0.02f)
            return null;

        // Prefer a filled potion over the first unused bottle. Never grab a
        // reticle, outline or portrait backdrop just because it renders first.
        return Descendants(source).OfType<TextureRect>()
            .Where(icon => icon.IsVisibleInTree() && icon.Texture != null && icon.Modulate.A > 0.02f
                && icon.Size.X > 0f && icon.Size.Y > 0f
                && (icon.Name == "Image" || icon.Name.ToString().EndsWith("Icon", StringComparison.Ordinal)))
            .OrderBy(icon => icon.Name == "EmptyIcon")
            .FirstOrDefault();
    }

    internal bool HasIcon(int slot) => GodotObject.IsInstanceValid(_icons[slot]);

    internal Vector2 SizeOf(int slot)
    {
        if (!HasIcon(slot))
            return new Vector2(54f, 46f);
        var icon = _icons[slot]!;
        var xf = _stage.Layer.GetGlobalTransformWithCanvas().AffineInverse() * icon.GetGlobalTransformWithCanvas();
        return DanmakuHopperUiFragment.DisplaySize(icon) * xf.Scale.Abs();
    }

    internal Vector2 PositionOf(int slot)
    {
        if (HasIcon(slot))
        {
            var icon = _icons[slot]!;
            return _stage.FromCanvas(icon.GetGlobalTransformWithCanvas() * DanmakuHopperUiFragment.Center(icon));
        }

        var screen = _stage.Layer.GetViewportRect();
        return _stage.FromCanvas(new Vector2(screen.Size.X * (0.08f + slot * 0.09f), 44f));
    }

    internal DanmakuHopperUiFragment Take(int slot)
    {
        var icon = HasIcon(slot) ? _icons[slot] : null;
        var fragment = new DanmakuHopperUiFragment(icon, SizeOf(slot));
        _stage.Layer.AddChild(fragment.Root);
        if (icon != null && _slots[slot] is { } root)
        {
            var entry = new HiddenSlot(root, icon);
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

    private sealed class HiddenSlot(Control root, TextureRect icon)
    {
        private readonly Color _modulate = icon.Modulate;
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
            if (GodotObject.IsInstanceValid(icon))
                icon.Modulate = new Color(_modulate.R, _modulate.G, _modulate.B, _modulate.A * progress);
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
