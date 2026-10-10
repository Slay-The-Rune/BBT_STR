using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=42</c> 追踪：全框一枚 <c>marker</c> 慢追灵魂。累计被套达到阈值就在该处落爪。
/// 脆弱按被套时长占整段的比例在弹末结算，全程躲开则为 0。上限 2 层，和原版一致。
/// 爪击默认再造成 <see cref="ClawDamage"/> 点伤害（原版这一招不造成伤害）；改成 0 即关掉。
/// <c>d≥1</c> 两枚准星，任一枚套住都计入被套时间。
/// </summary>
internal static class DanmakuRubyTrackerTrackPattern
{
    internal const int PatternId = 42;

    internal const int MaxFrail = 2;

    internal const int ClawDamage = 2;

    internal const float MinCoveredFraction = 0.08f;

    private const float DurationSeconds = 6.5f;

    private const float Speed0 = 78f;

    private const float Speed1 = 98f;

    private const float CoverRadius = 22f;

    private const float ClawThresholdSeconds = 1.15f;

    private const float ClawLifeSeconds = 0.32f;

    private static readonly Vector2 ReticleSize = new(26f, 26f);

    private static readonly Vector2 ClawSize = new(40f, 52f);

    private static int _frailStacks;

    internal static int FrailStacks => _frailStacks;

    internal static void ResetFrail() => _frailStacks = 0;

    internal static int StacksFor(float coveredFraction)
    {
        if (coveredFraction < MinCoveredFraction)
            return 0;

        var stacks = Mathf.CeilToInt(coveredFraction * MaxFrail);
        return Math.Clamp(stacks, 1, MaxFrail);
    }

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "track", session => RunAsync(session, hard: false));

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "track", session => RunAsync(session, hard: true));

    private static async Task RunAsync(DanmakuRubySession session, bool hard)
    {
        var count = hard ? 2 : 1;
        var speed = hard ? Speed1 : Speed0;
        var sights = new Sight[count];
        for (var i = 0; i < count; i++)
        {
            var start = i == 0
                ? new Vector2(session.Bounds.End.X - 36f, session.Bounds.Position.Y + 28f)
                : new Vector2(session.Bounds.Position.X + 36f, session.Bounds.End.Y - 28f);
            sights[i] = Sight.Spawn(session, start);
        }

        var elapsed = 0f;
        var covered = 0f;
        while (elapsed < DurationSeconds && session.Active)
        {
            var dt = await session.NextFrameAsync();
            if (dt == null)
                break;

            elapsed += dt.Value;
            var soul = session.SoulCenter;
            var anyCover = false;
            foreach (var sight in sights)
            {
                if (sight.Tick(session, soul, speed, dt.Value))
                    anyCover = true;
            }

            if (anyCover)
                covered += dt.Value;
        }

        foreach (var sight in sights)
            sight.Dispose();

        var fraction = DurationSeconds <= 0.01f ? 0f : covered / DurationSeconds;
        _frailStacks = StacksFor(fraction);
    }

    private sealed class Sight
    {
        private DanmakuRubySprite? _sprite;

        private Vector2 _position;

        private float _locked;

        private Claw? _claw;

        internal static Sight Spawn(DanmakuRubySession session, Vector2 position)
        {
            var sprite = session.Sprite(DanmakuRubyArt.Marker, ReticleSize, Colors.White, "TrackSight");
            sprite.Place(position);
            return new Sight { _sprite = sprite, _position = position };
        }

        internal bool Tick(DanmakuRubySession session, Vector2 soul, float speed, float dt)
        {
            var to = soul - _position;
            var distance = to.Length();
            if (distance > 0.5f)
                _position += to / distance * Math.Min(speed * dt, distance);

            var covered = distance <= CoverRadius;
            _locked = covered ? _locked + dt : Math.Max(0f, _locked - dt * 0.35f);
            _sprite?.Place(_position);
            var heat = Mathf.Clamp(_locked / ClawThresholdSeconds, 0f, 1f);
            _sprite?.SetModulate(new Color(1f, 1f - heat, 1f - heat));

            if (_locked >= ClawThresholdSeconds)
            {
                _locked = 0f;
                _claw?.Dispose(session);
                _claw = Claw.Drop(session, _position);
            }

            if (_claw != null && _claw.Tick(session, dt))
                _claw = null;

            return covered;
        }

        internal void Dispose() => _sprite?.Dispose();
    }

    private sealed class Claw
    {
        private DanmakuBullet? _bullet;

        private DanmakuRubySprite? _sprite;

        private float _age;

        internal static Claw Drop(DanmakuRubySession session, Vector2 at)
        {
            var sprite = session.Sprite(DanmakuRubyArt.MawlerStrike(0), ClawSize, new Color(1f, 0.8f, 0.7f), "TrackClaw");
            sprite.Place(at);
            return new Claw
            {
                _sprite = sprite,
                _bullet = session.SpawnHit(at, new Vector2(28f, 36f), Vector2.Zero, ClawDamage),
            };
        }

        internal bool Tick(DanmakuRubySession session, float dt)
        {
            _age += dt;
            var frame = (int)(_age / ClawLifeSeconds * DanmakuMawlerStrikeBullet.FrameCount);
            _sprite?.SetTexture(DanmakuRubyArt.MawlerStrike(Math.Clamp(frame, 0, DanmakuMawlerStrikeBullet.FrameCount - 1)));
            if (_age < ClawLifeSeconds)
                return false;

            Dispose(session);
            return true;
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
