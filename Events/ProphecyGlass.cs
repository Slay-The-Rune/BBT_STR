using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

namespace BBT_STR.Events;

// A portrait-local controller. Use built-in nodes so the mod does not need a scene script or a global frame hook.
internal sealed class ProphecyGlass
{
    internal const string ShaderPath = "res://BBT_STR/images/events/prophecy_glass.gdshader";
    private static readonly Color Blue = new("397df1"), Ice = new("a6eeff");
    private static readonly Vector2 Impact = new(0, -17);
    private readonly Node2D _root = new() { Name = "ProphecyGlass" };
    private readonly Node2D _stage = new() { Name = "Apparition" };
    private readonly Godot.Timer _timer = new() { WaitTime = 1.0 / 30.0, Autostart = true };
    private readonly List<(Node2D Root, int Delay, Vector2 Target)> _reveal = [];
    private readonly List<(Node2D Card, int Delay)> _cards = [];
    private readonly List<(Sprite2D Image, int Layer, float Drift)> _ghosts = [];
    private readonly List<Shard> _shards = [];
    private readonly Prophecy _event;
    private readonly Font _font = ProphecyTypography.Create();
    private readonly ImageTexture _seal = ProphecyInk.Seal();
    private readonly ImageTexture _halo = ProphecyInk.Halo();
    private readonly ShaderMaterial _glass, _picture, _letters;
    private Node2D _page = null!;
    private Node2D? _fading;
    private Node2D? _openingLine;
    private SceneTreeTimer? _freezeClock;
    private ProphecyPage? _shown;
    private int _tick, _age;

    private ProphecyGlass(Prophecy ev)
    {
        _event = ev;
        var shader = ResourceLoader.Load<Shader>(ShaderPath);
        _glass = new ShaderMaterial { Shader = shader };
        _picture = new ShaderMaterial { Shader = shader };
        _letters = new ShaderMaterial { Shader = shader };
        _picture.SetShaderParameter("portrait", true);
        _letters.SetShaderParameter("lettering", true);
        _root.AddChild(_stage);
        _root.AddChild(_timer);
        _timer.Timeout += Tick;
        _root.TreeExiting += Detach;
        Tick();
    }

    internal static Node2D Create(Prophecy ev)
    {
        try { return new ProphecyGlass(ev)._root; }
        catch (Exception e)
        {
            MainFile.Logger.Warn($"Prophecy: portrait unavailable ({e.Message}).");
            return new Node2D();
        }
    }

    private void Detach()
    {
        _timer.Stop();
        _timer.Timeout -= Tick;
        _root.TreeExiting -= Detach;
    }

    private void Tick()
    {
        if (NCapstoneContainer.Instance?.InUse == true || NMapScreen.Instance?.Visible == true)
            return;
        try
        {
            if (_shown != _event.Page)
                TurnPage();
            // Hold the entire illustration, including the currents, on the instant of impact.
            if (_shown == ProphecyPage.Cracked)
                return;

            _glass.SetShaderParameter("step_time", (float)_tick);
            _picture.SetShaderParameter("step_time", (float)_tick);
            _letters.SetShaderParameter("step_time", (float)_tick);
            float movement = _shown == ProphecyPage.Shattered ? 0 : 1;
            if (_shown == ProphecyPage.Freezing)
            {
                float ice = Mathf.Clamp(1 - (float)(_freezeClock?.TimeLeft ?? 0) / (_event.FreezeSeconds * 0.9f), 0, 1);
                _glass.SetShaderParameter("freeze_progress", ice);
                movement = 1 - Mathf.SmoothStep(0, 0.85f, ice);
                if (_openingLine != null)
                    _openingLine.Modulate = new Color(1, 1, 1, movement);
            }
            float bob = Mathf.Cos(_tick / 12f) * 6f * movement;
            _stage.Position = new Vector2(824, 600 + bob) - EventModel.VfxOffset;
            foreach (var (ghost, layer, drift) in _ghosts)
            {
                ghost.Position = new Vector2(bob * 2 * layer, bob * (2 * layer - 1)) * drift;
                if (_shown == ProphecyPage.Freezing)
                    ghost.Modulate = new Color(1, 1, 1, movement);
            }
            foreach (var (group, delay, target) in _reveal)
            {
                float amount = Mathf.Clamp((_age - delay) / 14f, 0, 1);
                group.Modulate = new Color(1, 1, 1, amount);
                group.Position = target + Vector2.Down * (12 * (1 - amount) * (1 - amount));
            }
            foreach (var (card, delay) in _cards)
            {
                float turn = Mathf.Clamp((_age - delay) / 11f, 0, 1);
                card.Scale = new Vector2(0.04f + 0.96f * Mathf.Sin(turn * Mathf.Pi / 2), 1);
            }
            if (_fading != null)
            {
                _fading.Modulate = new Color(1, 1, 1, Mathf.Max(0, 1 - _age / 10f));
                if (_age >= 10)
                {
                    _fading.QueueFree();
                    _fading = null;
                }
            }
            foreach (var shard in _shards)
                shard.Advance(_age);
            _age++;
            _tick++;
            if (_event.IsFinished && _age > (_shown == ProphecyPage.Departed ? 10 : 43))
                _timer.Stop();
        }
        catch (Exception e)
        {
            _timer.Stop();
            MainFile.Logger.Warn($"Prophecy: stopped portrait animation ({e.Message}).");
        }
    }

