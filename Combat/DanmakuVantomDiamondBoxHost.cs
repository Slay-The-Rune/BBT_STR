using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 战斗框原地顺时针旋到 45° 菱形，再沿竖直对角线竖切（C 形半框 + 缝焰）。
/// </summary>
internal sealed class DanmakuVantomDiamondBoxHost : IVantomSplitHost
{
    internal const float TargetDegrees = 45f;

    internal const float MaxDistancePx = 70f;

    internal const float HeartCarry = 1f;

    private const float WarningSeconds = 1f;

    private const float SlashAnimSeconds = 4f / 30f;

    private const string FlowShaderCode =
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
        	COLOR = vec4(tint.rgb, mask * m);
        }
        """;

    private readonly DanmakuArena _arena;

    private readonly float _warnAngleDeg;

    private readonly float _spinFlip;

    private readonly float _maxDistance;

    private Control? _spinFrame;

    private Control? _halvesRoot;

    private Control? _leftClip;

    private Control? _rightClip;

    private Control? _leftDiamond;

    private Control? _rightDiamond;

    private TextureRect? _warnLine;

    private Control? _warnClip;

    private TextureRect? _flowLine;

    private ShaderMaterial? _flowMaterial;

    private TextureRect? _slashSprite;

    private TextureRect? _slashUpper;

    private TextureRect? _flameLeft;

    private TextureRect? _flameRight;

    private TextureRect? _edgeLeft;

    private TextureRect? _edgeRight;

    private readonly List<Debris> _debris = [];

    private readonly List<(DanmakuSoul Soul, float Sign)> _hearts = [];

    private CanvasItemMaterial? _addMaterial;

    private float _angleDeg;

    private float _distance;

    private float _warnElapsed = -1f;

    private float _slashElapsed = -1f;

    private float _flameElapsed;

    private bool _horizontal;

    private bool _chromeHidden;

    private bool _disposed;

    internal DanmakuVantomDiamondBoxHost(
        DanmakuArena arena,
        float warnAngleDeg,
        float spinFlip,
        float maxDistancePx = MaxDistancePx)
    {
        _arena = arena;
        _warnAngleDeg = warnAngleDeg;
        _spinFlip = spinFlip >= 0f ? 1f : -1f;
        _maxDistance = Mathf.Max(1f, maxDistancePx);
    }

    internal float AngleDegrees => _angleDeg;

    internal float Distance => _distance;

    public float MaxDistance => _maxDistance;

    internal float Seam => AlongCut(_arena.Interior.Size).X * 0.5f;

    private Vector2 SplitNormal => _horizontal ? Vector2.Down : Vector2.Right;

    private Vector2 AlongCut(Vector2 value) => _horizontal ? new Vector2(value.Y, value.X) : value;

    private float WarnAngleDegrees => _horizontal ? 0f : _warnAngleDeg;

    internal void ShowSquare()
    {
        if (_disposed || _spinFrame != null)
            return;

        HideDefaultChrome();
        _spinFrame = CreateSquareFrame("DiamondSpinFrame", _arena.Node.Size);
        _arena.Node.AddChildSafely(_spinFrame);
        _arena.Node.MoveChild(_spinFrame, 0);
        SetAngle(0f);
    }

    internal void SetAngle(float degrees)
    {
        if (_disposed)
            return;

        _angleDeg = degrees;
        var radians = Mathf.DegToRad(_angleDeg);
        if (_spinFrame != null && GodotObject.IsInstanceValid(_spinFrame))
            _spinFrame.Rotation = radians;
        if (_leftDiamond != null)
            _leftDiamond.Rotation = radians;
        if (_rightDiamond != null)
            _rightDiamond.Rotation = radians;

        ApplySoulPlayable();
        ApplyFieldBounds();
    }

    public void BeginWarning()
    {
        if (_disposed || _warnLine != null)
            return;

        EnsureAddMaterial();
        SpawnWorldWarningLine();
        SpawnInteriorFlow();
        _warnElapsed = 0f;
        ApplyWarningVisual(0f);
    }

    public void Slash()
    {
        HideWarning();
        SpawnQuickslash();
        SpawnDebris();
        _slashElapsed = 0f;
    }

    public void BeginSplit()
    {
        if (_disposed || _halvesRoot != null)
            return;

        HideDefaultChrome();
        BuildHalves();
        if (_spinFrame != null && GodotObject.IsInstanceValid(_spinFrame))
            _spinFrame.Visible = false;
        LockHearts();
        SetDistance(0f);
    }

    public void SetDistance(float distance)
    {
        if (_disposed || _halvesRoot == null)
            return;

        var next = Mathf.Max(0f, distance);
        var ddist = next - _distance;
        _distance = next;
        LayoutHalves();
        ApplySoulCarry(ddist);
    }

    internal void PrepareHorizontalCut()
    {
        if (_halvesRoot != null && GodotObject.IsInstanceValid(_halvesRoot))
            _halvesRoot.Visible = false;
        FreeHalves();
        _hearts.Clear();
        _horizontal = true;
        if (_spinFrame != null && GodotObject.IsInstanceValid(_spinFrame))
            _spinFrame.Visible = true;
        ApplySoulPlayable();
        ApplyFieldBounds();
    }

    public void Tick(float dt)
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
        var handoff = _chromeHidden && _angleDeg > 0.5f;
        if (handoff)
            TransferRotationToArenaNode();

        RestoreDefaultChrome();
        HideWarning();
        FreeSlash();
        FreeDebris();
        RestoreSouls();
        FreeHalves();
        if (_spinFrame != null && GodotObject.IsInstanceValid(_spinFrame))
            _spinFrame.QueueFree();
        _spinFrame = null;
        if (!handoff)
        {
            _angleDeg = 0f;
            ApplyFieldBounds();
        }
    }

    /// <summary>
    /// 把菱形交给战斗框本体再离场：默认绿框在已旋转的 Node 上，离场动画从 45° 接着转、缩。
    /// </summary>
    private void TransferRotationToArenaNode()
    {
        var node = _arena.Node;
        if (!GodotObject.IsInstanceValid(node))
            return;

        node.PivotOffset = node.Size * 0.5f;
        node.Rotation = Mathf.DegToRad(_angleDeg);
    }

    private void ApplySoulPlayable()
    {
        var interior = _arena.Interior.Size;
        var center = interior * 0.5f;
        var half = interior * 0.5f;
        var radians = Mathf.DegToRad(_angleDeg);
        foreach (var soul in _arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node) || !soul.ParticipatesInDanmaku)
                continue;

            var sign = 0f;
            foreach (var (locked, s) in _hearts)
            {
                if (ReferenceEquals(locked, soul))
                {
                    sign = s;
                    break;
                }
            }

            soul.SetRotatedRectPlayable(center + SplitNormal * (sign * _distance), half, radians);
            var seam = Seam + sign * _distance;
            soul.SetSplitAxisLimit(sign > 0f ? seam : null, sign < 0f ? seam : null, _horizontal);
        }
    }

    private void ApplyFieldBounds()
    {
        var interior = _arena.Interior.Size;
        var scale = RotatedAabbScale(Mathf.DegToRad(_angleDeg));
        var extra = interior * (scale - 1f) * 0.5f;
        extra += SplitNormal * _distance;
        _arena.BulletField.ConfigureBounds(new Rect2(-extra, interior + extra * 2f));
    }

    private static float RotatedAabbScale(float clockwiseRadians)
    {
        var c = Mathf.Abs(Mathf.Cos(clockwiseRadians));
        var s = Mathf.Abs(Mathf.Sin(clockwiseRadians));
        return Mathf.Max(1f, c + s);
    }

    private Control CreateSquareFrame(string name, Vector2 size)
    {
        var frame = new Control
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = size,
            PivotOffset = size * 0.5f,
            Position = Vector2.Zero,
            Rotation = Mathf.DegToRad(_angleDeg),
            ZIndex = 0,
        };
        var bw = DanmakuArena.FrameBorderWidth;
        frame.AddChildSafely(new ColorRect
        {
            Name = "Fill",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = DanmakuArena.FrameInteriorFill,
            Position = new Vector2(bw, bw),
            Size = new Vector2(Mathf.Max(1f, size.X - bw * 2f), Mathf.Max(1f, size.Y - bw * 2f)),
        });
        frame.AddChildSafely(CreateBorderRect("Top", 0f, 0f, size.X, bw));
        frame.AddChildSafely(CreateBorderRect("Bottom", 0f, size.Y - bw, size.X, bw));
        frame.AddChildSafely(CreateBorderRect("Left", 0f, 0f, bw, size.Y));
        frame.AddChildSafely(CreateBorderRect("Right", size.X - bw, 0f, bw, size.Y));
        return frame;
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

    private void BuildHalves()
    {
        var node = _arena.Node;
        var outer = AlongCut(node.Size);
        var pad = Mathf.Max(outer.X, outer.Y) * 0.28f;
        var seamInArena = outer.X * 0.5f;
        _halvesRoot = new Control
        {
            Name = "VantomDiamondHalves",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = _horizontal ? new Vector2(node.Size.X, 0f) : Vector2.Zero,
            Rotation = _horizontal ? Mathf.Pi * 0.5f : 0f,
            Size = outer,
            ZIndex = 0,
        };
        node.AddChildSafely(_halvesRoot);
        node.MoveChild(_halvesRoot, 0);

        _leftClip = new Control
        {
            Name = "LeftClip",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = true,
            Position = new Vector2(-pad, -pad),
            Size = new Vector2(seamInArena + pad, outer.Y + pad * 2f),
        };
        _rightClip = new Control
        {
            Name = "RightClip",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = true,
            Position = new Vector2(seamInArena, -pad),
            Size = new Vector2(outer.X - seamInArena + pad, outer.Y + pad * 2f),
        };
        _leftDiamond = CreateSquareFrame("LeftDiamond", outer);
        _rightDiamond = CreateSquareFrame("RightDiamond", outer);
        _leftDiamond.Position = new Vector2(pad, pad);
        _rightDiamond.Position = new Vector2(-seamInArena, pad);
        _leftClip.AddChildSafely(_leftDiamond);
        _rightClip.AddChildSafely(_rightDiamond);
        _halvesRoot.AddChildSafely(_leftClip);
        _halvesRoot.AddChildSafely(_rightClip);

        _flameLeft = CreateFlame("FlameLeft", true);
        _flameRight = CreateFlame("FlameRight", false);
        _edgeLeft = CreateEdge("EdgeLeft");
        _edgeRight = CreateEdge("EdgeRight");
        _halvesRoot.AddChildSafely(_flameLeft);
        _halvesRoot.AddChildSafely(_flameRight);
        _halvesRoot.AddChildSafely(_edgeLeft);
        _halvesRoot.AddChildSafely(_edgeRight);
        LayoutHalves();
    }

    private void LayoutHalves()
    {
        if (_leftClip == null || _rightClip == null)
            return;

        var outer = AlongCut(_arena.Node.Size);
        var pad = Mathf.Max(outer.X, outer.Y) * 0.28f;
        var seamInArena = outer.X * 0.5f;
        _leftClip.Position = new Vector2(-pad - _distance, -pad);
        _rightClip.Position = new Vector2(seamInArena + _distance, -pad);

        var showFlames = _distance > 0.5f;
        var cy = outer.Y * 0.5f;
        var leftInnerX = seamInArena - _distance;
        var rightInnerX = seamInArena + _distance;
        PlaceFlame(_flameLeft, showFlames, new Vector2(leftInnerX - 1f, cy));
        PlaceFlame(_flameRight, showFlames, new Vector2(rightInnerX + 1f, cy));
        PlaceFlame(_edgeLeft, showFlames, new Vector2(leftInnerX, cy));
        PlaceFlame(_edgeRight, showFlames, new Vector2(rightInnerX, cy));
        ApplySoulPlayable();
        ApplyFieldBounds();
    }

    private void PlaceFlame(TextureRect? node, bool visible, Vector2 center)
    {
        if (node == null)
            return;

        node.Visible = visible;
        node.Scale = FlameScale();
        node.Position = center - node.PivotOffset;
    }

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
            PivotOffset = new Vector2(size.X * 0.5f, size.Y),
            RotationDegrees = left ? 90f : -90f,
            Scale = FlameScale(),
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
            Scale = FlameScale(),
            Modulate = new Color(0.55f, 0.55f, 0.55f, 1f),
            ZIndex = 3,
        };
        DanmakuBoxSplitterAssets.ApplyNearest(node);
        return node;
    }

    private Vector2 FlameScale()
    {
        var raw = 75f;
        var length = AlongCut(_arena.Interior.Size).Y / raw;
        return new Vector2(Mathf.Max(2f, length), 2f);
    }

    private void TickFlames(float dt)
    {
        if (_flameLeft == null)
            return;

        _flameElapsed += dt;
        var big = Mathf.FloorToInt(_flameElapsed * 15f) % DanmakuBoxSplitterAssets.FlameBigFrames;
        var edge = Mathf.FloorToInt(_flameElapsed * 15f) % DanmakuBoxSplitterAssets.FlameEdgeFrames;
        SetFlameFrame(_flameLeft, DanmakuBoxSplitterAssets.FlameBig(big), true);
        SetFlameFrame(_flameRight, DanmakuBoxSplitterAssets.FlameBig(big), true);
        SetFlameFrame(_edgeLeft, DanmakuBoxSplitterAssets.FlameEdge(edge), false);
        SetFlameFrame(_edgeRight, DanmakuBoxSplitterAssets.FlameEdge(edge), false);
    }

    private static void SetFlameFrame(TextureRect? node, Texture2D? tex, bool isBig)
    {
        if (node == null || !GodotObject.IsInstanceValid(node) || tex == null)
            return;

        node.Texture = tex;
        node.Size = tex.GetSize();
        node.PivotOffset = isBig ? new Vector2(node.Size.X * 0.5f, node.Size.Y) : node.Size * 0.5f;
    }

    private void LockHearts()
    {
        _hearts.Clear();
        var seam = Seam;
        foreach (var soul in _arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node) || !soul.ParticipatesInDanmaku)
                continue;

            var sign = soul.GetHitbox().GetCenter().Dot(SplitNormal) < seam ? -1f : 1f;
            _hearts.Add((soul, sign));
        }
    }

    private void ApplySoulCarry(float ddist)
    {
        foreach (var (soul, sign) in _hearts)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            if (ddist != 0f)
                soul.TranslateBy(SplitNormal * (ddist * sign * HeartCarry));
        }

        ApplySoulPlayable();
    }

    private void RestoreSouls()
    {
        var bounds = new Rect2(Vector2.Zero, _arena.Interior.Size);
        foreach (var soul in _arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            soul.ClearRotatedRectPlayable();
            soul.ConfigurePlayableBounds(bounds);
        }

        _hearts.Clear();
    }

    private void FreeHalves()
    {
        if (_halvesRoot != null && GodotObject.IsInstanceValid(_halvesRoot))
            _halvesRoot.QueueFree();

        _halvesRoot = null;
        _leftClip = null;
        _rightClip = null;
        _leftDiamond = null;
        _rightDiamond = null;
        _flameLeft = null;
        _flameRight = null;
        _edgeLeft = null;
        _edgeRight = null;
        _distance = 0f;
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
        var angle = WarnAngleDegrees + spin;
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
            PlaceCentered(_flowLine, _arena.Interior.Size * 0.5f);
            if (_flowMaterial != null)
                _flowMaterial.SetShaderParameter("tint", color with { A = 1f });
        }
    }

    private Vector2 InteriorCenterInArena()
    {
        var interior = _arena.Interior;
        return interior.Position + interior.Size * 0.5f;
    }

    private Vector2 WarningCenterInArena() => InteriorCenterInArena();

    private void SpawnWorldWarningLine()
    {
        var tex = DanmakuBoxSplitterAssets.PxWhite10 ?? DanmakuBoxSplitterAssets.WhitePixel;
        if (tex == null)
            return;

        _warnLine = CreatePixelLine("DiamondWarnLine", tex, 14);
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
            Name = "DiamondWarnClip",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = true,
            Position = Vector2.Zero,
            Size = interior.Size,
            ZIndex = 5,
        };
        interior.AddChildSafely(_warnClip);

        _flowLine = CreatePixelLine("DiamondWarnFlow", tex, 6);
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
        var yScale = WarnAngleDegrees > 0f ? -2f : 2f;
        var xScale = Mathf.Max(1f, AlongCut(_arena.Node.Size).Y / 240f);
        _slashSprite = CreateSlashSprite("DiamondQuickslash", DanmakuBoxSplitterAssets.Quickslash(0), 16, xScale, yScale);
        if (_slashSprite != null)
        {
            _arena.Node.AddChildSafely(_slashSprite);
            PlaceCentered(_slashSprite, origin);
        }

        _slashUpper = CreateSlashSprite("DiamondQuickslashUpper", DanmakuBoxSplitterAssets.QuickslashUpper(0), 8, xScale, yScale);
        if (_slashUpper != null)
        {
            _arena.Interior.AddChildSafely(_slashUpper);
            PlaceCentered(_slashUpper, _arena.Interior.Size * 0.5f);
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
            RotationDegrees = WarnAngleDegrees,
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
            _arena.Interior.Size * 0.5f);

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

    private void SpawnDebris()
    {
        var mark = DanmakuBoxSplitterAssets.SlashMark;
        if (mark == null)
            return;

        var origin = WarningCenterInArena();
        var angle = WarnAngleDegrees;
        var dir = Vector2.FromAngle(Mathf.DegToRad(angle));
        for (var i = 0; i < 16; i++)
        {
            var speed = (float)GD.RandRange(180.0, 380.0);
            var spread = (20f - speed / 30f) * ((i % 2 == 0) ? 1f : -1f) * (float)GD.RandRange(0.4, 1.0);
            var travel = angle + spread + ((i % 2 == 0) ? 180f : 0f);
            var offset = dir * 48f * ((i % 2 == 0) ? 1f : -1f);
            var size = mark.GetSize();
            var node = new TextureRect
            {
                Name = "DiamondSlashDebris",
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
