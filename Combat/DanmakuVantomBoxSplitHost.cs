using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// BoxSplitter 竖切视觉：DR 预警线 / 流纹、竖斩刀、C 形左右半框、缝上火焰。
/// </summary>
internal sealed class DanmakuVantomBoxSplitHost : IDisposable
{
    internal const float MaxDistancePx = 70f;

    internal const float HeartCarry = 1.25f;

    private const float WarningSeconds = 1f;

    private const float SlashAnimSeconds = 4f / 30f;

    /// <summary>
    /// 框内 hell_surface：<c>spr_pxwhite10_center</c> 作遮罩，<c>spr_knight_bullet_flow</c> dest_alpha 填缝。
    /// </summary>
    internal const string FlowShaderCode =
        """
        shader_type canvas_item;
        uniform sampler2D flow_tex : repeat_enable, filter_nearest;
        uniform float time = 0.0;
        uniform vec4 tint : source_color = vec4(1.0, 0.15, 0.12, 1.0);
        void fragment() {
        	float mask = texture(TEXTURE, UV).a;
        	vec2 uv1 = UV * vec2(12.0, 2.0) + vec2(time, time) * 0.08;
        	vec2 uv2 = UV * vec2(12.0, 2.0) + vec2(-time, -time) * 0.08 + vec2(0.125, 0.125);
        	float m = clamp((texture(flow_tex, uv1).r + texture(flow_tex, uv2).r) * 0.7, 0.0, 1.0);
            COLOR = vec4(tint.rgb, mask * m * tint.a);
        }
        """;

    private readonly DanmakuArena _arena;

    private readonly float _seamX;

    private readonly float _warnAngleDeg;

    private readonly float _spinFlip;

    private readonly float _maxDistance;

    private TextureRect? _warnLine;

    private Control? _warnClip;

    private TextureRect? _flowLine;

    private ShaderMaterial? _flowMaterial;

    private TextureRect? _slashSprite;

    private TextureRect? _slashUpper;

    private TextureRect? _zeroSeam;

    private Control? _halvesRoot;

    private Control? _leftHalf;

    private Control? _rightHalf;

    private Control? _packedCutFlames;

    private TextureRect? _flameLeft;

    private TextureRect? _flameRight;

    private TextureRect? _edgeLeft;

    private TextureRect? _edgeRight;

    private readonly List<Debris> _debris = [];

    private readonly List<(DanmakuSoul Soul, float Sign)> _hearts = [];

    private CanvasItemMaterial? _addMaterial;

    private float _distance;

    private float _warnElapsed = -1f;

    private float _slashElapsed = -1f;

    private float _flameElapsed;

    private bool _chromeHidden;

    private bool _disposed;

    internal DanmakuVantomBoxSplitHost(
        DanmakuArena arena,
        float seamX,
        float warnAngleDeg,
        float spinFlip,
        float maxDistancePx = MaxDistancePx)
    {
        _arena = arena;
        _seamX = seamX;
        _warnAngleDeg = warnAngleDeg;
        _spinFlip = spinFlip >= 0f ? 1f : -1f;
        _maxDistance = Mathf.Max(1f, maxDistancePx);
    }

    internal float SeamX => _seamX;

    internal float Distance => _distance;

    internal float MaxDistance => _maxDistance;

    internal void BeginWarning()
    {
        if (_disposed || _warnLine != null)
            return;

        EnsureAddMaterial();
        SpawnWorldWarningLine();
        SpawnInteriorFlow();
        _warnElapsed = 0f;
        ApplyWarningVisual(0f);
    }

    internal void Slash() => Slash(48f);