    private void TurnPage()
    {
        if (_shown == ProphecyPage.Sealed && _event.Page == ProphecyPage.Freezing)
        {
            // Keep the live seal in place. Use scene time so a slow render cannot delay the ice.
            _shown = ProphecyPage.Freezing;
            foreach (var (group, _, position) in _reveal)
            {
                group.Position = position;
                group.Modulate = Colors.White;
            }
            _reveal.Clear();
            _freezeClock = _root.GetTree().CreateTimer(_event.FreezeSeconds * 0.9f);
            return;
        }
        // Release the same pieces that were visible in the still, without rebuilding the mesh.
        if (_shown == ProphecyPage.Cracked && _event.Page == ProphecyPage.Shattered)
        {
            _shown = ProphecyPage.Shattered;
            _age = 1;
            return;
        }
        _fading?.QueueFree();
        _fading = null;
        if (_shown != null && (_event.Page == ProphecyPage.Departed || _shown == ProphecyPage.Sealed
                && _event.Page == ProphecyPage.Hand))
            _fading = _page;
        else if (_shown != null)
            _page.QueueFree();
        _page = new Node2D();
        _stage.AddChild(_page);
        _shown = _event.Page;
        _age = 0;
        _openingLine = null;
        _freezeClock = null;
        _glass.SetShaderParameter("freeze_progress", _shown is ProphecyPage.Cracked or ProphecyPage.Shattered ? 1f : 0f);
        _reveal.Clear();
        _cards.Clear();
        _ghosts.Clear();
        _shards.Clear();

        switch (_shown)
        {
            case ProphecyPage.Sealed:
            case ProphecyPage.Freezing:
                _openingLine = Reveal(0, -282, 3);
                LabelAt(_openingLine, Prophecy.Text("OPENING"), 0, 0, 700, 32, true);
                Emblem(Reveal(0, 16, 0), _seal, 2.08f);
                break;
            case ProphecyPage.Hand:
                Hand();
                break;
            case ProphecyPage.Encounters:
                Battles(_event.Reading?.Normal ?? [], false, -256, 0);
                Battles(_event.Reading?.Elite ?? [], true, 24, 10);
                break;
            case ProphecyPage.Ancients:
                Ancients();
                break;
            case ProphecyPage.Cracked:
            case ProphecyPage.Shattered:
                Shatter();
                break;
        }
    }

    private Node2D Reveal(float x, float y, int delay)
    {
        var item = new Node2D { Position = new(x, y), Modulate = Colors.Transparent };
        _page.AddChild(item);
        _reveal.Add((item, delay, item.Position));
        return item;
    }

    private void Emblem(Node2D parent, Texture2D texture, float scale, ShaderMaterial? material = null)
    {
        Vector2 size = texture.GetSize() * scale;
        float drift = Mathf.Clamp(size.X / 240, 0.45f, 1);
        // The opening seal already contains a radial mask. Smaller pictures share a second mask.
        if (texture != _seal)
        {
            parent.AddChild(new Sprite2D
            {
                Texture = _halo, Material = _glass,
                Scale = new Vector2(size.X * 1.8f, Mathf.Max(106, size.Y * 1.85f)) / _halo.GetSize(),
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest
            });
        }
        for (int layer = 2; layer >= 0; layer--)
        {
            var image = new Sprite2D
            {
                Texture = texture,
                Scale = Vector2.One * scale,
                Material = material ?? _glass,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                SelfModulate = layer == 0 ? Colors.White : new Color(0.52f, 0.78f, 1, 0.21f)
            };
            parent.AddChild(image);
            if (layer != 0)
                _ghosts.Add((image, layer, drift));
        }
    }

