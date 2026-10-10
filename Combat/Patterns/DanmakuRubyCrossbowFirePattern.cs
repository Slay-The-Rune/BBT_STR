using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=41</c> 射击：右缘正中弩身（常亮描边 + 呼吸），框外立绘同步发红。
/// 准心弹簧追灵魂，带过冲和低频漂移。套住灵魂时瞄准值上涨，白→红，满值收成一点，
/// 停 0.25 秒后朝准心当时的位置射箭。1 发 Big Shot 或 3 发小弹打在弩身上会清零瞄准值。
/// 最多 3 发，密度拥挤时降到 2 发。打光或到时结束。
/// </summary>
internal static class DanmakuRubyCrossbowFirePattern
{
    internal const int PatternId = 41;

    private const int BodyHp = 3;

    private const float AimRise0 = 0.48f;

    private const float AimRise1 = 0.74f;

    private const float AimFall = 0.22f;

    private const float CoverRadius = 26f;

    private const float Stiffness = 46f;

    private const float Damping = 3.4f;

    private const float DriftX = 22f;

    private const float DriftY = 16f;

    private const float DriftOmega = 1.2f;

    private const float FullPauseSeconds = 0.25f;

    private const float BoltSpeed = 640f;

    private const float InterruptCooldown0 = 0.85f;

    private const float InterruptCooldown1 = 0.45f;

    private const float MaxSeconds0 = 10.5f;

    private const float MaxSeconds1 = 9.2f;

    private const float RecoilPx = 16f;

    private static readonly Vector2 BodyHit = new(48f, 66f);

    private static readonly Vector2 BoltSize = new(26f, 8f);

