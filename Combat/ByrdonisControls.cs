using BBT_STR.Combat.Celeste;
using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>One local overlay, independent of the scrolling map and other players' progress.</summary>
internal sealed class ByrdonisControls
{
    private const float KeyScale = 0.43f;
    private static readonly Lazy<Font> TextFont = new(Events.ProphecyTypography.Create);
    private static readonly Color Gold = new("ffdf7b");
    private static readonly Color Backdrop = new(0, 0, 0, 0.88f);
    private readonly ByrdonisLesson _lesson = new(DanmakuTutorialState.ClearedByrdonisEntry);
    private readonly Node2D _root = new() { Name = "ByrdonisControls", ZIndex = 40, Visible = false };
    private readonly Node2D _banner = new() { Name = "ByrdonisRebind", ZIndex = 40 };
    private readonly string _rebind = StrLocalization.Ui("UI.byrdonis.rebind", "You can rebind keys in Options OwO");
    private readonly float _bannerWidth;
    private readonly DanmakuSettingsDto _settings = DanmakuInput.GetSettings();
    private readonly List<(DanmakuKeycap Key, TouchAction Action, List<string> Bindings)> _keys = [];
    private readonly List<(string Text, float X)> _labels = [];
    private ByrdonisCue _cue;
    private float _width;
    private float _age;

    internal ByrdonisControls(Control frame)
    {
        _bannerWidth = Mathf.Ceil(TextFont.Value.GetStringSize(_rebind, fontSize: 24).X) + 72;
        _banner.Draw += DrawBanner;
        frame.AddChildSafely(_banner);
        PlaceBanner(frame);
        _root.Draw += Draw;
        frame.AddChildSafely(_root);
    }

    internal void Tick(Control frame, Vector2 feet, float dt)
    {
        PlaceBanner(frame);
        var cue = _lesson.Update(feet.X, feet.Y, DanmakuBlueSoulGameplay.IsClimbing, dt,
            _cue == ByrdonisCue.Climb && DanmakuInput.IsGrabHeld());
        if (cue != _cue)
            Show(cue);
        if (_cue == ByrdonisCue.None)
            return;

        _age += dt;
        var zoom = Mathf.Min(1.1f, (frame.Size.X - 12) / _width);
        // Float above the frame so the prompt never masks the ceiling spikes.
        var y = frame.GlobalPosition.Y >= 150 ? -43 : 50;
        _root.Scale = Vector2.One * zoom;
        _root.Position = new Vector2((frame.Size.X - _width * zoom) / 2, y + 2 * Mathf.Sin(_age * 3.6f)).Round();
        _root.Modulate = Colors.White with { A = Mathf.Min(1, _age * 8) };
        var pad = DanmakuArenaHost.TouchPad;
        foreach (var (key, action, bindings) in _keys)
        {
            var held = DanmakuInput.IsAnyHeld(bindings) || pad != null &&
                (pad.IsDown(action) || (action == TouchAction.Right && pad.Direction.X > 0)
                    || (action == TouchAction.Up && pad.Direction.Y < 0));
            key.SetPress(held ? 1 : 0, glow: held ? 1 : 0);
        }
    }

    internal void Dispose()
    {
        if (GodotObject.IsInstanceValid(_banner))
        {
            _banner.Visible = false;
            _banner.QueueFree();
        }
        if (!GodotObject.IsInstanceValid(_root))
            return;
        _root.Visible = false;
        _root.QueueFree();
    }

    private void PlaceBanner(Control frame)
    {
        var zoom = Mathf.Min(1, (frame.Size.X - 12) / _bannerWidth);
        _banner.Scale = Vector2.One * zoom;
        _banner.Position = new Vector2((frame.Size.X - _bannerWidth * zoom) / 2, frame.Size.Y + 32 * zoom).Round();
    }

    private void DrawBanner()
    {
        // The lower ribbon stays still while the input prompts bob above the frame.
        _banner.DrawRect(new Rect2(8, -22, _bannerWidth - 16, 44), Backdrop);
        foreach (var edge in new[] { 0f, _bannerWidth - 8 })
        {
            _banner.DrawRect(new Rect2(edge, -16, 8, 32), Backdrop);
            var x = edge == 0 ? 18 : _bannerWidth - 22;
            _banner.DrawRect(new Rect2(x, -6, 4, 12), Gold);
            _banner.DrawRect(new Rect2(x - 4, -2, 12, 4), Gold);
        }
        _banner.DrawString(TextFont.Value, new Vector2(36, 8), _rebind, fontSize: 24, modulate: Gold);
    }

    private void Show(ByrdonisCue cue)
    {
        foreach (var (key, _, _) in _keys)
        {
            key.Root.Visible = false;
            key.Root.QueueFree();
        }
        _keys.Clear();
        _labels.Clear();
        _cue = cue;
        _age = 0;
        _width = 12;
        _root.Visible = cue != ByrdonisCue.None;
        if (!_root.Visible)
            return;

        var right = (TouchAction.Right, _settings.MoveRight);
        var up = (TouchAction.Up, _settings.MoveUp);
        var jump = (TouchAction.Jump, _settings.Jump);
        var dash = (TouchAction.Dash, _settings.Dash);
        var grab = (TouchAction.Grab, _settings.Grab);
        switch (cue)
        {
            case ByrdonisCue.Jump:
                Chord(right, jump);
                Text("jump", "Hold to jump");
                break;
            case ByrdonisCue.Dash:
                Chord(right, up, dash);
                Text("dash", "Dash up-right");
                break;
            case ByrdonisCue.Grab:
                Chord(right, grab);
                Text("grab", "Hold to grab");
                break;
            case ByrdonisCue.Climb:
                Chord(right, grab, up);
                Text("climb", "Hold to climb");
                break;
            case ByrdonisCue.Cross:
                Chord(right, jump);
                Text("edge", "Jump at the edge");
                Label("→");
                Chord(right, up, dash);
                Text("dash", "Dash up-right");
                break;
            case ByrdonisCue.Spring:
                Chord(right, up, dash);
                Text("spring", "Dash after bouncing");
                break;
        }
        _width += 8;
        _root.QueueRedraw();
    }

    private void Chord(params (TouchAction Action, List<string> Bindings)[] inputs)
    {
        for (var i = 0; i < inputs.Length; i++)
        {
            if (i != 0)
                Label("+");
            var (action, bindings) = inputs[i];
            var key = new DanmakuKeycap(DanmakuKeycap.Caption(bindings), action);
            _root.AddChild(key.Root);
            _keys.Add((key, action, bindings));
            key.Root.Scale = Vector2.One * KeyScale;
            var width = key.Width * KeyScale;
            key.Root.Position = new Vector2(_width + width / 2, 0);
            _width += width;
        }
    }

    private void Text(string key, string fallback)
    {
        _width += 6;
        Label(StrLocalization.Ui("UI.byrdonis." + key, fallback));
    }

    private void Label(string text)
    {
        _labels.Add((text, _width + 4));
        _width += 8 + TextFont.Value.GetStringSize(text, fontSize: 24).X;
    }

    private void Draw()
    {
        _root.DrawRect(new Rect2(0, -27, _width, 54), Backdrop);
        foreach (var (text, x) in _labels)
            _root.DrawString(TextFont.Value, new Vector2(x, 8), text, fontSize: 24,
                modulate: text is "+" or "→" ? Colors.White : Gold);
    }
}
