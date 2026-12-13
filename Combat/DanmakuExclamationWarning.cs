using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// 通用感叹号预警：双色交替闪烁、可选红框、闪烁期间高频 <c>alert.wav</c>。
/// </summary>
internal static class DanmakuExclamationWarning
{
    internal const float BlinkIntervalSeconds = 0.1f;

    internal const float AlertSoundIntervalSeconds = 0.1f;

    internal const float RedFrameBorderWidth = 2f;

    private static readonly Color RedFrameColor = Colors.Red;

    private static Texture2D? _texture0;

    private static Texture2D? _texture1;

    private static Vector2? _iconSize;

    /// <summary>单点预警规格：感叹号中心、持续时长、可选红框尺寸（以中心对齐）。</summary>
    internal readonly record struct Spec(Vector2 Center, float DurationSeconds, Vector2? RedFrameSize = null);

    internal static Spec ForRegion(Rect2 region, float durationSeconds) =>
        new(region.GetCenter(), durationSeconds, region.Size);

    internal static Rect2 TopRegion(Rect2 bounds, float heightFraction) =>
        new(bounds.Position, new Vector2(bounds.Size.X, bounds.Size.Y * heightFraction));

    internal static Rect2 BottomRegion(Rect2 bounds, float heightFraction)
    {
        var height = bounds.Size.Y * heightFraction;
        return new Rect2(
            new Vector2(bounds.Position.X, bounds.Position.Y + bounds.Size.Y - height),
            new Vector2(bounds.Size.X, height));
    }

    internal static Task PlayAsync(Control parent, Spec spec) =>
        PlayAllAsync(parent, [spec]);

    internal static Task PlayInArenaAsync(Spec spec)
    {
        var interior = DanmakuArenaHost.Arena?.Interior;
        return interior == null ? Task.CompletedTask : PlayAsync(interior, spec);
    }

    internal static ActiveWarning? TryShow(Control parent, Spec spec) =>
        GodotObject.IsInstanceValid(parent)
        && spec.DurationSeconds > 0f
        && TryLoadTextures(out var frame0, out var frame1, out var size)
            ? CreateActiveWarning(parent, spec, frame0, frame1, size)
            : null;

