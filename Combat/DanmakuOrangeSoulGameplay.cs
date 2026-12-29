using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// Deltarune 第五章 <c>obj_orangeheart</c>（<c>chargetype = 1</c>，推镜头）。
/// 原魂节点仍是受击 / 擦弹判定，每逻辑帧把位置写回去；画面用原作精灵另画。
/// 逻辑按 30fps 整帧推进，位移和镜头速度乘 <see cref="DanmakuOrangeSoulAssets.PixelScale"/>。
/// 判定仍落在逻辑帧上；心、残影和灰杆的画面位置在两帧之间补间。
/// </summary>
internal static class DanmakuOrangeSoulGameplay
{
    private static Session Data => SoulSimulation.State<Session>();

    private sealed class Session
    {
        internal bool Ready;
        internal float Accum;
        internal float NodeY;
        /// <summary>自由飞行时节点的 X。锁定横向（默认）时不读。</summary>
        internal float NodeX;
        internal float FromX;
        internal float ToX;
        /// <summary>还要停几个逻辑帧，见 <see cref="BeginHitstop"/>。</summary>
        internal int HitstopFrames;
        internal float FromY;
        internal float ToY;
        internal int ChargeCon;
        internal float ChargeTimer;
        internal int DashState;
        internal bool Dashing;
        internal float HeartCooldown;
        internal float DashTimer;
        internal float StopDashBuffer;
        internal int ChargeType = 1;
        internal bool Scrolling = true;
        internal float DoLines = 0.25f;
        internal float Base = CameraBaseDr;
        internal float BaseOriginal = CameraBaseDr;
        internal float Additional;
        /// <summary>
        /// 镜头前进方向。−1：世界向左滚（默认，尖头朝右）。
        /// +1：咆哮把魂转 180° 之后，世界向右回卷。冲刺的 <c>_additional</c> 跟这个符号走。
        /// 为 −1 时，蓄力和冲刺公式与原来逐项相同。
        /// </summary>
        internal float ForwardSign = -1f;
        /// <summary>心贴图绕中心的转角。0 尖头朝右，π 尖头朝左。</summary>
        internal float FacingRadians;
        internal float FakeCamX;
        internal float FakeCamSpeed;
        /// <summary>这一逻辑帧镜头实际走了多少（乘过 <see cref="WorldTimeScale"/>）。</summary>
        internal float FakeCamStep;
        internal bool CanCharge = true;
        internal bool CanMoveVertically = true;
        internal bool DrawAfterimages = true;
        internal bool RotateControl;
        internal int ShakeHeart;
        internal float GlowTimer;
        internal float ImageIndex;
        internal int Time;
        internal float Height;
        internal float HeightVal = -Mathf.Pi;
        internal float HeightFrames = 37f;
        // 教学 type 637 才会改变背景帧和缩放。
        internal int BgFrame;
        internal float ScaleFactor = 1f;
        internal readonly Vector2[] Prev = new Vector2[TrailCount];
        internal readonly Vector2[] PrevFrom = new Vector2[TrailCount];
        internal Control? FxRoot;
        internal TextureRect? Outline;
        internal TextureRect? Heart;
        internal TextureRect? Slot;
        internal TextureRect? Pulse;
        internal TextureRect? Shadow;
        internal TextureRect? Dash;
        internal TextureRect? DashFog;
        internal TextureRect? HeartFog;
        internal readonly TextureRect[] Orbs = new TextureRect[4];
        internal readonly TextureRect[] Trails = new TextureRect[TrailCount];
        internal AtlasTexture? SlotAtlas;
        internal ShaderMaterial? Fog;
        internal readonly List<Burst> Bursts = new();
        internal readonly RandomNumberGenerator Rng = new();
        internal float WorldTimeScale = 1f;
        internal bool ChargeInputLocked;
        internal float? CameraSpeedOverrideDr;
        internal bool Hitstop;
        internal bool FreeFlight;
        internal bool Dive;
        /// <summary>心画出的底边离框底留多少（px）。最轻的一下冲刺约 60px，要够得着。</summary>
        internal float DiveGapPx;
        internal float DiveOffset;
        internal readonly Queue<float> DiveFloorHitCharges = new();
        internal float DiveDashCharge01;
        internal float HitShiftX;
    }

    internal const float LogicFps = 30f;

    internal const float MoveSpeedDr = 8f;

    internal const float ChargeMoveScale = 0.8333333333333334f;

    internal const float ChargeFull = 16f;

    internal const float CameraBaseDr = -16f;

    /// <summary>无敌帧上限 24 个逻辑帧。没有护甲 id 35，不走 29 那一档。</summary>
    internal const float InvulnCapSeconds = 24f / LogicFps;

    private const float StepSeconds = 1f / LogicFps;

    private const int TrailCount = 10;

    /// <summary>原作出生点是框中心再往左 75。640 宽画面上大约在 38% 处，宽框按这个比例锁。</summary>
    private const float ReferenceCameraWidthDr = 640f;

    private const float SpawnLeftOfCenterDr = 75f;

    private static readonly Vector2 HeartTopLeft =
        DanmakuSoul.HitboxSize * 0.5f
        - Vector2.One * (DanmakuOrangeSoulAssets.HeartSourceSize * DanmakuOrangeSoulAssets.PixelScale * 0.5f);

    private static readonly Vector2 HeartDrawSize =
        Vector2.One * (DanmakuOrangeSoulAssets.HeartSourceSize * DanmakuOrangeSoulAssets.PixelScale);

    internal static bool IsActive =>
        DanmakuSoulColorOverride.TryGetActive(out var color) && color == DanmakuSoulColor.Orange;

    internal static bool IsDashing => Data.Dashing;

    /// <summary>正按住蓄力。只读，给外部按键提示用。</summary>
    internal static bool IsChargeHeld => Data.ChargeCon == 1;

    /// <summary>蓄力进度 0..1，满蓄是 <see cref="ChargeFull"/>。只读，给外部按键提示用。</summary>
    internal static float Charge01 => Data.ChargeCon == 1 ? Mathf.Clamp(Data.ChargeTimer / ChargeFull, 0f, 1f) : 0f;

    /// <summary>
    /// 冲刺中这一逻辑帧镜头额外前推多少 DR 像素（≥0，没在冲刺是 0）。
    /// 心的 X 锁住，冲刺靠镜头推进表现；场上独立的物体按它往心这边挪就和冲刺对得上。只读。
    /// </summary>
    internal static float DashPushDr => Data.ChargeCon == 3 ? Mathf.Max(0f, Data.ForwardSign * Data.Additional) : 0f;

    /// <summary>
    /// 框内滚屏（镜头）的时间倍率，默认 1。招式放慢「世界」时设小；心自己的逻辑、蓄力、冲刺照常走。
    /// <see cref="Reset"/> 时回到 1。
    /// </summary>
    internal static float WorldTimeScale { get => Data.WorldTimeScale; set => Data.WorldTimeScale = value; }

    /// <summary>
    /// 为真时不进入蓄力，也不会把松手收成冲刺。
    /// 咆哮打断要先清掉惯性再减速；这段时间里松手不能再打出一发旧方向的冲刺。
    /// </summary>
    internal static bool ChargeInputLocked { get => Data.ChargeInputLocked; set => Data.ChargeInputLocked = value; }

    /// <summary>
    /// 非 null 时这一逻辑帧的镜头速度用它，不用 <c>Data.Base + Data.Additional</c>。
    /// 单位仍是 DR/逻辑帧，之后照常乘 <see cref="WorldTimeScale"/>。null = 不覆盖。
    /// </summary>
    internal static float? CameraSpeedOverrideDr { get => Data.CameraSpeedOverrideDr; set => Data.CameraSpeedOverrideDr = value; }

