using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=37</c> 大力挥舞：上横带里 <c>marker_gradient</c> 横行预警，巨斧沿该行从右劈入，斩痕短暂封路。
/// 「下落中的斧头」按斧头沿预警行飞行的那一段处理（这一招是横斩，不是竖直下坠）。
/// Big Shot 命中会把斧头向右击退并取消这一斩（不再留斩痕）。小弹穿过斧头。
/// <c>d≥1</c> 预警更短，两行同时劈。
/// </summary>
internal static class DanmakuRubyAxeBigSwingPattern
{
    internal const int PatternId = 37;

    private const float WarnSeconds0 = 0.72f;

    private const float WarnSeconds1 = 0.4f;

    private const float Speed0 = 280f;

    private const float Speed1 = 360f;

    private const float SealSeconds = 0.48f;

    private const float KnockSeconds = 0.28f;

    private static readonly Vector2 AxeSize = new(96f, 22f);

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "axe_big", session => RunAsync(session, damagePerBullet, hard: false));

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "axe_big", session => RunAsync(session, damagePerBullet, hard: true));

    private static async Task RunAsync(DanmakuRubySession session, int damage, bool hard)
    {
        var band = DanmakuRubyLanes.Top(session.Bounds);
        var rows = hard ? 2 : 1;
        var warn = session.ScaleInterval(hard ? WarnSeconds1 : WarnSeconds0);
        var speed = hard ? Speed1 : Speed0;
        var ys = new float[rows];
        for (var i = 0; i < rows; i++)
            ys[i] = DanmakuRubyLanes.SpreadY(band, i, rows, 28f);

        if (!await WarnAsync(session, ys, warn))
            return;

        await SwingRowsAsync(session, damage, ys, speed);
    }

    private static async Task<bool> WarnAsync(DanmakuRubySession session, float[] ys, float seconds)
    {
        var bars = new DanmakuRubySprite[ys.Length];
        var width = session.Bounds.Size.X * 0.94f;
        var size = new Vector2(width, 14f);
        for (var i = 0; i < ys.Length; i++)
        {
            bars[i] = session.Sprite(
                DanmakuRubyArt.MarkerGradient,
                size,
                new Color(1f, 0.25f, 0.2f, 0.85f),
                "BigSwingWarn");
            bars[i].Place(new Vector2(session.Bounds.GetCenter().X, ys[i]));
        }

        var elapsed = 0f;
        while (elapsed < seconds)
        {
            var dt = await session.NextFrameAsync();
            if (dt == null)
                return false;

            elapsed += dt.Value;
            var alpha = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(elapsed * 18f));
            foreach (var bar in bars)
                bar.SetModulate(new Color(1f, 0.35f, 0.25f, alpha));
        }

        foreach (var bar in bars)
            bar.Dispose();

        return session.Active;
    }

    private static async Task SwingRowsAsync(DanmakuRubySession session, int damage, float[] ys, float speed)
    {
        var bounds = session.Bounds;
        var rows = new Row[ys.Length];
        for (var i = 0; i < ys.Length; i++)
            rows[i] = Row.Spawn(session, ys[i], speed, damage);

        var elapsed = 0f;
        var travel = (bounds.Size.X + AxeSize.X + 40f) / speed + 0.15f;
        var frame = 0;
        while (session.Active && AnySwinging(rows) && (elapsed < travel || AnyKnockback(rows)))
        {
            var dt = await session.NextFrameAsync();
            if (dt == null)
                break;

            elapsed += dt.Value;
            frame++;
            session.BeginShotScan();
            foreach (var row in rows)
                row.Tick(session, frame, dt.Value);
        }

        foreach (var row in rows)
            row.Finish(session);

        foreach (var row in rows)
        {
            if (!row.Cancelled && session.Active)
                await SealAsync(session, row.Y, damage);
        }
    }

    private static bool AnySwinging(Row[] rows)
    {
        foreach (var row in rows)
        {
            if (!row.Done)
                return true;
        }

        return false;
    }

    private static bool AnyKnockback(Row[] rows)
    {
        foreach (var row in rows)
        {
            if (row.Cancelled && !row.Done)
                return true;
        }

        return false;
    }

    private sealed class Row
    {
        internal float Y { get; private set; }

        internal bool Cancelled { get; private set; }

        internal bool Done { get; private set; }

        private DanmakuBullet? _bullet;

        private DanmakuRubySprite? _axe;

        private DanmakuYellowTarget? _target;

        private float _speed;

        private float _knock;

        internal static Row Spawn(DanmakuRubySession session, float y, float speed, int damage)
        {
            var start = new Vector2(session.Bounds.End.X + 30f, y);
            var visual = new Control
            {
                Name = "BigAxeTarget",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Size = AxeSize,
                ZIndex = 3,
            };
            var target = session.Target(visual, start, AxeSize, hp: 1);
            target.IgnoreSmallShots = true;
            target.BigDamage = 1;
            return new Row
            {
                Y = y,
                _speed = speed,
                _bullet = session.SpawnHit(start, AxeSize, Vector2.Left * speed, damage),
                _axe = session.Sprite(DanmakuRubyArt.Quickslash(1), AxeSize, new Color(1f, 0.55f, 0.4f), "BigAxe"),
                _target = target,
            };
        }

        internal void Tick(DanmakuRubySession session, int frame, float dt)
        {
            if (Done || _bullet == null || _axe == null)
            {
                Done = true;
                return;
            }

            var center = session.BulletCenter(_bullet);
            _axe.Place(center);
            _axe.SetTexture(DanmakuRubyArt.Quickslash((frame / 3) % DanmakuBoxSplitterAssets.QuickslashFrames));

            if (Cancelled)
            {
                _knock += dt;
                var alpha = 1f - Mathf.Clamp(_knock / KnockSeconds, 0f, 1f);
                _axe.SetModulate(new Color(1f, 1f, 1f, alpha));
                if (_knock >= KnockSeconds)
                    Done = true;
                return;
            }

            if (_target == null)
            {
                Done = true;
                return;
            }

            _target.Center = center;
            _target.Place();
            session.Offer(_target);
            if (!_target.Alive && _target.BrokenByBigShot)
            {
                Cancelled = true;
                _bullet.Damage = 0;
                _bullet.Velocity = Vector2.Right * (_speed + 140f);
                _target.Dispose();
                _target = null;
                return;
            }

            if (center.X < session.Bounds.Position.X - 16f)
                Done = true;
        }

        internal void Finish(DanmakuRubySession session)
        {
            session.RemoveBullet(_bullet);
            _axe?.Dispose();
            _target?.Dispose();
        }
    }

    private static async Task SealAsync(DanmakuRubySession session, float y, int damage)
    {
        var width = session.Bounds.Size.X * 0.8f;
        var size = new Vector2(width, 16f);
        var center = new Vector2(session.Bounds.GetCenter().X, y);
        var bullet = session.SpawnHit(center, size, Vector2.Zero, damage);
        var mark = session.Sprite(DanmakuRubyArt.SlashMark, size, new Color(1f, 0.45f, 0.35f, 0.95f), "BigSlashSeal");
        mark.Place(center);
        var elapsed = 0f;
        while (elapsed < SealSeconds)
        {
            var dt = await session.NextFrameAsync();
            if (dt == null)
                break;

            elapsed += dt.Value;
        }

        session.RemoveBullet(bullet);
        mark.Dispose();
    }
}
