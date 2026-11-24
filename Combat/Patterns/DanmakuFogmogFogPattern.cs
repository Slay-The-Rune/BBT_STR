using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Random;
using static BBT_STR.Combat.Patterns.DanmakuFogmogChargeSequence;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 雾菇 id=28，d=1/2/3：框外浓雾。方向播报复现该组攻击节拍，允许语音重叠，收尾后紧接 lead_in，
/// 再由藏在雾里的雾菇与半透明假身破雾冲盾。绿魂只有四向正方形盾。
/// d=1 的提示附带该方向的绿光；任一浓雾回合受击不少于 4 次后，本场此后的浓雾回合都附带绿光。
/// </summary>
internal static class DanmakuFogmogFogPattern
{
    private const string SummonSfx = "event:/sfx/enemy/enemy_attacks/fogmog/fogmog_summon";
    private const float BodySize = 152f;
    private const float CopyOpacity = 0.45f;
    private const int MaxCopies = 2;
    private const int CueLightHitThreshold = 4;
    private const float RiseSeconds = 1.05f;
    private const float SettleSeconds = 0.35f;
    private const float RecedeSeconds = 0.85f;
    private const float GroupGapSeconds = 0.45f;
    private const float ChallengeGroupGapSeconds = 0.25f;
    private const float ChargeTravelSeconds = 0.15f;
    private const float PushSeconds = 0.045f;
    private const float HoldSeconds = 0.03f;
    private const float RetreatSeconds = 0.3f;
    private const float ImpactStopSeconds = 0.1f;
    // 退场 ease-out 越过雾的羽化带所需时间；之后身体已藏好，可在雾里换位接下一撞。
    private const float HiddenAfterRetreatSeconds = 0.16f;
    private const float ColliderSize = 24f;
    private const float FogPushReach = 120f;
    private const float FogPushStrength = 0.5f;

    private enum Pace { Normal, Fast, Slow, VeryFast }

    /// <summary>一次冲撞。<see cref="Actor"/> 为 0 是真身，其余是假身槽位。</summary>
    private readonly record struct Beat(Direction From, float Start, float Travel, Pace Pace, int Actor);

    private static readonly Pace[][] Difficulty1 =
    [
        [Pace.Normal, Pace.Normal, Pace.Normal],
        [Pace.Fast, Pace.Fast],
        [Pace.Slow, Pace.Slow, Pace.Slow, Pace.Slow],
    ];

    private static readonly Pace[][] Difficulty2 =
    [
        [Pace.VeryFast],
        [Pace.VeryFast],
        [Pace.Fast, Pace.Fast, Pace.Fast],
        [Pace.Slow, Pace.Slow, Pace.Slow, Pace.Slow],
    ];

    // 每轮恰好 11 撞，慢:中:快:极快 = 1:2:4:4；洗牌后分成 4+4+3 三组。
    private static readonly Pace[] Difficulty3Bag =
    [
        Pace.Slow, Pace.Normal, Pace.Normal,
        Pace.Fast, Pace.Fast, Pace.Fast, Pace.Fast,
        Pace.VeryFast, Pace.VeryFast, Pace.VeryFast, Pace.VeryFast,
    ];

