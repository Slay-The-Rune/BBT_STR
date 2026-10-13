using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>刺击大墨滴：原色墨点贴图，圆判定，属于本波结算组。</summary>
internal static class DanmakuInkletDropBullet
{
    internal const string TypeId = "inklet_drop";

    internal const float VisualDiameter = 18f;

    internal const float HitDiameter = 12f;

    internal const float GrazePoints = 1.5f;

    internal const float FlightSeconds = 0.45f;

    internal const float SpawnAbovePlayablePx = 12f;

    internal static DanmakuBullet Create(
        Vector2 startCenter,
        Vector2 landingCenter,
        int wave,
        MonsterModel owner,
        DanmakuSettlementGroup group)
    {
        var visual = new Vector2(VisualDiameter, VisualDiameter);
        var hit = new Vector2(HitDiameter, HitDiameter);
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = startCenter - visual * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = visual,
            HitboxSize = hit,
            TexturePath = DanmakuBulletAssets.VantomAtlas,
            GrazePoints = GrazePoints,
            Indestructible = true,
            Damage = Math.Max(0, group.FirstHitDamage),
            SettlementGroup = group,
            InkletDropRuntime = new DanmakuInkletDropRuntime
            {
                Owner = owner,
                Wave = wave,
                Start = startCenter,
                Landing = landingCenter,
            },
        };
    }

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        var runtime = bullet.InkletDropRuntime;
        if (runtime == null)
            return;

        runtime.Elapsed += delta;
        var u = FlightSeconds <= 0f ? 1f : Mathf.Clamp(runtime.Elapsed / FlightSeconds, 0f, 1f);
        var center = runtime.Start.Lerp(runtime.Landing, u * u);
        bullet.Position = center - bullet.VisualSize * 0.5f;
    }

    internal static bool Touches(DanmakuBullet bullet, Rect2 rect)
    {
        var center = bullet.Position + bullet.VisualSize * 0.5f;
        var radius = bullet.HitboxSize.X * 0.5f;
        var closest = new Vector2(
            Mathf.Clamp(center.X, rect.Position.X, rect.End.X),
            Mathf.Clamp(center.Y, rect.Position.Y, rect.End.Y));
        return center.DistanceSquaredTo(closest) <= radius * radius;
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var center = bullet.Position + bullet.VisualSize * 0.5f;
        return new Rect2(center - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = "InkletDrop",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = data.VisualSize,
            PivotOffset = data.VisualSize * 0.5f,
            Position = data.Position,
        };

        var texture = DanmakuVantomInkDotBullet.GetSharedSprite();
        if (texture != null)
        {
            node.AddChild(new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Size = data.VisualSize,
            });
        }

        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data) =>
        node.Position = data.Position;
}

internal sealed class DanmakuInkletDropRuntime
{
    internal required MonsterModel Owner { get; init; }

    internal int Wave { get; init; }

    internal Vector2 Start { get; init; }

    internal Vector2 Landing { get; init; }

    internal float Elapsed { get; set; }
}

/// <summary>花瓣点：空心浅色圆环，无判定、无伤害、不可擦。</summary>
internal static class DanmakuInkletPetalBullet
{
    internal const string TypeId = "inklet_petal";

    internal const float VisualDiameter = 8f;

    internal const float StrokePx = 2f;

    internal const float ExpandSeconds = 0.6f;

    internal const float HoldEndSeconds = 0.8f;

    internal const float RemoveSeconds = 1.15f;

    private static readonly float[] SideOffsets = [-20f, -8f, 8f, 20f];

    private static ImageTexture? _ringTexture;

    internal static IEnumerable<DanmakuBullet> CreateFlower(
        Vector2 origin,
        float radius,
        float axis0Degrees,
        MonsterModel owner)
    {
        for (var petal = 0; petal < 3; petal++)
        {
            var axis = axis0Degrees + petal * 120f;
            foreach (var offset in SideOffsets)
            {
                var theta = axis + offset;
                yield return Create(origin, theta, RoseRadius(theta, axis0Degrees, radius), owner);
            }
        }
    }

    /// <summary>
    /// 三瓣玫瑰，一瓣对准 <paramref name="axis0Degrees"/>（0° = +x，顺时针为正）。
    /// 采样点都落在正瓣内，<c>|cos|</c> 与 <c>max(0, cos)</c> 在这些角度上一样。
    /// </summary>
    internal static float RoseRadius(float thetaDegrees, float axis0Degrees, float radius)
    {
        var phi = Mathf.DegToRad(thetaDegrees - axis0Degrees);
        return Math.Max(0f, radius) * Mathf.Abs(Mathf.Cos(3f * phi));
    }