    /// <summary>当前镜头速度（DR/逻辑帧），还没乘 <see cref="WorldTimeScale"/>。覆盖优先。</summary>
    internal static float CameraSpeedDr => CameraSpeedOverrideDr ?? (Data.Base + Data.Additional);

    /// <summary>−1 世界向左（尖头朝右）。咆哮回卷后为 +1。</summary>
    internal static float ForwardSign => Data.ForwardSign;

    /// <summary>尖头朝右为 −1（世界向左）。咆哮回卷时设成 +1。</summary>
    internal static void SetForwardSign(float sign) => Data.ForwardSign = sign < 0f ? -1f : 1f;

    /// <summary>心贴图转角。0 朝右，咆哮转到 π 朝左。擦弹环读同一个值。</summary>
    internal static float FacingRadians => Data.FacingRadians;

    /// <summary>心贴图转角。咆哮减速过程中从 0 收到 π。</summary>
    internal static void SetFacingRadians(float radians) => Data.FacingRadians = radians;

    /// <summary>
    /// 空闲滚屏基础速度（DR/逻辑帧，负值向左）。只改 <c>Data.Base</c>，不改蓄力的 <c>Data.Additional</c>。
    /// <see cref="Reset"/> 恢复 <see cref="CameraBaseDr"/>（−16）。
    /// </summary>
    internal static void SetCameraBaseDr(float drPerLogicFrame)
    {
        Data.BaseOriginal = drPerLogicFrame;
        Data.Base = drPerLogicFrame;
    }

    /// <summary>
    /// 顿帧（原作 <c>do_hitstop</c> 给 <c>obj_orangeheart.hitstop</c>）：为真时逻辑步不走，画面停在当前这一帧。
    /// <see cref="Reset"/> 时清掉。
    /// </summary>
    internal static bool Hitstop { get => Data.Hitstop; set => Data.Hitstop = value; }

    /// <summary>
    /// 心正停在顿帧里（<see cref="Hitstop"/> 或 <see cref="BeginHitstop"/> 的倒数）。
    /// 场上跟着心一起停的东西（星、钟）读这个。
    /// </summary>
    internal static bool IsFrozen => Hitstop || Data.HitstopFrames > 0;

    /// <summary>
    /// 自由飞行：框是封闭的，镜头不滚，心自己沿前进方向横着飞。
    /// 速度仍是 <c>Data.Base + Data.Additional</c>，蓄力拖慢、冲刺前推都照旧，只是落在心的 X 上而不是世界上。
    /// 碰到左右框边就掉头。必须在开框前设，出生点和飞入落点都读它。<see cref="Reset"/> 关掉。
    /// </summary>
    internal static bool FreeFlight { get => Data.FreeFlight; private set => Data.FreeFlight = value; }

    /// <summary>开框前打开自由飞行，<paramref name="baseDr"/> 是空闲速度（DR/逻辑帧，负值向右飞）。</summary>
    internal static void BeginFreeFlight(float baseDr)
    {
        FreeFlight = true;
        SetForwardSign(baseDr > 0f ? 1f : -1f);
        SetFacingRadians(baseDr > 0f ? Mathf.Pi : 0f);
        SetCameraBaseDr(baseDr);
    }

    /// <summary>招式没跑起来也要关掉，免得下一个橙魂招式还在自由飞行。</summary>
    internal static void EndFreeFlight() => FreeFlight = false;

    /// <summary>
    /// 俯冲锁高（id=64）：框是封闭的，镜头不滚，尖头朝下。心的高度锁在框底往上 <c>gap</c> 处，
    /// 左右键横着走。只有冲刺把心往下推，推多远照旧按 <c>Data.Additional</c> 算；撞到框底打断冲刺、顿帧，
    /// 记录这次冲刺松手时的蓄力。招式通过 <see cref="TryTakeDiveFloorHit"/> 取出，决定撞开距离。
    /// </summary>
    internal static bool Dive { get => Data.Dive; private set => Data.Dive = value; }

    /// <summary>封闭框：自由飞行或俯冲锁高。镜头不滚，灰杆不画，心的 X 由自己管。</summary>
    internal static bool ClosedFrame => FreeFlight || Dive;

    /// <summary>撞框底的顿帧，逻辑帧。</summary>
    private const int DiveFloorHitstopFrames = 3;

    /// <summary>不冲刺时每逻辑帧往回收多少 px。</summary>
    private const float DiveReturnPxPerFrame = 10f;

    internal static void BeginDive(float gapPx)
    {
        Dive = true;
        Data.DiveGapPx = Mathf.Max(0f, gapPx);
        Data.DiveOffset = 0f;
        Data.DiveFloorHitCharges.Clear();
        Data.DiveDashCharge01 = 0f;
        SetForwardSign(-1f);
        SetFacingRadians(Mathf.Pi * 0.5f);
        SetCameraBaseDr(0f);
    }

    internal static void EndDive()
    {
        if (!Dive)
            return;

        Dive = false;
        Data.DiveOffset = 0f;
        Data.DiveFloorHitCharges.Clear();
        Data.DiveDashCharge01 = 0f;
        SetFacingRadians(0f);
        DanmakuGraze.SetTipRadians(0f);
        SetCameraBaseDr(CameraBaseDr);
    }

    /// <summary>逐次取出撞底时保存的蓄力（0..1），不读已被打断清零的蓄力状态。</summary>
    internal static bool TryTakeDiveFloorHit(out float charge01) => Data.DiveFloorHitCharges.TryDequeue(out charge01);

    /// <summary>
    /// 框顶下移、框底钉住时，框内坐标整体上移 <paramref name="dy"/>（负值）。心和残影一起挪，补间不跳。
    /// </summary>
    internal static void ShiftLogicY(DanmakuSoul soul, float dy)
    {
        if (Mathf.IsZeroApprox(dy))
            return;

        Data.NodeY += dy;
        Data.FromY += dy;
        Data.ToY += dy;
        for (var i = 0; i < TrailCount; i++)
        {
            Data.Prev[i].Y += dy;
            Data.PrevFrom[i].Y += dy;
        }

        if (IsActive && GodotObject.IsInstanceValid(soul.Node) && !soul.ScriptedMotion)
            WritePosition(soul);
    }

    /// <summary>
    /// 顿帧 <paramref name="logicFrames"/> 个逻辑帧，到点自己松开。心、蓄力和场上读 <see cref="IsFrozen"/> 的东西一起停。
    /// 撞击都走这个，不用每个招式自己数帧。
    /// </summary>
    internal static void BeginHitstop(int logicFrames)
    {
        if (logicFrames <= 0)
            return;

        Data.HitstopFrames = Math.Max(Data.HitstopFrames, logicFrames);
    }

    /// <summary>
    /// 撞上可反弹的东西：打断冲刺，前进方向、空闲速度和尖头一起翻过来，再顿 <paramref name="hitstopFrames"/> 帧。
    /// 只改方向，不改速度大小。滚屏模式下翻的是世界滚动方向，自由飞行时翻的是心自己。
    /// </summary>
    internal static void ReverseFlight(int hitstopFrames)
    {
        if (!IsActive)
            return;

        InterruptCharge();
        SetForwardSign(-Data.ForwardSign);
        Data.BaseOriginal = Mathf.Abs(Data.BaseOriginal) * Data.ForwardSign;
        Data.Base = Data.BaseOriginal;
        SetFacingRadians(Data.ForwardSign < 0f ? 0f : Mathf.Pi);
        DanmakuGraze.SetTipRadians(Data.FacingRadians);
        BeginHitstop(hitstopFrames);
    }

