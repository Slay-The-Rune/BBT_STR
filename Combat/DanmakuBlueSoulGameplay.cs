using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 蓝魂玩法：Celeste 风格 Normal / Climb / Dash。
/// 战斗框底/侧/顶视为地面、墙、天花板。
/// <para>
/// 对齐开源 <c>Player.cs</c>：抓墙攀爬、耐力、ClimbJump、WallBoost、
/// ClimbHop、墙滑、冲刺状态机与 DashAttack、向上跳跃拐角修正、
/// 撞墙速度保留、冲刺撞角、贴地吸附、蹲下矮判定与下落起身。
/// 速度 / 加速度 / 距离统一乘 <see cref="FeelScale"/>；时间常量不缩放。
/// </para>
/// </summary>
internal static class DanmakuBlueSoulGameplay
{
    /// <summary>Celeste 像素 → 弹幕框像素。尖刺 / 平台一格边长 = 8 × 本值。</summary>
    internal const float FeelScale = 2.5f;

    /// <summary>本阶段实际倍率；默认 <see cref="FeelScale"/>。蔚蓝机位按 320×180 适配，优先保持 2.5。</summary>
    internal static float WorldScale { get; private set; } = FeelScale;

    /// <summary>碰撞只认跑酷实心，框壁不再当成墙（房间缺口可走出战斗框）。</summary>
    internal static bool IgnoreArenaBounds { get; set; }

    // —— Celeste 原值（未缩放）——
    private const float MaxFall = 160f;
    private const float Gravity = 900f;
    private const float HalfGravThreshold = 40f;
    private const float FastMaxFall = 240f;
    private const float FastMaxAccel = 300f;

    private const float MaxRun = 90f;
    private const float RunAccel = 1000f;
    private const float RunReduce = 400f;
    private const float AirMult = 0.65f;

    private const float JumpGraceTime = 0.1f;
    private const float JumpSpeed = -105f;
    private const float JumpHBoost = 40f;
    private const float VarJumpTime = 0.2f;
    /// <summary>顶头后仍保留变跳的宽限（Celeste <c>CeilingVarJumpGrace</c>）。</summary>
    private const float CeilingVarJumpGrace = 0.05f;
    /// <summary>向上撞角时左右试探像素数（Celeste <c>UpwardCornerCorrection</c>）。</summary>
    private const int UpwardCornerCorrection = 4;

    private const float WallJumpCheckDist = 3f;
    private const float WallJumpForceTime = 0.16f;
    private const float WallJumpHSpeed = MaxRun + JumpHBoost;
    private const float WallSlideStartMax = 20f;
    private const float WallSlideTime = 1.2f;

    private const float SuperJumpH = 260f;
    /// <summary>Celeste hyper：蹲滑超级跳水平 / 竖直倍率。</summary>
    private const float DuckSuperJumpXMult = 1.25f;
    private const float DuckSuperJumpYMult = 0.5f;
    /// <summary>贴地蹲下时水平刹停（Celeste <c>DuckFriction</c>）。</summary>
    private const float DuckFriction = 500f;
    private const float SuperWallJumpSpeed = -160f;
    private const float SuperWallJumpVarTime = 0.25f;
    private const float SuperWallJumpH = MaxRun + JumpHBoost * 2f;

    private const float ClimbMaxStamina = 110f;
    private const float ClimbUpCost = 100f / 2.2f;
    private const float ClimbStillCost = 100f / 10f;
    private const float ClimbJumpCost = 110f / 4f;
    private const float ClimbCheckDist = 2f;
    private const float ClimbUpCheckDist = 2f;
    private const float ClimbNoMoveTime = 0.1f;
    private const float ClimbTiredThreshold = 20f;
    private const float ClimbUpSpeed = -45f;
    private const float ClimbDownSpeed = 80f;
    private const float ClimbSlipSpeed = 30f;
    private const float ClimbAccel = 900f;
    private const float ClimbGrabYMult = 0.2f;
    private const float ClimbHopY = -120f;
    private const float ClimbHopX = 100f;
    private const float ClimbHopForceTime = 0.2f;
    private const float ClimbJumpBoostTime = 0.2f;

    private const float DashSpeed = 240f;
    private const float EndDashSpeed = 160f;
    private const float EndDashUpMult = 0.75f;
    private const float DashTime = 0.15f;
    private const float DashCooldown = 0.2f;
    private const float DashRefillCooldown = 0.1f;
    /// <summary>冲刺水平撞角试探像素（Celeste <c>DashCornerCorrection</c>）。</summary>
    private const int DashCornerCorrection = 4;
    /// <summary>水平冲刺贴地吸附距离（Celeste <c>DashVFloorSnapDist</c>）。</summary>
    private const float DashVFloorSnapDist = 3f;
    /// <summary>撞墙后若空隙出现则还原水平速度的窗口（Celeste <c>WallSpeedRetentionTime</c>）。</summary>
    private const float WallSpeedRetentionTime = 0.06f;
    private const float DashAttackTime = 0.3f;
    /// <summary>Celeste <c>DashBegin</c>：<c>Freeze(0.05f)</c>，约 3 帧世界停住。</summary>
    private const float DashFreezeTime = 0.05f;
    private const float DodgeSlideSpeedMult = 1.2f;
    private const float DashTrailInterval = 0.08f;

    private const float JumpBufferTime = 0.1f;

    private const int DefaultMaxDashes = 2;

    private static int _maxDashes = DefaultMaxDashes;

    private enum State
    {
        Normal,
        Climb,
        Dash,
    }

    private static Vector2 _speed;
    private static State _state;
    private static int _dashes = DefaultMaxDashes;
    private static int _lastVisualDashes = -1;

    private static float _stamina = ClimbMaxStamina;
    private static float _climbNoMoveTimer;
    private static int _lastClimbMove;
    private static float _wallBoostTimer;
    private static int _wallBoostDir;

    private static float _jumpGraceTimer;
    private static float _varJumpTimer;
    private static float _varJumpSpeed;
    private static bool _autoJump;

    private static float _dashCooldownTimer;
    private static float _dashRefillCooldownTimer;
    private static float _dashAttackTimer;
    private static float _dashTimer;
    private static float _dashTrailTimer;
    private static Vector2 _dashDir;
    private static Vector2 _beforeDashSpeed;
    private static Vector2 _lastAim = Vector2.Right;
    private static bool _wasDashB;
    private static bool _dashAwaitFirstFrame;
    private static bool _dashStartedOnGround;
    private static float _dashFreezeTimer;
    /// <summary>Dash Slide / 落地斜下冲转蹲滑，超级跳时走 hyper 倍率。</summary>
    private static bool _ducking;
    private static float _wallSpeedRetentionTimer;
    private static float _wallSpeedRetained;

    private static float _maxFall = MaxFall;
    private static float _wallSlideTimer = WallSlideTime;
    private static float _jumpBufferTimer;

    private static bool _jumpWasDown;
    private static bool _dashWasDown;
    private static int _facing = 1;
    private static int _forceMoveX;
    private static float _forceMoveXTimer;

    /// <summary>翻上墙沿时墙还在身侧，先记下方向，离开墙面再给水平速度。</summary>
    private static int _hopWaitX;

    private static float _hopWaitXSpeed;

    private static bool _onGround;
    private static bool _wasOnGround;
    private static bool _againstLeftWall;
    private static bool _againstRightWall;
    private static bool _againstCeiling;

