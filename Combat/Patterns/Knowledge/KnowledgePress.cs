using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>A local fallback for empty controls. No synthetic key events or
/// changes to saved bindings. Godot captures only touches that start here.</summary>
internal sealed class KnowledgePress : IDisposable
{
    private readonly Control _surface;
    private readonly Action? _began, _interrupted;
    private int? _owner;
    internal bool Held => _owner.HasValue;

    internal KnowledgePress(CanvasItem parent, Rect2 area, Action? began = null, Action? interrupted = null)
    {
        _began = began;
        _interrupted = interrupted;
        _surface = new Control
        {
            Name = "Contact",
            Position = area.Position,
            Size = area.Size,
            MouseFilter = Control.MouseFilterEnum.Stop,
            ProcessMode = Node.ProcessModeEnum.Always,
        };
        parent.AddChild(_surface);
        _surface.GuiInput += Receive;
    }

    private void Receive(InputEvent input)
    {
        if (KnowledgeStage.Paused || input.Device == InputEvent.DeviceIdEmulation) return;
        switch (input)
        {
            case InputEventScreenTouch touch: Update(touch.Index, touch.Pressed, touch.Canceled); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse:
                Update(-1, mouse.Pressed, mouse.Canceled); break;
        }
    }

    private void Update(int id, bool held, bool cancelled)
    {
        if (_owner == id && (!held || cancelled))
        {
            Clear();
            if (cancelled) _interrupted?.Invoke();
        }
        else if (!Held && held && !cancelled)
        {
            _owner = id;
            _began?.Invoke();
        }
    }

    internal void Clear() => _owner = null;
    public void Dispose()
    {
        if (!GodotObject.IsInstanceValid(_surface)) return;
        _surface.GuiInput -= Receive;
        _surface.Hide();
        _surface.QueueFree();
    }
}