    /// <summary>
    /// 撞上敌人时叠在锁定横向上的击退（橙魂节点像素，往左为负；和心贴图同一套，不乘像素缩放）。
    /// 横向仍由 <c>chargetype = 1</c> 锁住，这里只加受击位移。<see cref="Reset"/> 清掉。
    /// </summary>
    internal static float HitShiftX { get => Data.HitShiftX; private set => Data.HitShiftX = value; }

    /// <summary>
    /// Orange fake-camera X in DR. Decreasing scrolls the world left (soul flies right).
    /// Cry id=62 flips the base after the roar so this increases and the world rewinds.
    /// </summary>
    internal static float FakeCamXDr => Data.FakeCamX;

    /// <summary>
    /// Camera the scroll rods draw this frame. <see cref="FakeCamXDr"/> jumps once per 30 Hz
    /// logic tick; the rods glide across that step. Cry's deer and mid-band stars follow this
    /// so they stay planted in the strip instead of hitching sideways every tick.
    /// </summary>
    internal static float VisualFakeCamXDr
    {
        get
        {
            var fraction = Mathf.Clamp(Data.Accum / StepSeconds, 0f, 1f);
            return Data.FakeCamX - Data.FakeCamStep * (1f - fraction);
        }
    }

    /// <summary>Soul sprite left edge X in the box (excludes HitShiftX).</summary>
    internal static float HeartLeftEdgeX(DanmakuSoul soul) =>
        HeartLeftIn(soul.PlayableBounds);

    internal static void Reset()
    {
        DanmakuOrangeSoulSounds.StopChargeLoop();
        ClearFx();
        DanmakuOrangeSoulScroll.Clear();
        Data.Ready = false;
        Data.Accum = 0f;
        Data.NodeY = 0f;
        Data.FromY = 0f;
        Data.ToY = 0f;
        Data.NodeX = 0f;
        Data.FromX = 0f;
        Data.ToX = 0f;
        Data.HitstopFrames = 0;
        FreeFlight = false;
        Dive = false;
        Data.DiveOffset = 0f;
        Data.DiveFloorHitCharges.Clear();
        Data.DiveDashCharge01 = 0f;
        Data.ChargeCon = 0;
        Data.ChargeTimer = 0f;
        Data.DashState = 0;
        Data.Dashing = false;
        Data.HeartCooldown = 0f;
        Data.DashTimer = 0f;
        Data.StopDashBuffer = 0f;
        Data.ChargeType = 1;
        Data.Scrolling = true;
        Data.DoLines = 0.25f;
        Data.Base = CameraBaseDr;
        Data.BaseOriginal = CameraBaseDr;
        Data.Additional = 0f;
        Data.ForwardSign = -1f;
        Data.FacingRadians = 0f;
        DanmakuGraze.SetTipRadians(0f);
        Data.FakeCamX = 0f;
        Data.FakeCamSpeed = 0f;
        Data.FakeCamStep = 0f;
        WorldTimeScale = 1f;
        ChargeInputLocked = false;
        CameraSpeedOverrideDr = null;
        Hitstop = false;
        HitShiftX = 0f;
        Data.CanCharge = true;
        Data.CanMoveVertically = true;
        Data.DrawAfterimages = true;
        Data.RotateControl = false;
        Data.ShakeHeart = 0;
        Data.GlowTimer = 0f;
        Data.ImageIndex = 0f;
        Data.Time = 0;
        Data.Height = 0f;
        Data.HeightVal = -Mathf.Pi;
        Data.HeightFrames = 37f;
        Data.BgFrame = 0;
        Data.ScaleFactor = 1f;
        Array.Clear(Data.Prev);
        Array.Clear(Data.PrevFrom);
        DanmakuGraze.SetLyingFlat(false);
    }

    internal static void ClearVisualsForDeath()
    {
        DanmakuOrangeSoulSounds.StopChargeLoop();
        ClearFx();
        DanmakuOrangeSoulScroll.Clear();
        DanmakuGraze.SetTipRadians(0f);
        DanmakuGraze.SetLyingFlat(false);
    }

    internal static void Tick(DanmakuSoul soul, double delta)
    {
        if (!IsActive || !soul.ParticipatesInDanmaku || !soul.IsBoundToLocalPlayer())
            return;

        if (!GodotObject.IsInstanceValid(soul.Node))
            return;

        if (soul.ScriptedMotion)
        {
            Data.NodeY = soul.Node.Position.Y;
            Data.FromY = Data.NodeY;
            Data.ToY = Data.NodeY;
            Data.NodeX = soul.Node.Position.X;
            Data.FromX = Data.NodeX;
            Data.ToX = Data.NodeX;
            if (Data.FxRoot != null && GodotObject.IsInstanceValid(Data.FxRoot))
                Data.FxRoot.Position = Vector2.Zero;
            if (Data.ChargeCon == 1)
                DanmakuOrangeSoulSounds.TickChargeLoop((float)delta);
            Present(soul, 1f);
            return;
        }

        Ensure(soul);
        soul.GrazeAppear.SetLyingFlat(true);
        soul.GrazeAppear.SetTipRadians(Data.FacingRadians);
        DanmakuGraze.SetLyingFlat(true);
        DanmakuGraze.SetTipRadians(Data.FacingRadians);

        if (Hitstop)
        {
            Present(soul, Mathf.Clamp(Data.Accum / StepSeconds, 0f, 1f));
            return;
        }

        Data.Accum += (float)delta;
        while (Data.HitstopFrames > 0 && Data.Accum >= StepSeconds)
        {
            Data.Accum -= StepSeconds;
            Data.HitstopFrames--;
        }

        if (Data.HitstopFrames > 0)
        {
            Present(soul, 1f);
            WritePosition(soul);
            return;
        }

        var steps = 0;
        while (Data.Accum >= StepSeconds && steps < 4)
        {
            Data.Accum -= StepSeconds;
            StepLogic(soul);
            steps++;
        }

        var fraction = Mathf.Clamp(Data.Accum / StepSeconds, 0f, 1f);
        if (Data.ChargeCon == 1)
            DanmakuOrangeSoulSounds.TickChargeLoop((float)delta);
        Present(soul, fraction);
        // Heart sprite is a child of the soul node. Re-apply after Present so HitShiftX
        // is still on the node (and therefore on the sprite) at the end of this tick.
        WritePosition(soul);
    }