    private static Rect2 _allowedBounds;

    private static bool DashAttacking => _dashAttackTimer > 0f;

    private static bool IsTired => CheckStamina < ClimbTiredThreshold;

    private static float CheckStamina =>
        _wallBoostTimer > 0f ? _stamina + ClimbJumpCost : _stamina;

    internal static bool IsActive =>
        DanmakuSoulColorOverride.TryGetActive(out var color) && color == DanmakuSoulColor.Blue;

    /// <summary>冲刺冻结帧：弹幕与魂位移停住，特效仍播。</summary>
    internal static bool IsDashFreezeActive => _dashFreezeTimer > 0f;

    internal static bool IsDashing => _state == State.Dash;

    internal static bool IsDashAttacking => DashAttacking;

    internal static bool IsClimbing => _state == State.Climb;

    internal static int Dashes => _dashes;

    internal static Vector2 PhysicsSpeed
    {
        get => _speed;
        set => _speed = value;
    }

    internal static Vector2 LastAim => _lastAim == Vector2.Zero ? new Vector2(_facing, 0f) : _lastAim;

    internal static int Facing => _facing;

    internal static void SetWorldScale(float scale)
    {
        WorldScale = scale > 0.01f ? scale : FeelScale;
    }

    internal static void ResetWorldScale() => WorldScale = FeelScale;

    internal static void SetMaxDashes(int count)
    {
        _maxDashes = Math.Max(0, count);
        _dashes = _maxDashes;
        _lastVisualDashes = -1;
    }

    internal static void BounceUp()
    {
        _speed.Y = S(-185f);
        _varJumpTimer = VarJumpTime;
        _varJumpSpeed = _speed.Y;
        _autoJump = false;
        _state = State.Normal;
        RefillDash();
        DanmakuBlueSoulDashFx.BeginJumpRipples(sustained: true);
    }

    internal static void Launch(Vector2 celesteSpeed)
    {
        _speed = new Vector2(S(celesteSpeed.X), S(celesteSpeed.Y));
        _state = State.Normal;
        RefillDash();
        DanmakuBlueSoulDashFx.BeginJumpRipples(sustained: true);
    }

    /// <summary>踩异鸟。对齐 <c>Player.Bounce</c>：竖直 -140，补冲刺。</summary>
    internal static void SeekerBounce()
    {
        _speed.Y = S(-140f);
        _varJumpSpeed = _speed.Y;
        _varJumpTimer = 0.2f;
        _autoJump = true;
        _state = State.Normal;
        _dashAttackTimer = 0f;
        _stamina = ClimbMaxStamina;
        RefillDash();
    }

    /// <summary>撞上晕眩的异鸟。对齐 <c>Player.PointBounce</c>。</summary>
    internal static void SeekerPointBounce(Vector2 fromCeleste, Vector2 playerCeleste)
    {
        var away = playerCeleste - fromCeleste;
        if (away.LengthSquared() < 0.01f)
            away = Vector2.Up;
        away = away.Normalized() * 200f;
        away.X *= 1.2f;
        if (Mathf.Abs(away.X) < 120f)
            away.X = Mathf.Sign(away.X == 0f ? -1f : away.X) * 120f;

        _speed = new Vector2(S(away.X), S(away.Y));
        _state = State.Normal;
        _stamina = ClimbMaxStamina;
        RefillDash();
    }


    /// <summary>地板弹簧。对齐 <c>Player.SuperBounce</c>：竖直 -185，水平清零，补冲刺。</summary>
    internal static void SuperBounce()
    {
        _speed.X = 0f;
        _speed.Y = S(-185f);
        _varJumpSpeed = _speed.Y;
        _varJumpTimer = 0.2f;
        _autoJump = true;
        _state = State.Normal;
        _dashAttackTimer = 0f;
        _stamina = ClimbMaxStamina;
        RefillDash();
    }

    /// <summary>墙弹簧。对齐 <c>Player.SideBounce</c>：已比 240 更快且同向则不弹。</summary>
    internal static bool SideBounce(int dir)
    {
        if (dir == 0)
            dir = 1;

        if (Mathf.Abs(_speed.X) > S(240f) && Math.Sign(_speed.X) == dir)
            return false;

        _speed.X = S(240f * dir);
        _speed.Y = S(-140f);
        _varJumpSpeed = _speed.Y;
        _varJumpTimer = 0.2f;
        _autoJump = true;
        _state = State.Normal;
        _forceMoveX = dir;
        _forceMoveXTimer = 0.3f;
        _dashAttackTimer = 0f;
        _stamina = ClimbMaxStamina;
        RefillDash();
        return true;
    }

    /// <summary>冲刺块反弹。对齐 <c>Player.Rebound</c>。</summary>
    internal static void Rebound(int direction)
    {
        _speed.X = S(120f * direction);
        _speed.Y = S(-120f);
        _varJumpSpeed = _speed.Y;
        _varJumpTimer = 0.15f;
        _autoJump = true;
        _state = State.Normal;
        _dashAttackTimer = 0f;
        RefillDash();
    }

    /// <summary>被啃食脚本接管时清掉残留速度，冲刺次数和耐力保留。</summary>
    internal static void HaltScripted()
    {
        _speed = Vector2.Zero;
        _state = State.Normal;
        _dashTimer = 0f;
        _dashTrailTimer = 0f;
        _dashFreezeTimer = 0f;
        _dashAttackTimer = 0f;
        _dashDir = Vector2.Zero;
        _varJumpTimer = 0f;
        _forceMoveX = 0;
        _forceMoveXTimer = 0f;
        _hopWaitX = 0;
        _hopWaitXSpeed = 0f;
        _ducking = false;
        _onGround = false;
        _againstLeftWall = false;
        _againstRightWall = false;
        _againstCeiling = false;
    }

    internal static void Reset()
    {
        _speed = Vector2.Zero;
        _state = State.Normal;
        _maxDashes = DefaultMaxDashes;
        _dashes = _maxDashes;
        _lastVisualDashes = -1;
        _stamina = ClimbMaxStamina;
        _climbNoMoveTimer = 0f;
        _lastClimbMove = 0;
        _wallBoostTimer = 0f;
        _wallBoostDir = 0;
        _jumpGraceTimer = 0f;
        _varJumpTimer = 0f;
        _varJumpSpeed = 0f;
        _autoJump = false;
        _dashCooldownTimer = 0f;
        _dashRefillCooldownTimer = 0f;
        _dashAttackTimer = 0f;
        _dashTimer = 0f;
        _dashTrailTimer = 0f;
        _dashDir = Vector2.Zero;
        _beforeDashSpeed = Vector2.Zero;
        _lastAim = Vector2.Right;
        _wasDashB = false;
        _dashAwaitFirstFrame = false;
        _dashStartedOnGround = false;
        _dashFreezeTimer = 0f;
        _ducking = false;
        _wallSpeedRetentionTimer = 0f;
        _wallSpeedRetained = 0f;
        _maxFall = MaxFall;
        _wallSlideTimer = WallSlideTime;
        _jumpBufferTimer = 0f;
        _jumpWasDown = false;
        _dashWasDown = false;
        _facing = 1;
        _forceMoveX = 0;
        _forceMoveXTimer = 0f;
        _hopWaitX = 0;
        _hopWaitXSpeed = 0f;
        _onGround = false;
        _wasOnGround = false;
        _againstLeftWall = false;
        _againstRightWall = false;
        _againstCeiling = false;
        IgnoreArenaBounds = false;
        ResetWorldScale();
        DanmakuBlueSoulDashFx.Reset();
    }