    private void LabelAt(Node parent, string text, float x, float y, int width, int size,
        bool radiant = false, Color? color = null)
    {
        var label = new Label
        {
            Text = text, MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ZIndex = 1,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SelfModulate = color ?? (radiant ? Colors.White : Ice)
        };
        var font = _font;
        var lines = text.Split('\n');
        float extent = lines.Max(s => font.GetStringSize(s, fontSize: size).X);
        if (extent > width)
            size = Math.Max(15, (int)(size * width / extent));
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        if (radiant)
            label.Material = _letters;
        var height = MathF.Ceiling(font.GetHeight(size) + 5) * lines.Length;
        label.Position = new Vector2(x - width / 2f, y - height / 2);
        label.Size = new Vector2(width, height);
        parent.AddChild(label);
    }

    private void Picture(Node2D group, Func<Texture2D?> load, int width, int height, string fallback)
    {
        Texture2D? source = null;
        try { source = load(); }
        catch (Exception) { /* A modded portrait may not be loaded yet. Keep the name and the sigil. */ }
        if (source == null || source.GetWidth() < 1 || source.GetHeight() < 1)
        {
            Emblem(group, ProphecyInk.Sign(fallback, false), Math.Min(width / 82f, height / 58f));
            return;
        }
        Emblem(group, source, Math.Min(width / (float)source.GetWidth(), height / (float)source.GetHeight()), _picture);
    }

    private static void Trace(Node2D group, Color color, float width, params Vector2[] points)
    {
        group.AddChild(new Line2D { Points = points, Width = width, DefaultColor = color, Antialiased = false });
    }

    private void Hand()
    {
        var cards = _event.Reading?.Hand ?? [];
        LabelAt(Reveal(0, -264, 0), Prophecy.Text("HAND"), 0, 0, 700, 32, true);
        if (cards.Length == 0)
        {
            LabelAt(Reveal(0, 0, 0), Prophecy.Text("UNKNOWN"), 0, 0, 540, 26);
            return;
        }
        int total = Math.Min(cards.Length, 10);
        int rowSize = total <= 5 ? total : (total + 1) / 2;
        Emblem(Reveal(0, total > 5 ? -213 : -151, 1), ProphecyInk.Crest(), total > 5 ? 1.12f : 2.26f);
        for (int i = 0; i < total; i++)
        {
            var drawn = cards[i];
            var card = drawn.Value;
            var row = i / rowSize;
            var n = Math.Min(rowSize, total - row * rowSize);
            float offset = i % rowSize - (n - 1) / 2f;
            float arc = offset * offset;
            float y = total > 5 ? -99 + row * 222 + arc * 3 : -3 + arc * 14;
            int delay = 5 + 3 * i;
            var group = Reveal(offset * 140, y, delay);
            var tile = new Node2D { Rotation = offset * (total > 5 ? 0.035f : 0.095f) };
            group.AddChild(tile);
            _cards.Add((tile, delay));
            var edge = drawn.Extra ? new Color("a48bf8") : Blue;
            Trace(tile, edge, 3, new(-56,-47), new(-39,-65), new(39,-65), new(56,-47),
                new(56,56), new(0,70), new(-56,56), new(-56,-47));
            Trace(tile, Ice, 2, new(-28,-51), new(0,-58), new(28,-51));
            Picture(tile, () => ModelDb.GetByIdOrNull<CardModel>(card.Id)?.Portrait, 102, 80, card.Id.Entry);
            LabelAt(tile, (i + 1).ToString("00"), 0, 48, 62, 18, true);
            LabelAt(group, card.Name, 0, 95, 138, 22, color: card.Upgraded ? Colors.White : Ice);
        }
        if (cards.Length > total)
            LabelAt(Reveal(0, 254, 36), $"+{cards.Length - total}", 0, 0, 180, 21);
    }

    private void Battles(ForetoldFight[] fights, bool elite, int y, int delay)
    {
        LabelAt(Reveal(0, y, delay), Prophecy.Text(elite ? "ELITE" : "NORMAL"), 0, 0, 680, 32, true);
        for (int i = 0; i < fights.Length; i++)
        {
            var f = fights[i];
            var slot = Reveal((i - 1) * 238, y + 87, delay + i * 4 + 3);
            Emblem(slot, ProphecyInk.Sign(f.Id.Entry, elite), 1.9f);
            LabelAt(slot, f.Name, 0, 64, 222, 23);
            if (f.Party.Length > 0 && f.Party != f.Name)
            {
                var members = f.Party.Replace(" · ", "\n");
                int lines = members.Count(c => c == '\n') + 1;
                LabelAt(slot, members, 0, 96 + 12 * (lines - 1), 228, 18, color: new Color("a6bffc"));
            }
        }
        if (fights.Length == 0)
            LabelAt(Reveal(0, y + 88, delay), Prophecy.Text("UNKNOWN"), 0, 0, 550, 23);
    }