    internal static async Task PlayAllAsync(Control parent, IReadOnlyList<Spec> specs)
    {
        if (specs.Count == 0 || !GodotObject.IsInstanceValid(parent))
            return;

        if (!TryLoadTextures(out var texture0, out var texture1, out var iconSize))
            return;

        var active = new List<ActiveWarning>(specs.Count);
        foreach (var spec in specs)
        {
            if (spec.DurationSeconds <= 0f)
                continue;

            active.Add(CreateActiveWarning(parent, spec, texture0, texture1, iconSize));
        }

        if (active.Count == 0)
            return;

        try
        {
            while (active.Count > 0)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                if (!GodotObject.IsInstanceValid(parent))
                    return;

                var delta = await parent.AwaitProcessFrame();
                if (DanmakuDeathPresentationGate.IsBlocking)
                    continue;

                for (var i = active.Count - 1; i >= 0; i--)
                {
                    if (!active[i].Tick(delta))
                        active.RemoveAt(i);
                }
            }
        }
        finally
        {
            foreach (var warning in active)
                warning.Dispose();
        }
    }

    private static bool TryLoadTextures(out Texture2D texture0, out Texture2D texture1, out Vector2 iconSize)
    {
        if (_texture0 != null && _texture1 != null && _iconSize.HasValue)
        {
            texture0 = _texture0;
            texture1 = _texture1;
            iconSize = _iconSize.Value;
            return true;
        }

        if (!ResourceLoader.Exists(DanmakuExclamationWarningAssets.Frame0)
            || !ResourceLoader.Exists(DanmakuExclamationWarningAssets.Frame1))
        {
            texture0 = null!;
            texture1 = null!;
            iconSize = Vector2.Zero;
            MainFile.Logger.Warn("DanmakuExclamationWarning: exclamation textures missing.");
            return false;
        }

        _texture0 = GD.Load<Texture2D>(DanmakuExclamationWarningAssets.Frame0);
        _texture1 = GD.Load<Texture2D>(DanmakuExclamationWarningAssets.Frame1);
        _iconSize = _texture0.GetSize();
        texture0 = _texture0;
        texture1 = _texture1;
        iconSize = _iconSize.Value;
        return true;
    }

    private static ActiveWarning CreateActiveWarning(
        Control parent,
        Spec spec,
        Texture2D texture0,
        Texture2D texture1,
        Vector2 iconSize)
    {
        var host = new Control
        {
            Name = "ExclamationWarning",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 3,
        };
        parent.AddChildSafely(host);

        if (spec.RedFrameSize is Vector2 frameSize && frameSize.X > 0f && frameSize.Y > 0f)
        {
            var frame = CreateRedFrame(frameSize);
            frame.Position = spec.Center - frameSize * 0.5f;
            host.AddChildSafely(frame);
        }

        var icon = new TextureRect
        {
            Name = "Icon",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture0,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            Size = iconSize,
            Position = spec.Center - iconSize * 0.5f,
        };
        host.AddChildSafely(icon);

        DanmakuCombatSounds.PlayAlert();
        return new ActiveWarning(host, icon, texture0, texture1, spec.DurationSeconds);
    }

    private static Control CreateRedFrame(Vector2 size)
    {
        var frame = new Control
        {
            Name = "RedFrame",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = size,
            Size = size,
        };

        for (var i = 0; i < 4; i++)
        {
            var edge = Border(size, i);
            frame.AddChildSafely(CreateBorderRect(edge.Position, edge.Size));
        }
        return frame;
    }

    private static Rect2 Border(Vector2 size, int side) => side switch
    {
        0 => new(0f, 0f, size.X, RedFrameBorderWidth),
        1 => new(0f, size.Y - RedFrameBorderWidth, size.X, RedFrameBorderWidth),
        2 => new(0f, 0f, RedFrameBorderWidth, size.Y),
        _ => new(size.X - RedFrameBorderWidth, 0f, RedFrameBorderWidth, size.Y),
    };

    /// <summary>冲撞预警沿判定中心线旋转，流动箭头与警示框在同一帧换色。</summary>
    internal static void DrawCharge(CanvasItem canvas, Vector2 from, Vector2 to, float width, float seconds)
    {
        var delta = to - from;
        var length = delta.Length();
        if (length < 1f || width < 1f)
            return;

        var red = (int)(seconds / BlinkIntervalSeconds) % 2 == 0;
        var ink = red ? DanmakuExclamationWarningAssets.Frame0Color : DanmakuExclamationWarningAssets.Frame1Color;
        var size = new Vector2(length, width);
        var angle = delta.Angle();
        canvas.DrawSetTransform(from + new Vector2(0f, -width * 0.5f).Rotated(angle), angle);
        canvas.DrawRect(new Rect2(Vector2.Zero, size), new Color(ink, red ? 0.18f : 0.1f));
        for (var i = 0; i < 4; i++)
            canvas.DrawRect(Border(size, i), ink);

        var arm = Mathf.Min(width * 0.22f, 15f);
        const float spacing = 54f;
        for (var x = Mathf.PosMod(seconds * 220f, spacing); x < length; x += spacing)
        {
            var room = Mathf.Min(x - arm, length - x) - RedFrameBorderWidth;
            if (room <= 0f)
                continue;
            var tip = new Vector2(x, width * 0.5f);
            var color = new Color(ink, Mathf.Min(1f, room / 12f));
            var a = tip - new Vector2(arm, arm);
            var b = tip - new Vector2(arm, -arm);
            canvas.DrawLine(a, tip, color, 4f, true);
            canvas.DrawLine(tip, b, color, 4f, true);
        }
        canvas.DrawSetTransform(Vector2.Zero);
    }

    private static ColorRect CreateBorderRect(Vector2 position, Vector2 size) =>
        new()
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = RedFrameColor,
            Position = position,
            Size = size,
        };

    internal sealed class ActiveWarning : IDisposable
    {
        private readonly Control _host;
        private readonly TextureRect _icon;
        private readonly Texture2D _texture0;
        private readonly Texture2D _texture1;
        private readonly float _durationSeconds;

        private float _elapsed;
        private float _blinkTimer;
        private float _soundTimer;
        private bool _useFrame0 = true;

        internal ActiveWarning(
            Control host,
            TextureRect icon,
            Texture2D texture0,
            Texture2D texture1,
            float durationSeconds)
        {
            _host = host;
            _icon = icon;
            _texture0 = texture0;
            _texture1 = texture1;
            _durationSeconds = durationSeconds;
            _blinkTimer = BlinkIntervalSeconds;
            _soundTimer = AlertSoundIntervalSeconds;
        }

        internal bool Tick(float delta)
        {
            _elapsed += delta;
            if (_elapsed >= _durationSeconds)
            {
                Dispose();
                return false;
            }

            _blinkTimer -= delta;
            if (_blinkTimer <= 0f)
            {
                _useFrame0 = !_useFrame0;
                _icon.Texture = _useFrame0 ? _texture0 : _texture1;
                _blinkTimer += BlinkIntervalSeconds;
            }

            _soundTimer -= delta;
            if (_soundTimer <= 0f)
            {
                DanmakuCombatSounds.PlayAlert();
                _soundTimer += AlertSoundIntervalSeconds;
            }

            return true;
        }

        public void Dispose()
        {
            if (GodotObject.IsInstanceValid(_host))
                _host.QueueFree();
        }
    }
}
