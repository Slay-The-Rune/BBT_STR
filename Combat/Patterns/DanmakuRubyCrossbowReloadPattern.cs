using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=40</c> 装填：右缘慢速排箭，当作靶子。打掉立刻给 TP，并在右半边留拾取点；
/// 自己掉下去的箭只留拾取点。低危险，用来攒 Big Shot。不造成伤害。
/// <c>d≥1</c> 箭更多、掉落更频繁。密度会减少箭数并拉长间隔，但不少于 4 支。
/// </summary>
internal static class DanmakuRubyCrossbowReloadPattern
{
    internal const int PatternId = 40;

    private const int Arrows0 = 6;

    private const int Arrows1 = 9;

    private const int MinArrows = 4;

    private const float Speed = 46f;

    private const float GapSeconds = 0.32f;

    private const float DropChance0 = 0.4f;

    private const float DropChance1 = 0.7f;

    private const float MaxSeconds = 7.5f;

    private static readonly Vector2 ArrowSize = new(28f, 10f);

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "reload", session => RunAsync(session, hard: false));

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "reload", session => RunAsync(session, hard: true));

    private static async Task RunAsync(DanmakuRubySession session, bool hard)
    {
        var count = session.ScaleCount(hard ? Arrows1 : Arrows0, MinArrows);
        var dropChance = hard ? DropChance1 : DropChance0;
        var gap = session.ScaleInterval(GapSeconds);
        var arrows = new List<Arrow>();
        var spawned = 0;
        var nextSpawn = 0.15f;
        var elapsed = 0f;

        while (elapsed < MaxSeconds && session.Active)
        {
            var dt = await session.NextFrameAsync();
            if (dt == null)
                return;

            elapsed += dt.Value;
            if (spawned < count && elapsed >= nextSpawn)
            {
                arrows.Add(Arrow.Spawn(session, dropChance));
                spawned++;
                nextSpawn += gap;
            }

            session.BeginShotScan();
            var alive = false;
            foreach (var arrow in arrows)
            {
                arrow.Tick(session, dt.Value);
                if (!arrow.Finished)
                    alive = true;
            }

            if (spawned >= count && !alive)
                break;
        }

        foreach (var arrow in arrows)
            arrow.Finish(session);
    }

    private sealed class Arrow
    {
        private DanmakuRubySprite? _sprite;

        private DanmakuYellowTarget? _target;

        private Vector2 _center;

        private bool _dropping;

        private bool _finished;

        private bool _rewarded;

        private float _age;

        internal bool Finished => _finished;

        internal static Arrow Spawn(DanmakuRubySession session, float dropChance)
        {
            var band = session.Rng.NextInt(0, 3);
            var y = DanmakuRubyLanes.SpreadY(DanmakuRubyLanes.Third(session.Bounds, band), session.Rng.NextInt(0, 3), 3, 18f);
            var center = new Vector2(session.Bounds.End.X - 18f, y);
            var sprite = DanmakuRubyArt.Arrow(session.Field.Node);
            sprite.Place(center);
            var visual = new Control
            {
                Name = "ArrowHit",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Size = ArrowSize,
            };
            var target = session.Target(visual, center, ArrowSize, hp: 1);
            target.SmallDamage = 1;
            target.BigDamage = 1;
            return new Arrow
            {
                _sprite = session.Own(sprite),
                _target = target,
                _center = center,
                _dropping = session.Rng.NextFloat() < dropChance,
            };
        }

        internal void Tick(DanmakuRubySession session, float dt)
        {
            if (_finished || _sprite == null || _target == null)
            {
                _finished = true;
                return;
            }

            _age += dt;
            var rackX = session.Bounds.GetCenter().X + 24f;
            if (!_dropping)
                _center.X = Mathf.Max(rackX, _center.X - Speed * dt);
            else if (_age > 0.4f)
                _center += new Vector2(-Speed * 0.25f, 80f + _age * 50f) * dt;

            _sprite.Place(_center, _dropping && _age > 0.4f ? 0.7f : 0f);
            _target.Center = _center;
            _target.Place();
            var wasAlive = _target.Alive;
            session.Offer(_target);
            if (wasAlive && !_target.Alive)
            {
                DanmakuTpCardSupport.GainTpPercent(DanmakuBoxPickup.ArrowShotTpPercent);
                var dropAt = _center.X >= session.Bounds.GetCenter().X ? _center : session.RightHalfPoint();
                GrantPickup(session, dropAt);
                Finish(session);
                return;
            }

            if (_dropping && _center.Y > session.Bounds.End.Y - 8f)
            {
                GrantPickup(session, session.RightHalfPoint());
                Finish(session);
            }
        }

        internal void Finish(DanmakuRubySession session)
        {
            if (_finished)
                return;

            _finished = true;
            if (!_rewarded)
                GrantPickup(session, session.RightHalfPoint());

            _sprite?.Dispose();
            _target?.Dispose();
        }

        private void GrantPickup(DanmakuRubySession session, Vector2 at)
        {
            if (_rewarded)
                return;

            _rewarded = true;
            session.Pickup(at, DanmakuBoxPickup.ArrowDropTpPercent);
        }
    }
}