    internal static void Tick(DanmakuSoul soul, double delta)
    {
        if (!IsActive || !soul.ParticipatesInDanmaku || !soul.IsBoundToLocalPlayer())
            return;

        if (!GodotObject.IsInstanceValid(soul.Node))
            return;

        var dt = (float)delta;
        SyncMovementCollider(soul);

        ReadJumpBuffer();
        DanmakuBlueSoulDashFx.Tick(dt);
        DanmakuBlueSoulDashFx.TickJumpRipples(soul, dt);

        if (_dashFreezeTimer > 0f)
        {
            _dashFreezeTimer = Mathf.Max(0f, _dashFreezeTimer - dt);
            SyncDashVisual(soul);
            return;
        }

        UpdateLastAim();
        TickSharedTimers(dt);
        TickWallSpeedRetention(soul, dt);
        TickHopWait(soul);

        _wasOnGround = _onGround;

        switch (_state)
        {
            case State.Dash:
                TickDash(soul, dt);
                break;
            case State.Climb:
                TickClimb(soul, dt);
                break;
            default:
                TickNormal(soul, dt);
                break;
        }

        if (_dashFreezeTimer > 0f)
        {
            _dashFreezeTimer = Mathf.Max(0f, _dashFreezeTimer - dt);
            SyncDashVisual(soul);
            return;
        }

        SyncMovementCollider(soul);
        TryDashFloorSnap(soul);

        // Celeste：下落且能起身则取消蹲姿（在 MoveH/V 之前）。
        if (_speed.Y > 0f && !_onGround && CanUnDuck(soul))
            _ducking = false;

        SyncMovementCollider(soul);

        MoveAndCollide(soul, dt);

        if (_onGround && !_wasOnGround)
            TryConsumeJumpBuffer();

        if (_onGround && _state != State.Climb)
        {
            _autoJump = false;
            _stamina = ClimbMaxStamina;
            _wallSlideTimer = WallSlideTime;
            if (_dashRefillCooldownTimer <= 0f)
                RefillDash();
        }

        SyncDashVisual(soul);
    }

    private static float S(float celesteUnits) => celesteUnits * WorldScale;

    private static void SyncDashVisual(DanmakuSoul soul)
    {
        if (_lastVisualDashes == _dashes)
            return;

        var texture = DanmakuBlueSoulAssets.HeartForDashes(_dashes);
        if (texture == null)
            return;

        soul.ApplyExternalSoulTexture(texture);
        _lastVisualDashes = _dashes;
    }

    private static bool RefillDash()
    {
        if (_dashes >= _maxDashes)
            return false;

        _dashes = _maxDashes;
        return true;
    }

    private static void TickSharedTimers(float dt)
    {
        if (_jumpGraceTimer > 0f)
            _jumpGraceTimer = Mathf.Max(0f, _jumpGraceTimer - dt);
        if (_varJumpTimer > 0f)
            _varJumpTimer = Mathf.Max(0f, _varJumpTimer - dt);
        if (_dashCooldownTimer > 0f)
            _dashCooldownTimer = Mathf.Max(0f, _dashCooldownTimer - dt);
        if (_dashRefillCooldownTimer > 0f)
            _dashRefillCooldownTimer = Mathf.Max(0f, _dashRefillCooldownTimer - dt);
        if (_dashAttackTimer > 0f)
            _dashAttackTimer = Mathf.Max(0f, _dashAttackTimer - dt);
        if (_jumpBufferTimer > 0f)
            _jumpBufferTimer = Mathf.Max(0f, _jumpBufferTimer - dt);
        if (_forceMoveXTimer > 0f)
            _forceMoveXTimer = Mathf.Max(0f, _forceMoveXTimer - dt);

        // WallBoost：攀爬跳后短时按离墙方向 → 转墙跳并返还耐力
        if (_wallBoostTimer > 0f)
        {
            _wallBoostTimer = Mathf.Max(0f, _wallBoostTimer - dt);
            if (GetMoveX() == _wallBoostDir)
            {
                _speed.X = S(WallJumpHSpeed) * _wallBoostDir;
                _stamina += ClimbJumpCost;
                _wallBoostTimer = 0f;
            }
        }

        if (_onGround)
            _jumpGraceTimer = JumpGraceTime;
    }

    private static void UpdateLastAim()
    {
        var move = ReadMove();
        if (move == Vector2.Zero)
        {
            _lastAim = new Vector2(_facing, 0f);
            return;
        }

        var ax = move.X == 0f ? 0 : Math.Sign(move.X);
        var ay = move.Y == 0f ? 0 : Math.Sign(move.Y);
        var aim = new Vector2(ax, ay);
        _lastAim = aim.LengthSquared() > 1.5f ? aim.Normalized() : aim;
    }

    private static void ReadJumpBuffer()
    {
        var jumpDown = IsJumpHeld();
        if (jumpDown && !_jumpWasDown)
            _jumpBufferTimer = JumpBufferTime;
        _jumpWasDown = jumpDown;
    }

    private static int GetMoveX()
    {
        if (_forceMoveXTimer > 0f)
            return _forceMoveX;

        var move = ReadMove();
        return move.X == 0f ? 0 : Math.Sign(move.X);
    }

    private static int GetMoveY()
    {
        var move = ReadMove();
        return move.Y == 0f ? 0 : Math.Sign(move.Y);
    }

    /// <summary>dir &gt; 0 右侧有墙（Celeste <c>WallJumpCheck(1)</c>），dir &lt; 0 左侧。</summary>
    private static bool WallJumpCheck(DanmakuSoul soul, int dir)
    {
        if (dir == 0)
            return false;

        var wallDist = S(WallJumpCheckDist);
        var pos = soul.Node.Position;
        if (soul.HasPolygonPlayable)
        {
            if (soul.IsAgainstPolygonWall(dir, wallDist))
                return true;
        }
        else if (!IgnoreArenaBounds)
        {
            if (dir > 0)
            {
                if (_allowedBounds.End.X - pos.X <= wallDist)
                    return true;
            }
            else if (pos.X - _allowedBounds.Position.X <= wallDist)
            {
                return true;
            }
        }

        var movement = soul.GetMovementBoundsInNode();
        var world = new Rect2(pos + movement.Position, movement.Size);
        var againstLeft = false;
        var againstRight = false;
        DanmakuParkourSolids.ProbeWallContacts(world, wallDist, ref againstLeft, ref againstRight);
        return dir > 0 ? againstRight : againstLeft;
    }

    /// <summary>
    /// 蔚蓝 <c>ClimbCheck</c>：碰撞箱朝墙移 1 像素后是否碰到实心。
    /// 抓墙不把人吸到墙上。
    /// </summary>
    private static bool ClimbCheck(DanmakuSoul soul, int dir, float yAddPx = 0f)
    {
        if (dir == 0)
            return false;

        var movement = soul.GetMovementBoundsInNode();
        return DanmakuParkourSolids.IntersectsMovement(
            soul.Node.Position + new Vector2(S(dir), S(yAddPx)),
            movement);
    }

    private static bool FacingWallContact() =>
        _facing > 0 ? _againstRightWall : _againstLeftWall;