    private static void Ensure(DanmakuSoul soul)
    {
        if (Data.Ready && Data.FxRoot != null && GodotObject.IsInstanceValid(Data.FxRoot) && Data.FxRoot.GetParent() == soul.Node)
            return;

        ClearFx();
        Data.NodeY = ClampNodeY(soul, soul.Node.Position.Y);
        Data.FromY = Data.NodeY;
        Data.ToY = Data.NodeY;
        Data.NodeX = ClampNodeX(soul.PlayableBounds, soul.Node.Position.X);
        Data.FromX = Data.NodeX;
        Data.ToX = Data.NodeX;
        WritePosition(soul);
        var origin = VisualOrigin(soul);
        for (var i = 0; i < TrailCount; i++)
        {
            Data.Prev[i] = origin;
            Data.PrevFrom[i] = origin;
        }

        Data.FxRoot = new Control
        {
            Name = "OrangeHeartFx",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ClipContents = false,
        };
        soul.Node.AddChildSafely(Data.FxRoot);
        soul.Node.ClipContents = false;

        // 残影公式已经按 DR Draw_0（gml_Object_obj_orangeheart_Draw_0）写好：
        // 第 2–9 行 camspeed = min(base*0.25 + additional*2, 0)，槽位每帧加 camspeed；
        // 第 61–75 行从 a=9 画到 a=0，alpha = 0.55-a*0.05，a>0 且相邻 |dx|<1 的跳过。
        // 冲刺是第 124–133 行 spr_orangeheart_dash + 黄雾；落地粒子是第 22–55 行 spr_bellsparkle / spr_rouxls_ripple。
        // 灵魂在内底上 ZIndex=2。残影再放 -3，有效层级会落到不透明框底下面，移动时看不见。
        // 阴影、残影、蓄力球用 -1：高于框底，仍低于后加的描边和心。冲刺层 z=2 本来就在框上。
        Data.Shadow = MakeRect(Data.FxRoot, "Shadow", -1);
        // 原作从最旧的 a=9 画到最新的 a=0，新的盖在旧的上面：同层级按加入顺序画，所以倒着建。
        for (var i = TrailCount - 1; i >= 0; i--)
            Data.Trails[i] = MakeRect(Data.FxRoot, $"Trail{i}", -1);
        for (var i = 0; i < Data.Orbs.Length; i++)
            Data.Orbs[i] = MakeRect(Data.FxRoot, $"Charge{i}", -1);
        Data.Outline = MakeRect(Data.FxRoot, "Outline", -1);
        Data.Slot = MakeRect(Data.FxRoot, "ChargeSlot", -1);
        Data.Heart = MakeRect(Data.FxRoot, "Heart", 0);
        Data.Pulse = MakeRect(Data.FxRoot, "FullCharge", 1);
        Data.Dash = MakeRect(Data.FxRoot, "Dash", 2);
        Data.DashFog = MakeRect(Data.FxRoot, "DashFog", 3);
        Data.HeartFog = MakeRect(Data.FxRoot, "HeartFog", 4);
        Data.DashFog.Material = FogMaterial();
        Data.HeartFog.Material = FogMaterial();
        Data.Ready = true;
    }

    private static void StepLogic(DanmakuSoul soul)
    {
        Data.FromY = Data.NodeY;
        Data.FromX = Data.NodeX;
        Data.Time++;
        if (soul.BoundPlayerNetId is ulong netId)
            DanmakuInvulnerability.CapRemaining(netId, InvulnCapSeconds);

        var scale = DanmakuOrangeSoulAssets.PixelScale;
        var move = MoveSpeedDr * scale * UnderdocksWater.MovementFactor(soul);
        if (Data.ChargeCon == 1)
            move *= ChargeMoveScale;

        if (Dive && !Data.RotateControl)
        {
            var input = DanmakuInput.ReadMoveDirection();
            if (input.X < 0f)
                Data.NodeX -= move;
            if (input.X > 0f)
                Data.NodeX += move;
            Data.NodeX = ClampNodeX(soul.PlayableBounds, Data.NodeX);
            Data.ToX = Data.NodeX;
        }
        else if (Data.CanMoveVertically && !Data.RotateControl)
        {
            var input = DanmakuInput.ReadMoveDirection();
            if (input.Y < 0f)
                Data.NodeY -= move;
            if (input.Y > 0f)
                Data.NodeY += move;
        }

        if (Data.ChargeCon != 4)
            Data.Base = Data.BaseOriginal;

        if (Mathf.IsEqualApprox(Data.DoLines, 0.25f))
            Data.NodeY = ClampNodeY(soul, Data.NodeY);

        Data.ToY = Data.NodeY;
        WritePosition(soul);
        Data.HeartCooldown = Approach(Data.HeartCooldown, 0f, 1f);

        // 锁定时整段蓄力状态机都不走。若只把 shoot 当成没按下，chargeCon==1 的 else 会把松手当成出手。
        if (ChargeInputLocked)
        {
            if (Data.ChargeCon != 0 || Data.DashState != 0 || Data.Dashing || Data.Additional != 0f)
                InterruptCharge();
        }
        else
        {
            var shoot = DanmakuInput.IsOrangeChargeHeld();
            if (Data.ChargeCon == 0 && Data.ShakeHeart <= 0 && Data.HeartCooldown <= 0f && Data.CanCharge && shoot)
            {
                Data.ChargeCon = 1;
                DanmakuOrangeSoulSounds.BeginChargeLoop();
                Data.ChargeTimer = 0f;
                Data.GlowTimer = 0f;
            }

            if (Data.ChargeCon == 1)
            {
                if (shoot)
                {
                    Data.DashState = 1;
                    Data.ChargeTimer = Approach(Data.ChargeTimer, ChargeFull, 1f);
                    DanmakuOrangeSoulSounds.SetChargeLoopPitch(Data.ChargeTimer);
                    // 按住时 additional 顶着前进方向，把滚屏稍稍拖慢。forward=-1 时仍是正数。
                    if (Data.Scrolling)
                        Data.Additional = -Data.ForwardSign * Mathf.Min(Data.ChargeTimer, 8f) * 0.5f;
                }
                else
                {
                    // 在原作的轻蓄力补偿和撞墙清零之前保存真实按住时长。
                    Data.DiveDashCharge01 = Mathf.Clamp(Data.ChargeTimer / ChargeFull, 0f, 1f);
                    if (Data.ChargeTimer < ChargeFull)
                        Data.ChargeTimer = 8f + Data.ChargeTimer * 0.5f;

                    DanmakuOrangeSoulSounds.StopChargeLoop();
                    DanmakuOrangeSoulSounds.PlayExplosionMmx3(0.5f, 2f);
                    Data.ChargeCon = 2;
                    Data.DashTimer = 0f;
                }
            }

            if (Data.ChargeType == 1 && Data.ChargeCon == 2)
            {
                Data.DashState = 2;
                Data.Dashing = true;
                if (!Data.Scrolling)
                {
                    DanmakuOrangeSoulSounds.PlayExplosionMmx3(1f, 1f);
                    Data.Scrolling = true;
                    Data.BaseOriginal = -11f;
                    Data.Base = -11f;
                    Data.CanMoveVertically = true;
                    Data.DrawAfterimages = true;
                    Data.BgFrame = 1;
                }

                // 松手冲刺沿着当前前进方向推镜头。forward=-1 时仍是 -(2+蓄力)。
                Data.Additional = Data.ForwardSign * (2f + Data.ChargeTimer);
                Data.ChargeCon = 3;
            }

            if (Data.ChargeType == 1 && Data.ChargeCon == 3)
            {
                var dashTarget = 4f + Data.ChargeTimer;
                Data.DashTimer += 1f;
                var t = dashTarget <= 0.0001f ? 1f : Data.DashTimer / dashTarget;
                // scr_ease_out(..., 0) 是线性。每帧对当前值再 lerp 一次，不是从起点匀速拉到 0。
                Data.Additional = Mathf.Lerp(Data.Additional, 0f, t);
                var settled = Data.ForwardSign < 0f ? Data.Additional >= -1f : Data.Additional <= 1f;
                if (settled)
                {
                    Data.HeartCooldown = 2f;
                    Data.ChargeTimer = 0f;
                    Data.DashState = 0;
                    Data.Additional = 0f;
                    Data.ChargeCon = 0;
                    Data.DashTimer = 0f;
                    Data.StopDashBuffer = 4f;
                }
            }
        }

        if (Data.DashState == 0 || Data.ChargeCon == 0 || Data.ChargeCon == 1)
        {
            Data.StopDashBuffer -= 1f;
            if (Data.StopDashBuffer <= 0f)
                Data.Dashing = false;
        }

        if (Data.ChargeCon != 1)
            DanmakuOrangeSoulSounds.StopChargeLoop();

        StepHurtFrame(soul);
        StepCamera();
        StepFreeFlight(soul);
        StepDive(soul);
        StepTrail(soul);
        StepHeight(soul);
        StepBursts();
    }

    private static void StepHurtFrame(DanmakuSoul soul)
    {
        var inv = soul.BoundPlayerNetId is ulong netId
                  && DanmakuInvulnerability.IsInvulnerable(netId, Time.GetTicksMsec());
        if (!inv)
        {
            Data.ImageIndex = 0f;
            return;
        }

        Data.ImageIndex += 0.25f;
        if (Data.ImageIndex >= 2f)
            Data.ImageIndex -= 2f;
    }

