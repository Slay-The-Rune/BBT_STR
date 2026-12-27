using BBT_STR.Combat.Celeste;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 蔚蓝 <c>Seeker</c> 的状态机。数字对齐公开复刻 desk-madeline 对原版的移植：
/// 闲逛、发现、冲刺、打滑、踩头复苏、8 格寻路、视线和 6×6 实体碰撞。
/// 外观复用杀戮尖塔 2 的多尼斯异鸟。
/// </summary>
internal sealed class DanmakuCelesteSeeker
{
    private const string BirdScene = "res://scenes/creature_visuals/byrdonis.tscn";

    private const string BirdAttackSfx = "event:/sfx/enemy/enemy_attacks/byrdonis/byrdonis_attack";

    private const string BirdHurtSfx = "event:/sfx/enemy/enemy_attacks/byrdonis/byrdonis_hurt";

    private const float HalfSize = 3f;

    /// <summary>战斗场景里异鸟从脚到头顶的高度（<c>Bounds</c>）。</summary>
    private const float BirdNativeHeight = 461f;

    /// <summary>蔚蓝 Seeker 待机可见身高，<c>predator00</c> 在 96×96 画框里是 26 像素。</summary>
    private const float SeekerSpriteHeight = 26f;

    /// <summary>场景里 <c>CenterPos</c>，缩完后对准 Seeker 的中心。</summary>
    private static readonly Vector2 BirdCenterInScene = new(-13f, -253f);

    private enum State
    {
        Idle,
        Patrol,
        Spotted,
        Attack,
        Stunned,
        Skidding,
        Regenerate,
        Returned,
    }

    private readonly float _scale;

    private readonly float _roomW;

    private readonly float _roomH;

    private readonly List<Rect2> _barriers;

    private readonly List<Vector2> _patrolPoints;

    private readonly List<Vector2> _path = [];

    private readonly List<Rect2> _blockers = [];

    private readonly RandomNumberGenerator _rng = new();

    private const int StunFrames = 16;

    private const float StunFrameRate = 15f;

    private static readonly Texture2D?[] StunTextures = new Texture2D?[StunFrames];

    private readonly Node2D? _bird;

    private readonly TextureRect? _stunIcon;

    private Node? _spine;

    private int _stunFrame = -1;

    private float _stunAnim;

    private bool _stompLock;

    private string _anim = "";

    private Vector2 _pos;

    private Vector2 _speed;

    private Vector2 _counter;

    private Vector2 _lastSpotted;

    private Vector2 _lastPathTo;

    private State _state = State.Idle;

    private bool _spotted;

    private bool _canSee;

    private bool _attackWindUp;

    private bool _strongSkid;

    private bool _lastPathFound;

    private bool _patrolNeedsTarget;

    private int _facing = 1;

    private int _pathIndex;

    private float _stateTimer;

    private float _spottedLose = 0.6f;

    private float _spottedTurnDelay = 1f;

    private float _idlePatrol;

    private float _patrolWait;

    private float _attackSpeed;

    private float _idleX;

    private float _idleY;

    private float _sceneTime;

    private float _previousSceneTime;

    private float _scaleX = 1f;

    private float _scaleY = 1f;

    private float _wiggler;

    private float _wiggleSine;

    private int _regenStage;

    private DanmakuCelesteSeeker(
        Vector2 celestePos,
        IEnumerable<Vector2> patrol,
        float scale,
        float roomW,
        float roomH,
        List<Rect2> barriers,
        Node2D? bird,
        TextureRect? stunIcon)
    {
        _pos = celestePos;
        _scale = scale;
        _roomW = roomW;
        _roomH = roomH;
        _barriers = barriers;
        _bird = bird;
        _stunIcon = stunIcon;
        _patrolPoints = [..patrol];
        _rng.Randomize();
        PlayBird("idle_loop", true);
        SyncBird();
    }

    internal bool WantsKill { get; private set; }

    internal static DanmakuCelesteSeeker Create(
        CelesteEntity entity,
        float scale,
        float roomW,
        float roomH,
        Control parent,
        List<Rect2> barriers)
    {
        var bird = SpawnBird(parent);
        var stun = SpawnStunIcon(parent);
        return new DanmakuCelesteSeeker(
            new Vector2(entity.X, entity.Y),
            entity.Nodes,
            scale,
            roomW,
            roomH,
            barriers,
            bird,
            stun);
    }