    private static void TickNormal(DanmakuSoul soul, float dt)
    {
        // 抓墙进入 Climb（对齐 NormalUpdate）
        if (IsGrabHeld() && !IsTired && !(_onGround && GetMoveY() == 1) && CanUnDuck(soul))
        {
            if (_speed.Y >= 0f && Math.Sign(_speed.X) != -_facing)
            {
                if (ClimbCheck(soul, _facing))
                {
                    BeginClimb(soul);
                    return;
                }

                // 墙沿略高于头顶时，最多上移 2 像素再抓。不改水平位置。
                if (GetMoveY() < 1)
                {
                    for (var i = 1; i <= (int)ClimbUpCheckDist; i++)
                    {
                        if (!ClimbCheck(soul, _facing, -i))
                            continue;

                        var lifted = soul.Node.Position + new Vector2(0f, S(-i));
                        if (DanmakuParkourSolids.IntersectsMovement(lifted, soul.GetMovementBoundsInNode()))
                            continue;

                        soul.Node.Position = lifted;
                        BeginClimb(soul);
                        return;
                    }
                }
            }
        }

        if (CanStartDash())
        {
            BeginDash(soul);
            return;
        }

        var moveX = GetMoveX();
        if (moveX != 0)
            _facing = moveX;

        var moveY = GetMoveY();
        var crouchHeld = _onGround && moveY == 1 && _speed.Y >= 0f;
        if (crouchHeld)
            _ducking = true;
        else if (_ducking && _onGround && moveY != 1 && CanUnDuck(soul))
            _ducking = false;

        if (_ducking && _onGround)
        {
            _speed.X = Approach(_speed.X, 0f, S(DuckFriction) * dt);
        }
        else
        {
            var mult = _onGround ? 1f : AirMult;
            var max = S(MaxRun);
            if (Mathf.Abs(_speed.X) > max && Math.Sign(_speed.X) == moveX)
                _speed.X = Approach(_speed.X, max * moveX, S(RunReduce) * mult * dt);
            else
                _speed.X = Approach(_speed.X, max * moveX, S(RunAccel) * mult * dt);
        }
        if (moveY > 0 && _speed.Y >= S(MaxFall))
            _maxFall = Approach(_maxFall, S(FastMaxFall), S(FastMaxAccel) * dt);
        else
            _maxFall = Approach(_maxFall, S(MaxFall), S(FastMaxAccel) * dt);

        if (!_onGround)
        {
            var fallCap = _maxFall;
            var wallSlideDir = 0;

            // 对齐：朝墙按住 或 无水平输入但按住抓墙，且未下蹲快落
            if ((moveX == _facing || (moveX == 0 && IsGrabHeld())) && moveY != 1)
            {
                if (_speed.Y >= 0f && _wallSlideTimer > 0f && FacingWallContact() && CanUnDuck(soul))
                {
                    _ducking = false;
                    wallSlideDir = _facing;
                }
            }

            if (wallSlideDir != 0)
            {
                _wallSlideTimer = Mathf.Max(0f, _wallSlideTimer - dt);
                fallCap = Mathf.Lerp(S(MaxFall), S(WallSlideStartMax), _wallSlideTimer / WallSlideTime);
            }

            var gravMult = Mathf.Abs(_speed.Y) < S(HalfGravThreshold) && (IsJumpHeld() || _autoJump)
                ? 0.5f
                : 1f;
            _speed.Y = Approach(_speed.Y, fallCap, S(Gravity) * gravMult * dt);
        }
        else if (_speed.Y > 0f)
        {
            _speed.Y = 0f;
        }

        if (_varJumpTimer > 0f)
        {
            if (_autoJump || IsJumpHeld())
                _speed.Y = Mathf.Min(_speed.Y, _varJumpSpeed);
            else
                _varJumpTimer = 0f;
        }

        if (_jumpBufferTimer > 0f)
            TryJumpFromNormal(soul);
    }

    private static void BeginClimb(DanmakuSoul soul)
    {
        _state = State.Climb;
        _ducking = false;
        _wallSpeedRetentionTimer = 0f;
        _autoJump = false;
        _speed.X = 0f;
        _speed.Y *= ClimbGrabYMult;
        _wallSlideTimer = WallSlideTime;
        _climbNoMoveTimer = ClimbNoMoveTime;
        _wallBoostTimer = 0f;
        _lastClimbMove = 0;
    }

    private static void EndClimb()
    {
        _state = State.Normal;
        _climbNoMoveTimer = 0f;
        _lastClimbMove = 0;
    }

    private static void TickClimb(DanmakuSoul soul, float dt)
    {
        _climbNoMoveTimer = Mathf.Max(0f, _climbNoMoveTimer - dt);

        if (_onGround)
            _stamina = ClimbMaxStamina;

        // 攀爬中跳跃
        if (_jumpBufferTimer > 0f && CanUnDuck(soul))
        {
            var moveX = GetMoveX();
            if (moveX == -_facing)
                DoWallJump(-_facing);
            else
                DoClimbJump();

            EndClimb();
            return;
        }

        if (CanStartDash())
        {
            EndClimb();
            BeginDash(soul);
            return;
        }

        // 松抓
        if (!IsGrabHeld())
        {
            EndClimb();
            return;
        }

        // 失去墙面。头顶有实心，或朝墙里 8 像素能碰到墙沿上的刺，就只松手。
        if (!SolidOnePixelBeside(soul, _facing))
        {
            if (_speed.Y < 0f && !SolidAboveHead(soul) && !LedgeHopBlocked(soul))
                ClimbHop(soul);
            EndClimb();
            return;
        }

        float target = 0f;
        var trySlip = false;
        if (_climbNoMoveTimer <= 0f)
        {
            var moveY = GetMoveY();
            if (moveY < 0)
            {
                target = ClimbUpSpeed;
                // 蔚蓝只在手已经越过墙沿（SlipCheck(-1)）时，才让 LedgeBlocker 停住上爬。
                if (SolidAboveHead(soul) || (LedgeHopBlocked(soul) && SlipCheck(soul, -1f)))
                {
                    if (_speed.Y < 0f)
                        _speed.Y = 0f;
                    target = 0f;
                    trySlip = true;
                }
                else if (SlipCheck(soul))
                {
                    ClimbHop(soul);
                    EndClimb();
                    return;
                }
            }
            else if (moveY > 0)
            {
                target = ClimbDownSpeed;
                if (_onGround)
                {
                    if (_speed.Y > 0f)
                        _speed.Y = 0f;
                    target = 0f;
                }
            }
            else
            {
                trySlip = true;
            }
        }
        else
        {
            trySlip = true;
        }

        _lastClimbMove = Math.Sign(target);

        if (trySlip && SlipCheck(soul))
            target = ClimbSlipSpeed;

        _speed.Y = Approach(_speed.Y, S(target), S(ClimbAccel) * dt);
        _speed.X = 0f;

        // 下攀限制：脚底下方若无「墙脚」支撑则不允许继续正下落（框内简化：靠贴墙）
        if (GetMoveY() != 1 && _speed.Y > 0f && !SolidOnePixelBeside(soul, _facing))
            _speed.Y = 0f;

        // 耐力
        if (_climbNoMoveTimer <= 0f)
        {
            if (_lastClimbMove < 0)
                _stamina -= ClimbUpCost * dt;
            else if (_lastClimbMove == 0)
                _stamina -= ClimbStillCost * dt;
        }

        if (_stamina <= 0f)
        {
            _stamina = 0f;
            EndClimb();
        }
    }

