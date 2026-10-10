using Godot;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=43</c> 放狗：下横带猎犬分批从右向左跑，每只 1 血 1 伤。
/// 只数不跟密度缩（否则 1×8 的意图会失真）；密度只拉长波次间隔。
/// <c>d=0</c> 为 8 只，致命敌人为 9 只。<c>d≥1</c> 为 10 只，会跳，另有 1～2 只从左侧追来且不能被射中。
/// 左侧来袭走 <see cref="DanmakuRubyRaiderCount"/> 的同时上限。
/// 猎犬贴图是小啃兽斩击帧换色，没有专属图。
/// </summary>
internal static class DanmakuRubyTrackerHoundsPattern
{
    internal const int PatternId = 43;

    private const float Speed = 220f;

    private const float LeftSpeed = 170f;

    private const float WaveGapSeconds = 0.72f;

    private const float JumpAmplitude = 20f;

    private const float JumpHz = 1.7f;

    private static readonly Vector2 HoundSize = new(44f, 20f);

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "hounds", session => RunAsync(session, damagePerBullet, hard: false));

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "hounds", session => RunAsync(session, damagePerBullet, hard: true));

    internal static int HoundCount(bool hard) =>
        hard
            ? 10
            : AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 9, 8);

    private static async Task RunAsync(DanmakuRubySession session, int damage, bool hard)
    {
        var count = HoundCount(hard);
        var band = DanmakuRubyLanes.Bottom(session.Bounds);
        var gap = session.ScaleInterval(WaveGapSeconds);
        var hounds = new List<Hound>();
        var spawned = 0;
        var nextWave = 0.2f;
        var elapsed = 0f;
        var leftWanted = hard ? session.Rng.NextInt(1, 3) : 0;
        var leftSpawned = 0;

        try
        {
            while (session.Active)
            {
                var dt = await session.NextFrameAsync();
                if (dt == null)
                    break;

                elapsed += dt.Value;
                if (spawned < count && elapsed >= nextWave)
                {
                    var batch = Math.Min(2, count - spawned);
                    for (var i = 0; i < batch; i++)
                    {
                        var lane = (spawned + i) % 4;
                        var y = DanmakuRubyLanes.SpreadY(band, lane, 4, 16f);
                        hounds.Add(Hound.FromRight(session, y, damage, hard));
                    }

                    spawned += batch;
                    nextWave += gap;
                }

                if (leftSpawned < leftWanted && elapsed > 0.8f)
                {
                    if (!DanmakuRubyRaiderCount.TryAcquireLeftThreat())
                    {
                        leftSpawned = leftWanted;
                    }
                    else
                    {
                        var y = DanmakuRubyLanes.SpreadY(band, session.Rng.NextInt(0, 4), 4, 16f);
                        hounds.Add(Hound.FromLeft(session, y, damage));
                        leftSpawned++;
                    }
                }

                session.BeginShotScan();
                var alive = false;
                foreach (var hound in hounds)
                {
                    if (hound.Tick(session, dt.Value, elapsed))
                        alive = true;
                }

                if (spawned >= count && leftSpawned >= leftWanted && !alive)
                    break;
            }
        }
        finally
        {
            foreach (var hound in hounds)
                hound.Release(session);
        }
    }

    private sealed class Hound
    {
        private DanmakuBullet? _bullet;

        private DanmakuRubySprite? _sprite;

        private DanmakuYellowTarget? _target;

        private float _baseY;

        private bool _fromLeft;

        private bool _jumps;

        private bool _holdsLeftLease;

        private bool _done;

        internal static Hound FromRight(DanmakuRubySession session, float y, int damage, bool jumps)
        {
            var center = new Vector2(session.Bounds.End.X + 20f, y);
            return Create(session, center, Vector2.Left * Speed, y, damage, fromLeft: false, jumps, lease: false);
        }

        internal static Hound FromLeft(DanmakuRubySession session, float y, int damage)
        {
            var center = new Vector2(session.Bounds.Position.X - 20f, y);
            return Create(session, center, Vector2.Right * LeftSpeed, y, damage, fromLeft: true, jumps: true, lease: true);
        }

        internal bool Tick(DanmakuRubySession session, float dt, float time)
        {
            _ = dt;
            if (_done || _bullet == null || _sprite == null)
            {
                _done = true;
                return false;
            }

            var center = session.BulletCenter(_bullet);
            if (_jumps)
            {
                var y = _baseY + Mathf.Sin(time * JumpHz * Mathf.Tau) * JumpAmplitude;
                var band = DanmakuRubyLanes.Bottom(session.Bounds);
                y = Mathf.Clamp(y, band.Position.Y + 10f, band.End.Y - 10f);
                _bullet.Position = new Vector2(_bullet.Position.X, y - _bullet.HitboxSize.Y * 0.5f);
                center.Y = y;
            }

            _sprite.Place(center);
            if (_target != null)
            {
                _target.Center = center;
                _target.Place();
                session.Offer(_target);
                if (!_target.Alive)
                {
                    session.Burst(center, new Color(0.8f, 0.35f, 0.25f), 4);
                    Finish(session);
                    return false;
                }
            }

            var left = center.X < session.Bounds.Position.X - 36f;
            var right = center.X > session.Bounds.End.X + 36f;
            if ((_fromLeft && right) || (!_fromLeft && left))
            {
                Finish(session);
                return false;
            }

            return true;
        }

        internal void Release(DanmakuRubySession session) => Finish(session);

        private static Hound Create(
            DanmakuRubySession session,
            Vector2 center,
            Vector2 velocity,
            float baseY,
            int damage,
            bool fromLeft,
            bool jumps,
            bool lease)
        {
            var sprite = session.Own(DanmakuRubyArt.Hound(session.Field.Node, fromLeft));
            sprite.Place(center);
            DanmakuYellowTarget? target = null;
            if (!fromLeft)
            {
                var visual = new Control
                {
                    Name = "HoundHit",
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Size = HoundSize,
                };
                target = session.Target(visual, center, HoundSize, hp: 1);
                target.SmallDamage = 1;
                target.BigDamage = 1;
            }

            return new Hound
            {
                _bullet = session.SpawnHit(center, HoundSize, velocity, damage),
                _sprite = sprite,
                _target = target,
                _baseY = baseY,
                _fromLeft = fromLeft,
                _jumps = jumps,
                _holdsLeftLease = lease,
            };
        }

        private void Finish(DanmakuRubySession session)
        {
            if (_done)
                return;

            _done = true;
            session.RemoveBullet(_bullet);
            _sprite?.Dispose();
            _target?.Dispose();
            if (_holdsLeftLease)
            {
                DanmakuRubyRaiderCount.ReleaseLeftThreat();
                _holdsLeftLease = false;
            }
        }
    }
}