    /// <summary>Travel：快速冲到盾面的时间；Spacing：播报和攻击共用的节拍间隔。慢速只拉长间隔。</summary>
    private static (float Travel, float Spacing) Timing(Pace pace) => pace switch
    {
        Pace.Normal => (ChargeTravelSeconds, 0.62f),
        Pace.Fast => (ChargeTravelSeconds, 0.42f),
        Pace.Slow => (ChargeTravelSeconds, 0.98f),
        Pace.VeryFast => (0.10f, 0.3f),
        _ => throw new ArgumentOutOfRangeException(nameof(pace)),
    };

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damage) => RunAsync(enemy, damage, 1);
    internal static Task RunDifficulty2Async(MonsterModel enemy, int damage) => RunAsync(enemy, damage, 2);
    internal static Task RunDifficulty3Async(MonsterModel enemy, int damage) => RunAsync(enemy, damage, 3);

    private static async Task RunAsync(MonsterModel enemy, int damage, int difficulty)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;
        var soul = DanmakuGreenSoulTurn.FindActiveSoul() ?? arena.LocalSoul;
        if (soul?.BoundPlayerNetId is not ulong ownerId)
            return;
        var owner = enemy.CombatState.Players.FirstOrDefault(p => p.NetId == ownerId);
        if (owner == null)
            return;
        using var real = DanmakuFogmogActor.Capture(enemy);
        if (real == null)
        {
            MainFile.Logger.Error("雾菇浓雾回合缺少场上身体，无法播放骨骼演出。");
            return;
        }

        var eye = enemy.CombatState.Enemies.FirstOrDefault(c => c.IsAlive && c.Monster is EyeWithTeeth)?.Monster;
        var fogmog = enemy as Fogmog;
        // 各端用同一种子，方向与假身分配一致；不推进怪物 Rng，免得影响原版意图。
        var seed = unchecked(owner.RunState.Rng.Seed
            + (ulong)owner.RunState.TotalFloor * 7919UL
            + (ulong)enemy.CombatState.RoundNumber * 104729UL
            + (enemy.Creature.CombatId ?? 0u));
        var plan = Plan(difficulty, new Rng(seed, $"bbt_str_fogmog_fog_{difficulty}"), copies: eye != null);
        // 调试覆盖可能借用无伤害的召唤回合；攻击不能因此生成零伤害碰撞弹。
        damage = damage > 0 ? damage : 14;
        var hits = DanmakuFogmogHitSession.Begin(enemy, ownerId, damage, plan.Sum(group => group.Length));
        var run = new FogRun(arena, enemy, soul, real, eye, hits, damage, plan,
            cueLight: difficulty == 1 || (fogmog != null && DanmakuFogmogSchedule.HasFogCueLight(fogmog)),
            groupGap: difficulty == 3 ? ChallengeGroupGapSeconds : GroupGapSeconds);
        await run.ExecuteAsync();
        if (fogmog != null && run.Completed && hits.AcceptedHitCount >= CueLightHitThreshold)
            DanmakuFogmogSchedule.EnableFogCueLight(fogmog);
    }

    private static Pace[][] ChallengeGroups(Rng rng)
    {
        var paces = (Pace[])Difficulty3Bag.Clone();
        for (var i = paces.Length - 1; i > 0; i--)
        {
            var j = rng.NextInt(0, i + 1);
            (paces[i], paces[j]) = (paces[j], paces[i]);
        }
        return paces.Chunk(4).ToArray();
    }

    /// <summary>真身优先，空闲假身接替。d=3 洗牌混速且不连同方向；缺眼睛时延后真身出手，保留 11 撞。</summary>
    private static List<Beat[]> Plan(int difficulty, Rng rng, bool copies)
    {
        var groups = difficulty switch
        {
            1 => Difficulty1,
            2 => Difficulty2,
            3 => ChallengeGroups(rng),
            _ => throw new ArgumentOutOfRangeException(nameof(difficulty)),
        };
        var relentless = difficulty == 3;
        var plan = new List<Beat[]>();
        Direction? previous = null;
        foreach (var group in groups)
        {
            var freeAt = new float[copies ? 1 + MaxCopies : 1];
            var beats = new List<Beat>();
            var start = 0f;
            for (var i = 0; i < group.Length; i++)
            {
                var pace = group[i];
                var (travel, spacing) = Timing(pace);
                if (relentless)
                    travel = Timing(Pace.VeryFast).Travel;
                if (i > 0)
                    start += spacing;
                var from = relentless && previous is { } last
                    ? (Direction)((((int)last / 2 + 1 + rng.NextInt(0, 3)) % 4) * 2)
                    : (Direction)(rng.NextInt(0, 4) * 2);
                var slot = Array.FindIndex(freeAt, t => t <= start + 0.0001f);
                if (slot < 0)
                {
                    if (!relentless)
                        continue;
                    // 不靠删攻击补身体周转；眼睛缺席时也由真身完成整套 11 撞。
                    slot = Array.IndexOf(freeAt, freeAt.Min());
                    start = freeAt[slot];
                }
                var busy = travel + PushSeconds + HoldSeconds + ImpactStopSeconds + HiddenAfterRetreatSeconds + 0.05f;
                freeAt[slot] = start + busy;
                beats.Add(new Beat(from, start, travel, pace, slot));
                previous = from;
            }
            if (beats.Count > 0)
                plan.Add(beats.ToArray());
        }
        return plan;
    }

    private static Vector2 ToVector(Direction direction) =>
        Vector2.Up.Rotated((int)direction * Mathf.Pi / 4f).Round();

    private static string CueFile(Direction direction) => direction switch
    {
        Direction.Up => "up.wav",
        Direction.Down => "down.wav",
        Direction.Left => "left.wav",
        Direction.Right => "right.wav",
        _ => throw new ArgumentOutOfRangeException(nameof(direction)),
    };

    private sealed class FogRun
    {
        private readonly DanmakuArena _arena;
        private readonly DanmakuSoul _soul;
        private readonly DanmakuFogmogActor _real;
        private readonly MonsterModel? _eye;
        private readonly IReadOnlyList<Beat[]> _plan;
        private readonly bool _cueLight;
        private readonly float _groupGap;
        private readonly DanmakuFogmogActor?[] _actors = new DanmakuFogmogActor?[1 + MaxCopies];
        private readonly Attack?[] _owners = new Attack?[1 + MaxCopies];
        private readonly List<DanmakuFogmogActor> _copies = [];
        private DanmakuFogmogVeil? _veil;

        internal readonly MonsterModel Enemy;
        internal readonly DanmakuBulletField Field;
        internal readonly DanmakuFogmogHitSession Hits;
        internal readonly DanmakuFogmogEyeParticipation Participation;
        internal readonly List<DanmakuFogmogHitSession.Contact> EyeContacts = [];
        internal readonly Vector2 Center;
        internal readonly int Damage;
        private readonly Rect2 _bounds;

        internal bool Completed { get; private set; }
        internal DanmakuFogmogVeil Veil => _veil!;

        internal FogRun(DanmakuArena arena, MonsterModel enemy, DanmakuSoul soul, DanmakuFogmogActor real,
            MonsterModel? eye, DanmakuFogmogHitSession hits, int damage, IReadOnlyList<Beat[]> plan, bool cueLight, float groupGap)
        {
            _arena = arena;
            _soul = soul;
            _real = real;
            _eye = eye;
            _plan = plan;
            _cueLight = cueLight;
            _groupGap = groupGap;
            Enemy = enemy;
            Field = arena.BulletField;
            Hits = hits;
            _bounds = arena.BulletCoordinateBounds;
            Center = _bounds.GetCenter();
            Damage = damage;
            Participation = new DanmakuFogmogEyeParticipation(
                () => _eye?.Creature.IsAlive == true,
                () =>
                {
                    // 幻象的来源一死，假身与它们尚未接受的接触一起撤回。
                    foreach (var contact in EyeContacts)
                        contact.Retire();
                    foreach (var copy in _copies)
                        copy.Dispose();
                    _copies.Clear();
                    for (var i = 1; i < _actors.Length; i++)
                        _actors[i] = null;
                });
        }

        internal async Task ExecuteAsync()
        {
            var simulationStarted = false;
            var originalShape = DanmakuGreenSoulGameplay.GuideShape;
            void OnEyeDied(Creature _) => Participation.Withdraw();
            if (_eye != null)
                _eye.Creature.Died += OnEyeDied;
            try
            {
                Field.ConfigureBounds(_bounds);
                // 旁观端只渲染、执行同步动作；本地碰撞权威仅属于独战玩家。
                Field.BeginSimulation(Enemy, _soul.IsBoundToLocalPlayer() ? _soul : null);
                simulationStarted = true;
                DanmakuGreenSoulGameplay.SetGuideShape(DanmakuGreenSoulGuideShape.Square);
                _veil = new DanmakuFogmogVeil(_arena);
                SfxCmd.Play(SummonSfx);
                _veil.Rise(RiseSeconds);
                if (!await StepAsync(RiseSeconds + SettleSeconds))
                    return;

                // 雾已满屏，身体在雾里换位不会被看见。
                PrepareActors();
                foreach (var group in _plan)
                {
                    if (!await AnnounceAsync(group) || !await AttackAsync(group))
                        return;
                    if (!await StepAsync(_groupGap))
                        return;
                }
                Completed = true;

                // 身体先在雾里归位，雾再向下退去。
                ReleaseActors();
                Veil.ClearPushes();
                Veil.Recede(RecedeSeconds);
                await StepAsync(RecedeSeconds, t => Veil.FadeOut(Mathf.SmoothStep(0.55f, 1f, t)));
            }
            catch (Exception error)
            {
                Hits.Abort(error);
                throw;
            }
            finally
            {
                try
                {
                    if (_eye != null)
                        _eye.Creature.Died -= OnEyeDied;
                    foreach (var contact in EyeContacts)
                        contact.Retire();
                    ReleaseActors();
                    _veil?.Dispose();
                    DanmakuGreenSoulGameplay.SetGuideShape(originalShape);
                }
                catch (Exception error)
                {
                    Hits.Abort(error);
                    throw;
                }
                finally
                {
                    // 失败不是成功结算，但不能因此遗留 simulation 租约。
                    await Hits.FinishPatternAsync(() =>
                    {
                        if (simulationStarted && GodotObject.IsInstanceValid(Field.Node))
                            Field.EndSimulation();
                    });
                }
            }
        }

        private void PrepareActors()
        {
            var parking = Center + Vector2.Up * (OuterHalf(Vector2.Up) + 420f);
            _real.SetSize(BodySize, 1f);
            _real.Place(parking);
            _actors[0] = _real;
            var needed = _plan.SelectMany(group => group).Select(beat => beat.Actor).DefaultIfEmpty(0).Max();
            for (var i = 1; i <= needed && Participation.Check(); i++)
            {
                var copy = _real.Clone() ?? throw new InvalidOperationException("雾菇浓雾假身骨架复制失败。");
                _copies.Add(copy);
                copy.SetSize(BodySize, CopyOpacity);
                copy.Place(parking);
                _actors[i] = copy;
            }
        }

        private void ReleaseActors()
        {
            for (var i = 0; i < _owners.Length; i++)
            {
                _owners[i]?.Abandon();
                _owners[i] = null;
            }
            foreach (var copy in _copies)
                copy.Dispose();
            _copies.Clear();
            for (var i = 0; i < _actors.Length; i++)
                _actors[i] = null;
            _real.Dispose();
        }

        private async Task<bool> AnnounceAsync(Beat[] group)
        {
            var cues = group.Where(beat => beat.Actor == 0 || Participation.Check()).ToArray();
            var next = 0;
            var clock = 0f;
            var voicesEnd = 0f;
            // 与实际攻击共用绝对起点；素材长短不再拖慢后续方向，快连击可以叠声。
            while (next < cues.Length || clock < voicesEnd)
            {
                while (next < cues.Length && cues[next].Start <= clock + 0.0001f)
                {
                    var cue = cues[next++];
                    var seconds = DanmakuCombatSounds.PlayFogmogCue(CueFile(cue.From));
                    voicesEnd = Mathf.Max(voicesEnd, clock + seconds);
                    Veil.Beat();
                    if (_cueLight)
                    {
                        var interval = next < cues.Length ? cues[next].Start - cue.Start : Timing(cue.Pace).Spacing;
                        Veil.Cue(ToVector(cue.From), interval);
                    }
                }
                if (next >= cues.Length && clock >= voicesEnd)
                    break;
                if (await NextFrameAsync() is not { } delta)
                    return false;
                clock += delta;
                Veil.Advance(delta);
            }

            // 所有叠声收尾后接 lead_in；雾在这一声里慢慢压暗，第一撞起跑时松开。
            var leadIn = DanmakuCombatSounds.PlayFogmogCue("lead_in.wav");
            var active = await StepAsync(leadIn, t => Veil.HoldBreath(t * t));
            Veil.ReleaseBreath();
            return active;
        }

        private async Task<bool> AttackAsync(Beat[] group)
        {
            var attacks = new List<Attack>();
            var next = 0;
            var clock = 0f;
            while (true)
            {
                while (next < group.Length && group[next].Start <= clock + 0.0001f)
                {
                    if (Launch(group[next]) is { } attack)
                        attacks.Add(attack);
                    next++;
                }
                if (next >= group.Length && attacks.All(attack => attack.Done))
                    break;
                if (await NextFrameAsync() is not { } delta)
                    return false;
                clock += delta;
                foreach (var attack in attacks)
                    attack.Advance(delta);
                Veil.Advance(delta);
            }
            Veil.ClearPushes();
            return true;
        }

        private Attack? Launch(Beat beat)
        {
            if (beat.Actor > 0 && !Participation.Check())
                return null;
            if (_actors[beat.Actor] is not { IsValid: true } actor)
                return null;
            // 按计划上一撞的身体此时已退回雾中；交接时不再由旧动作搬动它。
            _owners[beat.Actor]?.Abandon();
            var attack = new Attack(this, beat, actor);
            _owners[beat.Actor] = attack;
            return attack;
        }

        internal float OuterHalf(Vector2 direction)
        {
            var half = Mathf.Abs(direction.X) > 0.5f ? _bounds.Size.X * 0.5f : _bounds.Size.Y * 0.5f;
            return half + _arena.CurrentFrameThickness;
        }

        internal Vector2? ToGlobal(Vector2 field) => DanmakuCoordBridge.TryBulletFieldToGlobal(field);

        internal float FieldScale => GodotObject.IsInstanceValid(_arena.Interior)
            ? Mathf.Max(0.01f, _arena.Interior.GetGlobalTransformWithCanvas().Scale.X)
            : 1f;

        private bool IsActive() =>
            Enemy.Creature.IsAlive && DanmakuArenaHost.Arena?.BulletField == Field
            && GodotObject.IsInstanceValid(Field.Node) && Field.Node.IsInsideTree();

        private async Task<float?> NextFrameAsync()
        {
            if (!IsActive())
                return null;
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsActive())
                return null;
            var delta = await DanmakuFrameWait.NextClampedDeltaAsync();
            if (!IsActive())
                return null;
            Participation.Check();
            return delta;
        }

        private async Task<bool> StepAsync(float seconds, Action<float>? progress = null)
        {
            var elapsed = 0f;
            while (elapsed < seconds)
            {
                if (await NextFrameAsync() is not { } delta)
                    return false;
                elapsed += delta;
                Veil.Advance(delta);
                progress?.Invoke(Mathf.Min(1f, elapsed / seconds));
            }
            return IsActive();
        }
    }

    private sealed class Attack
    {
        private enum Stage { Approach, Push, Hold, Retreat, Done }

        private readonly FogRun _run;
        private readonly Beat _beat;
        private readonly DanmakuFogmogActor _actor;
        private readonly Vector2 _from;
        private readonly Vector2 _origin;
        private readonly Vector2 _shieldPoint;
        private readonly Vector2 _soulPoint;
        private readonly Vector2 _contactOffset;
        private readonly float _outerHalf;
        private readonly DanmakuFogmogHitSession.Contact _contact;
        private readonly DanmakuBullet? _bullet;
        private Stage _stage;
        private float _clock;
        private float _stop;
        private Vector2 _position;
        private Vector2 _retreatFrom;
        private bool _inside;

        internal bool Done => _stage == Stage.Done;

        internal Attack(FogRun run, Beat beat, DanmakuFogmogActor actor)
        {
            _run = run;
            _beat = beat;
            _actor = actor;
            _from = ToVector(beat.From);
            actor.SetMirrored(beat.From == Direction.Left);
            actor.SetAnimationSpeed(1f);
            _contactOffset = actor.ChargeContactOffset(_from, ColliderSize * 0.5f);
            _outerHalf = run.OuterHalf(_from);
            var reach = _contactOffset.Length() + ColliderSize * 0.5f;
            // 整个身体藏在雾里起跑，前沿离框外沿还隔着卷边和一段余量。
            _origin = run.Center + _from * (_outerHalf + DanmakuFogmogVeil.HoleCurl + reach + 40f);
            _shieldPoint = run.Center + _contactOffset
                + _from * (DanmakuGreenSoulGameplay.ShieldOuterRadius + ColliderSize * 0.5f - 1f);
            _soulPoint = run.Center + _contactOffset;
            _position = _origin;
            actor.Place(_origin);

            _contact = run.Hits.CreateContact(run.Damage, () => beat.Actor == 0 || run.Participation.Check(), OnImpact);
            if (beat.Actor > 0)
                run.EyeContacts.Add(_contact);
            actor.SetCharging(true);
            var size = new Vector2(ColliderSize, ColliderSize);
            _bullet = run.Field.Spawn(new DanmakuBullet
            {
                TypeId = DanmakuFogmogChargePattern.ChargeTypeId,
                Position = _origin - _contactOffset - size * 0.5f,
                Velocity = Vector2.Zero,
                VisualSize = size,
                HitboxSize = size,
                TexturePath = string.Empty,
                Damage = run.Damage,
                Indestructible = false,
                GrazePoints = 0f,
                FogmogContact = _contact,
            }, run.Enemy, "fogmog.fog.body");
        }

        internal void Abandon()
        {
            if (Done)
                return;
            _contact.Retire();
            _stage = Stage.Done;
        }

        internal void Advance(float delta)
        {
            if (Done)
                return;
            if (!_actor.IsValid || (_beat.Actor > 0 && !_run.Participation.Check()))
            {
                Finish();
                return;
            }
            if (_stop > 0f)
            {
                var held = Mathf.Min(delta, _stop);
                _stop -= held;
                delta -= held;
                if (_stop <= 0f)
                    _actor.SetAnimationSpeed(1f);
                if (delta <= 0f)
                {
                    UpdateFog();
                    return;
                }
            }

            _clock += delta;
            switch (_stage)
            {
                case Stage.Approach:
                {
                    // lead_in 结束就全速出发，避免缓入拖慢提示到撞盾的响应。
                    var t = Mathf.Min(1f, _clock / _beat.Travel);
                    MoveTo(_origin.Lerp(_shieldPoint, t));
                    if (t >= 1f)
                        Enter(Stage.Push, _beat.Travel);
                    break;
                }
                case Stage.Push:
                {
                    var t = Mathf.Min(1f, _clock / PushSeconds);
                    MoveTo(_shieldPoint.Lerp(_soulPoint, t));
                    if (t >= 1f)
                        Enter(Stage.Hold, PushSeconds);
                    break;
                }
                case Stage.Hold:
                    if (_clock >= HoldSeconds)
                    {
                        _contact.Retire();
                        _actor.SetCharging(false);
                        _retreatFrom = _position;
                        Enter(Stage.Retreat, HoldSeconds);
                    }
                    break;
                case Stage.Retreat:
                {
                    var t = Mathf.Min(1f, _clock / RetreatSeconds);
                    _position = _retreatFrom.Lerp(_origin, 1f - (1f - t) * (1f - t));
                    _actor.Place(_position);
                    if (t >= 1f)
                        Finish();
                    break;
                }
            }
            UpdateFog();
        }

        private void Enter(Stage stage, float duration)
        {
            _stage = stage;
            _clock = Mathf.Max(0f, _clock - duration);
        }

        private void MoveTo(Vector2 position)
        {
            // 挡住或命中后即收步，不让已消弹的身体继续穿过盾。
            if (_bullet == null || _bullet.Consumed || !_contact.CanCollide)
                return;
            _position = position;
            _actor.Place(position);
            _bullet.Position = position - _contactOffset - new Vector2(ColliderSize, ColliderSize) * 0.5f;
        }

        private void OnImpact()
        {
            _stop = ImpactStopSeconds;
            _actor.SetAnimationSpeed(0f);
            NGame.Instance?.ScreenShake(
                _beat.Pace is Pace.Fast or Pace.VeryFast ? ShakeStrength.Weak : ShakeStrength.Medium,
                ShakeDuration.Short, 90f);
        }

        /// <summary>身体逼近框边时顶开那一片雾，越过框边时带出雾丝。</summary>
        private void UpdateFog()
        {
            var front = (_position - _contactOffset - _run.Center).Dot(_from);
            var strength = Done ? 0f
                : Mathf.Clamp(1f - (front - _outerHalf) / FogPushReach, 0f, 1f) * FogPushStrength;
            var edgeField = _run.Center + _from * _outerHalf;
            if (_run.ToGlobal(_run.Center + _from * (_outerHalf + 34f)) is { } pushAt)
                _run.Veil.SetPush(_beat.Actor, pushAt, 150f * _run.FieldScale, strength);

            var inside = front < _outerHalf;
            if (inside == _inside || _run.ToGlobal(edgeField) is not { } edge)
                return;
            _inside = inside;
            _run.Veil.Puff(edge, _from, inside ? 1f : 0.55f);
        }

        private void Finish()
        {
            if (Done)
                return;
            _contact.Retire();
            _stage = Stage.Done;
            _run.Veil.SetPush(_beat.Actor, Vector2.Zero, 0f, 0f);
            if (!_actor.IsValid)
                return;
            _actor.SetCharging(false);
            _actor.SetAnimationSpeed(1f);
            _actor.Place(_origin);
        }
    }
}