    internal void Tick(float dt, DanmakuArena arena, Rect2 cameraCeleste)
    {
        WantsKill = false;
        var soul = NearestSoul(arena);
        _previousSceneTime = _sceneTime;
        _sceneTime += dt;
        _scaleX = Approach(_scaleX, 1f, 2f * dt);
        _scaleY = Approach(_scaleY, 1f, 2f * dt);
        _idleX += Mathf.Tau * 0.5f * dt;
        _idleY += Mathf.Tau * 0.7f * dt;
        if (_wiggler > 0f)
        {
            _wiggleSine += Mathf.Tau * 2f * dt;
            _wiggler = Mathf.Max(0f, _wiggler - dt / 0.8f);
        }

        _stateTimer += dt;
        if (DanmakuParkourSolids.Covers(WorldBox(_pos)))
        {
            _speed = Vector2.Zero;
            _canSee = false;
            WantsKill = false;
            SyncBird();
            SyncStun(dt);
            return;
        }

        var player = soul != null && GodotObject.IsInstanceValid(soul.Node)
            ? soul.GetTrailSampleCenter() / _scale
            : _pos;
        var hurt = soul != null && GodotObject.IsInstanceValid(soul.Node)
            ? ToCeleste(soul.GetHurtboxWorldRect())
            : default;
        var alive = soul is { ParticipatesInDanmaku: true };

        _canSee = alive && _state != State.Regenerate && CanSee(player, cameraCeleste);
        if (_canSee)
        {
            _spotted = true;
            _lastSpotted = player;
        }

        if (_lastPathTo != _lastSpotted)
        {
            _lastPathTo = _lastSpotted;
            _pathIndex = 0;
            FindPath();
        }

        if (alive)
            Touch(soul!, player, hurt);

        switch (_state)
        {
            case State.Idle:
                UpdateIdle(dt, player);
                break;
            case State.Patrol:
                UpdatePatrol(dt, player);
                break;
            case State.Spotted:
                UpdateSpotted(dt, player);
                break;
            case State.Attack:
                UpdateAttack(dt);
                break;
            case State.Stunned:
                _speed = Approach(_speed, Vector2.Zero, 150f * dt);
                if (_stateTimer >= 0.8f)
                    SetState(State.Idle);
                break;
            case State.Skidding:
                if (_stateTimer >= 0.08f)
                    _strongSkid = true;
                _speed = Approach(_speed, Vector2.Zero, (_strongSkid ? 400f : 200f) * dt);
                if (_speed.LengthSquared() < 400f)
                    SetState(_canSee ? State.Spotted : State.Idle);
                break;
            case State.Regenerate:
                UpdateRegenerate(dt);
                break;
            case State.Returned:
                if (_stateTimer >= 0.3f)
                    SetState(State.Idle);
                break;
        }

        MoveH(_speed.X * dt);
        MoveV(_speed.Y * dt);
        KeepInside();
        BreakCracked();
        SyncBird();
        SyncStun(dt);
    }

    internal Rect2 PhysicsWorld => ToWorld(new Rect2(_pos.X - HalfSize, _pos.Y - HalfSize, HalfSize * 2f, HalfSize * 2f));

    internal Rect2 AttackWorld => ToWorld(AttackCeleste());

    internal Rect2 BounceWorld => ToWorld(BounceCeleste());

    private Rect2 AttackCeleste() => new(_pos.X - 6f, _pos.Y - 2f, 12f, 8f);

    private Rect2 BounceCeleste()
    {
        var wide = _state == State.Attack && (_speed.X > 0f || _speed.Y < 0f);
        var left = _pos.X - (_state == State.Attack && _speed.X > 0f ? 10f : 6f);
        return new Rect2(left, _pos.Y - 8f, wide ? 16f : 12f, 6f);
    }

    private Rect2 ToWorld(Rect2 celeste) => new(celeste.Position * _scale, celeste.Size * _scale);

    private void Touch(DanmakuSoul soul, Vector2 player, Rect2 hurt)
    {
        var attack = AttackCeleste();
        var bounce = BounceCeleste();
        var feet = soul.GetMovementWorldRect().End.Y / _scale;
        var onHead = hurt.Intersects(bounce) && feet <= _pos.Y + 1f && !hurt.Intersects(attack);
        if (onHead)
        {
            if (!_stompLock)
            {
                _stompLock = true;
                Stomp(soul, player);
            }

            return;
        }

        _stompLock = false;
        if (_state == State.Regenerate || !hurt.Intersects(attack))
            return;

        if (_state != State.Stunned)
        {
            WantsKill = true;
            return;
        }

        var source = bounce.GetCenter();
        DanmakuBlueSoulGameplay.SeekerPointBounce(source, player);
        _speed = Direction(source - player, 100f);
        StartWiggler();
    }

