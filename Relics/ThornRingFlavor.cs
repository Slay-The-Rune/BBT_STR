using System.Globalization;
using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.InspectScreens;
using MegaCrit.Sts2.Core.Saves;

namespace BBT_STR.Relics;

[HarmonyPatch(typeof(NInspectRelicScreen), "UpdateRelicDisplay")]
internal static class ThornRingFlavorPatch
{
    private static readonly ConditionalWeakTable<NInspectRelicScreen, ThornRingFlavor> Active = new();

    private static void Postfix(NInspectRelicScreen __instance, IReadOnlyList<RelicModel> ____relics,
        int ____index, MegaRichTextLabel ____flavor, Control ____popup)
    {
        string phrase = ____relics[____index] is ThornRing && SaveManager.Instance.PrefsSave.TextEffectsEnabled
            ? ____flavor.GetParsedText().Trim()
            : string.Empty;

        if (Active.TryGetValue(__instance, out var current))
        {
            if (phrase.Length != 0)
                return;
            current.Dispose();
        }
        if (phrase.Length != 0)
        {
            var effect = new ThornRingFlavor(__instance, ____popup, ____flavor, phrase,
                () => Active.Remove(__instance));
            Active.Add(__instance, effect);
        }
    }
}

internal sealed class ThornRingFlavor : IDisposable
{
    private const int MaxCopies = 96;
    private const float OpeningDelay = 0.28f;
    private const float LastBeat = 0.45f;
    private const ulong TremorFrameIntervalUsec = 16_000;
    private static readonly Color Red = new("#ff404d");
    private static readonly Color Shadow = new(0.10f, 0.018f, 0.025f, 0.86f);

    private readonly NInspectRelicScreen _screen;
    private readonly MegaRichTextLabel _flavor;
    private readonly Node2D _ink = new() { Name = "ThornRingFlavor" };
    private readonly SceneTree _tree;
    private readonly Viewport _viewport;
    private readonly Action _onDispose;
    private readonly Font _font;
    private readonly int _fontSize;
    private readonly Color _paper;
    private readonly Color _originalModulate;
    private readonly string[] _prefixes;
    private readonly float[] _starts = new float[MaxCopies];
    private readonly float[] _characterBeats = new float[MaxCopies];
    private readonly float _phraseWidth;
    private readonly float _lineHeight;
    private readonly ulong _openedAt = Time.GetTicksUsec();
    private float _elapsed;
    private int? _copyLimit;
    private ulong _nextTremorFrame;
    private bool _disposed;

    internal ThornRingFlavor(NInspectRelicScreen screen, Control popup, MegaRichTextLabel flavor,
        string phrase, Action onDispose)
    {
        _screen = screen;
        _flavor = flavor;
        _tree = screen.GetTree();
        _viewport = screen.GetViewport();
        _onDispose = onDispose;
        _font = flavor.GetThemeFont("normal_font");
        _fontSize = flavor.GetThemeFontSize("normal_font_size");
        _paper = flavor.GetThemeColor("default_color");
        _originalModulate = flavor.SelfModulate;
        int[] characters = StringInfo.ParseCombiningCharacters(phrase);
        _prefixes = characters.Skip(1).Select(end => phrase[..end]).Append(phrase).ToArray();
        _phraseWidth = _font.GetStringSize(phrase, fontSize: _fontSize).X;
        _lineHeight = _font.GetHeight(_fontSize) + 3f;
        BuildRhythm();

        popup.AddChild(_ink);
        _flavor.SelfModulate = new Color(_originalModulate, 0f);
        _ink.Draw += Draw;
        _tree.ProcessFrame += Tick;
        _viewport.SizeChanged += _ink.QueueRedraw;
        _screen.VisibilityChanged += OnVisibilityChanged;
        _screen.TreeExiting += Dispose;
    }