    /// <summary>
    /// 蔚蓝 <c>SlipCheck</c>：朝向一侧、头顶往下 4 像素和头顶角都没有实心，手已经越过墙沿。
    /// </summary>
    private static bool SlipCheck(DanmakuSoul soul, float addY = 0f)
    {
        var movement = soul.GetMovementBoundsInNode();
        var world = new Rect2(soul.Node.Position + movement.Position, movement.Size);
        var y = world.Position.Y + S(4f + addY);
        var at = _facing > 0
            ? new Vector2(world.End.X, y)
            : new Vector2(world.Position.X - S(1f), y);
        var above = at + new Vector2(0f, S(-4f + addY));
        return !DanmakuParkourSolids.ContainsPoint(at) && !DanmakuParkourSolids.ContainsPoint(above);
    }

    /// <summary>
    /// 蔚蓝 <c>LedgeBlocker.HopBlockCheck</c>：朝抓墙方向挪 8 像素，看会不会碰到带阻挡的刺或圆刺。
    /// 墙侧面的圆刺在这个位置外面，不会把整面墙的上爬停掉。
    /// </summary>
    private static bool LedgeHopBlocked(DanmakuSoul soul)
    {
        var host = DanmakuCelesteRoomHost.Active;
        if (host == null || _facing == 0)
            return false;

        var movement = soul.GetMovementBoundsInNode();
        var world = new Rect2(soul.Node.Position + movement.Position, movement.Size);
        world.Position += new Vector2(S(8f) * _facing, 0f);
        return host.OverlapsLedgeBlocker(world);
    }

    /// <summary>
    /// 头顶这段高度里有实心就不翻。只测头顶上方，不算身侧还贴着的墙。
    /// </summary>
    private static bool SolidAboveHead(DanmakuSoul soul)
    {
        const float clearance = 8f;
        var movement = soul.GetMovementBoundsInNode();
        var world = new Rect2(soul.Node.Position + movement.Position, movement.Size);
        var height = S(clearance);
        var above = new Rect2(world.Position.X + 1f, world.Position.Y - height, Mathf.Max(1f, world.Size.X - 2f), height);
        return DanmakuParkourSolids.IntersectsBlocking(above);
    }

    /// <summary>碰撞箱朝 <paramref name="dir"/> 移 1 像素是否还挨着实心。</summary>
    private static bool SolidOnePixelBeside(DanmakuSoul soul, int dir)
    {
        if (dir == 0)
            return false;

        var movement = soul.GetMovementBoundsInNode();
        return DanmakuParkourSolids.IntersectsMovement(
            soul.Node.Position + new Vector2(S(dir), 0f),
            movement);
    }

    private static void ClimbHop(DanmakuSoul soul)
    {
        if (SolidOnePixelBeside(soul, _facing))
        {
            _hopWaitX = _facing;
            _hopWaitXSpeed = S(ClimbHopX) * _facing;
        }
        else
        {
            _hopWaitX = 0;
            _speed.X = S(ClimbHopX) * _facing;
        }

        _speed.Y = Mathf.Min(_speed.Y, S(ClimbHopY));
        _forceMoveX = 0;
        _forceMoveXTimer = ClimbHopForceTime;
        DanmakuBlueSoulSounds.PlayJump();
    }

    /// <summary>蔚蓝 <c>hopWaitX</c>：身体还贴着墙时不给水平速度，离开后再送上去。</summary>
    private static void TickHopWait(DanmakuSoul soul)
    {
        if (_hopWaitX == 0)
            return;

        if (Math.Sign(_speed.X) == -_hopWaitX || _speed.Y > 0f)
        {
            _hopWaitX = 0;
            return;
        }

        if (SolidOnePixelBeside(soul, _hopWaitX))
            return;

        _speed.X = _hopWaitXSpeed;
        _hopWaitX = 0;
    }

    private static void DoClimbJump()
    {
        _jumpBufferTimer = 0f;
        _jumpGraceTimer = 0f;
        _stamina -= ClimbJumpCost;
        _wallBoostDir = -_facing;
        _wallBoostTimer = ClimbJumpBoostTime;

        _varJumpTimer = VarJumpTime;
        _autoJump = false;
        _dashAttackTimer = 0f;
        _wallSlideTimer = WallSlideTime;

        if (GetMoveX() == 0)
        {
            // 纯攀爬跳：竖直为主，略带离墙
            _speed.X = S(JumpHBoost) * -_facing * 0.25f;
        }

        _speed.Y = S(JumpSpeed);
        _varJumpSpeed = _speed.Y;
        DanmakuBlueSoulSounds.PlayJump();
        DanmakuBlueSoulDashFx.BeginJumpRipples(sustained: false);
    }

    private static void TryJumpFromNormal(DanmakuSoul soul)
    {
        if (_jumpGraceTimer > 0f)
        {
            if (DashAttacking && _dashDir.Y == 0f && _dashDir.X != 0f)
                DoSuperJump();
            else
                DoJump();
            return;
        }

        if (!CanUnDuck(soul))
            return;

        if (WallJumpCheck(soul, 1))
        {
            if (DashAttacking && _dashDir.X == 0f && _dashDir.Y < 0f)
                DoSuperWallJump(-1);
            else
                DoWallJump(-1);
            return;
        }

        if (WallJumpCheck(soul, -1))
        {
            if (DashAttacking && _dashDir.X == 0f && _dashDir.Y < 0f)
                DoSuperWallJump(1);
            else
                DoWallJump(1);
        }
    }

    private static void TryConsumeJumpBuffer()
    {
        if (_jumpBufferTimer <= 0f)
            return;

        if (DashAttacking && _dashDir.Y == 0f && _dashDir.X != 0f)
            DoSuperJump();
        else
            DoJump();
    }

    private static void DoJump()
    {
        _jumpBufferTimer = 0f;
        _jumpGraceTimer = 0f;
        _varJumpTimer = VarJumpTime;
        _autoJump = false;
        _dashAttackTimer = 0f;
        _wallSlideTimer = WallSlideTime;
        _wallBoostTimer = 0f;
        _forceMoveXTimer = 0f;

        var moveX = GetMoveX();
        _speed.X += S(JumpHBoost) * moveX;
        _speed.Y = S(JumpSpeed);
        _varJumpSpeed = _speed.Y;
        DanmakuBlueSoulSounds.PlayJump();
    }

    private static void DoSuperJump()
    {
        _jumpBufferTimer = 0f;
        _jumpGraceTimer = 0f;
        _varJumpTimer = VarJumpTime;
        _autoJump = false;
        _dashAttackTimer = 0f;
        _wallSlideTimer = WallSlideTime;
        _wallBoostTimer = 0f;
        _forceMoveXTimer = 0f;

        _speed.X = S(SuperJumpH) * _facing;
        _speed.Y = S(JumpSpeed);

        if (_ducking)
        {
            _ducking = false;
            _speed.X *= DuckSuperJumpXMult;
            _speed.Y *= DuckSuperJumpYMult;
        }

        _varJumpSpeed = _speed.Y;
        DanmakuBlueSoulSounds.PlayJump();
        DanmakuBlueSoulDashFx.BeginJumpRipples(sustained: true);
    }