    private void Stomp(DanmakuSoul soul, Vector2 player)
    {
        soul.SetMovementFeet(new Vector2(soul.GetMovementWorldRect().GetCenter().X, (_pos.Y - 2f) * _scale));
        DanmakuBlueSoulSounds.PlayBoop();
        DanmakuBlueSoulGameplay.SeekerBounce();
        _speed = Direction(_pos - player, 200f);
        _scaleX = 1.4f;
        _scaleY = 0.6f;
        StartWiggler();
        if (_state == State.Regenerate)
        {
            _stateTimer = 0f;
            _regenStage = 0;
            return;
        }

        SetState(State.Regenerate);
    }

    private void UpdateIdle(float dt, Vector2 player)
    {
        if (_canSee)
        {
            SetState(State.Spotted);
            return;
        }

        var follow = Follow;
        Vector2 target;
        if (_spotted && _pos.DistanceSquaredTo(follow) > 64f)
        {
            var magnitude = SpeedMagnitude(50f, player);
            target = _lastPathFound ? PathSpeed(magnitude) : Direction(follow - _pos, magnitude);
        }
        else
        {
            target = new Vector2(Mathf.Sin(_idleX) * 6f, Mathf.Sin(_idleY) * 6f);
        }

        _speed = Approach(_speed, target, 200f * dt);
        if (_speed.LengthSquared() > 400f)
            Turn(_speed.X);
        PlayBird("idle_loop", true);
        if (_spotted && _patrolPoints.Count > 0 && _pos.DistanceSquaredTo(follow) <= 64f)
        {
            _idlePatrol += dt;
            if (_idlePatrol >= 0.3f)
                SetState(State.Patrol);
        }
        else
        {
            _idlePatrol = 0f;
        }
    }

    private void UpdatePatrol(float dt, Vector2 player)
    {
        if (_canSee)
        {
            SetState(State.Spotted);
            return;
        }

        if (_patrolNeedsTarget)
        {
            _patrolNeedsTarget = false;
            if (!ChoosePatrol(player))
            {
                SetState(State.Idle);
                return;
            }
        }

        if (_patrolWait > 0f)
        {
            _patrolWait -= dt;
            if (_patrolWait <= 0f && !ChoosePatrol(player))
            {
                SetState(State.Idle);
                return;
            }
        }
        else if (_pos.DistanceSquaredTo(_lastSpotted) < 144f)
        {
            _patrolWait = 0.4f;
        }

        var magnitude = SpeedMagnitude(25f, player);
        var target = _lastPathFound ? PathSpeed(magnitude) : Direction(Follow - _pos, magnitude);
        _speed = Approach(_speed, target, 600f * dt);
        if (_speed.LengthSquared() > 100f)
            Turn(_speed.X);
        PlayBird("idle_loop", true);
    }

    private void UpdateSpotted(float dt, Vector2 player)
    {
        if (!_canSee)
        {
            _spottedLose -= dt;
            if (_spottedLose < 0f)
            {
                SetState(State.Idle);
                return;
            }
        }
        else
        {
            _spottedLose = 0.6f;
        }

        var magnitude = SpeedMagnitude(60f, player);
        var target = _lastPathFound ? PathSpeed(magnitude) : Direction(Follow - _pos, magnitude);
        if (_pos.DistanceSquaredTo(Follow) < 2500f && _pos.Y < Follow.Y)
        {
            var angle = target.Angle();
            if (_pos.Y < Follow.Y - 2f)
                angle = Mathf.LerpAngle(angle, Mathf.Pi * 0.5f, 0.5f);
            else if (_pos.Y > Follow.Y + 2f)
                angle = Mathf.LerpAngle(angle, -Mathf.Pi * 0.5f, 0.5f);
            target = Vector2.Right.Rotated(angle) * 60f;
            var offset = Mathf.Sign(_pos.X - _lastSpotted.X) * 48f;
            if (Mathf.Abs(_pos.X - _lastSpotted.X) < 36f
                && !CollidesAt(_pos.X + offset, _pos.Y)
                && !CollidesAt(_lastSpotted.X + offset, _lastSpotted.Y))
                target.X = Mathf.Sign(_pos.X - _lastSpotted.X) * 60f;
        }

        _speed = Approach(_speed, target, 600f * dt);
        _spottedTurnDelay -= dt;
        if (_spottedTurnDelay <= 0f)
            Turn(_speed.X);
        PlayBird("get_angry", false);
        if (_stateTimer >= 0.2f && CanAttack())
            SetState(State.Attack);
    }

