using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=38</c> 致命射击：残影停在右缘上点或下点，2 发小弹可取消。
/// Big Shot 按 2 点伤害计，一发即可取消。未取消则 <c>marker</c> 画突进线，0.6 秒后沿斜线向左突，留斩痕。
/// 每回合 3 次。<c>d≥1</c> 每次是二连突，第二段指向突进开始时的灵魂位置。
/// </summary>
internal static class DanmakuRubyAssassinPattern
{
    internal const int PatternId = 38;

    private const int Lunges = 3;

    private const int CancelHp = 2;

    private const float PoseSeconds = 0.5f;

    private const float TelegraphSeconds = 0.6f;

    private const float SecondTelegraphSeconds = 0.35f;

    private const float DashSpeed = 460f;

    private const float GapSeconds = 0.22f;

    private const float AimJitter = 26f;

    private static readonly Vector2 GhostSize = new(36f, 36f);

    private static readonly Vector2 DashSize = new(42f, 16f);

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "assassin", session => RunAsync(session, damagePerBullet, hard: false));

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "assassin", session => RunAsync(session, damagePerBullet, hard: true));

    private static async Task RunAsync(DanmakuRubySession session, int damage, bool hard)
    {
        for (var i = 0; i < Lunges; i++)
        {
            if (!session.Active)
                return;

            var fromUpper = i % 2 == 0;
            var origin = fromUpper
                ? DanmakuRubyLanes.RightUpper(session.Bounds)
                : DanmakuRubyLanes.RightLower(session.Bounds);

            if (!await PoseAsync(session, origin))
            {
                if (!await session.WaitAsync(session.ScaleInterval(GapSeconds)))
                    return;
                continue;
            }

            var aim = AimPoint(session, origin);
            if (!await DashAsync(session, origin, aim, damage, session.ScaleInterval(TelegraphSeconds)))
                return;

            if (hard)
            {
                var secondFrom = aim;
                var secondAim = AimPoint(session, secondFrom);
                if (!await DashAsync(session, secondFrom, secondAim, damage, SecondTelegraphSeconds))
                    return;
            }

            if (i + 1 < Lunges && !await session.WaitAsync(session.ScaleInterval(GapSeconds)))
                return;
        }
    }

    private static async Task<bool> PoseAsync(DanmakuRubySession session, Vector2 origin)
    {
        var ghost = session.Sprite(
            DanmakuRubyArt.Quickslash(0),
            GhostSize,
            new Color(1f, 0.45f, 0.5f, 0.8f),
            "Afterimage");
        ghost.Place(origin);
        var visual = new Control
        {
            Name = "AfterimageHit",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = GhostSize,
        };
        var target = session.Target(visual, origin, GhostSize, CancelHp);
        target.SmallDamage = 1;
        target.BigDamage = CancelHp;

        var elapsed = 0f;
        var pose = session.ScaleInterval(PoseSeconds);
        while (elapsed < pose && session.Active)
        {
            var dt = await session.NextFrameAsync();
            if (dt == null)
                return false;

            elapsed += dt.Value;
            var pulse = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(elapsed * 16f));
            ghost.SetModulate(new Color(1f, 0.4f, 0.48f, pulse));
            session.BeginShotScan();
            session.Offer(target);
            if (!target.Alive)
            {
                session.Burst(origin, new Color(1f, 0.5f, 0.55f), 6);
                session.Pickup(session.RightHalfPoint(), DanmakuBoxPickup.CancelTpPercent);
                ghost.Dispose();
                target.Dispose();
                return false;
            }
        }

        ghost.Dispose();
        target.Dispose();
        return session.Active;
    }

    private static Vector2 AimPoint(DanmakuRubySession session, Vector2 from)
    {
        var soul = session.SoulCenter;
        var delta = soul - from;
        if (delta.LengthSquared() < 4f)
            delta = Vector2.Left;

        var dir = delta.Normalized();
        var side = new Vector2(-dir.Y, dir.X);
        var jitter = (session.Rng.NextFloat() * 2f - 1f) * AimJitter;
        var point = soul + side * jitter;
        point.X = Mathf.Clamp(point.X, session.Bounds.Position.X + 12f, session.Bounds.End.X - 12f);
        point.Y = Mathf.Clamp(point.Y, session.Bounds.Position.Y + 12f, session.Bounds.End.Y - 12f);
        return point;
    }

    private static async Task<bool> DashAsync(
        DanmakuRubySession session,
        Vector2 from,
        Vector2 through,
        int damage,
        float telegraph)
    {
        var dir = through - from;
        if (dir.LengthSquared() < 4f)
            dir = Vector2.Left;
        dir = dir.Normalized();

        var line = session.Sprite(
            DanmakuRubyArt.Marker,
            new Vector2(session.Bounds.Size.Length(), 4f),
            new Color(1f, 0.35f, 0.4f, 0.9f),
            "DashLine");
        PlaceLine(line, from, from + dir * session.Bounds.Size.Length());

        if (!await session.WaitAsync(telegraph))
        {
            line.Dispose();
            return false;
        }

        line.Dispose();
        var bullet = session.SpawnHit(from, DashSize, dir * DashSpeed, damage);
        var slash = session.Sprite(DanmakuRubyArt.Quickslash(0), new Vector2(72f, 16f), Colors.White, "DashSlash");
        var marks = new List<DanmakuRubySprite>();
        var traveled = 0f;
        var nextMark = 0f;
        var frame = 0;
        var limit = session.Bounds.Size.Length() + 80f;

        while (traveled < limit && session.Active && bullet != null)
        {
            var dt = await session.NextFrameAsync();
            if (dt == null)
                break;

            frame++;
            var center = session.BulletCenter(bullet);
            traveled += DashSpeed * dt.Value;
            slash.Place(center, dir.Angle());
            slash.SetTexture(DanmakuRubyArt.Quickslash((frame / 3) % DanmakuBoxSplitterAssets.QuickslashFrames));
            if (traveled >= nextMark)
            {
                nextMark += 34f;
                var mark = session.Sprite(
                    DanmakuRubyArt.SlashMark,
                    new Vector2(28f, 12f),
                    new Color(1f, 0.55f, 0.5f, 0.75f),
                    "DashMark");
                mark.Place(center, dir.Angle());
                marks.Add(mark);
            }

            if (!session.Bounds.Grow(48f).HasPoint(center))
                break;
        }

        session.RemoveBullet(bullet);
        slash.Dispose();
        if (!await session.WaitAsync(0.12f))
            return false;

        foreach (var mark in marks)
            mark.Dispose();

        return session.Active;
    }

    private static void PlaceLine(DanmakuRubySprite line, Vector2 from, Vector2 to)
    {
        var delta = to - from;
        var length = Math.Max(8f, delta.Length());
        var mid = (from + to) * 0.5f;
        line.Node.Size = new Vector2(length, 4f);
        line.Node.PivotOffset = new Vector2(length * 0.5f, 2f);
        line.Node.Position = mid - line.Node.PivotOffset;
        line.Node.Rotation = delta.Angle();
        if (line.Node.GetNodeOrNull("Sprite") is TextureRect sprite)
        {
            sprite.Size = line.Node.Size;
            sprite.StretchMode = TextureRect.StretchModeEnum.Scale;
        }
    }
}
