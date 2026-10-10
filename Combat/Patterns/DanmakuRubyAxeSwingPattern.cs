using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=36</c> 挥舞：上横带弧光从右往左，刃前挂 cubex 盾。
/// 小弹打盾被吸收；Big Shot 碎盾。碎盾在右半边掉 TP。
/// 格挡按剩余盾比例（<see cref="HalveOnAnyShieldBreak"/> 为 false）。
/// 改成 true 则「只要碎过一块，整段格挡减半」，对应设计稿正文而不是待定项。
/// </summary>
internal static class DanmakuRubyAxeSwingPattern
{
    internal const int PatternId = 36;

    internal const bool HalveOnAnyShieldBreak = false;

    private const int ArcCount0 = 3;

    private const int ArcCount1 = 4;

    private const float GapSeconds0 = 0.38f;

    private const float GapSeconds1 = 0.22f;

    private const float Speed0 = 165f;

    private const float Speed1 = 220f;

    private const float SealSeconds = 0.5f;

    private static readonly Vector2 BladeSize = new(128f, 16f);

    private static readonly Vector2 ShieldSize = new(20f, 30f);

    private static float _blockMultiplier = 1f;

    internal static float BlockMultiplier => _blockMultiplier;

    internal static void ResetBlockMultiplier() => _blockMultiplier = 1f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "axe_swing", session => RunAsync(session, damagePerBullet, hard: false));

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "axe_swing", session => RunAsync(session, damagePerBullet, hard: true));

    internal static float ComputeBlockMultiplier(int spawned, int broken)
    {
        if (spawned <= 0)
            return 1f;

        broken = Math.Clamp(broken, 0, spawned);
        if (HalveOnAnyShieldBreak)
            return broken > 0 ? 0.5f : 1f;

        return (spawned - broken) / (float)spawned;
    }

    private static async Task RunAsync(DanmakuRubySession session, int damagePerBullet, bool hard)
    {
        var arcs = hard
            ? session.ScaleCount(ArcCount1, ArcCount0)
            : ArcCount0;
        var shieldsPerArc = hard ? 2 : 1;
        var speed = hard ? Speed1 : Speed0;
        var gap = session.ScaleInterval(hard ? GapSeconds1 : GapSeconds0);
        var band = DanmakuRubyLanes.Top(session.Bounds);
        var spawned = 0;
        var broken = 0;

        for (var i = 0; i < arcs; i++)
        {
            if (!session.Active)
                break;

            var y = DanmakuRubyLanes.SpreadY(band, i % 2, 2, 34f);
            var broke = await RunArcAsync(session, damagePerBullet, y, speed, shieldsPerArc);
            spawned += shieldsPerArc;
            broken += broke;
            _blockMultiplier = ComputeBlockMultiplier(spawned, broken);

            if (i + 1 < arcs && !await session.WaitAsync(gap))
                break;
        }

        _blockMultiplier = ComputeBlockMultiplier(spawned, broken);
    }

    private static async Task<int> RunArcAsync(
        DanmakuRubySession session,
        int damage,
        float y,
        float speed,
        int shieldsPerArc)
    {
        var bounds = session.Bounds;
        var start = new Vector2(bounds.End.X + 24f, y);
        var bullet = session.SpawnHit(start, BladeSize, Vector2.Left * speed, damage);
        var blade = session.Sprite(DanmakuRubyArt.Quickslash(0), BladeSize, new Color(1f, 0.82f, 0.72f), "AxeArc");
        var shields = new DanmakuYellowTarget[shieldsPerArc];
        for (var s = 0; s < shieldsPerArc; s++)
        {
            var visual = BuildShieldVisual();
            var offsetY = shieldsPerArc == 1 ? 0f : (s == 0 ? -9f : 9f);
            var center = start + new Vector2(-78f, offsetY);
            var shield = session.Target(visual, center, ShieldSize, hp: 1);
            shield.AbsorbSmallShots = true;
            shield.BigDamage = 1;
            shields[s] = shield;
        }

        var broken = 0;
        var frame = 0;
        var elapsed = 0f;
        var travel = (start.X - bounds.Position.X + BladeSize.X) / speed + 0.2f;

        while (elapsed < travel && session.Active)
        {
            var dt = await session.NextFrameAsync();
            if (dt == null || bullet == null)
                break;

            elapsed += dt.Value;
            frame++;
            var center = session.BulletCenter(bullet);
            blade.Place(center);
            blade.SetTexture(DanmakuRubyArt.Quickslash((frame / 4) % DanmakuBoxSplitterAssets.QuickslashFrames));

            session.BeginShotScan();
            for (var s = 0; s < shields.Length; s++)
            {
                var shield = shields[s];
                if (!shield.Alive)
                    continue;

                var offsetY = shields.Length == 1 ? 0f : (s == 0 ? -9f : 9f);
                shield.Center = center + new Vector2(-78f, offsetY);
                shield.Place();
                var wasAlive = shield.Alive;
                session.Offer(shield);
                if (wasAlive && !shield.Alive)
                {
                    broken++;
                    shield.Dispose();
                    session.Burst(shield.Center, new Color(0.7f, 0.85f, 1f), 5);
                    session.Pickup(session.RightHalfPoint(), DanmakuBoxPickup.ShieldBreakTpPercent);
                }
            }

            if (center.X < bounds.Position.X - 20f)
                break;
        }

        session.RemoveBullet(bullet);
        blade.Dispose();
        foreach (var shield in shields)
        {
            if (!shield.Disposed)
                shield.Dispose();
        }

        if (session.Active)
            await HoldSealAsync(session, y, damage);

        return broken;
    }

    private static async Task HoldSealAsync(DanmakuRubySession session, float y, int damage)
    {
        var width = session.Bounds.Size.X * 0.72f;
        var size = new Vector2(width, 16f);
        var center = new Vector2(session.Bounds.GetCenter().X, y);
        var bullet = session.SpawnHit(center, size, Vector2.Zero, damage);
        var mark = session.Sprite(DanmakuRubyArt.SlashMark, size, new Color(1f, 0.75f, 0.7f, 0.9f), "SlashSeal");
        mark.Place(center);
        var elapsed = 0f;
        while (elapsed < SealSeconds)
        {
            var dt = await session.NextFrameAsync();
            if (dt == null)
                break;

            elapsed += dt.Value;
            mark.SetModulate(new Color(1f, 0.7f, 0.65f, 1f - elapsed / SealSeconds));
        }

        session.RemoveBullet(bullet);
        mark.Dispose();
    }

    private static Control BuildShieldVisual()
    {
        var texture = DanmakuRubyArt.Shield;
        var root = new Control
        {
            Name = "AxeShield",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = ShieldSize,
            PivotOffset = ShieldSize * 0.5f,
            ZIndex = 3,
        };
        if (texture != null)
        {
            root.AddChildSafely(new TextureRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = ShieldSize,
            });
        }
        else
        {
            root.AddChildSafely(new ColorRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = new Color(0.45f, 0.75f, 1f),
                Size = ShieldSize,
            });
        }

        return root;
    }
}