    private void UpdateAttack(float dt)
    {
        if (_attackWindUp)
        {
            PlayBird("get_angry", false);
            if (_stateTimer < 0.3f)
                return;

            _attackWindUp = false;
            _attackSpeed = 180f;
            _speed = Direction(new Vector2(_lastSpotted.X, _lastSpotted.Y - 2f) - _pos, 180f);
            Snap(_speed.X);
            SfxCmd.Play(BirdAttackSfx);
        }

        var aim = Direction(Follow - _pos, 1f);
        var moving = _speed.LengthSquared() > 0.01f ? _speed.Normalized() : aim;
        if (moving.Dot(aim) < 0.4f)
        {
            SetState(State.Skidding);
            return;
        }

        _attackSpeed = Approach(_attackSpeed, 260f, 300f * dt);
        _speed = RotateTowards(_speed, aim.Angle(), 0.61086524f * dt);
        _speed = Direction(_speed, _attackSpeed);
        PlayBird("attack", true);
    }

    private void UpdateRegenerate(float dt)
    {
        _speed.X = Approach(_speed.X, 0f, 150f * dt);
        _speed = Approach(_speed, Vector2.Zero, 150f * dt);
        PlayBird("hurt", false);
        if (_regenStage == 0 && _stateTimer >= 1f)
            _regenStage = 1;
        if (_regenStage == 1 && _stateTimer >= 1.2f)
            _regenStage = 2;
        if (_regenStage == 2 && _stateTimer >= 1.7f)
            _regenStage = 3;
        if (_regenStage != 3 || _stateTimer < 1.85f)
            return;

        _regenStage = 4;
        SetState(State.Returned);
    }

    private void SetState(State state)
    {
        if (_state == state)
            return;

        _state = state;
        _stateTimer = 0f;
        switch (state)
        {
            case State.Idle:
                _idlePatrol = 0f;
                PlayBird("idle_loop", true);
                break;
            case State.Patrol:
                _patrolWait = 0f;
                _patrolNeedsTarget = true;
                PlayBird("idle_loop", true);
                break;
            case State.Spotted:
                Turn(_lastSpotted.X - _pos.X);
                _spottedLose = 0.6f;
                _spottedTurnDelay = 1f;
                PlayBird("get_angry", false);
                SfxCmd.Play(BirdAttackSfx);
                break;
            case State.Attack:
                _attackWindUp = true;
                _attackSpeed = -60f;
                _speed = Direction(Follow - _pos, -60f);
                Turn(_lastSpotted.X - _pos.X);
                PlayBird("get_angry", false);
                break;
            case State.Skidding:
                _strongSkid = false;
                Turn(-_facing);
                break;
            case State.Regenerate:
                _regenStage = 0;
                _scaleX = 1.4f;
                _scaleY = 0.6f;
                PlayBird("hurt", false);
                break;
            case State.Stunned:
                PlayBird("hurt", false);
                SfxCmd.Play(BirdHurtSfx);
                break;
        }
    }

    private bool ChoosePatrol(Vector2 player)
    {
        var choices = new List<Vector2>();
        foreach (var point in _patrolPoints)
        {
            if (point.X < 0f || point.Y < 0f || point.X > _roomW || point.Y > _roomH)
                continue;
            if (CollidesAt(point.X, point.Y) || _pos.DistanceSquaredTo(point) < 576f)
                continue;

            choices.Add(point);
        }

        if (choices.Count == 0)
            return false;

        choices.Sort((a, b) => a.DistanceSquaredTo(player).CompareTo(b.DistanceSquaredTo(player)));
        var take = Mathf.Min(3, choices.Count);
        var selected = choices[_rng.RandiRange(0, take - 1)];
        _lastSpotted = selected;
        _lastPathTo = selected;
        _pathIndex = 0;
        FindPath();
        return true;
    }

    private bool CanAttack()
    {
        if (Mathf.Abs(_pos.Y - _lastSpotted.Y) > 24f || Mathf.Abs(_pos.X - _lastSpotted.X) < 16f)
            return false;

        var aim = Direction(Follow - _pos, 1f);
        if (-aim.Y > 0.5f || aim.Y > 0.5f)
            return false;

        return !CollidesAt(_pos.X + Mathf.Sign(_lastSpotted.X - _pos.X) * 24f, _pos.Y);
    }