    private void BuildRhythm()
    {
        float next = OpeningDelay;
        for (int i = 0; i < MaxCopies; i++)
        {
            _starts[i] = next;
            _characterBeats[i] = i == 0 ? 0.105f : 0.016f + 0.059f * MathF.Exp(-i * 0.19f);
            // Let the first command hang in the silence. Each repetition leaves less room to breathe.
            float pause = i == 0 ? 0.57f : 0.025f + 0.24f * MathF.Exp(-i * 0.22f);
            next += _prefixes.Length * _characterBeats[i] + pause;
        }
    }

    private Layout Measure()
    {
        Transform2D toInk = _ink.GetGlobalTransformWithCanvas().AffineInverse();
        var origin = toInk * (_flavor.GetGlobalTransformWithCanvas() * Vector2.Zero);
        var viewportBounds = toInk * _viewport.GetVisibleRect();
        float width = _flavor.Size.X;
        float stride = _phraseWidth + 17f;
        int columns = Math.Clamp((int)((width + 17f) / stride), 1, 6);
        int rows = Math.Max(1, (int)MathF.Ceiling((viewportBounds.End.Y - origin.Y) / _lineHeight) + 1);
        return new Layout(origin, width, stride, columns, Math.Min(MaxCopies, 1 + (rows - 1) * columns));
    }

    private void Tick()
    {
        ulong now = Time.GetTicksUsec();
        if (_copyLimit.HasValue && now < _nextTremorFrame)
            return;

        _elapsed = (now - _openedAt) / 1_000_000f;
        if (!_copyLimit.HasValue)
        {
            int capacity = Measure().Capacity;
            int last = capacity - 1;
            if (_elapsed >= _starts[last] + _prefixes.Length * _characterBeats[last] + LastBeat)
                _copyLimit = capacity;
        }

        // Keep the last visible lines shaking after the typewriter reaches the viewport edge.
        _nextTremorFrame = now + TremorFrameIntervalUsec;
        _ink.QueueRedraw();
    }

    private void Draw()
    {
        Layout layout = Measure();
        int count = Math.Min(layout.Capacity, _copyLimit ?? MaxCopies);
        Vector2 baseline = layout.Origin + Vector2.Down * _font.GetAscent(_fontSize);
        float lineWidth = (layout.Columns - 1) * layout.Stride + _phraseWidth;
        for (int i = 0; i < count && _elapsed >= _starts[i]; i++)
        {
            int glyphs = _copyLimit.HasValue
                ? _prefixes.Length
                : Math.Min(_prefixes.Length, 1 + (int)((_elapsed - _starts[i]) / _characterBeats[i]));
            Vector2 position = baseline;
            if (i == 0)
            {
                position.X += (layout.Width - _phraseWidth) * 0.5f;
            }
            else
            {
                position.X += (layout.Width - lineWidth) * 0.5f + (i - 1) % layout.Columns * layout.Stride;
                position.Y += (1 + (i - 1) / layout.Columns) * _lineHeight;
            }

            float pressure = Mathf.SmoothStep(1.5f, 14f, i);
            float tremor = 3.3f * pressure;
            position += tremor * new Vector2(MathF.Sin(_elapsed * 83f + i * 16.1f),
                0.65f * MathF.Sin(_elapsed * 107f + i * 9.7f));
            string text = _prefixes[glyphs - 1];
            _ink.DrawString(_font, position + new Vector2(2f, 2f), text,
                HorizontalAlignment.Left, -1f, _fontSize, Shadow);
            _ink.DrawString(_font, position, text, HorizontalAlignment.Left, -1f, _fontSize,
                _paper.Lerp(Red, pressure));
        }
    }

    private void OnVisibilityChanged()
    {
        if (!_screen.IsVisibleInTree())
            Dispose();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _tree.ProcessFrame -= Tick;
        _viewport.SizeChanged -= _ink.QueueRedraw;
        _screen.VisibilityChanged -= OnVisibilityChanged;
        _screen.TreeExiting -= Dispose;
        _flavor.SelfModulate = _originalModulate;
        _ink.Hide();
        _ink.QueueFree();
        _onDispose();
    }

    private readonly record struct Layout(Vector2 Origin, float Width, float Stride, int Columns, int Capacity);
}