    internal void SlashPackedBox(float height)
    {
        Slash(height * 0.5f);
        _packedCutFlames = new Control
        {
            Name = "PackedCutFlames",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _arena.Node.AddChildSafely(_packedCutFlames);
        BuildFlames(_packedCutFlames);
    }

    internal void DrawPackedCutFlames(Vector2 offset, float height, float alpha)
    {
        var center = WarningCenterInArena() + Vector2.Down * offset.Y;
        var scale = new Vector2(height / 75f, 1f);
        LayoutFlames(center.X - offset.X, center.X + offset.X, center.Y, scale, alpha);
    }

    private void Slash(float debrisOffset)
    {
        HideWarning();
        SpawnQuickslash();
        SpawnDebris(debrisOffset);
        _slashElapsed = 0f;
    }

    internal void BeginSplit()
    {
        if (_disposed || _halvesRoot != null)
            return;

        HideDefaultChrome();
        BuildHalves();
        LockHearts();
        SetDistance(0f);
    }

    internal void SetDistance(float distance)
    {
        if (_disposed || _halvesRoot == null)
            return;

        var next = Mathf.Max(0f, distance);
        var ddist = next - _distance;
        _distance = next;
        LayoutHalves();
        ApplySoulCarry(ddist);
    }

    internal void Tick(float dt)
    {
        if (_disposed || dt <= 0f)
            return;

        TickWarning(dt);
        TickSlash(dt);
        TickDebris(dt);
        TickFlames(dt);
        if (_halvesRoot != null)
            LayoutHalves();
        if (_flowMaterial != null && _warnElapsed >= 0f)
            _flowMaterial.SetShaderParameter("time", _warnElapsed * 30f);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        HideWarning();
        FreeSlash();
        FreeDebris();
        RestoreSouls();
        FreeHalves();
        RestoreDefaultChrome();
    }

    /// <summary>把隐藏默认框的职责交给后续视觉，Dispose 时不再恢复绿框。</summary>
    internal void ReleaseHiddenChrome() => _chromeHidden = false;

    private void TickWarning(float dt)
    {
        if (_warnElapsed < 0f)
            return;

        _warnElapsed += dt;
        ApplyWarningVisual(Mathf.Clamp(_warnElapsed / WarningSeconds, 0f, 1f));
    }

    private void ApplyWarningVisual(float t)
    {
        var ease = 1f - Mathf.Pow(1f - t, 3f);
        var spin = ((ease * 15f) - 15f) * _spinFlip;
        var angle = _warnAngleDeg + spin;
        var blend = Mathf.Clamp(_warnElapsed / (20f / 30f), 0f, 1f);
        var color = Colors.Black.Lerp(new Color(1f, 0.08f, 0.08f, 1f), blend);
        var alpha = Mathf.Min(1f, _warnElapsed * 30f * 0.05f);
        var thickness = Mathf.Max(0.12f, Mathf.Lerp(4f, 0f, ease));

        if (_warnLine != null && GodotObject.IsInstanceValid(_warnLine))
        {
            StretchLine(_warnLine, Mathf.Max(0.2f, ease * 180f), thickness);
            _warnLine.RotationDegrees = angle;
            _warnLine.Modulate = color with { A = alpha };
            PlaceCentered(_warnLine, WarningCenterInArena());
        }

        if (_flowLine != null && GodotObject.IsInstanceValid(_flowLine))
        {
            StretchLine(_flowLine, Mathf.Max(0.2f, t * 90f), thickness);
            _flowLine.RotationDegrees = angle;
            _flowLine.Modulate = Colors.White with { A = alpha };
            PlaceCentered(_flowLine, new Vector2(_seamX, _arena.Interior.Size.Y * 0.5f));
            if (_flowMaterial != null)
                _flowMaterial.SetShaderParameter("tint", color with { A = 1f });
        }
    }

    private Vector2 WarningCenterInArena()
    {
        var interior = _arena.Interior;
        return new Vector2(interior.Position.X + _seamX, interior.Position.Y + interior.Size.Y * 0.5f);
    }

    private void SpawnWorldWarningLine()
    {
        var tex = DanmakuBoxSplitterAssets.PxWhite10 ?? DanmakuBoxSplitterAssets.WhitePixel;
        if (tex == null)
            return;

        _warnLine = CreatePixelLine("SplitWarnLine", tex, 14);
        _warnLine.Material = _addMaterial;
        _arena.Node.AddChildSafely(_warnLine);
        PlaceCentered(_warnLine, WarningCenterInArena());
    }

    private void SpawnInteriorFlow()
    {
        var interior = _arena.Interior;
        if (!GodotObject.IsInstanceValid(interior))
            return;

        var tex = DanmakuBoxSplitterAssets.PxWhite10 ?? DanmakuBoxSplitterAssets.WhitePixel;
        if (tex == null)
            return;

        _warnClip = new Control
        {
            Name = "SplitWarnClip",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = true,
            Position = Vector2.Zero,
            Size = interior.Size,
            ZIndex = 5,
        };
        interior.AddChildSafely(_warnClip);

        _flowLine = CreatePixelLine("SplitWarnFlow", tex, 6);
        var flow = DanmakuBoxSplitterAssets.Flow;
        if (flow != null)
        {
            _flowMaterial = new ShaderMaterial
            {
                Shader = new Shader { Code = FlowShaderCode },
            };
            _flowMaterial.SetShaderParameter("flow_tex", flow);
            _flowMaterial.SetShaderParameter("tint", new Color(1f, 0.18f, 0.12f, 1f));
            _flowLine.Material = _flowMaterial;
        }
        else
            _flowLine.Material = _addMaterial;

        _warnClip.AddChildSafely(_flowLine);
    }

    private static TextureRect CreatePixelLine(string name, Texture2D tex, int z)
    {
        var size = tex.GetSize();
        var node = new TextureRect
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = tex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = size,
            PivotOffset = size * 0.5f,
            ZIndex = z,
        };
        DanmakuBoxSplitterAssets.ApplyNearest(node);
        return node;
    }