    private static void DoWallJump(int dir)
    {
        _jumpBufferTimer = 0f;
        _jumpGraceTimer = 0f;
        _varJumpTimer = VarJumpTime;
        _autoJump = false;
        _dashAttackTimer = 0f;
        _wallSlideTimer = WallSlideTime;
        _wallBoostTimer = 0f;
        _facing = dir;

        if (GetMoveX() != 0)
        {
            _forceMoveX = dir;
            _forceMoveXTimer = WallJumpForceTime;
        }

        _ducking = false;
        _speed.X = S(WallJumpHSpeed) * dir;
        _speed.Y = S(JumpSpeed);
        _varJumpSpeed = _speed.Y;
        DanmakuBlueSoulSounds.PlayWallJump(dir);
        DanmakuBlueSoulDashFx.BeginJumpRipples(sustained: false);
    }

    private static void DoSuperWallJump(int dir)
    {
        _jumpBufferTimer = 0f;
        _jumpGraceTimer = 0f;
        _varJumpTimer = SuperWallJumpVarTime;
        _autoJump = false;
        _dashAttackTimer = 0f;
        _wallSlideTimer = WallSlideTime;
        _wallBoostTimer = 0f;
        _forceMoveXTimer = 0f;
        _facing = dir;
        _ducking = false;

        _speed.X = S(SuperWallJumpH) * dir;
        _speed.Y = S(SuperWallJumpSpeed);
        _varJumpSpeed = _speed.Y;
        DanmakuBlueSoulSounds.PlayWallJump(dir);
        DanmakuBlueSoulDashFx.BeginJumpRipples(sustained: true);
    }

    private static bool CanStartDash()
    {
        var dashDown = IsDashHeld();
        var pressed = dashDown && !_dashWasDown;
        _dashWasDown = dashDown;
        return pressed && _dashCooldownTimer <= 0f && _dashes > 0;
    }

    private static void BeginDash(DanmakuSoul soul)
    {
        _wasDashB = _dashes == 2;
        _dashes = Math.Max(0, _dashes - 1);

        _dashStartedOnGround = _onGround;
        _dashCooldownTimer = DashCooldown;
        _dashRefillCooldownTimer = DashRefillCooldown;
        _dashAttackTimer = DashAttackTime;
        _dashTrailTimer = 0f;
        _wallSlideTimer = WallSlideTime;
        _wallBoostTimer = 0f;
        _autoJump = false;
        _varJumpTimer = 0f;

        _beforeDashSpeed = _speed;
        _speed = Vector2.Zero;
        _dashDir = Vector2.Zero;

        _state = State.Dash;
        _dashAwaitFirstFrame = true;
        _dashTimer = DashTime;
        _wallSpeedRetentionTimer = 0f;

        if (!_onGround && _ducking && CanUnDuck(soul))
            _ducking = false;

        // 已在时停 / 强减速里时，再叠冻结帧会感觉像卡死。
        if (!DanmakuTimeStopController.IsActive && Engine.TimeScale > 0.25)
            _dashFreezeTimer = DashFreezeTime;
    }

    private static void TickDash(DanmakuSoul soul, float dt)
    {
        if (_dashAwaitFirstFrame)
        {
            _dashAwaitFirstFrame = false;
            ApplyDashSpeedFromAim(soul);
            _dashTrailTimer = DashTrailInterval;
        }

        if (_jumpBufferTimer > 0f && CanUnDuck(soul))
        {
            if (_dashDir.Y == 0f && _jumpGraceTimer > 0f)
            {
                DoSuperJump();
                EndDash(soul, applyEndSpeed: false);
                return;
            }

            if (_dashDir.X == 0f && _dashDir.Y < 0f)
            {
                if (WallJumpCheck(soul, 1))
                {
                    DoSuperWallJump(-1);
                    EndDash(soul, applyEndSpeed: false);
                    return;
                }

                if (WallJumpCheck(soul, -1))
                {
                    DoSuperWallJump(1);
                    EndDash(soul, applyEndSpeed: false);
                    return;
                }
            }
            else
            {
                if (WallJumpCheck(soul, 1))
                {
                    DoWallJump(-1);
                    EndDash(soul, applyEndSpeed: false);
                    return;
                }

                if (WallJumpCheck(soul, -1))
                {
                    DoWallJump(1);
                    EndDash(soul, applyEndSpeed: false);
                    return;
                }
            }
        }

        // Celeste DashUpdate 不会因按住抓墙进入攀爬；否则抓墙上冲会立刻被抓回去，蹭墙跳做不出来。

        if (_dashTrailTimer > 0f)
        {
            _dashTrailTimer -= dt;
            if (_dashTrailTimer <= 0f)
            {
                DanmakuBlueSoulDashFx.SpawnTrail(soul, _wasDashB);
                _dashTrailTimer = DashTrailInterval;
            }
        }

        if (_dashDir != Vector2.Zero)
            DanmakuBlueSoulDashFx.TickDashStreaks(soul, _dashDir, dt, _wasDashB);

        _dashTimer -= dt;
        if (_dashTimer <= 0f)
            EndDash(soul, applyEndSpeed: true);
    }

    private static void ApplyDashSpeedFromAim(DanmakuSoul soul)
    {
        var dir = _lastAim;
        if (dir == Vector2.Zero)
            dir = new Vector2(_facing, 0f);

        var newSpeed = dir * S(DashSpeed);
        if (Math.Sign(_beforeDashSpeed.X) == Math.Sign(newSpeed.X)
            && Mathf.Abs(_beforeDashSpeed.X) > Mathf.Abs(newSpeed.X))
            newSpeed.X = _beforeDashSpeed.X;

        _speed = newSpeed;
        _dashDir = dir;
        if (_dashDir.X != 0f)
            _facing = Math.Sign(_dashDir.X);

        if (_onGround)
            TryConvertDashSlide(ref _speed.X, ref _speed.Y);

        DanmakuBlueSoulSounds.PlayDash(_dashDir, _wasDashB, _facing);
        DanmakuBlueSoulDashFx.OnDashLaunch(soul, _dashDir, _wasDashB);
    }

    private static void EndDash(DanmakuSoul soul, bool applyEndSpeed)
    {
        if (applyEndSpeed)
            DanmakuBlueSoulDashFx.SpawnTrail(soul, _wasDashB);

        _state = State.Normal;
        _dashAwaitFirstFrame = false;
        _autoJump = true;

        if (!applyEndSpeed)
            return;

        if (_dashDir.Y <= 0f)
            _speed = _dashDir * S(EndDashSpeed);
        if (_speed.Y < 0f)
            _speed.Y *= EndDashUpMult;
    }