    private bool CanSee(Vector2 player, Rect2 camera)
    {
        if (_state != State.Spotted && !camera.HasPoint(_pos) && _pos.DistanceSquaredTo(player) > 25600f)
            return false;

        var perpendicular = new Vector2(-(player.Y - _pos.Y), player.X - _pos.X);
        if (perpendicular.LengthSquared() > 0.01f)
            perpendicular = perpendicular.Normalized() * 2f;

        if (SegmentBlocked(_pos + perpendicular, player + perpendicular))
            return false;

        return !SegmentBlocked(_pos - perpendicular, player - perpendicular);
    }

    private float SpeedMagnitude(float baseMagnitude, Vector2 player) =>
        _pos.DistanceSquaredTo(player) > 12544f ? baseMagnitude * 3f : baseMagnitude * 1.5f;

    private Vector2 Follow => new(_lastSpotted.X, _lastSpotted.Y - 2f);

    private Vector2 PathSpeed(float magnitude)
    {
        while (_pathIndex < _path.Count && _pos.DistanceSquaredTo(_path[_pathIndex]) < 36f)
            _pathIndex++;

        if (_pathIndex >= _path.Count)
            return Vector2.Zero;

        return Direction(_path[_pathIndex] - _pos, magnitude);
    }

    private void FindPath()
    {
        CollectBlockers();
        _lastPathFound = SeekerPath.Find(_path, _pos, Follow, _blockers, new Rect2(0f, 0f, _roomW, _roomH));
    }

    private void MoveH(float amount)
    {
        _counter.X += amount;
        var move = Mathf.RoundToInt(_counter.X);
        _counter.X -= move;
        var sign = move > 0 ? 1 : -1;
        while (move != 0)
        {
            if (CollidesAt(_pos.X + sign, _pos.Y))
            {
                if (_state == State.Attack)
                {
                    if (!CollidesAt(_pos.X + sign, _pos.Y + 4f))
                    {
                        MoveVExact(4);
                        move = 0;
                        continue;
                    }

                    if (!CollidesAt(_pos.X + sign, _pos.Y - 4f))
                    {
                        MoveVExact(-4);
                        move = 0;
                        continue;
                    }
                }

                _counter.X = 0f;
                if (HeldInside(_pos.X + sign, _pos.Y))
                    _speed.X = 0f;
                else
                    CollideH(sign);
                return;
            }

            _pos.X += sign;
            move -= sign;
        }
    }

    private void MoveV(float amount)
    {
        _counter.Y += amount;
        var move = Mathf.RoundToInt(_counter.Y);
        _counter.Y -= move;
        var sign = move > 0 ? 1 : -1;
        while (move != 0)
        {
            if (CollidesAt(_pos.X, _pos.Y + sign))
            {
                _counter.Y = 0f;
                if (HeldInside(_pos.X, _pos.Y + sign))
                    _speed.Y = 0f;
                else
                    _speed.Y *= _state == State.Attack ? -0.6f : -0.2f;
                return;
            }

            _pos.Y += sign;
            move -= sign;
        }
    }

    private bool MoveVExact(int amount)
    {
        var sign = amount > 0 ? 1 : -1;
        while (amount != 0)
        {
            if (CollidesAt(_pos.X, _pos.Y + sign))
                return false;

            _pos.Y += sign;
            amount -= sign;
        }

        return true;
    }

    private void CollideH(int direction)
    {
        if ((_state is State.Attack or State.Skidding) && Mathf.Abs(_speed.X) >= 100f)
        {
            _speed.X = Mathf.Sign(_speed.X) * -100f;
            _speed.Y *= 0.4f;
            _scaleX = 0.6f;
            _scaleY = 1.4f;
            StartWiggler();
            SetState(State.Stunned);
            return;
        }

        _ = direction;
        _speed.X *= -0.2f;
    }

    private void KeepInside()
    {
        if (_pos.X - 3f < 0f && _speed.X < 0f)
        {
            _pos.X = 3f;
            CollideH(-1);
        }
        else if (_pos.X + 3f > _roomW && _speed.X > 0f)
        {
            _pos.X = _roomW - 3f;
            CollideH(1);
        }

        if (_pos.Y - 3f < -8f && _speed.Y < 0f)
        {
            _pos.Y = -5f;
            _speed.Y *= _state == State.Attack ? -0.6f : -0.2f;
        }
        else if (_pos.Y + 3f > _roomH && _speed.Y > 0f)
        {
            _pos.Y = _roomH - 3f;
            _speed.Y *= _state == State.Attack ? -0.6f : -0.2f;
        }
    }