    private static void StretchLine(TextureRect line, float xScale, float yScale)
    {
        var raw = line.Texture?.GetSize() ?? new Vector2(10f, 10f);
        line.Size = new Vector2(Mathf.Max(1f, raw.X * xScale), Mathf.Max(1f, raw.Y * yScale));
        line.PivotOffset = line.Size * 0.5f;
        line.Scale = Vector2.One;
    }

    private void HideWarning()
    {
        _warnElapsed = -1f;
        if (_warnLine != null && GodotObject.IsInstanceValid(_warnLine))
            _warnLine.QueueFree();
        _warnLine = null;
        if (_warnClip != null && GodotObject.IsInstanceValid(_warnClip))
            _warnClip.QueueFree();
        _warnClip = null;
        _flowLine = null;
        _flowMaterial = null;
    }

    private void SpawnQuickslash()
    {
        FreeSlash();
        var origin = WarningCenterInArena();
        var yScale = _warnAngleDeg > 0f ? -2f : 2f;
        var xScale = Mathf.Max(1f, _arena.Node.Size.Y / 240f);
        _slashSprite = CreateSlashSprite("SplitQuickslash", DanmakuBoxSplitterAssets.Quickslash(0), 16, xScale, yScale);
        if (_slashSprite != null)
        {
            _arena.Node.AddChildSafely(_slashSprite);
            PlaceCentered(_slashSprite, origin);
        }

        _slashUpper = CreateSlashSprite("SplitQuickslashUpper", DanmakuBoxSplitterAssets.QuickslashUpper(0), 8, xScale, yScale);
        if (_slashUpper != null)
        {
            _arena.Interior.AddChildSafely(_slashUpper);
            PlaceCentered(_slashUpper, new Vector2(_seamX, _arena.Interior.Size.Y * 0.5f));
        }
    }

