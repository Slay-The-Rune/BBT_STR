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
    private static Session Data => SoulSimulation.State<Session>();

    private sealed class Session
    {
        internal float WorldScale = FeelScale;
        internal bool IgnoreArenaBounds;
        internal int MaxDashes = DefaultMaxDashes;
        internal Vector2 Speed;
        internal State State;
        internal int Dashes = DefaultMaxDashes;
        internal int LastVisualDashes = -1;
        internal float Stamina = ClimbMaxStamina;
        internal float ClimbNoMoveTimer;
        internal int LastClimbMove;
        internal float WallBoostTimer;
        internal int WallBoostDir;
        internal float JumpGraceTimer;
        internal float VarJumpTimer;
        internal float VarJumpSpeed;
        internal bool AutoJump;
        internal float DashCooldownTimer;
        internal float DashRefillCooldownTimer;
        internal float DashAttackTimer;
        internal float DashTimer;
        internal float DashTrailTimer;
        internal Vector2 DashDir;
        internal Vector2 BeforeDashSpeed;
        internal Vector2 LastAim = Vector2.Right;
        internal bool WasDashB;
        internal bool DashAwaitFirstFrame;
        internal bool DashStartedOnGround;
        internal float DashFreezeTimer;
        /// <summary>Dash Slide / 落地斜下冲转蹲滑，超级跳时走 hyper 倍率。</summary>
        internal bool Ducking;
        internal float WallSpeedRetentionTimer;
        internal float WallSpeedRetained;
        internal float MaxFall = DanmakuBlueSoulGameplay.MaxFall;
        internal float WallSlideTimer = WallSlideTime;
        internal float JumpBufferTimer;
        internal bool JumpWasDown;
        internal bool DashWasDown;
        internal int Facing = 1;
        internal int ForceMoveX;
        internal float ForceMoveXTimer;
        /// <summary>翻上墙沿时墙还在身侧，先记下方向，离开墙面再给水平速度。</summary>
        internal int HopWaitX;
        internal float HopWaitXSpeed;
        internal bool OnGround;
        internal bool WasOnGround;
        internal bool AgainstLeftWall;
        internal bool AgainstRightWall;
        internal bool AgainstCeiling;
        internal Rect2 AllowedBounds;
    }

    /// <summary>Celeste 像素 → 弹幕框像素。尖刺 / 平台一格边长 = 8 × 本值。</summary>
    internal const float FeelScale = 2.5f;

    /// <summary>本阶段实际倍率；默认 <see cref="FeelScale"/>。蔚蓝机位按 320×180 适配，优先保持 2.5。</summary>
    internal static float WorldScale { get => Data.WorldScale; private set => Data.WorldScale = value; }

    /// <summary>碰撞只认跑酷实心，框壁不再当成墙（房间缺口可走出战斗框）。</summary>
    internal static bool IgnoreArenaBounds { get => Data.IgnoreArenaBounds; set => Data.IgnoreArenaBounds = value; }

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

    private enum State
    {
        Normal,
        Climb,
        Dash,
    }

    private static bool DashAttacking => Data.DashAttackTimer > 0f;

    private static bool IsTired => CheckStamina < ClimbTiredThreshold;

    private static float CheckStamina =>
        Data.WallBoostTimer > 0f ? Data.Stamina + ClimbJumpCost : Data.Stamina;

    internal static bool IsActive =>
        DanmakuSoulColorOverride.TryGetActive(out var color) && color == DanmakuSoulColor.Blue;

    /// <summary>冲刺冻结帧：弹幕与魂位移停住，特效仍播。</summary>
    internal static bool IsDashFreezeActive => Data.DashFreezeTimer > 0f;

    internal static bool IsDashing => Data.State == State.Dash;

    internal static bool IsDashAttacking => DashAttacking;

    internal static bool IsClimbing => Data.State == State.Climb;

    internal static int Dashes => Data.Dashes;

    internal static Vector2 PhysicsSpeed
    {
        get => Data.Speed;
        set => Data.Speed = value;
    }

    internal static Vector2 LastAim => Data.LastAim == Vector2.Zero ? new Vector2(Data.Facing, 0f) : Data.LastAim;

    internal static int Facing => Data.Facing;

    internal static void SetWorldScale(float scale)
    {
        WorldScale = scale > 0.01f ? scale : FeelScale;
    }

    internal static void ResetWorldScale() => WorldScale = FeelScale;

    internal static void SetMaxDashes(int count)
    {
        Data.MaxDashes = Math.Max(0, count);
        Data.Dashes = Data.MaxDashes;
        Data.LastVisualDashes = -1;
    }

    internal static void BounceUp()
    {
        Data.Speed.Y = S(-185f);
        Data.VarJumpTimer = VarJumpTime;
        Data.VarJumpSpeed = Data.Speed.Y;
        Data.AutoJump = false;
        Data.State = State.Normal;
        RefillDash();
        DanmakuBlueSoulDashFx.BeginJumpRipples(sustained: true);
    }

    internal static void Launch(Vector2 celesteSpeed)
    {
        Data.Speed = new Vector2(S(celesteSpeed.X), S(celesteSpeed.Y));
        Data.State = State.Normal;
        RefillDash();
        DanmakuBlueSoulDashFx.BeginJumpRipples(sustained: true);
    }

    /// <summary>踩异鸟。对齐 <c>Player.Bounce</c>：竖直 -140，补冲刺。</summary>
    internal static void SeekerBounce()
    {
        Data.Speed.Y = S(-140f);
        Data.VarJumpSpeed = Data.Speed.Y;
        Data.VarJumpTimer = 0.2f;
        Data.AutoJump = true;
        Data.State = State.Normal;
        Data.DashAttackTimer = 0f;
        Data.Stamina = ClimbMaxStamina;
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

        Data.Speed = new Vector2(S(away.X), S(away.Y));
        Data.State = State.Normal;
        Data.Stamina = ClimbMaxStamina;
        RefillDash();
    }

    /// <summary>地板弹簧。对齐 <c>Player.SuperBounce</c>：竖直 -185，水平清零，补冲刺。</summary>
    internal static void SuperBounce()
    {
        Data.Speed.X = 0f;
        Data.Speed.Y = S(-185f);
        Data.VarJumpSpeed = Data.Speed.Y;
        Data.VarJumpTimer = 0.2f;
        Data.AutoJump = true;
        Data.State = State.Normal;
        Data.DashAttackTimer = 0f;
        Data.Stamina = ClimbMaxStamina;
        RefillDash();
    }

    /// <summary>墙弹簧。对齐 <c>Player.SideBounce</c>：已比 240 更快且同向则不弹。</summary>
    internal static bool SideBounce(int dir)
    {
        if (dir == 0)
            dir = 1;

        if (Mathf.Abs(Data.Speed.X) > S(240f) && Math.Sign(Data.Speed.X) == dir)
            return false;

        Data.Speed.X = S(240f * dir);
        Data.Speed.Y = S(-140f);
        Data.VarJumpSpeed = Data.Speed.Y;
        Data.VarJumpTimer = 0.2f;
        Data.AutoJump = true;
        Data.State = State.Normal;
        Data.ForceMoveX = dir;
        Data.ForceMoveXTimer = 0.3f;
        Data.DashAttackTimer = 0f;
        Data.Stamina = ClimbMaxStamina;
        RefillDash();
        return true;
    }

    /// <summary>冲刺块反弹。对齐 <c>Player.Rebound</c>。</summary>
    internal static void Rebound(int direction)
    {
        Data.OnGround = false;
        Data.JumpGraceTimer = 0f;
        Data.WallSpeedRetentionTimer = 0f;
        Data.DashRefillCooldownTimer = 0f;
        Data.Speed.X = S(120f * direction);
        Data.Speed.Y = S(-120f);
        Data.VarJumpSpeed = Data.Speed.Y;
        Data.VarJumpTimer = 0.15f;
        Data.AutoJump = true;
        Data.State = State.Normal;
        Data.DashAttackTimer = 0f;
        RefillDash();
    }

    /// <summary>被啃食脚本接管时清掉残留速度，冲刺次数和耐力保留。</summary>
    internal static void HaltScripted()
    {
        Data.Speed = Vector2.Zero;
        Data.State = State.Normal;
        Data.DashTimer = 0f;
        Data.DashTrailTimer = 0f;
        Data.DashFreezeTimer = 0f;
        Data.DashAttackTimer = 0f;
        Data.DashDir = Vector2.Zero;
        Data.VarJumpTimer = 0f;
        Data.ForceMoveX = 0;
        Data.ForceMoveXTimer = 0f;
        Data.HopWaitX = 0;
        Data.HopWaitXSpeed = 0f;
        Data.Ducking = false;
        Data.OnGround = false;
        Data.AgainstLeftWall = false;
        Data.AgainstRightWall = false;
        Data.AgainstCeiling = false;
    }

    internal static void Reset()
    {
        Data.Speed = Vector2.Zero;
        Data.State = State.Normal;
        Data.MaxDashes = DefaultMaxDashes;
        Data.Dashes = Data.MaxDashes;
        Data.LastVisualDashes = -1;
        Data.Stamina = ClimbMaxStamina;
        Data.ClimbNoMoveTimer = 0f;
        Data.LastClimbMove = 0;
        Data.WallBoostTimer = 0f;
        Data.WallBoostDir = 0;
        Data.JumpGraceTimer = 0f;
        Data.VarJumpTimer = 0f;
        Data.VarJumpSpeed = 0f;
        Data.AutoJump = false;
        Data.DashCooldownTimer = 0f;
        Data.DashRefillCooldownTimer = 0f;
        Data.DashAttackTimer = 0f;
        Data.DashTimer = 0f;
        Data.DashTrailTimer = 0f;
        Data.DashDir = Vector2.Zero;
        Data.BeforeDashSpeed = Vector2.Zero;
        Data.LastAim = Vector2.Right;
        Data.WasDashB = false;
        Data.DashAwaitFirstFrame = false;
        Data.DashStartedOnGround = false;
        Data.DashFreezeTimer = 0f;
        Data.Ducking = false;
        Data.WallSpeedRetentionTimer = 0f;
        Data.WallSpeedRetained = 0f;
        Data.MaxFall = MaxFall;
        Data.WallSlideTimer = WallSlideTime;
        Data.JumpBufferTimer = 0f;
        Data.JumpWasDown = false;
        Data.DashWasDown = false;
        Data.Facing = 1;
        Data.ForceMoveX = 0;
        Data.ForceMoveXTimer = 0f;
        Data.HopWaitX = 0;
        Data.HopWaitXSpeed = 0f;
        Data.OnGround = false;
        Data.WasOnGround = false;
        Data.AgainstLeftWall = false;
        Data.AgainstRightWall = false;
        Data.AgainstCeiling = false;
        IgnoreArenaBounds = false;
        ResetWorldScale();
        DanmakuBlueSoulDashFx.Reset();
        DanmakuBlueSoulMovementFx.Reset();
    }

    internal static void Tick(DanmakuSoul soul, double delta)
    {
        if (!IsActive || !soul.ParticipatesInDanmaku || !soul.IsBoundToLocalPlayer())
            return;

        if (!GodotObject.IsInstanceValid(soul.Node))
            return;

        var dt = (float)delta;
        soul.SetPhysicsDucking(Data.Ducking);
        Data.AllowedBounds = soul.GetAllowedNodePositionRect();

        ReadJumpBuffer();
        DanmakuBlueSoulDashFx.Tick(dt);
        DanmakuBlueSoulMovementFx.Tick(dt, IsClimbing);
        DanmakuBlueSoulDashFx.TickJumpRipples(soul, dt);

        if (Data.DashFreezeTimer > 0f)
        {
            Data.DashFreezeTimer = Mathf.Max(0f, Data.DashFreezeTimer - dt);
            SyncDashVisual(soul);
            return;
        }

        UpdateLastAim();
        TickSharedTimers(dt);
        TickWallSpeedRetention(soul, dt);
        TickHopWait(soul);

        Data.WasOnGround = Data.OnGround;

        switch (Data.State)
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

        if (Data.DashFreezeTimer > 0f)
        {
            Data.DashFreezeTimer = Mathf.Max(0f, Data.DashFreezeTimer - dt);
            SyncDashVisual(soul);
            return;
        }

        soul.SetPhysicsDucking(Data.Ducking);
        Data.AllowedBounds = soul.GetAllowedNodePositionRect();
        TryDashFloorSnap(soul);

        // Celeste：下落且能起身则取消蹲姿（在 MoveH/V 之前）。
        if (Data.Speed.Y > 0f && !Data.OnGround && CanUnDuck(soul))
            Data.Ducking = false;

        soul.SetPhysicsDucking(Data.Ducking);
        Data.AllowedBounds = soul.GetAllowedNodePositionRect();

        MoveAndCollide(soul, dt);

        if (Data.OnGround && !Data.WasOnGround)
            TryConsumeJumpBuffer(soul);

        if (Data.OnGround && Data.State != State.Climb)
        {
            Data.AutoJump = false;
            Data.Stamina = ClimbMaxStamina;
            Data.WallSlideTimer = WallSlideTime;
            if (Data.DashRefillCooldownTimer <= 0f)
                RefillDash();
        }

        SyncDashVisual(soul);
    }

    private static float S(float celesteUnits) => celesteUnits * WorldScale;

    private static void SyncDashVisual(DanmakuSoul soul)
    {
        if (Data.LastVisualDashes == Data.Dashes)
            return;

        var texture = DanmakuBlueSoulAssets.HeartForDashes(Data.Dashes);
        if (texture == null)
            return;

        soul.ApplyExternalSoulTexture(texture);
        Data.LastVisualDashes = Data.Dashes;
    }

    private static bool RefillDash()
    {
        if (Data.Dashes >= Data.MaxDashes)
            return false;

        Data.Dashes = Data.MaxDashes;
        return true;
    }

    private static void TickSharedTimers(float dt)
    {
        if (Data.JumpGraceTimer > 0f)
            Data.JumpGraceTimer = Mathf.Max(0f, Data.JumpGraceTimer - dt);
        if (Data.VarJumpTimer > 0f)
            Data.VarJumpTimer = Mathf.Max(0f, Data.VarJumpTimer - dt);
        if (Data.DashCooldownTimer > 0f)
            Data.DashCooldownTimer = Mathf.Max(0f, Data.DashCooldownTimer - dt);
        if (Data.DashRefillCooldownTimer > 0f)
            Data.DashRefillCooldownTimer = Mathf.Max(0f, Data.DashRefillCooldownTimer - dt);
        if (Data.DashAttackTimer > 0f)
            Data.DashAttackTimer = Mathf.Max(0f, Data.DashAttackTimer - dt);
        if (Data.JumpBufferTimer > 0f)
            Data.JumpBufferTimer = Mathf.Max(0f, Data.JumpBufferTimer - dt);
        if (Data.ForceMoveXTimer > 0f)
            Data.ForceMoveXTimer = Mathf.Max(0f, Data.ForceMoveXTimer - dt);

        // WallBoost：攀爬跳后短时按离墙方向 → 转墙跳并返还耐力
        if (Data.WallBoostTimer > 0f)
        {
            Data.WallBoostTimer = Mathf.Max(0f, Data.WallBoostTimer - dt);
            if (GetMoveX() == Data.WallBoostDir)
            {
                Data.Speed.X = S(WallJumpHSpeed) * Data.WallBoostDir;
                Data.Stamina += ClimbJumpCost;
                Data.WallBoostTimer = 0f;
            }
        }

        if (Data.OnGround)
            Data.JumpGraceTimer = JumpGraceTime;
    }

    private static void UpdateLastAim()
    {
        var move = ReadMove();
        if (move == Vector2.Zero)
        {
            Data.LastAim = new Vector2(Data.Facing, 0f);
            return;
        }

        var ax = move.X == 0f ? 0 : Math.Sign(move.X);
        var ay = move.Y == 0f ? 0 : Math.Sign(move.Y);
        var aim = new Vector2(ax, ay);
        Data.LastAim = aim.LengthSquared() > 1.5f ? aim.Normalized() : aim;
    }

    private static void ReadJumpBuffer()
    {
        var jumpDown = IsJumpHeld();
        if (jumpDown && !Data.JumpWasDown)
            Data.JumpBufferTimer = JumpBufferTime;
        Data.JumpWasDown = jumpDown;
    }

    private static int GetMoveX()
    {
        if (Data.ForceMoveXTimer > 0f)
            return Data.ForceMoveX;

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
                if (Data.AllowedBounds.End.X - pos.X <= wallDist)
                    return true;
            }
            else if (pos.X - Data.AllowedBounds.Position.X <= wallDist)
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
        Data.Facing > 0 ? Data.AgainstRightWall : Data.AgainstLeftWall;

    private static void TickNormal(DanmakuSoul soul, float dt)
    {
        // 抓墙进入 Climb（对齐 NormalUpdate）
        if (IsGrabHeld() && !IsTired && !(Data.OnGround && GetMoveY() == 1))
        {
            if (Data.Speed.Y >= 0f && Math.Sign(Data.Speed.X) != -Data.Facing)
            {
                if (ClimbCheck(soul, Data.Facing))
                {
                    BeginClimb(soul);
                    return;
                }

                // 墙沿略高于头顶时，最多上移 2 像素再抓。不改水平位置。
                if (GetMoveY() < 1)
                {
                    for (var i = 1; i <= (int)ClimbUpCheckDist; i++)
                    {
                        if (!ClimbCheck(soul, Data.Facing, -i))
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
            Data.Facing = moveX;

        var moveY = GetMoveY();
        var crouchHeld = Data.OnGround && moveY == 1 && Data.Speed.Y >= 0f;
        if (crouchHeld)
            Data.Ducking = true;
        else if (Data.Ducking && Data.OnGround && moveY != 1 && CanUnDuck(soul))
            Data.Ducking = false;

        if (Data.Ducking && Data.OnGround)
        {
            Data.Speed.X = Approach(Data.Speed.X, 0f, S(DuckFriction) * dt);
        }
        else
        {
            var mult = Data.OnGround ? 1f : AirMult;
            var max = S(MaxRun);
            if (Mathf.Abs(Data.Speed.X) > max && Math.Sign(Data.Speed.X) == moveX)
                Data.Speed.X = Approach(Data.Speed.X, max * moveX, S(RunReduce) * mult * dt);
            else
                Data.Speed.X = Approach(Data.Speed.X, max * moveX, S(RunAccel) * mult * dt);
        }
        if (moveY > 0 && Data.Speed.Y >= S(MaxFall))
            Data.MaxFall = Approach(Data.MaxFall, S(FastMaxFall), S(FastMaxAccel) * dt);
        else
            Data.MaxFall = Approach(Data.MaxFall, S(MaxFall), S(FastMaxAccel) * dt);

        if (!Data.OnGround)
        {
            var fallCap = Data.MaxFall;
            var wallSlideDir = 0;

            // 对齐：朝墙按住 或 无水平输入但按住抓墙，且未下蹲快落
            if ((moveX == Data.Facing || (moveX == 0 && IsGrabHeld())) && moveY != 1)
            {
                if (Data.Speed.Y >= 0f && Data.WallSlideTimer > 0f && FacingWallContact() && CanUnDuck(soul))
                {
                    Data.Ducking = false;
                    wallSlideDir = Data.Facing;
                }
            }

            if (wallSlideDir != 0)
            {
                Data.WallSlideTimer = Mathf.Max(0f, Data.WallSlideTimer - dt);
                fallCap = Mathf.Lerp(S(MaxFall), S(WallSlideStartMax), Data.WallSlideTimer / WallSlideTime);
            }

            var gravMult = Mathf.Abs(Data.Speed.Y) < S(HalfGravThreshold) && (IsJumpHeld() || Data.AutoJump)
                ? 0.5f
                : 1f;
            Data.Speed.Y = Approach(Data.Speed.Y, fallCap, S(Gravity) * gravMult * dt);
        }
        else if (Data.Speed.Y > 0f)
        {
            Data.Speed.Y = 0f;
        }

        if (Data.VarJumpTimer > 0f)
        {
            if (Data.AutoJump || IsJumpHeld())
                Data.Speed.Y = Mathf.Min(Data.Speed.Y, Data.VarJumpSpeed);
            else
                Data.VarJumpTimer = 0f;
        }

        if (Data.JumpBufferTimer > 0f)
            TryJumpFromNormal(soul);
    }

    private static void BeginClimb(DanmakuSoul soul)
    {
        Data.State = State.Climb;
        Data.Ducking = false;
        Data.WallSpeedRetentionTimer = 0f;
        Data.AutoJump = false;
        Data.Speed.X = 0f;
        Data.Speed.Y *= ClimbGrabYMult;
        Data.WallSlideTimer = WallSlideTime;
        Data.ClimbNoMoveTimer = ClimbNoMoveTime;
        Data.WallBoostTimer = 0f;
        Data.LastClimbMove = 0;
    }

    private static void EndClimb()
    {
        Data.State = State.Normal;
        Data.ClimbNoMoveTimer = 0f;
        Data.LastClimbMove = 0;
    }

    private static void TickClimb(DanmakuSoul soul, float dt)
    {
        Data.ClimbNoMoveTimer = Mathf.Max(0f, Data.ClimbNoMoveTimer - dt);

        if (Data.OnGround)
            Data.Stamina = ClimbMaxStamina;

        // 攀爬中跳跃
        if (Data.JumpBufferTimer > 0f && CanUnDuck(soul))
        {
            var moveX = GetMoveX();
            DanmakuBlueSoulMovementFx.GripJump(soul, Data.Facing);
            if (moveX == -Data.Facing)
                DoWallJump(soul, -Data.Facing);
            else
                DoClimbJump(soul);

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
        if (!SolidOnePixelBeside(soul, Data.Facing))
        {
            if (Data.Speed.Y < 0f && !SolidAboveHead(soul) && !LedgeHopBlocked(soul))
                ClimbHop(soul);
            EndClimb();
            return;
        }

        float target = 0f;
        var trySlip = false;
        if (Data.ClimbNoMoveTimer <= 0f)
        {
            var moveY = GetMoveY();
            if (moveY < 0)
            {
                target = ClimbUpSpeed;
                // 蔚蓝只在手已经越过墙沿（SlipCheck(-1)）时，才让 LedgeBlocker 停住上爬。
                if (SolidAboveHead(soul) || (LedgeHopBlocked(soul) && SlipCheck(soul, -1f)))
                {
                    if (Data.Speed.Y < 0f)
                        Data.Speed.Y = 0f;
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
                if (Data.OnGround)
                {
                    if (Data.Speed.Y > 0f)
                        Data.Speed.Y = 0f;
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

        Data.LastClimbMove = Math.Sign(target);

        if (trySlip && SlipCheck(soul))
            target = ClimbSlipSpeed;

        Data.Speed.Y = Approach(Data.Speed.Y, S(target), S(ClimbAccel) * dt);
        Data.Speed.X = 0f;

        // 下攀限制：脚底下方若无「墙脚」支撑则不允许继续正下落（框内简化：靠贴墙）
        if (GetMoveY() != 1 && Data.Speed.Y > 0f && !SolidOnePixelBeside(soul, Data.Facing))
            Data.Speed.Y = 0f;

        // 耐力
        if (Data.ClimbNoMoveTimer <= 0f)
        {
            if (Data.LastClimbMove < 0)
                Data.Stamina -= ClimbUpCost * dt;
            else if (Data.LastClimbMove == 0)
                Data.Stamina -= ClimbStillCost * dt;
        }

        if (!Data.OnGround && Data.LastClimbMove <= 0)
            DanmakuBlueSoulMovementFx.Sweat(soul, Data.Facing, Data.LastClimbMove < 0, IsTired, dt);

        if (Data.Stamina <= 0f)
        {
            Data.Stamina = 0f;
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
        // ClimbCheck accepts gaps below one map pixel. A point on the collider edge
        // can still be in that gap and make a flat wall look like a new ledge.
        var reach = S(1f);
        var x = Data.Facing > 0 ? world.End.X : world.Position.X - reach;
        return !DanmakuParkourSolids.IntersectsHorizontal(x, x + reach, y)
            && !DanmakuParkourSolids.IntersectsHorizontal(x, x + reach, y + S(-4f + addY));
    }

    /// <summary>
    /// 蔚蓝 <c>LedgeBlocker.HopBlockCheck</c>：朝抓墙方向挪 8 像素，看会不会碰到带阻挡的刺或圆刺。
    /// 墙侧面的圆刺在这个位置外面，不会把整面墙的上爬停掉。
    /// </summary>
    private static bool LedgeHopBlocked(DanmakuSoul soul)
    {
        var host = SoulSimulation.IsPractice ? null : DanmakuCelesteRoomHost.Active;
        if (host == null || Data.Facing == 0)
            return false;

        var movement = soul.GetMovementBoundsInNode();
        var world = new Rect2(soul.Node.Position + movement.Position, movement.Size);
        world.Position += new Vector2(S(8f) * Data.Facing, 0f);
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
        if (SolidOnePixelBeside(soul, Data.Facing))
        {
            Data.HopWaitX = Data.Facing;
            Data.HopWaitXSpeed = S(ClimbHopX) * Data.Facing;
        }
        else
        {
            Data.HopWaitX = 0;
            Data.Speed.X = S(ClimbHopX) * Data.Facing;
        }

        Data.Speed.Y = Mathf.Min(Data.Speed.Y, S(ClimbHopY));
        Data.ForceMoveX = 0;
        Data.ForceMoveXTimer = ClimbHopForceTime;
        DanmakuBlueSoulSounds.PlayJump();
    }

    /// <summary>蔚蓝 <c>hopWaitX</c>：身体还贴着墙时不给水平速度，离开后再送上去。</summary>
    private static void TickHopWait(DanmakuSoul soul)
    {
        if (Data.HopWaitX == 0)
            return;

        if (Math.Sign(Data.Speed.X) == -Data.HopWaitX || Data.Speed.Y > 0f)
        {
            Data.HopWaitX = 0;
            return;
        }

        if (SolidOnePixelBeside(soul, Data.HopWaitX))
            return;

        Data.Speed.X = Data.HopWaitXSpeed;
        Data.HopWaitX = 0;
    }

    private static void DoClimbJump(DanmakuSoul soul)
    {
        Data.JumpBufferTimer = 0f;
        Data.JumpGraceTimer = 0f;
        Data.Stamina -= ClimbJumpCost;
        Data.WallBoostDir = -Data.Facing;
        Data.WallBoostTimer = ClimbJumpBoostTime;

        Data.VarJumpTimer = VarJumpTime;
        Data.AutoJump = false;
        Data.DashAttackTimer = 0f;
        Data.WallSlideTimer = WallSlideTime;

        if (GetMoveX() == 0)
        {
            // 纯攀爬跳：竖直为主，略带离墙
            Data.Speed.X = S(JumpHBoost) * -Data.Facing * 0.25f;
        }

        Data.Speed.Y = S(JumpSpeed);
        Data.VarJumpSpeed = Data.Speed.Y;
        DanmakuBlueSoulMovementFx.Jump(soul, -Data.Facing);
        DanmakuBlueSoulSounds.PlayJump();
        DanmakuBlueSoulDashFx.BeginJumpRipples(sustained: false);
    }

    private static void TryJumpFromNormal(DanmakuSoul soul)
    {
        if (Data.JumpGraceTimer > 0f)
        {
            if (DashAttacking && Data.DashDir.Y == 0f && Data.DashDir.X != 0f)
                DoSuperJump(soul);
            else
                DoJump(soul);
            return;
        }

        if (!CanUnDuck(soul))
            return;

        if (WallJumpCheck(soul, 1))
        {
            if (DashAttacking && Data.DashDir.X == 0f && Data.DashDir.Y < 0f)
                DoSuperWallJump(soul, -1);
            else
                DoWallJump(soul, -1);
            return;
        }

        if (WallJumpCheck(soul, -1))
        {
            if (DashAttacking && Data.DashDir.X == 0f && Data.DashDir.Y < 0f)
                DoSuperWallJump(soul, 1);
            else
                DoWallJump(soul, 1);
        }
    }

    private static void TryConsumeJumpBuffer(DanmakuSoul soul)
    {
        if (Data.JumpBufferTimer <= 0f)
            return;

        if (DashAttacking && Data.DashDir.Y == 0f && Data.DashDir.X != 0f)
            DoSuperJump(soul);
        else
            DoJump(soul);
    }

    private static void DoJump(DanmakuSoul soul)
    {
        Data.JumpBufferTimer = 0f;
        Data.JumpGraceTimer = 0f;
        Data.VarJumpTimer = VarJumpTime;
        Data.AutoJump = false;
        Data.DashAttackTimer = 0f;
        Data.WallSlideTimer = WallSlideTime;
        Data.WallBoostTimer = 0f;
        Data.ForceMoveXTimer = 0f;

        var moveX = GetMoveX();
        Data.Speed.X += S(JumpHBoost) * moveX;
        Data.Speed.Y = S(JumpSpeed);
        Data.VarJumpSpeed = Data.Speed.Y;
        DanmakuBlueSoulMovementFx.Jump(soul);
        DanmakuBlueSoulSounds.PlayJump();
    }

    private static void DoSuperJump(DanmakuSoul soul)
    {
        Data.JumpBufferTimer = 0f;
        Data.JumpGraceTimer = 0f;
        Data.VarJumpTimer = VarJumpTime;
        Data.AutoJump = false;
        Data.DashAttackTimer = 0f;
        Data.WallSlideTimer = WallSlideTime;
        Data.WallBoostTimer = 0f;
        Data.ForceMoveXTimer = 0f;

        Data.Speed.X = S(SuperJumpH) * Data.Facing;
        Data.Speed.Y = S(JumpSpeed);

        if (Data.Ducking)
        {
            Data.Ducking = false;
            Data.Speed.X *= DuckSuperJumpXMult;
            Data.Speed.Y *= DuckSuperJumpYMult;
        }

        Data.VarJumpSpeed = Data.Speed.Y;
        DanmakuBlueSoulMovementFx.Jump(soul);
        DanmakuBlueSoulSounds.PlayJump();
        DanmakuBlueSoulDashFx.BeginJumpRipples(sustained: true);
    }

    private static void DoWallJump(DanmakuSoul soul, int dir)
    {
        Data.JumpBufferTimer = 0f;
        Data.JumpGraceTimer = 0f;
        Data.VarJumpTimer = VarJumpTime;
        Data.AutoJump = false;
        Data.DashAttackTimer = 0f;
        Data.WallSlideTimer = WallSlideTime;
        Data.WallBoostTimer = 0f;
        Data.Facing = dir;

        if (GetMoveX() != 0)
        {
            Data.ForceMoveX = dir;
            Data.ForceMoveXTimer = WallJumpForceTime;
        }

        Data.Ducking = false;
        Data.Speed.X = S(WallJumpHSpeed) * dir;
        Data.Speed.Y = S(JumpSpeed);
        Data.VarJumpSpeed = Data.Speed.Y;
        DanmakuBlueSoulMovementFx.Jump(soul, dir);
        DanmakuBlueSoulSounds.PlayWallJump(dir);
        DanmakuBlueSoulDashFx.BeginJumpRipples(sustained: false);
    }

    private static void DoSuperWallJump(DanmakuSoul soul, int dir)
    {
        Data.JumpBufferTimer = 0f;
        Data.JumpGraceTimer = 0f;
        Data.VarJumpTimer = SuperWallJumpVarTime;
        Data.AutoJump = false;
        Data.DashAttackTimer = 0f;
        Data.WallSlideTimer = WallSlideTime;
        Data.WallBoostTimer = 0f;
        Data.ForceMoveXTimer = 0f;
        Data.Facing = dir;
        Data.Ducking = false;

        Data.Speed.X = S(SuperWallJumpH) * dir;
        Data.Speed.Y = S(SuperWallJumpSpeed);
        Data.VarJumpSpeed = Data.Speed.Y;
        DanmakuBlueSoulMovementFx.Jump(soul, dir);
        DanmakuBlueSoulSounds.PlayWallJump(dir);
        DanmakuBlueSoulDashFx.BeginJumpRipples(sustained: true);
    }

    private static bool CanStartDash()
    {
        var dashDown = IsDashHeld();
        var pressed = dashDown && !Data.DashWasDown;
        Data.DashWasDown = dashDown;
        return pressed && Data.DashCooldownTimer <= 0f && Data.Dashes > 0;
    }

    private static void BeginDash(DanmakuSoul soul)
    {
        Data.WasDashB = Data.Dashes == 2;
        Data.Dashes = Math.Max(0, Data.Dashes - 1);

        Data.DashStartedOnGround = Data.OnGround;
        Data.DashCooldownTimer = DashCooldown;
        Data.DashRefillCooldownTimer = DashRefillCooldown;
        Data.DashAttackTimer = DashAttackTime;
        Data.DashTrailTimer = 0f;
        Data.WallSlideTimer = WallSlideTime;
        Data.WallBoostTimer = 0f;
        Data.AutoJump = false;
        Data.VarJumpTimer = 0f;

        Data.BeforeDashSpeed = Data.Speed;
        Data.Speed = Vector2.Zero;
        Data.DashDir = Vector2.Zero;

        Data.State = State.Dash;
        Data.DashAwaitFirstFrame = true;
        Data.DashTimer = DashTime;
        Data.WallSpeedRetentionTimer = 0f;

        if (!Data.OnGround && Data.Ducking && CanUnDuck(soul))
            Data.Ducking = false;

        // 已在时停 / 强减速里时，再叠冻结帧会感觉像卡死。
        if (SoulSimulation.IsPractice || (!DanmakuTimeStopController.IsActive && Engine.TimeScale > 0.25))
            Data.DashFreezeTimer = DashFreezeTime;
    }

    private static void TickDash(DanmakuSoul soul, float dt)
    {
        if (Data.DashAwaitFirstFrame)
        {
            Data.DashAwaitFirstFrame = false;
            ApplyDashSpeedFromAim(soul);
            Data.DashTrailTimer = DashTrailInterval;
        }

        if (Data.JumpBufferTimer > 0f && CanUnDuck(soul))
        {
            if (Data.DashDir.Y == 0f && Data.JumpGraceTimer > 0f)
            {
                DoSuperJump(soul);
                EndDash(soul, applyEndSpeed: false);
                return;
            }

            if (Data.DashDir.X == 0f && Data.DashDir.Y < 0f)
            {
                if (WallJumpCheck(soul, 1))
                {
                    DoSuperWallJump(soul, -1);
                    EndDash(soul, applyEndSpeed: false);
                    return;
                }

                if (WallJumpCheck(soul, -1))
                {
                    DoSuperWallJump(soul, 1);
                    EndDash(soul, applyEndSpeed: false);
                    return;
                }
            }
            else
            {
                if (WallJumpCheck(soul, 1))
                {
                    DoWallJump(soul, -1);
                    EndDash(soul, applyEndSpeed: false);
                    return;
                }

                if (WallJumpCheck(soul, -1))
                {
                    DoWallJump(soul, 1);
                    EndDash(soul, applyEndSpeed: false);
                    return;
                }
            }
        }

        // Celeste DashUpdate 不会因按住抓墙进入攀爬；否则抓墙上冲会立刻被抓回去，蹭墙跳做不出来。

        if (Data.DashTrailTimer > 0f)
        {
            Data.DashTrailTimer -= dt;
            if (Data.DashTrailTimer <= 0f)
            {
                DanmakuBlueSoulDashFx.SpawnTrail(soul, Data.WasDashB);
                Data.DashTrailTimer = DashTrailInterval;
            }
        }

        if (Data.DashDir != Vector2.Zero)
            DanmakuBlueSoulDashFx.TickDashStreaks(soul, Data.DashDir, dt, Data.WasDashB);

        Data.DashTimer -= dt;
        if (Data.DashTimer <= 0f)
            EndDash(soul, applyEndSpeed: true);
    }

    private static void ApplyDashSpeedFromAim(DanmakuSoul soul)
    {
        var dir = Data.LastAim;
        if (dir == Vector2.Zero)
            dir = new Vector2(Data.Facing, 0f);

        var newSpeed = dir * S(DashSpeed);
        if (Math.Sign(Data.BeforeDashSpeed.X) == Math.Sign(newSpeed.X)
            && Mathf.Abs(Data.BeforeDashSpeed.X) > Mathf.Abs(newSpeed.X))
            newSpeed.X = Data.BeforeDashSpeed.X;

        Data.Speed = newSpeed;
        Data.DashDir = dir;
        if (Data.DashDir.X != 0f)
            Data.Facing = Math.Sign(Data.DashDir.X);

        if (Data.OnGround)
            TryConvertDashSlide(ref Data.Speed.X, ref Data.Speed.Y);

        DanmakuBlueSoulSounds.PlayDash(Data.DashDir, Data.WasDashB, Data.Facing);
        DanmakuBlueSoulDashFx.OnDashLaunch(soul, Data.DashDir, Data.WasDashB);
    }

    private static void EndDash(DanmakuSoul soul, bool applyEndSpeed)
    {
        if (applyEndSpeed)
            DanmakuBlueSoulDashFx.SpawnTrail(soul, Data.WasDashB);

        Data.State = State.Normal;
        Data.DashAwaitFirstFrame = false;
        Data.AutoJump = true;

        if (!applyEndSpeed)
            return;

        if (Data.DashDir.Y <= 0f)
            Data.Speed = Data.DashDir * S(EndDashSpeed);
        if (Data.Speed.Y < 0f)
            Data.Speed.Y *= EndDashUpMult;
    }

    private static void MoveAndCollide(DanmakuSoul soul, float dt)
    {
        var allowed = Data.AllowedBounds;
        var pos = soul.Node.Position;
        var movementInNode = soul.GetMovementBoundsInNode();
        var wallDist = S(WallJumpCheckDist);
        var speedX = Data.Speed.X;
        var speedY = Data.Speed.Y;
        var speedXBefore = speedX;
        var speedYIncoming = speedY;
        var wasGoingUp = speedY < 0f;
        var wasGoingDown = speedY > 0f;
        var groundedAtMove = speedY >= 0f && IsOnGroundAt(pos.X, pos.Y, movementInNode, allowed);

        Data.AgainstLeftWall = false;
        Data.AgainstRightWall = false;
        Data.AgainstCeiling = false;
        Data.OnGround = false;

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
                Data.AgainstLeftWall = true;
            }
            else if (nextX >= allowed.End.X)
            {
                nextX = allowed.End.X;
                if (speedX > 0f)
                    speedX = 0f;
                Data.AgainstRightWall = true;
            }
        }

        nextX = DanmakuParkourSolids.ResolveX(
            pos.X,
            nextX,
            yAfterX,
            movementInNode,
            ref speedX,
            ref Data.AgainstLeftWall,
            ref Data.AgainstRightWall);

        if (Math.Abs(speedXBefore) > 0.01f && Mathf.IsEqualApprox(speedX, 0f))
        {
            if (DashAttacking && speedXBefore * Data.DashDir.X > 0f
                && TryDashWall(soul, new Vector2(nextX, yAfterX), movementInNode, Vector2.Right * Math.Sign(speedXBefore)))
                return;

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
                Data.DashAttackTimer = 0f;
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
                Data.AgainstCeiling = true;
            }
            else if (nextY >= allowed.End.Y)
            {
                nextY = allowed.End.Y;
                if (speedY >= 0f)
                    speedY = 0f;
                Data.OnGround = true;
            }
        }

        nextY = DanmakuParkourSolids.ResolveY(
            yAfterX,
            nextY,
            nextX,
            movementInNode,
            ref speedY,
            ref Data.OnGround,
            ref Data.AgainstCeiling);

        if (DashAttacking && speedYIncoming * Data.DashDir.Y > 0f && Mathf.IsZeroApprox(speedY)
            && TryDashWall(soul, new Vector2(nextX, nextY), movementInNode, Vector2.Down * Math.Sign(speedYIncoming)))
            return;

        // Celeste OnCollideV：向上撞角修正；失败才清速度 / 按 CeilingVarJumpGrace 切变跳
        if (wasGoingUp && Data.AgainstCeiling)
        {
            if (TryUpwardCornerCorrection(
                    ref nextX,
                    ref nextY,
                    speedXBefore: speedX,
                    movementInNode,
                    allowed))
            {
                Data.AgainstCeiling = false;
                speedY = speedYBeforeCeil;
            }
            else
            {
                speedY = 0f;
                if (Data.VarJumpTimer < VarJumpTime - CeilingVarJumpGrace)
                    Data.VarJumpTimer = 0f;
            }
        }

        var next = new Vector2(nextX, nextY);

        if (soul.HasPolygonPlayable)
        {
            soul.Node.Position = next;
            soul.ResolvePolygonCollision(
                ref speedX,
                ref speedY,
                ref Data.OnGround,
                ref Data.AgainstLeftWall,
                ref Data.AgainstRightWall,
                ref Data.AgainstCeiling);
            next = soul.Node.Position;
        }

        if (!soul.HasPolygonPlayable && !Data.OnGround && speedY >= 0f && !IgnoreArenaBounds && allowed.End.Y - next.Y <= 0.5f)
        {
            next.Y = allowed.End.Y;
            speedY = 0f;
            Data.OnGround = true;
        }

        var slippedDashCorner = false;
        if (Data.OnGround && wasGoingDown)
        {
            if (TryDashVerticalCorner(ref next.X, ref next.Y, speedX, movementInNode, allowed))
            {
                speedY = speedYIncoming;
                Data.OnGround = false;
                slippedDashCorner = true;
            }
            else
                TryConvertDashSlide(ref speedX, ref speedY);
        }

        if (!soul.HasPolygonPlayable && !IgnoreArenaBounds)
        {
            if (next.X - allowed.Position.X <= wallDist)
                Data.AgainstLeftWall = true;
            if (allowed.End.X - next.X <= wallDist)
                Data.AgainstRightWall = true;
            if (next.Y - allowed.Position.Y <= wallDist)
                Data.AgainstCeiling = true;
        }

        var movementWorld = new Rect2(next + movementInNode.Position, movementInNode.Size);
        DanmakuParkourSolids.ProbeWallContacts(movementWorld, wallDist, ref Data.AgainstLeftWall, ref Data.AgainstRightWall);
        DanmakuParkourSolids.ProbeVerticalContacts(movementWorld, 0.5f, ref Data.OnGround, ref Data.AgainstCeiling);
        if (slippedDashCorner && !IsOnGroundAt(next.X, next.Y, movementInNode, allowed))
            Data.OnGround = false;

        Data.Speed = new Vector2(speedX, speedY);
        soul.Node.Position = next;
    }

    private static bool TryDashWall(DanmakuSoul soul, Vector2 position, Rect2 bounds, Vector2 direction)
    {
        if (!DanmakuParkourSolids.TryDashImpact(new Rect2(position + bounds.Position, bounds.Size), direction))
            return false;
        soul.Node.Position = position;
        Rebound(-(int)direction.X);
        return true;
    }

    /// <summary>Celeste <c>WallSpeedRetention</c>：撞墙后短时若前方 1 格变空则还原水平速度。</summary>
    private static void TickWallSpeedRetention(DanmakuSoul soul, float dt)
    {
        if (Data.WallSpeedRetentionTimer <= 0f)
            return;

        if (Math.Sign(Data.Speed.X) == -Math.Sign(Data.WallSpeedRetained))
        {
            Data.WallSpeedRetentionTimer = 0f;
            return;
        }

        var dir = Math.Sign(Data.WallSpeedRetained);
        if (dir == 0)
        {
            Data.WallSpeedRetentionTimer = 0f;
            return;
        }

        var pos = soul.Node.Position;
        var movement = soul.GetMovementBoundsInNode();
        if (IsMovementPositionFree(pos.X + dir * S(1f), pos.Y, movement, Data.AllowedBounds))
        {
            Data.Speed.X = Data.WallSpeedRetained;
            Data.WallSpeedRetentionTimer = 0f;
            return;
        }

        Data.WallSpeedRetentionTimer = Mathf.Max(0f, Data.WallSpeedRetentionTimer - dt);
    }

    private static void RetainWallSpeed(float speedX)
    {
        if (Data.WallSpeedRetentionTimer > 0f)
            return;

        Data.WallSpeedRetained = speedX;
        Data.WallSpeedRetentionTimer = WallSpeedRetentionTime;
    }

    /// <summary>水平冲刺且 <c>DashDir.Y == 0</c> 时，脚下 3 格内有地面则吸附（Celeste <c>DashVFloorSnapDist</c>）。</summary>
    private static void TryDashFloorSnap(DanmakuSoul soul)
    {
        if (Data.OnGround || !DashAttacking || Data.DashDir.Y != 0f)
            return;

        var snap = S(DashVFloorSnapDist);
        var pos = soul.Node.Position;
        var movement = soul.GetMovementBoundsInNode();
        var allowed = Data.AllowedBounds;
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
        if (Data.State != State.Dash)
            return false;

        var dir = Math.Sign(speedXBefore);
        if (dir == 0)
            return false;

        var step = S(1f);
        if (groundedAtMove && DuckFreeAt(soul, x + dir * step, y))
        {
            Data.Ducking = true;
            soul.SetPhysicsDucking(true);
            movementInNode = soul.GetMovementBoundsInNode();
            allowed = soul.GetAllowedNodePositionRect();
            Data.AllowedBounds = allowed;
            return true;
        }

        if (!Mathf.IsEqualApprox(Data.Speed.Y, 0f) || Mathf.IsEqualApprox(speedXBefore, 0f))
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
        if (Data.State != State.Dash || Data.DashStartedOnGround)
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

    private static bool CanUnDuck(DanmakuSoul soul)
    {
        if (!Data.Ducking)
            return true;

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
        if (Data.DashDir.X == 0f || Data.DashDir.Y <= 0f)
            return;

        Data.DashDir = new Vector2(Math.Sign(Data.DashDir.X), 0f);
        speedY = 0f;
        speedX *= DodgeSlideSpeedMult;
        Data.Ducking = true;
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