    private static void StepCamera()
    {
        Data.FakeCamSpeed = CameraSpeedOverrideDr ?? (Data.Base + Data.Additional);
        Data.FakeCamStep = Data.FakeCamSpeed * Mathf.Clamp(WorldTimeScale, 0f, 1f);
        if (!ClosedFrame)
            Data.FakeCamX += Data.FakeCamStep;
    }

    /// <summary>冲刺把心往下推（尖头朝下），不冲刺就退回锁定高度。撞到框底打断冲刺并记一次。</summary>
    private static void StepDive(DanmakuSoul soul)
    {
        if (!Dive)
            return;

        var bounds = soul.PlayableBounds;
        var floor = ClampNodeY(bounds, float.MaxValue);
        var ceiling = ClampNodeY(bounds, float.MinValue);
        var lockY = Mathf.Max(ceiling, floor - Data.DiveGapPx);
        var push = DashPushDr * DanmakuOrangeSoulAssets.PixelScale;
        if (push > 0f)
            Data.DiveOffset += push;
        else
            Data.DiveOffset = Approach(Data.DiveOffset, 0f, DiveReturnPxPerFrame);

        var y = lockY + Data.DiveOffset;
        if (y >= floor)
        {
            y = floor;
            Data.DiveOffset = floor - lockY;
            if (push > 0f)
            {
                Data.DiveFloorHitCharges.Enqueue(Data.DiveDashCharge01);
                InterruptCharge();
                BeginHitstop(DiveFloorHitstopFrames);
            }
        }

        Data.NodeY = y;
        Data.ToY = y;
        WritePosition(soul);
    }

    /// <summary>
    /// 镜头这一步落到心上：世界向左滚多少，心就向右飞多少。
    /// 顶到左右框边就掉头，不然一直朝墙飞的心再也转不回来。
    /// </summary>
    private static void StepFreeFlight(DanmakuSoul soul)
    {
        if (!FreeFlight)
            return;

        var bounds = soul.PlayableBounds;
        var x = Data.NodeX - Data.FakeCamStep * DanmakuOrangeSoulAssets.PixelScale;
        var clamped = ClampNodeX(bounds, x);
        Data.NodeX = clamped;
        Data.ToX = Data.NodeX;
        WritePosition(soul);
        if (Mathf.IsEqualApprox(clamped, x))
            return;

        var hitRight = clamped < x && Data.ForwardSign < 0f;
        var hitLeft = clamped > x && Data.ForwardSign > 0f;
        if (hitRight || hitLeft)
            ReverseFlight(0);
    }

    /// <summary>
    /// 残影只用前进方向上的镜头分量。符号为 −1 时与原来的 <c>min(..., 0)</c> 相同。
    /// </summary>
    private static float CameraTrailDr()
    {
        if (ClosedFrame)
            return 0f;

        var camDr = CameraSpeedOverrideDr ?? (Data.Base * 0.25f + Data.Additional * 2f);
        return Data.ForwardSign < 0f ? Mathf.Min(camDr, 0f) : Mathf.Max(camDr, 0f);
    }

    private static void StepTrail(DanmakuSoul soul)
    {
        if (!Data.DrawAfterimages)
            return;

        Array.Copy(Data.Prev, Data.PrevFrom, TrailCount);
        // The camera step already includes WorldTimeScale. Data.Trails used the unscaled
        // formula, so cry's 0.22 spotlight threw the ghosts ahead of the heart once
        // per logic tick. Scale 1 is the original DR step.
        var camPx = CameraTrailDr() * DanmakuOrangeSoulAssets.PixelScale
            * Mathf.Clamp(WorldTimeScale, 0f, 1f);
        for (var a = TrailCount - 1; a > 0; a--)
            Data.Prev[a] = Data.Prev[a - 1] + new Vector2(camPx, 0f);

        Data.Prev[0] = VisualOrigin(soul) + new Vector2(camPx, 0f);
    }

    private static void StepHeight(DanmakuSoul soul)
    {
        if (!Mathf.IsEqualApprox(Data.HeightVal, -Mathf.Pi))
        {
            var step = Mathf.Pi / Mathf.Max(1f, Data.HeightFrames);
            Data.HeightVal = Approach(Data.HeightVal, Mathf.Pi, step);
            if (Data.HeightVal >= Mathf.Pi - 0.0001f)
                Land(soul);
        }

        Data.Height = Mathf.Sin(Data.HeightVal) * 105f;
        if (Data.ShakeHeart > 0)
            Data.ShakeHeart--;

        if (Data.DashState == 1 && Data.ChargeTimer >= ChargeFull)
            Data.GlowTimer += 0.5f;
    }

    private static void Land(DanmakuSoul soul)
    {
        Data.HeightVal = -Mathf.Pi;
        Data.HeightFrames += Mathf.Floor((37f - Data.HeightFrames) * 0.5f);
        Data.Additional = 0f;
        Data.ChargeCon = 3;
        DanmakuOrangeSoulSounds.PlaySplash();
        SpawnLanding(soul);
    }

    private static void StepBursts()
    {
        var cam = ClosedFrame
            ? 0f
            : Data.FakeCamSpeed * Mathf.Clamp(WorldTimeScale, 0f, 1f) * DanmakuOrangeSoulAssets.PixelScale;
        for (var i = Data.Bursts.Count - 1; i >= 0; i--)
        {
            if (!Data.Bursts[i].Tick(cam))
            {
                Data.Bursts[i].Free();
                Data.Bursts.RemoveAt(i);
            }
        }
    }

    private static void Present(DanmakuSoul soul, float fraction)
    {
        soul.SetBuiltinSpriteVisible(false);
        soul.ReleaseLockedSpriteRotation();
        var parent = soul.Node.GetParent() as Control;
        if (parent != null && !ClosedFrame)
        {
            // 刚走完一步时 fraction≈0，先画上一步的镜头，再滑向这一步。和心的 Y 同一套滞后。
            var visualCamDr = Data.FakeCamX - Data.FakeCamStep * (1f - fraction);
            DanmakuOrangeSoulScroll.Tick(parent, visualCamDr);
        }

        var drawnOffset = Vector2.Zero;
        if (Data.FxRoot != null && GodotObject.IsInstanceValid(Data.FxRoot))
        {
            var visualY = Mathf.Lerp(Data.FromY, Data.ToY, fraction);
            // Node Y is the logic sample (it steps at 30 Hz). The heart lives on this
            // offset so it glides. Cry holds the graze frame for the whole turn; that
            // frame is a sibling of the heart, so it has to take the same offset or it
            // leaps a full logic step ahead of the heart every tick.
            var offsetX = ClosedFrame ? Mathf.Lerp(Data.FromX, Data.ToX, fraction) - soul.Node.Position.X : 0f;
            drawnOffset = new Vector2(offsetX, visualY - soul.Node.Position.Y);
            Data.FxRoot.Position = drawnOffset;
        }

        soul.GrazeAppear.SetHeartOffset(drawnOffset);

        if (Data.Heart == null || !GodotObject.IsInstanceValid(Data.Heart))
            return;

        var lift = new Vector2(0f, -Data.Height * DanmakuOrangeSoulAssets.PixelScale);
        var ground = HeartTopLeft;
        var top = ground + lift;
        var frame = (int)Data.ImageIndex;
        var heartTex = DanmakuOrangeSoulAssets.HeartWhite(frame) ?? DanmakuOrangeSoulAssets.HeartWhite(0);
        Show(Data.Heart, heartTex, top, HeartDrawSize, DanmakuOrangeSoulAssets.GmOrange, heartTex != null);
        if (Data.Outline != null)
            Show(Data.Outline, DanmakuOrangeSoulAssets.Outline(0), top, HeartDrawSize, DanmakuOrangeSoulAssets.GmOrange, true);
        PresentSlot(top);
        PresentPulse(top);
        PresentOrbs(top);
        PresentDash(top);
        PresentShadow(ground);
        PresentTrails(soul, fraction);
    }