    private void BreakCracked()
    {
        var box = WorldBox(_pos);
        // Cracked blocks are broken by the caller via the public body rect.
        _bodyWorld = box;
    }

    internal Rect2 BodyWorld => _bodyWorld;

    private Rect2 _bodyWorld;

    private bool CollidesAt(float x, float y)
    {
        if (x - HalfSize < 0f || y - HalfSize < -16f || x + HalfSize > _roomW || y + HalfSize > _roomH)
            return true;

        var box = WorldBox(new Vector2(x, y));
        if (DanmakuParkourSolids.IntersectsBlocking(box))
            return true;

        foreach (var barrier in _barriers)
        {
            if (box.Intersects(barrier))
                return true;
        }

        return false;
    }

    private bool HeldInside(float x, float y) =>
        CollidesAt(x, y) && CollidesAt(_pos.X, _pos.Y);

    private Rect2 WorldBox(Vector2 celeste)
    {
        var half = HalfSize * _scale;
        var center = celeste * _scale;
        return new Rect2(center.X - half, center.Y - half, half * 2f, half * 2f);
    }

    private void CollectBlockers()
    {
        DanmakuParkourSolids.CopyBlocking(_blockers);
        foreach (var barrier in _barriers)
            _blockers.Add(barrier);
        for (var i = 0; i < _blockers.Count; i++)
        {
            var world = _blockers[i];
            _blockers[i] = new Rect2(world.Position / _scale, world.Size / _scale);
        }
    }

    private bool SegmentBlocked(Vector2 from, Vector2 to)
    {
        CollectBlockers();
        foreach (var solid in _blockers)
        {
            if (SegmentHits(from, to, solid))
                return true;
        }

        return false;
    }

    private Rect2 ToCeleste(Rect2 world) =>
        new(world.Position / _scale, world.Size / _scale);

    private void Turn(float dir)
    {
        if (dir != 0f)
            _facing = Mathf.Sign(dir) >= 0f ? 1 : -1;
    }

    private void Snap(float dir) => Turn(dir);

    private void StartWiggler()
    {
        _wiggler = 1f;
        _wiggleSine = 0f;
    }

    private DanmakuSoul? NearestSoul(DanmakuArena arena)
    {
        DanmakuSoul? best = null;
        var bestDist = float.MaxValue;
        foreach (var soul in arena.Souls)
        {
            if (!soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node))
                continue;

            var dist = (soul.GetTrailSampleCenter() / _scale).DistanceSquaredTo(_pos);
            if (dist >= bestDist)
                continue;

            bestDist = dist;
            best = soul;
        }