    private static readonly Vector2 ReticleSize = new(28f, 28f);

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "fire", session => RunAsync(session, damagePerBullet, hard: false));

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "fire", session => RunAsync(session, damagePerBullet, hard: true));

    private static async Task RunAsync(DanmakuRubySession session, int damage, bool hard)
    {
        var home = Highlight(session.Enemy);
        try
        {
            await RunBodyAsync(session, damage, hard);
        }
        finally
        {
            Restore(home);
        }
    }

    private static async Task RunBodyAsync(DanmakuRubySession session, int damage, bool hard)
    {
        var anchor = DanmakuRubyLanes.RightCenter(session.Bounds);
        var bodySprite = session.Own(DanmakuRubyArt.CrossbowBody(session.Field.Node, out var glow));
        bodySprite.Place(anchor);
        var visual = new Control
        {
            Name = "CrossbowHit",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = BodyHit,
        };
        var body = session.Target(visual, anchor, BodyHit, BodyHp);
        body.SmallDamage = 1;
        body.BigDamage = BodyHp;

        var reticle = session.Sprite(DanmakuRubyArt.Marker, ReticleSize, Colors.White, "Reticle");
        var reticlePos = session.SoulCenter;
        var reticleVel = Vector2.Zero;
        var aim = 0f;
        var cooldown = 0f;
        var pause = 0f;
        var recoil = 0f;
        var fired = 0;
        var elapsed = 0f;
        var maxShots = session.ScaleCount(3, 2);
        var maxSeconds = hard ? MaxSeconds1 : MaxSeconds0;
        var rise = hard ? AimRise1 : AimRise0;
        var interruptCooldown = hard ? InterruptCooldown1 : InterruptCooldown0;
        var bolts = new List<Bolt>();

        while (elapsed < maxSeconds && fired < maxShots && session.Active)
        {
            var dt = await session.NextFrameAsync();
            if (dt == null)
                break;

            elapsed += dt.Value;
            var soul = session.SoulCenter;
            var drift = new Vector2(
                Mathf.Sin(elapsed * DriftOmega) * DriftX,
                Mathf.Cos(elapsed * DriftOmega * 0.8f) * DriftY);
            var desired = soul + drift;
            if (pause <= 0f)
            {
                reticleVel += (desired - reticlePos) * Stiffness * dt.Value;
                reticleVel *= Mathf.Exp(-Damping * dt.Value);
                reticlePos += reticleVel * dt.Value;
            }

            var covered = reticlePos.DistanceTo(soul) <= CoverRadius;
            if (pause > 0f)
            {
                pause -= dt.Value;
                if (pause <= 0f)
                {
                    bolts.Add(Bolt.Fire(session, anchor, reticlePos, damage));
                    fired++;
                    aim = 0f;
                    cooldown = 0.3f;
                }
            }
            else if (cooldown > 0f)
            {
                cooldown -= dt.Value;
            }
            else if (covered)
            {
                aim = Mathf.Min(1f, aim + rise * dt.Value);
                if (aim >= 1f)
                    pause = FullPauseSeconds;
            }
            else
            {
                aim = Mathf.Max(0f, aim - AimFall * dt.Value);
            }

            recoil = Mathf.Max(0f, recoil - dt.Value);
            var recoilOffset = recoil > 0f ? new Vector2(RecoilPx * (recoil / 0.18f), 0f) : Vector2.Zero;
            var bodyCenter = anchor + recoilOffset;
            body.Center = bodyCenter;
            body.Place();
            bodySprite.Place(bodyCenter);
            var breathe = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(elapsed * 7f));
            glow.Modulate = new Color(1f, 0.95f, 0.7f, breathe);
            if (body.FlashRemaining <= 0f)
                bodySprite.SetModulate(Colors.White);

            var snapped = pause > 0f;
            var scale = snapped ? 0.35f : 1f;
            reticle.Node.Scale = Vector2.One * scale;
            reticle.Place(reticlePos);
            reticle.SetModulate(new Color(1f, 1f - aim, 1f - aim, snapped ? 1f : 0.85f));
            PulsePortrait(session.Enemy, elapsed, aim);

            session.BeginShotScan();
            var wasAlive = body.Alive;
            session.Offer(body);
            if (wasAlive && !body.Alive)
            {
                body.Revive();
                aim = 0f;
                pause = 0f;
                cooldown = interruptCooldown;
                recoil = 0.18f;
                reticleVel = new Vector2(
                    (session.Rng.NextFloat() * 2f - 1f) * 360f,
                    (session.Rng.NextFloat() * 2f - 1f) * 280f);
                bodySprite.SetModulate(new Color(1.4f, 1.4f, 1.4f));
            }

            for (var i = bolts.Count - 1; i >= 0; i--)
            {
                if (bolts[i].Tick(session, dt.Value))
                    bolts.RemoveAt(i);
            }
        }

        foreach (var bolt in bolts)
            bolt.Dispose(session);
    }

    private readonly struct PortraitHome
    {
        internal CanvasItem? Visuals { get; init; }

        internal Color Modulate { get; init; }
    }

    private static PortraitHome Highlight(MonsterModel enemy)
    {
        if (NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals is CanvasItem visuals
            && GodotObject.IsInstanceValid(visuals))
        {
            return new PortraitHome { Visuals = visuals, Modulate = visuals.Modulate };
        }

        return default;
    }

    private static void PulsePortrait(MonsterModel enemy, float elapsed, float aim)
    {
        if (NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals is not CanvasItem visuals
            || !GodotObject.IsInstanceValid(visuals))
            return;

        var breathe = 0.65f + 0.35f * (0.5f + 0.5f * Mathf.Sin(elapsed * 7f));
        visuals.Modulate = new Color(1f, 0.45f + 0.2f * (1f - aim), 0.4f, breathe);
    }

    private static void Restore(PortraitHome home)
    {
        if (home.Visuals != null && GodotObject.IsInstanceValid(home.Visuals))
            home.Visuals.Modulate = home.Modulate;
    }

    private sealed class Bolt
    {
        private DanmakuBullet? _bullet;

        private DanmakuRubySprite? _sprite;

        private float _age;

        internal static Bolt Fire(DanmakuRubySession session, Vector2 from, Vector2 at, int damage)
        {
            var dir = at - from;
            if (dir.LengthSquared() < 4f)
                dir = Vector2.Left;
            dir = dir.Normalized();
            var sprite = session.Sprite(null, BoltSize, new Color(0.95f, 0.88f, 0.55f), "Bolt");
            return new Bolt
            {
                _bullet = session.SpawnHit(from, BoltSize, dir * BoltSpeed, damage),
                _sprite = sprite,
            };
        }

        internal bool Tick(DanmakuRubySession session, float dt)
        {
            _age += dt;
            if (_bullet == null || _sprite == null || _age > 2.2f)
            {
                Dispose(session);
                return true;
            }

            var center = session.BulletCenter(_bullet);
            var angle = _bullet.Velocity.LengthSquared() > 1f ? _bullet.Velocity.Angle() : 0f;
            _sprite.Place(center, angle);
            if (!session.Bounds.Grow(70f).HasPoint(center))
            {
                Dispose(session);
                return true;
            }

            return false;
        }

        internal void Dispose(DanmakuRubySession session)
        {
            session.RemoveBullet(_bullet);
            _bullet = null;
            _sprite?.Dispose();
            _sprite = null;
        }
    }
}