    private static void PresentSlot(Vector2 top)
    {
        if (Data.Slot == null)
            return;

        float widthDr = 0f;
        if (Data.ChargeCon != 5)
        {
            // 冲刺分量与前进方向同号，蓄力分量顶着前进方向。
            // forward=-1 时与原来的 additional<0（冲刺）/ additional>0（蓄力）相同。
            var along = Data.ForwardSign * Data.Additional;
            if (along > 0f)
                widthDr = Mathf.Min(20f, Mathf.Abs(Data.Additional * 1.11f));
            else if (along < 0f)
                widthDr = Mathf.Min(20f, Mathf.Abs(Data.ChargeTimer * 1.25f));
        }

        var texture = DanmakuOrangeSoulAssets.Outline(1);
        if (texture == null || widthDr < 0.5f)
        {
            Data.Slot.Visible = false;
            return;
        }

        Data.SlotAtlas ??= new AtlasTexture();
        Data.SlotAtlas.Atlas = texture;
        Data.SlotAtlas.Region = new Rect2(0f, 0f, widthDr, DanmakuOrangeSoulAssets.HeartSourceSize);
        Data.Slot.Texture = Data.SlotAtlas;
        Data.Slot.Position = top;
        Data.Slot.Size = new Vector2(HeartDrawSize.X * (widthDr / 20f), HeartDrawSize.Y);
        Data.Slot.Scale = Vector2.One;
        // 缩放是 1，转角为 0 时支点不改位置。掉头后蓄力条跟着尖头翻到另一侧。
        Data.Slot.PivotOffset = HeartDrawSize * 0.5f;
        Data.Slot.Rotation = Data.FacingRadians;
        Data.Slot.Modulate = DanmakuOrangeSoulAssets.ChargeSlot;
        Data.Slot.Visible = true;
    }

    private static void PresentPulse(Vector2 top)
    {
        if (Data.Pulse == null)
            return;

        if (Data.DashState != 1 || Data.ChargeTimer < ChargeFull)
        {
            Data.Pulse.Visible = false;
            return;
        }

        var alpha = 0.5f + Mathf.Sin(Data.GlowTimer) * 0.5f;
        Show(Data.Pulse, DanmakuOrangeSoulAssets.Outline(1), top, HeartDrawSize, new Color(1f, 1f, 1f, alpha), true);
    }

    private static void PresentOrbs(Vector2 top)
    {
        var show = Data.DashState == 1 && Data.ChargeTimer < ChargeFull;
        var texture = DanmakuOrangeSoulAssets.ChargeOrb;
        var zCharge = (Data.ChargeTimer * 2f) % 35f;
        var alf = Data.ChargeTimer / 10f - 0.2f;
        var alpha = 0.25f + alf * 0.75f;
        var gm = 4f - zCharge * 2f / 35f;
        var display = gm * DanmakuOrangeSoulAssets.PixelScale;
        var origin = new Vector2(3f, 3f);
        var radius = 35f - zCharge;
        for (var i = 0; i < Data.Orbs.Length; i++)
        {
            var orb = Data.Orbs[i];
            if (orb == null || !GodotObject.IsInstanceValid(orb))
                continue;

            if (!show || texture == null)
            {
                orb.Visible = false;
                continue;
            }

            var rot = i * 90f + zCharge * 5f;
            var rad = Mathf.DegToRad(rot);
            var xx = Mathf.Sin(rad) * radius;
            var yy = Mathf.Cos(rad) * radius;
            var center = top + new Vector2(9f - xx, 10f - yy) * DanmakuOrangeSoulAssets.PixelScale;
            orb.Texture = texture;
            orb.Size = texture.GetSize();
            orb.Scale = Vector2.One * display;
            orb.Position = center - origin * display;
            orb.Modulate = new Color(1f, 1f, 1f, alpha);
            orb.Visible = true;
        }
    }

    private static void PresentDash(Vector2 top)
    {
        if (Data.Dash == null || Data.DashFog == null || Data.HeartFog == null)
            return;

        if (Data.DashState != 2)
        {
            Data.Dash.Visible = false;
            Data.DashFog.Visible = false;
            Data.HeartFog.Visible = false;
            return;
        }

        var wave = Mathf.Sin(Data.Time * 1.5f);
        var texture = DanmakuOrangeSoulAssets.Dash(Data.Time);
        var anchor = top + new Vector2(-2f, 0f) * DanmakuOrangeSoulAssets.PixelScale;
        var origin = new Vector2(39f, 3f);
        if (Data.ChargeCon != 5 && texture != null)
        {
            var scaleX = 1.25f - (0.45f + wave * 0.2f);
            var alpha = 0.45f + wave * 0.2f;
            PlaceOrigin(Data.Dash, texture, anchor, origin, new Vector2(scaleX, 1f), DanmakuOrangeSoulAssets.GmOrange with { A = alpha });

            var fogScale = 1.25f - (0.225f + wave * 0.1f);
            var fogAlpha = 0.225f + wave * 0.1f;
            PlaceOrigin(Data.DashFog, texture, anchor, origin, new Vector2(fogScale, 1f), new Color(1f, 1f, 1f, fogAlpha));
        }
        else
        {
            Data.Dash.Visible = false;
            Data.DashFog.Visible = false;
        }

        var heart = DanmakuOrangeSoulAssets.HeartWhite(0);
        var heartAlpha = 0.45f + wave * 0.2f;
        Show(Data.HeartFog, heart, top, HeartDrawSize, new Color(1f, 1f, 1f, heartAlpha), heart != null);
        var heartCenter = top + HeartDrawSize * 0.5f;
        FaceAround(Data.Dash, heartCenter);
        FaceAround(Data.DashFog, heartCenter);
    }

    /// <summary>
    /// 绕心的中心转，冲刺残影跟着尖头换到另一侧。
    /// <see cref="PlaceOrigin"/> 把图摆在支点 0 上，缩放又不是 1。只改 PivotOffset 会把图挪走。
    /// 这里同时改位置，转角为 0 时和改支点前重合。
    /// </summary>
    private static void FaceAround(TextureRect? rect, Vector2 pivotInParent)
    {
        if (rect == null || !GodotObject.IsInstanceValid(rect) || !rect.Visible)
            return;

        var scale = rect.Scale;
        var placed = rect.Position;
        var sx = Mathf.Abs(scale.X) < 0.0001f ? 1f : scale.X;
        var sy = Mathf.Abs(scale.Y) < 0.0001f ? 1f : scale.Y;
        var pivot = new Vector2(
            (pivotInParent.X - placed.X) / sx,
            (pivotInParent.Y - placed.Y) / sy);
        rect.Position = pivotInParent - pivot;
        rect.PivotOffset = pivot;
        rect.Rotation = Data.FacingRadians;
    }

    private static void PresentShadow(Vector2 ground)
    {
        if (Data.Shadow == null)
            return;

        var texture = DanmakuOrangeSoulAssets.Shadow;
        // Sin(-Pi) is a tiny positive float, so height>0 was true on the ground and drew a
        // permanent brown ellipse under the heart. Only show while clearly airborne.
        if (Data.Height <= 1f || Mathf.IsEqualApprox(Data.HeightVal, -Mathf.Pi) || texture == null)
        {
            Data.Shadow.Visible = false;
            return;
        }

        var sine = Mathf.Sin(Data.HeightVal);
        var gm = new Vector2(3f - sine, 1.5f - sine * 0.5f);
        var anchor = ground + new Vector2(10f, 10f) * DanmakuOrangeSoulAssets.PixelScale;
        PlaceOrigin(Data.Shadow, texture, anchor, texture.GetSize() * 0.5f, gm, DanmakuOrangeSoulAssets.ShadowTint);
    }