        return best;
    }

    private void SyncBird()
    {
        if (_bird == null || !GodotObject.IsInstanceValid(_bird))
            return;

        var wiggle = Mathf.Cos(_wiggleSine) * _wiggler;
        var unit = SeekerSpriteHeight / BirdNativeHeight * _scale;
        // 尖塔里的异鸟默认朝左，正的缩放会把脸转到速度的反方向。
        var sx = -_facing * unit * _scaleX * (1f - 0.3f * wiggle);
        var sy = unit * _scaleY * (1f - 0.3f * wiggle);
        _bird.Scale = new Vector2(sx, sy);
        _bird.Position = _pos * _scale - new Vector2(BirdCenterInScene.X * sx, BirdCenterInScene.Y * sy);
    }

    private void SyncStun(float dt)
    {
        if (_stunIcon == null || !GodotObject.IsInstanceValid(_stunIcon))
            return;

        var show = _state == State.Regenerate;
        _stunIcon.Visible = show;
        if (!show)
            return;

        _stunAnim += dt;
        var frame = (int)(_stunAnim * StunFrameRate) % StunFrames;
        if (frame != _stunFrame)
        {
            _stunFrame = frame;
            var texture = StunFrame(frame);
            if (texture != null)
                _stunIcon.Texture = texture;
        }

        var size = 18f * _scale;
        var bob = Mathf.Sin(_stunAnim * Mathf.Pi) * 1.5f * _scale;
        var head = _pos * _scale + new Vector2(0f, (-SeekerSpriteHeight * 0.5f - 10f) * _scale + bob);
        _stunIcon.Size = new Vector2(size, size);
        _stunIcon.Position = head - _stunIcon.Size * 0.5f;
    }

    internal static void PreloadVisuals()
    {
        for (var frame = 0; frame < StunFrames; frame++)
            StunFrame(frame);

        if (!ResourceLoader.Exists(BirdScene))
            return;

        GD.Load<PackedScene>(BirdScene);
    }

    private static Texture2D? StunFrame(int frame)
    {
        if (StunTextures[frame] != null && GodotObject.IsInstanceValid(StunTextures[frame]))
            return StunTextures[frame];

        var path = $"res://images/packed/intents/stun/intent_stunned_{frame:00}.png";
        if (!ResourceLoader.Exists(path))
            return null;

        StunTextures[frame] = GD.Load<Texture2D>(path);
        return StunTextures[frame];
    }

    private static TextureRect SpawnStunIcon(Control parent)
    {
        var icon = new TextureRect
        {
            Name = "SeekerStun",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ZIndex = 12,
        };
        var first = StunFrame(0);
        if (first != null)
            icon.Texture = first;
        parent.AddChildSafely(icon);
        return icon;
    }

    private void PlayBird(string anim, bool loop)
    {
        if (_anim == anim || _bird == null || !GodotObject.IsInstanceValid(_bird))
            return;

        _spine ??= SpineOf(_bird);
        if (_spine == null)
            return;

        try
        {
            var state = _spine.Call("get_animation_state").AsGodotObject();
            state?.Callv("set_animation", [anim, loop, 0]);
            _anim = anim;
        }
        catch (Exception)
        {
            _anim = "";
        }
    }

    private static Node2D? SpawnBird(Control parent)
    {
        if (!ResourceLoader.Exists(BirdScene))
            return null;

        var scene = GD.Load<PackedScene>(BirdScene);
        var bird = scene?.Instantiate<Node2D>(PackedScene.GenEditState.Disabled);
        if (bird == null)
            return null;

        bird.Name = "ByrdonisSeeker";
        bird.ZIndex = 8;
        parent.AddChildSafely(bird);
        return bird;
    }

    private static Node? SpineOf(Node bird)
    {
        var visuals = bird.GetNodeOrNull<Node>("%Visuals");
        if (visuals != null && visuals.GetClass() == "SpineSprite")
            return visuals;

        return null;
    }

    private static float Approach(float value, float target, float amount) =>
        value > target ? Mathf.Max(target, value - amount) : Mathf.Min(target, value + amount);

    private static Vector2 Approach(Vector2 value, Vector2 target, float amount)
    {
        var delta = target - value;
        var length = delta.Length();
        if (length <= amount || length <= 0.00001f)
            return target;

        return value + delta / length * amount;
    }

    private static Vector2 Direction(Vector2 delta, float length)
    {
        if (delta.LengthSquared() <= 0.00001f)
            return Vector2.Zero;

        return delta.Normalized() * length;
    }

    private static Vector2 RotateTowards(Vector2 speed, float target, float max)
    {
        var current = speed.LengthSquared() <= 0.00001f ? 0f : speed.Angle();
        var delta = Mathf.Wrap(target - current, -Mathf.Pi, Mathf.Pi);
        delta = Mathf.Clamp(delta, -max, max);
        var length = Mathf.Max(speed.Length(), 0.0001f);
        return Vector2.Right.Rotated(current + delta) * length;
    }

    internal static bool SegmentHits(Vector2 from, Vector2 to, Rect2 solid)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var t0 = 0f;
        var t1 = 1f;
        return Clip(-dx, from.X - solid.Position.X, ref t0, ref t1)
               && Clip(dx, solid.End.X - from.X, ref t0, ref t1)
               && Clip(-dy, from.Y - solid.Position.Y, ref t0, ref t1)
               && Clip(dy, solid.End.Y - from.Y, ref t0, ref t1);
    }

    private static bool Clip(float p, float q, ref float t0, ref float t1)
    {
        if (p == 0f)
            return q >= 0f;

        var r = q / p;
        if (p < 0f)
        {
            if (r > t1)
                return false;
            if (r > t0)
                t0 = r;
        }
        else
        {
            if (r < t0)
                return false;
            if (r < t1)
                t1 = r;
        }

        return true;
    }
}

/// <summary>8 像素格寻路，代价和 desk-madeline 对蔚蓝 Seeker 的移植一致。</summary>
internal static class SeekerPath
{
    private static readonly Vector2I[] Directions = [new(1, 0), new(0, 1), new(-1, 0), new(0, -1)];