    private static void MoveAndCollide(DanmakuSoul soul, float dt)
    {
        var allowed = _allowedBounds;
        var pos = soul.Node.Position;
        var movementInNode = soul.GetMovementBoundsInNode();
        var wallDist = S(WallJumpCheckDist);
        var speedX = _speed.X;
        var speedY = _speed.Y;
        var speedXBefore = speedX;
        var speedYIncoming = speedY;
        var wasGoingUp = speedY < 0f;
        var wasGoingDown = speedY > 0f;
        var groundedAtMove = speedY >= 0f && IsOnGroundAt(pos.X, pos.Y, movementInNode, allowed);

        _againstLeftWall = false;
        _againstRightWall = false;
        _againstCeiling = false;
        _onGround = false;

        // —— X：框壁 + 跑酷实心（撞角成功则保留速度；否则撞墙速度保留）——
        var yAfterX = pos.Y;
        var nextX = pos.X + speedX * dt;
        if (!IgnoreArenaBounds)
        {
            if (nextX <= allowed.Position.X)
            {
                nextX = allowed.Position.X;
                if (speedX < 0f)
                    speedX = 0f;
                _againstLeftWall = true;
            }
            else if (nextX >= allowed.End.X)
            {
                nextX = allowed.End.X;
                if (speedX > 0f)
                    speedX = 0f;
                _againstRightWall = true;
            }
        }

        nextX = DanmakuParkourSolids.ResolveX(
            pos.X,
            nextX,
            yAfterX,
            movementInNode,
            ref speedX,
            ref _againstLeftWall,
            ref _againstRightWall);

        if (Math.Abs(speedXBefore) > 0.01f && Mathf.IsEqualApprox(speedX, 0f))
        {
            if (TryDashHorizontalCorner(
                    soul,
                    ref nextX,
                    ref yAfterX,
                    speedXBefore,
                    groundedAtMove,
                    ref movementInNode,
                    ref allowed))
            {
                speedX = speedXBefore;
            }
            else
            {
                RetainWallSpeed(speedXBefore);
                speedX = 0f;
                _dashAttackTimer = 0f;
            }
        }

        // —— Y：框壁 + 跑酷实心 ——
        var speedYBeforeCeil = speedY;
        var nextY = yAfterX + speedY * dt;
        if (!IgnoreArenaBounds)
        {
            if (nextY <= allowed.Position.Y)
            {
                nextY = allowed.Position.Y;
                _againstCeiling = true;
            }
            else if (nextY >= allowed.End.Y)
            {
                nextY = allowed.End.Y;
                if (speedY >= 0f)
                    speedY = 0f;
                _onGround = true;
            }
        }

        nextY = DanmakuParkourSolids.ResolveY(
            yAfterX,
            nextY,
            nextX,
            movementInNode,
            ref speedY,
            ref _onGround,
            ref _againstCeiling);

        // Celeste OnCollideV：向上撞角修正；失败才清速度 / 按 CeilingVarJumpGrace 切变跳
        if (wasGoingUp && _againstCeiling)
        {
            if (TryUpwardCornerCorrection(
                    ref nextX,
                    ref nextY,
                    speedXBefore: speedX,
                    movementInNode,
                    allowed))
            {
                _againstCeiling = false;
                speedY = speedYBeforeCeil;
            }
            else
            {
                speedY = 0f;
                if (_varJumpTimer < VarJumpTime - CeilingVarJumpGrace)
                    _varJumpTimer = 0f;
            }
        }

        var next = new Vector2(nextX, nextY);

        if (soul.HasPolygonPlayable)
        {
            soul.Node.Position = next;
            soul.ResolvePolygonCollision(
                ref speedX,
                ref speedY,
                ref _onGround,
                ref _againstLeftWall,
                ref _againstRightWall,
                ref _againstCeiling);
            next = soul.Node.Position;
        }

        if (!soul.HasPolygonPlayable && !_onGround && speedY >= 0f && !IgnoreArenaBounds && allowed.End.Y - next.Y <= 0.5f)
        {
            next.Y = allowed.End.Y;
            speedY = 0f;
            _onGround = true;
        }

        var slippedDashCorner = false;
        if (_onGround && wasGoingDown)
        {
            if (TryDashVerticalCorner(ref next.X, ref next.Y, speedX, movementInNode, allowed))
            {
                speedY = speedYIncoming;
                _onGround = false;
                slippedDashCorner = true;
            }
            else
                TryConvertDashSlide(ref speedX, ref speedY);
        }

        if (!soul.HasPolygonPlayable && !IgnoreArenaBounds)
        {
            if (next.X - allowed.Position.X <= wallDist)
                _againstLeftWall = true;
            if (allowed.End.X - next.X <= wallDist)
                _againstRightWall = true;
            if (next.Y - allowed.Position.Y <= wallDist)
                _againstCeiling = true;
        }

        var movementWorld = new Rect2(next + movementInNode.Position, movementInNode.Size);
        DanmakuParkourSolids.ProbeWallContacts(movementWorld, wallDist, ref _againstLeftWall, ref _againstRightWall);
        DanmakuParkourSolids.ProbeVerticalContacts(movementWorld, 0.5f, ref _onGround, ref _againstCeiling);
        if (slippedDashCorner && !IsOnGroundAt(next.X, next.Y, movementInNode, allowed))
            _onGround = false;

        _speed = new Vector2(speedX, speedY);
        soul.Node.Position = next;
    }

    /// <summary>Celeste <c>WallSpeedRetention</c>：撞墙后短时若前方 1 格变空则还原水平速度。</summary>
    private static void TickWallSpeedRetention(DanmakuSoul soul, float dt)
    {
        if (_wallSpeedRetentionTimer <= 0f)
            return;

        if (Math.Sign(_speed.X) == -Math.Sign(_wallSpeedRetained))
        {
            _wallSpeedRetentionTimer = 0f;
            return;
        }

        var dir = Math.Sign(_wallSpeedRetained);
        if (dir == 0)
        {
            _wallSpeedRetentionTimer = 0f;
            return;
        }

        var pos = soul.Node.Position;
        var movement = soul.GetMovementBoundsInNode();
        if (IsMovementPositionFree(pos.X + dir * S(1f), pos.Y, movement, _allowedBounds))
        {
            _speed.X = _wallSpeedRetained;
            _wallSpeedRetentionTimer = 0f;
            return;
        }

        _wallSpeedRetentionTimer = Mathf.Max(0f, _wallSpeedRetentionTimer - dt);
    }

    private static void RetainWallSpeed(float speedX)
    {
        if (_wallSpeedRetentionTimer > 0f)
            return;

        _wallSpeedRetained = speedX;
        _wallSpeedRetentionTimer = WallSpeedRetentionTime;
    }

    /// <summary>水平冲刺且 <c>DashDir.Y == 0</c> 时，脚下 3 格内有地面则吸附（Celeste <c>DashVFloorSnapDist</c>）。</summary>
    private static void TryDashFloorSnap(DanmakuSoul soul)
    {
        if (_onGround || !DashAttacking || _dashDir.Y != 0f)
            return;

        var snap = S(DashVFloorSnapDist);
        var pos = soul.Node.Position;
        var movement = soul.GetMovementBoundsInNode();
        var allowed = _allowedBounds;
        var wouldHitArena = !IgnoreArenaBounds && pos.Y + snap >= allowed.End.Y;
        if (!wouldHitArena && !DanmakuParkourSolids.IsSolidBelow(pos, movement, snap))
            return;

        var dummy = 0f;
        var onGround = false;
        var againstCeiling = false;
        var nextY = IgnoreArenaBounds ? pos.Y + snap : Mathf.Min(pos.Y + snap, allowed.End.Y);
        nextY = DanmakuParkourSolids.ResolveY(
            pos.Y,
            nextY,
            pos.X,
            movement,
            ref dummy,
            ref onGround,
            ref againstCeiling);
        soul.Node.Position = new Vector2(pos.X, nextY);
    }