    private static void PresentTrails(DanmakuSoul soul, float fraction)
    {
        var view = (soul.Node.GetParent() as Control)?.Size ?? Vector2.Zero;
        var fx = Data.FxRoot != null && GodotObject.IsInstanceValid(Data.FxRoot) ? Data.FxRoot.Position : Vector2.Zero;
        for (var a = 0; a < TrailCount; a++)
        {
            var trail = Data.Trails[a];
            if (trail == null || !GodotObject.IsInstanceValid(trail))
                continue;

            if (!Data.DrawAfterimages)
            {
                trail.Visible = false;
                continue;
            }

            if (a > 0)
            {
                // 俯冲是竖着走的，按两帧之间的距离算，不然往下冲没有残影。
                var dxDr = (Dive
                        ? Data.Prev[a].DistanceTo(Data.Prev[a - 1])
                        : Mathf.Abs(Data.Prev[a].X - Data.Prev[a - 1].X))
                    / DanmakuOrangeSoulAssets.PixelScale;
                if (dxDr < 1f)
                {
                    trail.Visible = false;
                    continue;
                }
            }

            var drawn = new Vector2(
                Mathf.Lerp(Data.PrevFrom[a].X, Data.Prev[a].X, fraction),
                Mathf.Lerp(Data.PrevFrom[a].Y, Data.Prev[a].Y, fraction));
            var texture = DanmakuOrangeSoulAssets.HeartWhite((int)Data.ImageIndex) ?? DanmakuOrangeSoulAssets.HeartWhite(0);
            var local = drawn - soul.Node.Position - fx;
            if (view != Vector2.Zero && (drawn.X < -48f || drawn.X > view.X + 48f))
            {
                trail.Visible = false;
                continue;
            }

            var alpha = 0.55f - a * 0.05f;
            Show(trail, texture, local, HeartDrawSize, DanmakuOrangeSoulAssets.GmOrange with { A = alpha }, texture != null);
        }
    }

    private static void SpawnLanding(DanmakuSoul soul)
    {
        var parent = soul.Node.GetParent() as Control;
        if (parent == null)
            return;

        var scale = DanmakuOrangeSoulAssets.PixelScale;
        var corner = soul.Node.Position + HeartTopLeft + new Vector2(20f, 20f) * scale;
        var count = Data.Rng.RandiRange(5, 10);
        for (var i = 0; i < count; i++)
        {
            var dir = 45f + Data.Rng.RandfRange(-20f, 20f);
            var speed = (16f + Data.Rng.Randf() * 12f) * scale;
            var rad = Mathf.DegToRad(dir);
            var velocity = new Vector2(Mathf.Cos(rad), -Mathf.Sin(rad)) * speed;
            var gravity = (0.5f + Data.Rng.Randf() * 0.5f) * scale;
            var accel = 0.9f - Data.Rng.Randf() * 0.1f;
            var shrink = 0.05f + Data.Rng.Randf() * 0.05f;
            var at = corner + new Vector2(Data.Rng.RandfRange(-48f, 0f), Data.Rng.RandfRange(-12f, 12f)) * scale;
            Data.Bursts.Add(Burst.Sparkle(parent, at, velocity, gravity, accel, shrink));
        }

        for (var a = 0; a < 2; a++)
            Data.Bursts.Add(Burst.Ripple(parent, corner, 2f + a * 2f));
    }

    /// <summary>飞入动画的落点：判定中心，和 <see cref="PlaceLogicPosition"/> 同一颗心。</summary>
    internal static Vector2 GetAppearCenterLocal(Vector2 interiorSize) =>
        LogicNodePosition(new Rect2(Vector2.Zero, interiorSize)) + DanmakuSoul.HitboxSize * 0.5f;

    /// <summary>出现结束时把逻辑坐标放到原作出生点，避免先落到几何中心再被拽走。</summary>
    internal static void PlaceLogicPosition(DanmakuSoul soul)
    {
        if (!GodotObject.IsInstanceValid(soul.Node))
            return;

        var bounds = soul.PlayableBounds;
        if (bounds.Size == Vector2.Zero && soul.Node.GetParent() is Control parent)
            bounds = new Rect2(Vector2.Zero, parent.Size);

        var node = LogicNodePosition(bounds);
        Data.NodeY = node.Y;
        Data.FromY = Data.NodeY;
        Data.ToY = Data.NodeY;
        Data.NodeX = node.X;
        Data.FromX = Data.NodeX;
        Data.ToX = Data.NodeX;
        soul.Node.Position = node;
    }

    /// <summary>
    /// 撞上时打断冲刺，照 floweryjarona：清掉 dash / 蓄力，心可以马上再蓄。
    /// 不改移动速度、蓄力上限这些参数。
    /// </summary>
    internal static void InterruptCharge()
    {
        if (!IsActive)
            return;

        DanmakuOrangeSoulSounds.StopChargeLoop();
        Data.ChargeCon = 0;
        Data.ChargeTimer = 0f;
        Data.DashState = 0;
        Data.Dashing = false;
        Data.DashTimer = 0f;
        Data.Additional = 0f;
        Data.DiveDashCharge01 = 0f;
        Data.HeartCooldown = 0f;
        Data.StopDashBuffer = 0f;
        Data.GlowTimer = 0f;
    }

    /// <summary>写下 <see cref="HitShiftX"/> 并立刻改心的位置，同一帧的碰撞能读到击退。</summary>
    internal static void SetHitShiftX(DanmakuSoul soul, float pixels)
    {
        HitShiftX = pixels;
        if (!IsActive || !GodotObject.IsInstanceValid(soul.Node) || soul.ScriptedMotion)
            return;

        WritePosition(soul);
    }

    private static void WritePosition(DanmakuSoul soul)
    {
        if (ClosedFrame)
            soul.Node.Position = new Vector2(Data.NodeX + HitShiftX, Data.NodeY);
        else if (Data.ChargeType == 1)
            soul.Node.Position = new Vector2(LockedX(soul) + HitShiftX, Data.NodeY);
    }

    private static float LockedX(DanmakuSoul soul) =>
        HeartLeftIn(soul.PlayableBounds) - HeartTopLeft.X;

    /// <summary>自由飞行出生在框的几何中心（判定中心对准）。锁定横向时是原作出生点。</summary>
    private static Vector2 LogicNodePosition(Rect2 bounds)
    {
        if (FreeFlight)
        {
            var center = bounds.GetCenter() - DanmakuSoul.HitboxSize * 0.5f;
            return new Vector2(ClampNodeX(bounds, center.X), ClampNodeY(bounds, center.Y));
        }

        if (Dive)
        {
            var center = bounds.GetCenter() - DanmakuSoul.HitboxSize * 0.5f;
            var floor = ClampNodeY(bounds, float.MaxValue);
            var lockY = Mathf.Max(ClampNodeY(bounds, float.MinValue), floor - Data.DiveGapPx);
            return new Vector2(ClampNodeX(bounds, center.X), lockY);
        }

        return new Vector2(
            HeartLeftIn(bounds) - HeartTopLeft.X,
            ClampNodeY(bounds, bounds.GetCenter().Y - HeartTopLeft.Y));
    }