    private void Ancients()
    {
        var ancients = _event.Reading?.Ancients ?? [];
        if (ancients.Length == 0)
            LabelAt(Reveal(0, 0, 0), Prophecy.Text("UNKNOWN"), 0, 0, 580, 28);
        for (int i = 0; i < ancients.Length; i++)
        {
            var ancient = ancients[i];
            int y = ancients.Length == 1 ? 0 : -150 + i * 247;
            // All four columns share the same axis as the caption and the closing line.
            const int column = 160;
            var group = Reveal(-1.5f * column, y, i * 9);
            Picture(group, () =>
            {
                if (ancient.Id == null)
                    return null;
                var model = ModelDb.GetByIdOrNull<AncientEventModel>(ancient.Id);
                var path = model?.MapNodeAssetPaths.FirstOrDefault();
                return path != null && ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
            }, 125, 130, "ancient");
            LabelAt(group, ancient.Name, 0, 86, 198, 24, true);
            LabelAt(Reveal(0, y - 99, i * 9), Prophecy.Text(ancient.Act == 2 ? "ACT2" : "ACT3"), 0, 0, 700, 32, true);

            for (int j = 0; j < 3; j++)
            {
                var gift = ancient.Gifts.ElementAtOrDefault(j);
                var frame = Reveal((j - 0.5f) * column, y + 8, 5 + i * 9 + j * 3);
                if (gift == null || gift.Id == ModelId.none)
                {
                    LabelAt(frame, "?", 0, 0, 120, 48);
                    continue;
                }
                Picture(frame, () => ModelDb.GetByIdOrNull<RelicModel>(gift.Id)?.Icon, 83, 83, gift.Id.Entry);
                LabelAt(frame, gift.Name, 0, 64, 148, 20);
            }
        }
        LabelAt(Reveal(0, 264, 23), Prophecy.Text("CLOSING"), 0, 0, 700, 30, true);
    }

    private void Shatter()
    {
        var glass = new Node2D { Position = new Vector2(0, 16), Scale = Vector2.One * 2.08f };
        _page.AddChild(glass);
        var half = _seal.GetSize() / 2;
        var points = new List<Vector2> { new(-half.X, -half.Y), new(half.X, -half.Y), half, new(-half.X, half.Y), Impact };
        for (int ring = 0; ring < 3; ring++)
        {
            for (int j = 0; j < 12; j++)
            {
                var dir = Vector2.Right.Rotated(0.52f * j + 0.26f * ring);
                var r = 28 + ring * 53 + Mathf.Sin(j * 18f + ring) * 11;
                points.Add((new Vector2(dir.X * 1.25f, dir.Y) * r + Impact).Clamp(-half, half));
            }
        }
        var triangles = Geometry2D.TriangulateDelaunay(points.ToArray());
        for (int i = 0; i < triangles.Length; i += 3)
        {
            var a = points[triangles[i]];
            var b = points[triangles[i + 1]];
            var c = points[triangles[i + 2]];
            var p = (a + b + c) / 3;
            var node = new Polygon2D
            {
                Texture = _seal, Material = _glass, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                Position = p, Polygon = [a - p, b - p, c - p], UV = [a + half, b + half, c + half]
            };
            glass.AddChild(node);
            // Light one outward edge at a time. Never outline the rectangular texture border.
            var vertices = new[] { a, b, c }.OrderBy(v => v.DistanceSquaredTo(Impact)).ToArray();
            var crack = new Line2D { Points = [vertices[0] - p, vertices[2] - p], Width = 1.15f, DefaultColor = Ice };
            node.AddChild(crack);
            var shard = new Shard(node, crack, p, i);
            shard.Advance(0);
            _shards.Add(shard);
        }
    }

    private sealed record Shard(Polygon2D Piece, Line2D Edge, Vector2 Origin, int Index)
    {
        internal void Advance(int frame)
        {
            var phase = Mathf.Sin(Index * 7.4f);
            var radial = Origin - Impact;
            float t = frame / 30f;
            var impulse = radial.Normalized() * (110 + phase * 53);
            Piece.Position = Origin + impulse * t + new Vector2(0, 325 * t * t - 52 * t);
            Piece.Rotation = t * phase * 4.2f;
            Piece.Modulate = new Color(1, 1, 1, Mathf.Clamp(1.36f - t * 1.5f, 0, 1));
            float strength = Mathf.Clamp(1.15f - radial.Length() / 145f, 0, 1);
            Edge.Modulate = new Color(1, 1, 1, strength * Mathf.Clamp(1 - frame / 9f, 0, 1));
        }
    }
}