    internal static bool TickLifetime(DanmakuBullet bullet, float delta)
    {
        var runtime = bullet.InkletPetalRuntime;
        if (runtime == null)
            return true;

        runtime.Elapsed += delta;
        if (runtime.Elapsed >= RemoveSeconds)
            return true;

        var radius = AnimatedRadius(runtime);
        var alpha = AnimatedAlpha(runtime);
        runtime.Alpha = alpha;
        var center = runtime.Origin + Vector2.FromAngle(Mathf.DegToRad(runtime.ThetaDegrees)) * radius;
        bullet.Position = center - bullet.VisualSize * 0.5f;
        return false;
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var center = bullet.Position + bullet.VisualSize * 0.5f;
        return new Rect2(center, Vector2.Zero);
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = "InkletPetal",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = data.VisualSize,
            Position = data.Position,
            Modulate = Colors.White,
        };

        node.AddChild(new TextureRect
        {
            Name = "Ring",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = GetRingTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            Size = data.VisualSize,
        });
        SyncVisual(node, data);
        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        node.Position = data.Position;
        var alpha = data.InkletPetalRuntime?.Alpha ?? 1f;
        node.Modulate = Colors.White with { A = alpha };
    }

    private static DanmakuBullet Create(Vector2 origin, float thetaDegrees, float targetRadius, MonsterModel owner)
    {
        var visual = new Vector2(VisualDiameter, VisualDiameter);
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = origin - visual * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = visual,
            HitboxSize = Vector2.Zero,
            TexturePath = string.Empty,
            GrazePoints = 0f,
            Indestructible = true,
            Damage = 0,
            InkletPetalRuntime = new DanmakuInkletPetalRuntime
            {
                Owner = owner,
                Origin = origin,
                ThetaDegrees = thetaDegrees,
                TargetRadius = targetRadius,
                Alpha = 1f,
            },
        };
    }

    private static float AnimatedRadius(DanmakuInkletPetalRuntime runtime)
    {
        var tau = runtime.Elapsed;
        var target = runtime.TargetRadius;
        if (tau < ExpandSeconds)
        {
            var u = ExpandSeconds <= 0f ? 1f : tau / ExpandSeconds;
            return target * EaseOutQuad(Mathf.Clamp(u, 0f, 1f));
        }

        if (tau < HoldEndSeconds)
            return target;

        var retract = RemoveSeconds - HoldEndSeconds;
        var retractU = retract <= 0f ? 1f : (tau - HoldEndSeconds) / retract;
        return target * (1f - EaseInQuad(Mathf.Clamp(retractU, 0f, 1f)));
    }

    private static float AnimatedAlpha(DanmakuInkletPetalRuntime runtime)
    {
        if (runtime.Elapsed < HoldEndSeconds)
            return 1f;

        var retract = RemoveSeconds - HoldEndSeconds;
        if (retract <= 0f)
            return 0f;

        var u = Mathf.Clamp((runtime.Elapsed - HoldEndSeconds) / retract, 0f, 1f);
        return 1f - u;
    }

    private static float EaseOutQuad(float u) => 1f - (1f - u) * (1f - u);

    private static float EaseInQuad(float u) => u * u;

    private static ImageTexture GetRingTexture()
    {
        if (_ringTexture != null && GodotObject.IsInstanceValid(_ringTexture))
            return _ringTexture;

        const int n = 64;
        var image = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        var center = n * 0.5f;
        var outer = n * 0.5f;
        var stroke = StrokePx / VisualDiameter * n;
        var inner = Math.Max(0f, outer - stroke);
        var color = DanmakuInkletConstants.PetalColor;
        for (var y = 0; y < n; y++)
        {
            for (var x = 0; x < n; x++)
            {
                var d = new Vector2(x + 0.5f, y + 0.5f).DistanceTo(new Vector2(center, center));
                var a = d <= outer && d >= inner ? color.A : 0f;
                image.SetPixel(x, y, new Color(color.R, color.G, color.B, a));
            }
        }

        _ringTexture = ImageTexture.CreateFromImage(image);
        return _ringTexture;
    }
}

internal sealed class DanmakuInkletPetalRuntime
{
    internal required MonsterModel Owner { get; init; }

    internal Vector2 Origin { get; init; }

    internal float ThetaDegrees { get; init; }

    internal float TargetRadius { get; init; }

    internal float Elapsed { get; set; }

    internal float Alpha { get; set; }
}