    /// <summary>
    /// 冲刺水平撞角：贴地时可钻入矮洞并蹲下；否则上下各试 4 格再水平挤 1 格。
    /// </summary>
    private static bool TryDashHorizontalCorner(
        DanmakuSoul soul,
        ref float x,
        ref float y,
        float speedXBefore,
        bool groundedAtMove,
        ref Rect2 movementInNode,
        ref Rect2 allowed)
    {
        if (_state != State.Dash)
            return false;

        var dir = Math.Sign(speedXBefore);
        if (dir == 0)
            return false;

        var step = S(1f);
        if (groundedAtMove && DuckFreeAt(soul, x + dir * step, y))
        {
            _ducking = true;
            soul.SetPhysicsDucking(true);
            movementInNode = soul.GetMovementBoundsInNode();
            allowed = soul.GetAllowedNodePositionRect();
            _allowedBounds = allowed;
            return true;
        }

        if (!Mathf.IsEqualApprox(_speed.Y, 0f) || Mathf.IsEqualApprox(speedXBefore, 0f))
            return false;

        for (var i = 1; i <= DashCornerCorrection; i++)
        {
            for (var j = 1; j >= -1; j -= 2)
            {
                var testX = x + dir * step;
                var testY = y + i * j * step;
                if (!IsMovementPositionFree(testX, testY, movementInNode, allowed))
                    continue;

                x = testX;
                y = testY;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 空中起冲后落地撞角：左右最多 4 格滑出平台沿，再下移 1 格，保留竖直速度。
    /// </summary>
    private static bool TryDashVerticalCorner(
        ref float x,
        ref float y,
        float speedX,
        Rect2 movementInNode,
        Rect2 allowed)
    {
        if (_state != State.Dash || _dashStartedOnGround)
            return false;

        var step = S(1f);
        if (speedX <= 0f
            && TryDashVerticalCornerDir(ref x, ref y, -1, step, movementInNode, allowed))
            return true;

        if (speedX >= 0f
            && TryDashVerticalCornerDir(ref x, ref y, 1, step, movementInNode, allowed))
            return true;

        return false;
    }

    private static bool TryDashVerticalCornerDir(
        ref float x,
        ref float y,
        int dir,
        float step,
        Rect2 movementInNode,
        Rect2 allowed)
    {
        for (var i = 1; i <= DashCornerCorrection; i++)
        {
            var testX = x + dir * i * step;
            if (IsOnGroundAt(testX, y, movementInNode, allowed))
                continue;
            if (!IsMovementPositionFree(testX, y, movementInNode, allowed))
                continue;

            var testY = y + step;
            if (!IsMovementPositionFree(testX, testY, movementInNode, allowed))
                continue;

            x = testX;
            y = testY;
            return true;
        }

        return false;
    }

    private static void SyncMovementCollider(DanmakuSoul soul)
    {
        // A buffered hyper or wall grab can end the crouch while the heart is
        // still under a low ceiling. Expanding inside the rock would cause the
        // horizontal overlap resolver to shove the heart through the next wall.
        if (!_ducking && soul.GetMovementBoundsInNode().Size.Y < soul.GetStandingMovementBoundsInNode().Size.Y
            && !StandingFits(soul))
            _ducking = true;

        soul.SetPhysicsDucking(_ducking);
        _allowedBounds = soul.GetAllowedNodePositionRect();
    }

    private static bool CanUnDuck(DanmakuSoul soul) => !_ducking || StandingFits(soul);

    private static bool StandingFits(DanmakuSoul soul)
    {
        var standing = soul.GetStandingMovementBoundsInNode();
        var allowed = soul.GetAllowedNodePositionRectFor(standing);
        var pos = soul.Node.Position;
        return IsMovementPositionFree(pos.X, pos.Y, standing, allowed);
    }

    private static bool DuckFreeAt(DanmakuSoul soul, float nodeX, float nodeY)
    {
        var duck = soul.GetDuckingMovementBoundsInNode();
        var allowed = soul.GetAllowedNodePositionRectFor(duck);
        return IsMovementPositionFree(nodeX, nodeY, duck, allowed);
    }

    private static bool IsOnGroundAt(float nodeX, float nodeY, Rect2 movementInNode, Rect2 allowed)
    {
        if (!IgnoreArenaBounds && nodeY >= allowed.End.Y - 0.5f)
            return true;

        var world = new Rect2(new Vector2(nodeX, nodeY) + movementInNode.Position, movementInNode.Size);
        var onGround = false;
        var againstCeiling = false;
        DanmakuParkourSolids.ProbeVerticalContacts(world, S(1f), ref onGround, ref againstCeiling);
        return onGround;
    }

    /// <summary>
    /// 斜下冲碰到地面时转为水平 Dash Slide，并进入 duck（随后超级跳为 hyper）。
    /// </summary>
    private static void TryConvertDashSlide(ref float speedX, ref float speedY)
    {
        if (_dashDir.X == 0f || _dashDir.Y <= 0f)
            return;

        _dashDir = new Vector2(Math.Sign(_dashDir.X), 0f);
        speedY = 0f;
        speedX *= DodgeSlideSpeedMult;
        _ducking = true;
    }

    /// <summary>
    /// Celeste 跳跃拐角修正：头顶撞到角时，左右试探最多 <see cref="UpwardCornerCorrection"/> 格并上移 1 格；
    /// 成功则绕开，保留向上速度（见 <c>OnCollideV</c> Corner Correction）。
    /// </summary>
    private static bool TryUpwardCornerCorrection(
        ref float x,
        ref float y,
        float speedXBefore,
        Rect2 movementInNode,
        Rect2 allowed)
    {
        var step = S(1f);

        if (speedXBefore <= 0f
            && TryUpwardCornerCorrectionDir(ref x, ref y, -1, step, movementInNode, allowed))
            return true;

        if (speedXBefore >= 0f
            && TryUpwardCornerCorrectionDir(ref x, ref y, 1, step, movementInNode, allowed))
            return true;

        return false;
    }

    private static bool TryUpwardCornerCorrectionDir(
        ref float x,
        ref float y,
        int dir,
        float step,
        Rect2 movementInNode,
        Rect2 allowed)
    {
        for (var i = 1; i <= UpwardCornerCorrection; i++)
        {
            var testX = x + dir * i * step;
            var testY = y - step;
            if (!IsMovementPositionFree(testX, testY, movementInNode, allowed))
                continue;

            x = testX;
            y = testY;
            return true;
        }

        return false;
    }

    private static bool IsMovementPositionFree(float nodeX, float nodeY, Rect2 movementInNode, Rect2 allowed)
    {
        if (!IgnoreArenaBounds)
        {
            if (nodeX < allowed.Position.X || nodeX > allowed.End.X)
                return false;
            if (nodeY < allowed.Position.Y || nodeY > allowed.End.Y)
                return false;
        }

        return !DanmakuParkourSolids.IntersectsMovement(new Vector2(nodeX, nodeY), movementInNode);
    }

    private static Vector2 ReadMove() => DanmakuInput.ReadMoveDirection();

    private static bool IsJumpHeld() => DanmakuInput.IsJumpHeld();

    private static bool IsDashHeld() => DanmakuInput.IsDashHeld();

    private static bool IsGrabHeld() => DanmakuInput.IsGrabHeld();

    private static float Approach(float value, float target, float maxDelta)
    {
        if (value > target)
            return Mathf.Max(value - maxDelta, target);
        return Mathf.Min(value + maxDelta, target);
    }
}