    internal static bool Find(List<Vector2> result, Vector2 from, Vector2 to, List<Rect2> solids, Rect2 bounds)
    {
        var ox = Mathf.FloorToInt(bounds.Position.X / 8f);
        var oy = Mathf.FloorToInt(bounds.Position.Y / 8f);
        var w = Mathf.Max(1, Mathf.CeilToInt(bounds.Size.X / 8f));
        var h = Mathf.Max(1, Mathf.CeilToInt(bounds.Size.Y / 8f));
        if ((long)w * h > 1_500_000)
            return false;

        var solid = new bool[w, h];
        foreach (var block in solids)
        {
            var left = Mathf.FloorToInt(block.Position.X / 8f) - ox;
            var right = Mathf.CeilToInt(block.End.X / 8f) - ox;
            var top = Mathf.FloorToInt(block.Position.Y / 8f) - oy;
            var bottom = Mathf.CeilToInt(block.End.Y / 8f) - oy;
            for (var x = Mathf.Max(0, left); x < Mathf.Min(w, right); x++)
            {
                for (var y = Mathf.Max(0, top); y < Mathf.Min(h, bottom); y++)
                    solid[x, y] = true;
            }
        }

        var start = new Vector2I(Mathf.FloorToInt(from.X / 8f) - ox, Mathf.FloorToInt(from.Y / 8f) - oy);
        var end = new Vector2I(Mathf.FloorToInt(to.X / 8f) - ox, Mathf.FloorToInt(to.Y / 8f) - oy);
        if (start.X < 0 || start.Y < 0 || start.X >= w || start.Y >= h
            || end.X < 0 || end.Y < 0 || end.X >= w || end.Y >= h
            || solid[start.X, start.Y] || solid[end.X, end.Y])
            return false;

        var nodes = new Dictionary<Vector2I, Node>();
        var active = new List<Node>();
        var first = new Node(start, 0);
        nodes[start] = first;
        active.Add(first);
        Node? found = null;
        while (active.Count > 0 && found == null)
        {
            active.Sort((a, b) => b.Cost.CompareTo(a.Cost));
            var current = active[^1];
            active.RemoveAt(active.Count - 1);
            foreach (var direction in Directions)
            {
                var cell = current.Cell + direction;
                if (cell.X < 0 || cell.Y < 0 || cell.X >= w || cell.Y >= h || solid[cell.X, cell.Y])
                    continue;

                var add = 1;
                foreach (var around in Directions)
                {
                    var x = cell.X + around.X;
                    var y = cell.Y + around.Y;
                    if (x >= 0 && y >= 0 && x < w && y < h && solid[x, y])
                    {
                        add = 7;
                        break;
                    }
                }

                if (current.HasParent && cell.X != current.Parent.X && cell.Y != current.Parent.Y)
                    add += 4;
                if (direction.Y != 0)
                    add += (int)(current.Cost * 0.5f);

                var cost = current.Cost + add;
                if (!nodes.TryGetValue(cell, out var node))
                {
                    node = new Node(cell, int.MaxValue);
                    nodes[cell] = node;
                }

                if (node.Cost <= cost)
                    continue;

                node.Cost = cost;
                node.Parent = current.Cell;
                node.HasParent = true;
                active.Add(node);
                if (cell == end)
                {
                    found = node;
                    break;
                }
            }
        }

        if (found == null)
            return false;

        result.Clear();
        var cursor = found;
        var guard = 0;
        while (cursor.Cell != start && guard++ < 1000)
        {
            result.Add(new Vector2((cursor.Cell.X + ox + 0.5f) * 8f, (cursor.Cell.Y + oy + 0.5f) * 8f));
            cursor = nodes[cursor.Parent];
        }

        if (guard >= 1000)
            return false;

        result.Reverse();
        for (var i = 1; i < result.Count - 1; i++)
        {
            var straightX = Mathf.IsEqualApprox(result[i].X, result[i - 1].X)
                            && Mathf.IsEqualApprox(result[i].X, result[i + 1].X);
            var straightY = Mathf.IsEqualApprox(result[i].Y, result[i - 1].Y)
                            && Mathf.IsEqualApprox(result[i].Y, result[i + 1].Y);
            if (!straightX && !straightY)
                continue;

            result.RemoveAt(i);
            i--;
        }

        return true;
    }

    private sealed class Node
    {
        internal Node(Vector2I cell, int cost)
        {
            Cell = cell;
            Cost = cost;
        }

        internal Vector2I Cell;
        internal Vector2I Parent;
        internal bool HasParent;
        internal int Cost;
    }
}