    /// <summary>画出的心整颗留在框里。</summary>
    private static float ClampNodeX(Rect2 bounds, float x)
    {
        var left = bounds.Position.X - HeartTopLeft.X;
        var right = bounds.End.X - HeartDrawSize.X - HeartTopLeft.X;
        if (right < left)
            return (left + right) * 0.5f;

        return Mathf.Clamp(x, left, right);
    }

    /// <summary>精灵左缘。原作 <c>scr_get_box(4) - 75</c>，按 640 宽画面的比例落到当前框。</summary>
    private static float HeartLeftIn(Rect2 bounds) =>
        bounds.Position.X + bounds.Size.X * (0.5f - SpawnLeftOfCenterDr / ReferenceCameraWidthDr);

    private static float ClampNodeY(DanmakuSoul soul, float y) => ClampNodeY(soul.PlayableBounds, y);

    private static float ClampNodeY(Rect2 bounds, float y)
    {
        var scale = DanmakuOrangeSoulAssets.PixelScale;
        var top = bounds.Position.Y + 5f * scale - HeartTopLeft.Y;
        var bottom = bounds.End.Y - 23f * scale - HeartTopLeft.Y;
        if (bottom < top)
            return (top + bottom) * 0.5f;

        return Mathf.Clamp(y, top, bottom);
    }

    private static Vector2 VisualOrigin(DanmakuSoul soul) =>
        soul.Node.Position + HeartTopLeft + new Vector2(0f, -Data.Height * DanmakuOrangeSoulAssets.PixelScale);

    private static float Approach(float value, float target, float amount)
    {
        if (value < target)
            return Mathf.Min(value + amount, target);

        if (value > target)
            return Mathf.Max(value - amount, target);

        return value;
    }

    private static TextureRect MakeRect(Control parent, string name, int z)
    {
        var rect = new TextureRect
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ZIndex = z,
            Visible = false,
        };
        parent.AddChildSafely(rect);
        return rect;
    }

    private static void Show(TextureRect rect, Texture2D? texture, Vector2 topLeft, Vector2 size, Color modulate, bool visible)
    {
        if (!visible || texture == null)
        {
            rect.Visible = false;
            return;
        }

        rect.Texture = texture;
        rect.Position = topLeft;
        rect.Size = size;
        rect.Scale = Vector2.One;
        rect.PivotOffset = size * 0.5f;
        rect.Rotation = Data.FacingRadians;
        rect.Modulate = modulate;
        rect.Visible = true;
    }

    private static void PlaceOrigin(
        TextureRect rect,
        Texture2D texture,
        Vector2 anchor,
        Vector2 origin,
        Vector2 gmScale,
        Color modulate)
    {
        var display = gmScale * DanmakuOrangeSoulAssets.PixelScale;
        rect.Texture = texture;
        rect.Size = texture.GetSize();
        rect.Scale = display;
        rect.Position = anchor - origin * display;
        rect.PivotOffset = Vector2.Zero;
        rect.Rotation = 0f;
        rect.Modulate = modulate;
        rect.Visible = true;
    }

    private static ShaderMaterial? FogMaterial()
    {
        if (Data.Fog != null && GodotObject.IsInstanceValid(Data.Fog))
            return Data.Fog;

        var shader = new Shader
        {
            Code = """
                shader_type canvas_item;
                void fragment() {
                    vec4 tex = texture(TEXTURE, UV);
                    COLOR = vec4(1.0, 1.0, 0.0, tex.a * COLOR.a);
                }
                """,
        };
        Data.Fog = new ShaderMaterial { Shader = shader };
        return Data.Fog;
    }

    private static void ClearFx()
    {
        foreach (var burst in Data.Bursts)
            burst.Free();
        Data.Bursts.Clear();

        if (Data.FxRoot != null && GodotObject.IsInstanceValid(Data.FxRoot))
        {
            var soulNode = Data.FxRoot.GetParent();
            Data.FxRoot.QueueFree();
            if (soulNode != null)
            {
                foreach (var child in soulNode.GetChildren())
                {
                    if (child is CanvasItem sprite && sprite.Name == "Sprite")
                        sprite.Visible = true;
                }
            }
        }

        Data.FxRoot = null;
        Data.Outline = null;
        Data.Heart = null;
        Data.Slot = null;
        Data.Pulse = null;
        Data.Shadow = null;
        Data.Dash = null;
        Data.DashFog = null;
        Data.HeartFog = null;
        Array.Clear(Data.Orbs);
        Array.Clear(Data.Trails);
        Data.Ready = false;
    }

    private sealed class Burst
    {
        private TextureRect? _rect;

        private Vector2 _velocity;

        private float _gravity;

        private float _accel = 1f;

        private float _shrink;

        private float _gmScale = 1f;

        private float _age;

        private float _life;

        private bool _sparkle;

        private float _growTo = 1f;

        private Vector2 _origin;

        internal static Burst Sparkle(
            Control parent,
            Vector2 at,
            Vector2 velocity,
            float gravity,
            float accel,
            float shrink)
        {
            var burst = new Burst
            {
                _velocity = velocity,
                _gravity = gravity,
                _accel = accel,
                _shrink = shrink,
                _sparkle = true,
                _life = 48f,
                _origin = new Vector2(7.5f, 7.5f),
            };
            burst.Attach(parent, at, DanmakuOrangeSoulAssets.Sparkle(0));
            return burst;
        }

        internal static Burst Ripple(Control parent, Vector2 at, float growTo)
        {
            var texture = DanmakuOrangeSoulAssets.Ripple(0);
            var burst = new Burst
            {
                _sparkle = false,
                _life = 16f,
                _gmScale = 0f,
                _growTo = growTo,
                _origin = texture?.GetSize() * 0.5f ?? Vector2.Zero,
            };
            burst.Attach(parent, at, texture);
            return burst;
        }

        internal bool Tick(float cameraPixels)
        {
            if (_rect == null || !GodotObject.IsInstanceValid(_rect))
                return false;

            _age += 1f;
            if (_sparkle)
            {
                _velocity *= _accel;
                _velocity.Y += _gravity;
                _rect.Position += _velocity + new Vector2(cameraPixels, 0f);
                _gmScale = Mathf.Max(0f, _gmScale - _shrink);
                var frame = DanmakuOrangeSoulAssets.Sparkle((int)_age);
                if (frame != null)
                    _rect.Texture = frame;
            }
            else
            {
                var u = Mathf.Clamp(_age / 16f, 0f, 1f);
                _gmScale = Mathf.Lerp(0f, _growTo, u);
                _rect.Position += new Vector2(cameraPixels, 0f);
                var alpha = Mathf.Lerp(1f, 0f, u);
                _rect.Modulate = DanmakuOrangeSoulAssets.SplashTint with { A = alpha };
            }

            var display = _gmScale * DanmakuOrangeSoulAssets.PixelScale;
            _rect.Scale = Vector2.One * display;
            if (_sparkle)
                _rect.Modulate = DanmakuOrangeSoulAssets.SplashTint;

            return _age < _life && _gmScale > 0.02f;
        }

        internal void Free()
        {
            if (_rect != null && GodotObject.IsInstanceValid(_rect))
                _rect.QueueFree();
            _rect = null;
        }

        private void Attach(Control parent, Vector2 anchor, Texture2D? texture)
        {
            if (texture == null)
                return;

            var display = _gmScale * DanmakuOrangeSoulAssets.PixelScale;
            _rect = new TextureRect
            {
                Name = _sparkle ? "Sparkle" : "Ripple",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                Size = texture.GetSize(),
                Scale = Vector2.One * Mathf.Max(display, 0.01f),
                Position = anchor - _origin * Mathf.Max(display, 0.01f),
                Modulate = DanmakuOrangeSoulAssets.SplashTint,
                ZIndex = 4,
            };
            parent.AddChildSafely(_rect);
        }
    }
}