    private TextureRect? CreateSlashSprite(string name, Texture2D? tex, int z, float xScale, float yScale)
    {
        if (tex == null)
            return null;

        var size = tex.GetSize();
        var node = new TextureRect
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = tex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            Size = size,
            PivotOffset = size * 0.5f,
            RotationDegrees = _warnAngleDeg,
            Scale = new Vector2(xScale, yScale),
            Modulate = Colors.White,
            ZIndex = z,
        };
        DanmakuBoxSplitterAssets.ApplyNearest(node);
        return node;
    }

    private void TickSlash(float dt)
    {
        if (_slashElapsed < 0f)
            return;

        _slashElapsed += dt;
        var frame = Mathf.Clamp(Mathf.FloorToInt(_slashElapsed * 30f), 0, DanmakuBoxSplitterAssets.QuickslashFrames - 1);
        ApplySlashFrame(_slashSprite, DanmakuBoxSplitterAssets.Quickslash(frame), WarningCenterInArena());
        ApplySlashFrame(
            _slashUpper,
            DanmakuBoxSplitterAssets.QuickslashUpper(frame),
            new Vector2(_seamX, _arena.Interior.Size.Y * 0.5f));

        if (_slashElapsed > SlashAnimSeconds)
        {
            var fade = 1f - Mathf.Clamp((_slashElapsed - SlashAnimSeconds) / 0.16f, 0f, 1f);
            if (_slashSprite != null && GodotObject.IsInstanceValid(_slashSprite))
                _slashSprite.Modulate = Colors.White with { A = fade };
            if (_slashUpper != null && GodotObject.IsInstanceValid(_slashUpper))
                _slashUpper.Modulate = Colors.White with { A = fade };
            if (fade <= 0f)
                FreeSlash();
        }
    }

    private static void ApplySlashFrame(TextureRect? node, Texture2D? tex, Vector2 center)
    {
        if (node == null || !GodotObject.IsInstanceValid(node) || tex == null)
            return;

        node.Texture = tex;
        node.Size = tex.GetSize();
        node.PivotOffset = node.Size * 0.5f;
        PlaceCentered(node, center);
    }

    private void FreeSlash()
    {
        _slashElapsed = -1f;
        if (_slashSprite != null && GodotObject.IsInstanceValid(_slashSprite))
            _slashSprite.QueueFree();
        _slashSprite = null;
        if (_slashUpper != null && GodotObject.IsInstanceValid(_slashUpper))
            _slashUpper.QueueFree();
        _slashUpper = null;
    }

    private void SpawnDebris(float originOffset)
    {
        var mark = DanmakuBoxSplitterAssets.SlashMark;
        if (mark == null)
            return;

        var origin = WarningCenterInArena();
        var angle = _warnAngleDeg;
        var dir = Vector2.FromAngle(Mathf.DegToRad(angle));
        for (var i = 0; i < 16; i++)
        {
            var speed = (float)GD.RandRange(180.0, 380.0);
            var spread = (20f - speed / 30f) * ((i % 2 == 0) ? 1f : -1f) * (float)GD.RandRange(0.4, 1.0);
            var travel = angle + spread + ((i % 2 == 0) ? 180f : 0f);
            var offset = dir * originOffset * ((i % 2 == 0) ? 1f : -1f);
            var size = mark.GetSize();
            var node = new TextureRect
            {
                Name = "SlashDebris",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = mark,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep,
                Size = size,
                PivotOffset = size * 0.5f,
                RotationDegrees = travel,
                Scale = new Vector2(speed / 220f, 0.12f),
                Modulate = Colors.White,
                ZIndex = 15,
            };
            _arena.Node.AddChildSafely(node);
            DanmakuBoxSplitterAssets.ApplyNearest(node);
            PlaceCentered(node, origin + offset);
            _debris.Add(new Debris(node, Vector2.FromAngle(Mathf.DegToRad(travel)) * speed, 0.22f + (float)GD.RandRange(0.0, 0.08)));
        }
    }

    private void TickDebris(float dt)
    {
        for (var i = _debris.Count - 1; i >= 0; i--)
        {
            var d = _debris[i];
            d.Elapsed += dt;
            if (!GodotObject.IsInstanceValid(d.Node))
            {
                _debris.RemoveAt(i);
                continue;
            }

            d.Node.Position += d.Velocity * dt;
            d.Velocity *= Mathf.Max(0f, 1f - 8f * dt);
            var u = Mathf.Clamp(d.Elapsed / d.Life, 0f, 1f);
            d.Node.Scale = new Vector2(Mathf.Lerp(d.Node.Scale.X, 0.04f, u), d.Node.Scale.Y);
            d.Node.Modulate = Colors.White with { A = 1f - u };
            if (u >= 1f)
            {
                d.Node.QueueFree();
                _debris.RemoveAt(i);
            }
        }
    }

    private void FreeDebris()
    {
        foreach (var d in _debris)
        {
            if (GodotObject.IsInstanceValid(d.Node))
                d.Node.QueueFree();
        }

        _debris.Clear();
    }

    private void HideDefaultChrome()
    {
        if (_chromeHidden)
            return;

        _arena.SetDefaultChromeVisible(false);
        _chromeHidden = true;
    }

    private void RestoreDefaultChrome()
    {
        if (!_chromeHidden)
            return;

        _arena.SetDefaultChromeVisible(true);
        _chromeHidden = false;
    }

    private void BuildHalves()
    {
        var node = _arena.Node;
        if (!GodotObject.IsInstanceValid(node))
            return;

        _halvesRoot = new Control
        {
            Name = "VantomSplitHalves",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = Vector2.Zero,
            Size = node.Size,
            ZIndex = 0,
        };
        node.AddChildSafely(_halvesRoot);
        node.MoveChild(_halvesRoot, 0);

        var seamInArena = _arena.Interior.Position.X + _seamX;
        _leftHalf = CreateCHalf("LeftHalf", new Vector2(seamInArena, node.Size.Y), openRight: true);
        _rightHalf = CreateCHalf("RightHalf", new Vector2(Mathf.Max(1f, node.Size.X - seamInArena), node.Size.Y), openRight: false);
        _halvesRoot.AddChildSafely(_leftHalf);
        _halvesRoot.AddChildSafely(_rightHalf);

        BuildFlames(_halvesRoot);

        var pixel = DanmakuBoxSplitterAssets.WhitePixel;
        if (pixel != null)
        {
            _zeroSeam = new TextureRect
            {
                Name = "ZeroSeam",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = pixel,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = new Vector2(2f, node.Size.Y),
                ZIndex = 4,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            _halvesRoot.AddChildSafely(_zeroSeam);
        }

        LayoutHalves();
    }

    private void BuildFlames(Control parent)
    {
        _flameLeft = CreateFlame("FlameLeft", true);
        _flameRight = CreateFlame("FlameRight", false);
        _edgeLeft = CreateEdge("EdgeLeft");
        _edgeRight = CreateEdge("EdgeRight");
        parent.AddChildSafely(_flameLeft);
        parent.AddChildSafely(_flameRight);
        parent.AddChildSafely(_edgeLeft);
        parent.AddChildSafely(_edgeRight);
    }

    private static Control CreateCHalf(string name, Vector2 size, bool openRight)
    {
        var half = new Control
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = size,
        };
        var bw = DanmakuArena.FrameBorderWidth;
        var fillX = openRight ? bw : 0f;
        var fillW = Mathf.Max(1f, size.X - bw);
        half.AddChildSafely(new ColorRect
        {
            Name = "Fill",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = DanmakuArena.FrameInteriorFill,
            Position = new Vector2(fillX, bw),
            Size = new Vector2(fillW, Mathf.Max(1f, size.Y - bw * 2f)),
        });
        half.AddChildSafely(CreateBorderRect("Top", 0f, 0f, size.X, bw));
        half.AddChildSafely(CreateBorderRect("Bottom", 0f, size.Y - bw, size.X, bw));
        if (openRight)
            half.AddChildSafely(CreateBorderRect("Outer", 0f, 0f, bw, size.Y));
        else
            half.AddChildSafely(CreateBorderRect("Outer", size.X - bw, 0f, bw, size.Y));
        return half;
    }

    private static ColorRect CreateBorderRect(string name, float x, float y, float width, float height) =>
        new()
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = DanmakuArena.FrameGreen,
            Position = new Vector2(x, y),
            Size = new Vector2(width, height),
        };

    private TextureRect CreateFlame(string name, bool left)
    {
        var tex = DanmakuBoxSplitterAssets.FlameBig(0);
        var size = tex?.GetSize() ?? new Vector2(75f, 18f);
        var node = new TextureRect
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = tex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            Size = size,
            PivotOffset = FlameBigPivot(size),
            RotationDegrees = left ? 90f : -90f,
            Modulate = new Color(0.55f, 0.55f, 0.55f, 1f),
            ZIndex = 3,
        };
        DanmakuBoxSplitterAssets.ApplyNearest(node);
        return node;
    }

    private TextureRect CreateEdge(string name)
    {
        var tex = DanmakuBoxSplitterAssets.FlameEdge(0);
        var size = tex?.GetSize() ?? new Vector2(75f, 4f);
        var node = new TextureRect
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = tex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            Size = size,
            PivotOffset = size * 0.5f,
            RotationDegrees = 90f,
            Modulate = new Color(0.55f, 0.55f, 0.55f, 1f),
            ZIndex = 3,
        };
        DanmakuBoxSplitterAssets.ApplyNearest(node);
        return node;
    }

    private void LayoutHalves()
    {
        if (_leftHalf == null || _rightHalf == null || !GodotObject.IsInstanceValid(_leftHalf))
            return;

        var interior = _arena.Interior;
        var seamInArena = interior.Position.X + _seamX;
        var outer = _arena.Node.Size;
        _leftHalf.Position = new Vector2(-_distance, 0f);
        _leftHalf.Size = new Vector2(seamInArena, outer.Y);
        ResizeCHalf(_leftHalf, openRight: true);
        _rightHalf.Position = new Vector2(seamInArena + _distance, 0f);
        _rightHalf.Size = new Vector2(Mathf.Max(1f, outer.X - seamInArena), outer.Y);
        ResizeCHalf(_rightHalf, openRight: false);

        var flameScale = new Vector2(Mathf.Max(2f, interior.Size.Y / 75f), 2f);
        LayoutFlames(seamInArena - _distance, seamInArena + _distance, outer.Y * 0.5f,
            flameScale, _distance > 0.5f ? 1f : 0f);

        if (_zeroSeam != null && GodotObject.IsInstanceValid(_zeroSeam))
        {
            _zeroSeam.Visible = _distance < 0.5f;
            _zeroSeam.Position = new Vector2(seamInArena - 1f, 0f);
            _zeroSeam.Size = new Vector2(2f, outer.Y);
        }
    }

    private void LayoutFlames(float leftX, float rightX, float y, Vector2 scale, float alpha)
    {
        PlaceFlame(_flameLeft, leftX - 1f);
        PlaceFlame(_flameRight, rightX + 1f);
        PlaceFlame(_edgeLeft, leftX);
        PlaceFlame(_edgeRight, rightX);

        void PlaceFlame(TextureRect? flame, float x)
        {
            if (flame == null)
                return;

            flame.Visible = alpha > 0f;
            flame.Modulate = flame.Modulate with { A = alpha };
            flame.Scale = scale;
            PlaceCentered(flame, new Vector2(x, y));
        }
    }

    private static void ResizeCHalf(Control half, bool openRight)
    {
        var bw = DanmakuArena.FrameBorderWidth;
        var size = half.Size;
        if (half.GetNodeOrNull<ColorRect>("Fill") is { } fill)
        {
            fill.Position = new Vector2(openRight ? bw : 0f, bw);
            fill.Size = new Vector2(Mathf.Max(1f, size.X - bw), Mathf.Max(1f, size.Y - bw * 2f));
        }

        if (half.GetNodeOrNull<ColorRect>("Top") is { } top)
        {
            top.Position = Vector2.Zero;
            top.Size = new Vector2(size.X, bw);
        }

        if (half.GetNodeOrNull<ColorRect>("Bottom") is { } bottom)
        {
            bottom.Position = new Vector2(0f, size.Y - bw);
            bottom.Size = new Vector2(size.X, bw);
        }

        if (half.GetNodeOrNull<ColorRect>("Outer") is { } outer)
        {
            outer.Position = openRight ? Vector2.Zero : new Vector2(size.X - bw, 0f);
            outer.Size = new Vector2(bw, size.Y);
        }
    }

    private void TickFlames(float dt)
    {
        if (_flameLeft == null)
            return;

        _flameElapsed += dt;
        var big = Mathf.FloorToInt(_flameElapsed * 15f) % DanmakuBoxSplitterAssets.FlameBigFrames;
        var edge = Mathf.FloorToInt(_flameElapsed * 15f) % DanmakuBoxSplitterAssets.FlameEdgeFrames;
        SetFlameFrame(_flameLeft, DanmakuBoxSplitterAssets.FlameBig(big));
        SetFlameFrame(_flameRight, DanmakuBoxSplitterAssets.FlameBig(big));
        SetFlameFrame(_edgeLeft, DanmakuBoxSplitterAssets.FlameEdge(edge));
        SetFlameFrame(_edgeRight, DanmakuBoxSplitterAssets.FlameEdge(edge));
    }

    private static void SetFlameFrame(TextureRect? node, Texture2D? tex)
    {
        if (node == null || !GodotObject.IsInstanceValid(node) || tex == null)
            return;

        node.Texture = tex;
        node.Size = tex.GetSize();
        var isBig = node.Name == "FlameLeft" || node.Name == "FlameRight";
        node.PivotOffset = isBig ? FlameBigPivot(node.Size) : node.Size * 0.5f;
    }

    /// <summary>
    /// <c>flame_big</c> 底部是实心黑座，应对齐半框内沿；枢轴放底边中点，旋转后黑座贴缝、火苗伸进开口。
    /// </summary>
    private static Vector2 FlameBigPivot(Vector2 size) => new(size.X * 0.5f, size.Y);

    private void LockHearts()
    {
        _hearts.Clear();
        foreach (var soul in _arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node) || !soul.ParticipatesInDanmaku)
                continue;

            var sign = soul.GetHitbox().GetCenter().X < _seamX ? -1f : 1f;
            _hearts.Add((soul, sign));
        }
    }

    private void ApplySoulCarry(float ddist)
    {
        foreach (var (soul, sign) in _hearts)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            soul.ConfigurePlayableBounds(HalfBounds(sign));
            if (ddist != 0f)
                soul.TranslateBy(new Vector2(ddist * sign * HeartCarry, 0f));
        }
    }

    private Rect2 HalfBounds(float sign)
    {
        var interior = _arena.Interior.Size;
        if (sign < 0f)
            return new Rect2(-_distance, 0f, _seamX, interior.Y);

        return new Rect2(_seamX + _distance, 0f, interior.X - _seamX, interior.Y);
    }

    private void RestoreSouls()
    {
        var bounds = new Rect2(Vector2.Zero, _arena.Interior.Size);
        foreach (var soul in _arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            soul.ConfigurePlayableBounds(bounds);
        }

        _hearts.Clear();
    }

    private void FreeHalves()
    {
        if (_halvesRoot != null && GodotObject.IsInstanceValid(_halvesRoot))
            _halvesRoot.QueueFree();
        if (_packedCutFlames != null && GodotObject.IsInstanceValid(_packedCutFlames))
            _packedCutFlames.QueueFree();

        _halvesRoot = null;
        _packedCutFlames = null;
        _leftHalf = null;
        _rightHalf = null;
        _flameLeft = null;
        _flameRight = null;
        _edgeLeft = null;
        _edgeRight = null;
        _zeroSeam = null;
        _distance = 0f;
    }

    private void EnsureAddMaterial() =>
        _addMaterial ??= new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };

    private static void PlaceCentered(Control node, Vector2 center) =>
        node.Position = center - node.PivotOffset;

    private sealed class Debris
    {
        internal Debris(TextureRect node, Vector2 velocity, float life)
        {
            Node = node;
            Velocity = velocity;
            Life = life;
        }

        internal TextureRect Node { get; }

        internal Vector2 Velocity;

        internal float Life;

        internal float Elapsed;
    }
}
