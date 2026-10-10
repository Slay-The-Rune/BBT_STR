using BBT_STR.Combat;
using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Events;

internal static partial class ArchitectYellowCg
{
    private sealed partial class Performance
    {
        /// <summary>
        /// 这段 CG 的手感旋钮。时间单位是秒，位移是像素。
        /// 过场里 Engine.TimeScale 为 0，这里的动画都吃未缩放 delta，不要改去用 Tween。
        /// KnockBoltPx 是每下点射最终把闪电推上去的距离，和改之前的 36 一致。
        /// </summary>
        private static class Juice
        {
            internal const float PromptIdleDelaySec = 2.15f;

            internal const float KeyLoopHz = 1.35f;

            internal const float KeyLoopApproach = 0.32f;

            internal const float KeyLoopRelease = 0.58f;

            internal const float KeyPressEchoSec = 0.34f;

            internal const float KeyEchoHoldPortion = 0.42f;

            internal const float KeySpring = 340f;

            internal const float KeyDamp = 26f;

            internal const float ArrowSpring = 460f;

            internal const float ArrowDamp = 28f;

            internal const float KeyTapKick = 14f;

            internal const float ArrowTapKick = 18f;

            internal const float KeySquashX = 0.11f;

            internal const float KeySquashY = 0.16f;

            internal const float KeyReleaseStretch = 0.045f;

            internal const float KeyReleaseMax = 0.2f;

            internal const float KeyDipPx = 3.5f;

            internal const float KeyFlashDecay = 7.5f;

            internal const float KeyImpactAt = 0.72f;

            internal const float KeyImpactRearm = 0.4f;

            internal const float KeyImpactCooldown = 0.16f;

            internal const float PromptPop = 0.05f;

            internal const float PromptFadePerSec = 2.8f;

            internal const float PromptAppearPerSec = 4.2f;

            internal const int KeyPuffCount = 7;

            internal const float KeyWaveLife = 0.28f;

            internal const float RingPadding = 36f;

            internal const float RingFullPulse = 0.045f;

            internal const float ChargeInviteSlow = 0.82f;

            internal const float ChargeRumblePx = 1.6f;

            internal const float ChargeFullRumblePx = 3.4f;

            internal const float ChargeFullPulseHz = 22f;

            internal const float ChargeSoulRumble = 0.7f;

            internal const float ChargeSoulRumbleFull = 1.5f;

            internal const float RumbleDecayPxPerSec = 18f;

            internal static readonly Color RingColor = new(1f, 0.86f, 0.22f, 1f);

            internal static readonly Color RingTrackColor = new(1f, 0.9f, 0.5f, 0.4f);

            internal const float KnockBoltPx = 36f;

            internal const float KnockBoltKick = 210f;

            internal const float KnockSoulRecoil = 90f;

            internal const int KnockSparkCount = 5;

            internal const float KnockSparkSpeed = 220f;

            internal const float KnockSparkLife = 0.28f;

            internal static readonly float[] KnockHitstopSec = [0.04f, 0.055f, 0.075f];

            internal static readonly float[] KnockShakePx = [5f, 8f, 12f];

            /// <summary>点射只在命中点亮一下，不铺满屏。三下略微变大。</summary>
            internal static readonly float[] KnockGlowAlpha = [0.4f, 0.5f, 0.62f];

            internal static readonly float[] KnockGlowStart = [0.22f, 0.28f, 0.34f];

            internal const float KnockGlowExpand = 1.7f;

            internal const float KnockGlowLife = 0.14f;

            internal static readonly float[] KnockSoulFlash = [0.08f, 0.14f, 0.2f];

            internal const float BoltSpring = 190f;

            internal const float BoltDamp = 13f;

            internal const float SoulSpring = 240f;

            internal const float SoulDamp = 15f;

            internal const float SoulSquashFromVel = 0.00115f;

            internal const float SoulSquashFromOffset = 0.012f;

            internal const float SoulSquashMax = 0.2f;

            internal const float SoulFlashDecay = 5.5f;

            internal const float ReleaseSoulKick = 140f;

            internal const float ReleaseShakePx = 7f;

            internal const float ReleaseFlashA = 0.48f;

            internal const float ReleaseChroma = 0.006f;

            /// <summary>斩击时间：先缓进近停，再缓进慢放，切开后缓回原速，不要阶跃。</summary>
            internal const float SlashHitstopFloor = 0.05f;

            internal const float SlashEaseInSec = 0.08f;

            internal const float SlashEaseToSlowSec = 0.18f;

            internal const float SlashSlowScale = 0.34f;

            internal const float SlashEaseOutSec = 0.45f;

            internal const float SlashSlowMaxSec = 1.35f;

            internal const float SlashLingerSec = 0.68f;

            internal const float SlashMissHoldSec = 0.28f;

            internal const float SlashFadeSec = 0.48f;

            internal const float SlashShakePx = 16f;

            internal const float SlashSoulFlash = 0.28f;

            internal const float SlashSoulRecoil = 110f;

            internal const int SlashSparkCount = 22;

            internal const float SlashSparkSpeed = 380f;

            internal const float SlashSparkLife = 0.42f;

            internal const float SlashRingEndScale = 2.8f;

            internal const float SlashRingLife = 0.36f;

            internal const float SlashImpactScale = 0.55f;

            internal const float SlashImpactAlpha = 0.7f;

            internal const float SlashImpactLife = 0.22f;

            internal const float SliceOpenSec = 0.4f;

            internal const float SliceStaggerSec = 0.12f;

            internal const float SliceGapPx = 92f;

            internal const float SliceDriftPxPerSec = 34f;

            internal const float SlicePeelRadians = 0.5f;

            internal const float SliceCruiseSpin = 0.4f;

            internal const float SliceFallPx = 14f;

            internal const float SliceFallDriftPxPerSec = 20f;

            internal const float SliceStretch = 0.1f;

            internal const float SliceFadeDelay = 0.2f;

            internal const float SliceFadeSec = 0.72f;

            internal const float SliceHotSec = 0.18f;

            internal const float SliceHotR = 0.4f;

            internal const float SliceHotG = 0.24f;

            internal const float SliceHotB = 0.06f;

            internal const int SliceSparkCount = 8;

            internal const float SliceSparkSpeed = 260f;

            internal const float SliceSparkLife = 0.34f;

            internal const float SeamWidth = 5f;

            internal const float SeamFadeSec = 0.45f;

            internal const float SeamRemain = 0.22f;

            internal const float ScarGlowWidth = 26f;

            internal const float ScarGlowAlpha = 0.2f;

            internal const float ScarCoreWidth = 1.8f;

            internal const float ScarCoreAlpha = 0.32f;

            internal const float AfterglowLinger = 0.4f;

            internal const float AfterglowSettlePerSec = 1.35f;

            internal const float ArcBowPx = 28f;

            internal const float ArcSwayPx = 7f;

            internal const float ArcSwayTurns = 1.2f;

            internal const float ArcPointSpacing = 8f;

            internal const float ArcGlowWidth = 15f;

            internal const float ArcCoreWidth = 2.1f;

            internal const float CutHeadAlpha = 0.45f;

            internal const float CutHeadScale = 0.4f;

            internal const float SparkInterval = 0.028f;

            internal const float TrailSparkSpeed = 180f;

            internal const float TrailSparkLife = 0.24f;

            internal const float ShakeDecayPxPerSec = 46f;

            internal const float ShakeStepSec = 0.028f;

            internal const float FlashDecay = 16f;

            internal const float ChromaDecay = 0.055f;

            internal const float MoteDrag = 2.6f;

            internal const float MoteGravity = 70f;

            internal const float SparkVelMin = 0.22f;

            internal const float SparkVelMax = 1.55f;

            internal const float SparkGravityMin = 20f;

            internal const float SparkGravityMax = 240f;

            internal const float SparkLiftChance = 0.32f;

            internal const float SparkSpread = 1.15f;

            internal const int MoteCap = 72;
        }

        private enum SlashClock
        {
            None,
            IntoFreeze,
            IntoSlow,
            Hold,
            EaseOut,
        }

        private Vector2 _hostRest;

        private Vector2 _soulBase;

        private Vector2 _boltTarget;

        private Vector2 _boltKick;

        private Vector2 _boltKickVel;

        private Vector2 _soulKick;

        private Vector2 _soulKickVel;

        private float _shake;

        private Vector2 _shakeOffset = Vector2.Right;

        private float _shakeStep;

        private float _knockFreeze;

        private SlashClock _slashClock;

        private float _motionScale = 1f;

        private float _motionFrom = 1f;

        private float _motionTo = 1f;

        private float _motionEase;

        private float _motionEaseDur = 0.001f;

        private float _slashHold;

        private float _afterglow = 1f;

        private bool _afterglowSettling;

        private bool _trackingCut;

        private Vector2 _lastPartGlobal;

        private float _flashA;

        private Color _flashTint = Colors.White;

        private float _chromaAmt;

        private float _soulFlash;

        private float _keyFlash;

        private float _keyGlow;

        private float _cuePress;

        private float _cuePressVel;

        private float _cueArrow;

        private float _cueArrowVel;

        private bool _cueImpactArmed = true;

        private float _impactCooldown;

        private float _promptEcho;

        private float _promptRumble;

        private bool _zWasDown;

        private int _releaseBurstId = -1;

        private float _sparkTimer;

        private float _scarX;

        private float _scarBottom;

        private float _scarTop;

        private ColorRect? _flash;

        private ColorRect? _chroma;

        private BackBufferCopy? _chromaCopy;

        private ShaderMaterial? _chromaMaterial;

        private Line2D? _scarGlow;

        private Line2D? _scarCore;

        private Sprite2D? _cutHead;

        private Line2D? _slashArc;

        private Line2D? _slashArcGlow;

        private readonly List<Vector2> _arcPoints = [];

        private float _arcLean = 1f;

        private Sprite2D? _chargeGlow;

        private readonly List<Mote> _motes = [];

        private readonly List<Wave> _waves = [];

        private static Texture2D? _discTex;

        private static Texture2D? _ringTex;

        private static CanvasItemMaterial? _additive;

        private void PrepareJuice()
        {
            if (_host != null)
                _hostRest = _host.Position;

            if (_layer == null)
                return;

            _chromaCopy = new BackBufferCopy
            {
                Name = "YellowCgChromaCopy",
                CopyMode = BackBufferCopy.CopyModeEnum.Viewport,
                ZIndex = 44,
                Visible = false,
            };
            _layer.AddChildSafely(_chromaCopy);

            _chromaMaterial = new ShaderMaterial { Shader = ChromaShader };
            _chromaMaterial.SetShaderParameter("amount", 0f);
            _chroma = new ColorRect
            {
                Name = "YellowCgChroma",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = Colors.White,
                Material = _chromaMaterial,
                ZIndex = 45,
                Visible = false,
            };
            _layer.AddChildSafely(_chroma);
            _chroma.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

            _flash = new ColorRect
            {
                Name = "YellowCgFlash",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = Colors.White,
                ZIndex = 46,
            };
            _flash.Modulate = Colors.White with { A = 0f };
            _layer.AddChildSafely(_flash);
            _flash.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

            if (_host == null)
                return;

            _chargeGlow = new Sprite2D
            {
                Name = "YellowChargeGlow",
                Texture = DiscTex(),
                Centered = true,
                ZIndex = 1,
                Visible = false,
                Material = AdditiveMat(),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            _host.AddChild(_chargeGlow);
        }

        private void BeginShootJuice()
        {
            if (_soul == null || !GodotObject.IsInstanceValid(_soul.Node))
                return;

            _soulBase = _soul.Node.Position;
            _soul.Node.PivotOffset = DanmakuSoul.HitboxSize * 0.5f;
            _soul.Node.Scale = Vector2.One;
        }

        private void FinishShootJuice()
        {
            _shake = 0f;
            _soulKick = Vector2.Zero;
            _soulKickVel = Vector2.Zero;
            _soulFlash = 0f;
            if (_host != null && GodotObject.IsInstanceValid(_host))
                _host.Position = _hostRest;

            if (_soul != null && GodotObject.IsInstanceValid(_soul.Node))
            {
                _soul.Node.Position = _soulBase;
                _soul.Node.Scale = Vector2.One;
                _soul.SetSpriteSelfModulate(Colors.White);
            }

            if (_chargeGlow != null && GodotObject.IsInstanceValid(_chargeGlow))
                _chargeGlow.Visible = false;

            if (_prompt != null && GodotObject.IsInstanceValid(_prompt))
                _prompt.Scale = Vector2.One;

            ClearBursts();
            _flashA = 0f;
            if (_flash != null && GodotObject.IsInstanceValid(_flash))
                _flash.Modulate = Colors.White with { A = 0f };

            _chromaAmt = 0f;
            if (_chroma != null && GodotObject.IsInstanceValid(_chroma))
                _chroma.Visible = false;

            if (_chromaCopy != null && GodotObject.IsInstanceValid(_chromaCopy))
                _chromaCopy.Visible = false;
        }

        /// <summary>
        /// 点射顿帧仍把子弹 delta 压成 0（输入沿照常记）。
        /// 斩击则把速度从 1 缓到近停，再缓到慢放，切开后缓回 1，中间不跳变。
        /// </summary>
        private float ConsumeMotionScale(float dt)
        {
            if (_knockFreeze > 0f)
            {
                _knockFreeze = Mathf.Max(0f, _knockFreeze - dt);
                return 0f;
            }

            if (_slashClock == SlashClock.None)
                return dt;

            if (_slashClock is SlashClock.IntoFreeze or SlashClock.IntoSlow or SlashClock.EaseOut)
            {
                _motionEase += dt;
                var u = _motionEaseDur <= 0.0001f ? 1f : Mathf.Clamp(_motionEase / _motionEaseDur, 0f, 1f);
                _motionScale = Mathf.Lerp(_motionFrom, _motionTo, Mathf.SmoothStep(0f, 1f, u));
                if (u >= 1f)
                    AdvanceSlashClock();
            }
            else if (_slashClock == SlashClock.Hold)
            {
                _motionScale = Juice.SlashSlowScale;
                _slashHold -= dt;
                if (AllSlicesSplit() || _slashHold <= 0f)
                    BeginSlashEase(_motionScale, 1f, Juice.SlashEaseOutSec, SlashClock.EaseOut);
            }

            return dt * _motionScale;
        }

        private void BeginSlashEase(float from, float to, float seconds, SlashClock phase)
        {
            _slashClock = phase;
            _motionFrom = from;
            _motionTo = to;
            _motionEase = 0f;
            _motionEaseDur = Mathf.Max(seconds, 0.001f);
            _motionScale = from;
        }

        private void AdvanceSlashClock()
        {
            switch (_slashClock)
            {
                case SlashClock.IntoFreeze:
                    BeginSlashEase(_motionScale, Juice.SlashSlowScale, Juice.SlashEaseToSlowSec, SlashClock.IntoSlow);
                    break;
                case SlashClock.IntoSlow:
                    _slashClock = SlashClock.Hold;
                    _slashHold = Juice.SlashSlowMaxSec;
                    _motionScale = Juice.SlashSlowScale;
                    break;
                case SlashClock.EaseOut:
                    _slashClock = SlashClock.None;
                    _motionScale = 1f;
                    break;
            }
        }

        private void PunchKnock(int knock)
        {
            var i = Mathf.Clamp(knock, 1, Juice.KnockHitstopSec.Length) - 1;
            var power = 0.82f + 0.16f * knock;
            _boltTarget.Y -= Juice.KnockBoltPx;
            _boltKickVel.Y -= Juice.KnockBoltKick * power;
            _soulKickVel.Y += Juice.KnockSoulRecoil * power;
            _knockFreeze = Mathf.Max(_knockFreeze, Juice.KnockHitstopSec[i]);
            _shake = Mathf.Max(_shake, Juice.KnockShakePx[i]);
            _soulFlash = Mathf.Max(_soulFlash, Juice.KnockSoulFlash[i]);
            _keyFlash = 1f;
            var impact = BoltBottomLocal();
            SpawnLocalFlash(impact, Juice.KnockGlowStart[i], Juice.KnockGlowAlpha[i], Juice.KnockGlowLife);
            Burst(impact, Juice.KnockSparkCount + knock, Juice.KnockSparkSpeed, horizontal: true, Juice.KnockSparkLife, _host);
            SpawnRing(
                _host,
                impact,
                0.16f + 0.04f * knock,
                0.42f + 0.1f * knock,
                0.16f,
                new Color(1f, 0.9f, 0.45f, 0.45f + 0.08f * knock));
        }

        private void NoteBigShot(int id)
        {
            if (_releaseBurstId == id)
                return;

            _releaseBurstId = id;
            PunchRelease();
        }

        private void PunchRelease()
        {
            _soulKickVel.Y -= Juice.ReleaseSoulKick;
            _soulFlash = 1f;
            _shake = Mathf.Max(_shake, Juice.ReleaseShakePx);
            _keyFlash = 1f;
            PunchFlash(Juice.ReleaseFlashA, Colors.White, Juice.ReleaseChroma);
            SpawnRing(_host, _soulLocal + _soulKick, 0.15f, 1.35f, 0.24f, new Color(1f, 0.95f, 0.6f, 0.9f));
        }

        private void OnChargeLatched()
        {
            _shake = Mathf.Max(_shake, 4f);
            _keyFlash = 1f;
        }

        private void OnBoltCleaved()
        {
            BeginSlashEase(1f, Juice.SlashHitstopFloor, Juice.SlashEaseInSec, SlashClock.IntoFreeze);
            _afterglow = 1f;
            _afterglowSettling = false;
            _shake = Mathf.Max(_shake, Juice.SlashShakePx);
            _soulKickVel.Y += Juice.SlashSoulRecoil;
            _soulFlash = Mathf.Max(_soulFlash, Juice.SlashSoulFlash);
            var bottom = BoltBottomLocal();
            SpawnLocalFlash(bottom, Juice.SlashImpactScale, Juice.SlashImpactAlpha, Juice.SlashImpactLife);
            Burst(bottom, Juice.SlashSparkCount, Juice.SlashSparkSpeed, horizontal: true, Juice.SlashSparkLife, _host);
            Burst(bottom, 8, Juice.SlashSparkSpeed * 0.45f, horizontal: false, Juice.SlashSparkLife, _host);
            SpawnRing(_host, bottom, 0.28f, Juice.SlashRingEndScale * 0.7f, Juice.SlashRingLife, new Color(1f, 0.94f, 0.7f, 0.55f));
        }

        private void TickRecoil(float dt)
        {
            var step = Mathf.Max(dt, 0.0001f);
            var boltAcc = (_boltTarget - _boltKick) * Juice.BoltSpring - _boltKickVel * Juice.BoltDamp;
            _boltKickVel += boltAcc * step;
            _boltKick += _boltKickVel * step;
            _boltKick.X = Mathf.Clamp(_boltKick.X, -24f, 24f);
            _boltKick.Y = Mathf.Clamp(_boltKick.Y, -200f, 36f);
            if (_bolt != null && GodotObject.IsInstanceValid(_bolt) && _bolt.Visible)
                _bolt.Position = _boltRest + _boltKick;

            var soulAcc = -_soulKick * Juice.SoulSpring - _soulKickVel * Juice.SoulDamp;
            _soulKickVel += soulAcc * step;
            _soulKick += _soulKickVel * step;
            _soulKick.X = Mathf.Clamp(_soulKick.X, -12f, 12f);
            _soulKick.Y = Mathf.Clamp(_soulKick.Y, -16f, 16f);

            if (_soul != null && GodotObject.IsInstanceValid(_soul.Node))
            {
                var charge = _partShotId >= 0 || _releaseBurstId >= 0
                    ? 0f
                    : DanmakuYellowSoulGameplay.Charge01;
                var rumble = Vector2.Zero;
                if (charge > 0.04f)
                {
                    var amp = charge >= 0.999f ? Juice.ChargeSoulRumbleFull : charge * Juice.ChargeSoulRumble;
                    rumble = new Vector2(Mathf.Sin(_clock * 78f), Mathf.Cos(_clock * 63f)) * amp;
                }

                _soul.Node.Position = _soulBase + _soulKick + rumble;
                var squash = Mathf.Clamp(
                    _soulKickVel.Y * Juice.SoulSquashFromVel + _soulKick.Y * Juice.SoulSquashFromOffset,
                    -Juice.SoulSquashMax,
                    Juice.SoulSquashMax);
                _soul.Node.Scale = new Vector2(
                    Mathf.Clamp(1f + squash, 0.78f, 1.28f),
                    Mathf.Clamp(1f - squash, 0.72f, 1.34f));

                if (_slashClock == SlashClock.EaseOut)
                    _afterglowSettling = true;

                if (_afterglowSettling)
                    _afterglow = Mathf.MoveToward(_afterglow, Juice.AfterglowLinger, dt * Juice.AfterglowSettlePerSec);

                _soulFlash = Mathf.MoveToward(_soulFlash, 0f, dt * Juice.SoulFlashDecay);
                var hot = _soulFlash;
                _soul.SetSpriteSelfModulate(new Color(
                    1f + hot * 0.9f + charge * 0.18f,
                    1f + hot * 0.72f + charge * 0.06f,
                    1f + hot * 0.4f - charge * 0.25f,
                    1f));
                TickChargeGlow(charge);
            }

            TickShake(dt);
            TickMotes(dt);
            TickWaves(dt);
            TickFlash(dt);
        }

        private void TickChargeGlow(float charge)
        {
            if (_chargeGlow == null || !GodotObject.IsInstanceValid(_chargeGlow) || _host == null || _soul == null)
                return;

            if (charge <= 0.02f)
            {
                _chargeGlow.Visible = false;
                return;
            }

            _chargeGlow.Visible = true;
            _chargeGlow.Position = _host.ToLocal(_soul.GetGlobalHitboxCenter());
            var pulse = 1f + 0.06f * Mathf.Sin(_clock * (6f + charge * 16f));
            var scale = (0.85f + charge * 1.15f) * pulse;
            _chargeGlow.Scale = new Vector2(scale, scale * 0.72f);
            _chargeGlow.Modulate = new Color(1f, 0.86f, 0.28f, 0.22f + charge * 0.55f);
        }

        private void TickShake(float dt)
        {
            if (_host == null || !GodotObject.IsInstanceValid(_host))
                return;

            _shake = Mathf.Max(0f, _shake - Juice.ShakeDecayPxPerSec * dt);
            _shakeStep -= dt;
            if (_shakeStep <= 0f)
            {
                _shakeStep = Juice.ShakeStepSec;
                _shakeOffset = Vector2.FromAngle((float)GD.RandRange(0, Mathf.Tau));
            }

            _host.Position = _hostRest + _shakeOffset * _shake;
        }

        private void TickParting(Vector2? shotGlobal, float dt)
        {
            if (shotGlobal != null)
            {
                _lastPartGlobal = shotGlobal.Value;
                _trackingCut = true;
            }

            if (!_trackingCut || _host == null || _slices.Count == 0)
                return;

            var shotY = _host.ToLocal(_lastPartGlobal).Y;
            foreach (var slice in _slices)
            {
                if (!slice.Split && shotY <= slice.CenterY)
                {
                    slice.Split = true;
                    SeedSlice(slice);
                    DanmakuTutorialSounds.PlayBomb();
                    Burst(
                        new Vector2(_scarX, slice.CenterY),
                        Juice.SliceSparkCount,
                        Juice.SliceSparkSpeed,
                        horizontal: true,
                        Juice.SliceSparkLife,
                        _host);
                }

                if (!slice.Split)
                    continue;

                slice.Age += dt;
                PoseHalf(slice.Left, slice.LeftSeam, slice.LeftRest, slice.Age, slice.LeftLag, slice.LeftGapMul, slice.LeftSpin, slice.LeftFallMul, -1);
                PoseHalf(slice.Right, slice.RightSeam, slice.RightRest, slice.Age, slice.RightLag, slice.RightGapMul, slice.RightSpin, slice.RightFallMul, 1);
            }

            if (shotGlobal != null)
            {
                var cutY = Mathf.Clamp(shotY, _scarTop, _scarBottom);
                AdvanceScar(cutY);
                if (dt > 0f)
                {
                    _sparkTimer -= dt;
                    if (_sparkTimer <= 0f)
                    {
                        _sparkTimer = Juice.SparkInterval;
                        var head = _arcPoints.Count > 0 ? _arcPoints[^1] : new Vector2(_scarX, cutY);
                        Burst(head, 2, Juice.TrailSparkSpeed, horizontal: false, Juice.TrailSparkLife, _host);
                    }
                }
            }

            ApplyScarLook(1f);
        }

        private static void SeedSlice(BoltSlice slice)
        {
            var leadLeft = GD.Randf() < 0.5f;
            slice.LeftLag = leadLeft
                ? (float)GD.RandRange(0f, 0.02f)
                : (float)GD.RandRange(0.045f, Juice.SliceStaggerSec);
            slice.RightLag = leadLeft
                ? (float)GD.RandRange(0.045f, Juice.SliceStaggerSec)
                : (float)GD.RandRange(0f, 0.02f);
            slice.LeftGapMul = (float)GD.RandRange(0.72f, 1.28f);
            slice.RightGapMul = (float)GD.RandRange(0.72f, 1.28f);
            slice.LeftSpin = Juice.SlicePeelRadians * (float)GD.RandRange(0.55f, 1.35f);
            slice.RightSpin = Juice.SlicePeelRadians * (float)GD.RandRange(0.55f, 1.35f);
            slice.LeftFallMul = (float)GD.RandRange(-0.25f, 1.2f);
            slice.RightFallMul = (float)GD.RandRange(-0.25f, 1.2f);
        }

        private static void PoseHalf(
            Sprite2D? sprite,
            Line2D? seam,
            Vector2 rest,
            float age,
            float lag,
            float gapMul,
            float spin,
            float fallMul,
            int side)
        {
            if (sprite == null || !GodotObject.IsInstanceValid(sprite))
                return;

            var lived = age - lag;
            if (lived <= 0f)
            {
                sprite.Position = rest;
                sprite.Rotation = 0f;
                sprite.Scale = Vector2.One;
                sprite.Modulate = Colors.White;
                TintSeam(seam, 1f);
                return;
            }

            var openT = Mathf.Clamp(lived / Juice.SliceOpenSec, 0f, 1f);
            var open = Mathf.SmoothStep(0f, 1f, openT);
            var cruise = Mathf.Max(0f, lived - Juice.SliceOpenSec);
            var gap = (Juice.SliceGapPx * open + Juice.SliceDriftPxPerSec * cruise) * gapMul;
            var fall = (Juice.SliceFallPx * open + Juice.SliceFallDriftPxPerSec * cruise) * fallMul;
            var dir = side < 0 ? -1f : 1f;
            sprite.Position = rest + new Vector2(dir * gap, fall);
            var rot = spin * open + Juice.SliceCruiseSpin * cruise;
            sprite.Rotation = dir * rot;
            var stretch = Mathf.Sin(openT * Mathf.Pi);
            sprite.Scale = new Vector2(1f - 0.05f * stretch, 1f + Juice.SliceStretch * stretch);
            var fadeT = Mathf.Clamp((lived - Juice.SliceFadeDelay) / Juice.SliceFadeSec, 0f, 1f);
            var alpha = 1f - Mathf.SmoothStep(0f, 1f, fadeT);
            var hot = Mathf.Clamp(1f - lived / Juice.SliceHotSec, 0f, 1f);
            sprite.Modulate = new Color(
                1f + hot * Juice.SliceHotR,
                1f + hot * Juice.SliceHotG,
                1f + hot * Juice.SliceHotB,
                alpha);
            var seamA = alpha * Mathf.Lerp(0.85f, Juice.SeamRemain, Mathf.Clamp(lived / Juice.SeamFadeSec, 0f, 1f));
            TintSeam(seam, seamA);
        }

        private void EnsureScar(float height)
        {
            if (_host == null || _bolt == null)
                return;

            _scarX = _bolt.Position.X;
            _scarBottom = _bolt.Position.Y + height * 0.5f;
            _scarTop = _bolt.Position.Y - height * 0.5f;
            _arcPoints.Clear();
            _arcLean = GD.Randf() < 0.5f ? -1f : 1f;
            _scarGlow = CreateScarLine("BoltScarGlow", Juice.ScarGlowWidth, Colors.White, 3, additive: true);
            _scarCore = CreateScarLine("BoltScarCore", Juice.ScarCoreWidth, Colors.White, 4, additive: false);
            _slashArcGlow = CreateScarLine("BoltSlashArcGlow", Juice.ArcGlowWidth, Colors.White, 5, additive: true);
            _slashArcGlow.Gradient = ArcGlowGradient();
            _slashArc = CreateScarLine("BoltSlashArc", Juice.ArcCoreWidth, Colors.White, 6, additive: true);
            _slashArc.Gradient = ArcCoreGradient();
            _cutHead = new Sprite2D
            {
                Name = "BoltCutHead",
                Texture = DiscTex(),
                Centered = true,
                ZIndex = 7,
                Visible = false,
                Material = AdditiveMat(),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            _host.AddChild(_cutHead);
        }

        private static Gradient ArcGlowGradient()
        {
            var gradient = new Gradient();
            gradient.SetColor(0, new Color(1f, 0.62f, 0.16f, 0f));
            gradient.SetColor(1, new Color(1f, 0.84f, 0.42f, 0.28f));
            gradient.AddPoint(0.62f, new Color(1f, 0.74f, 0.24f, 0.1f));
            return gradient;
        }

        private static Gradient ArcCoreGradient()
        {
            var gradient = new Gradient();
            gradient.SetColor(0, new Color(1f, 0.7f, 0.22f, 0.02f));
            gradient.SetColor(1, new Color(1f, 0.98f, 0.9f, 0.9f));
            gradient.AddPoint(0.78f, new Color(1f, 0.92f, 0.6f, 0.28f));
            return gradient;
        }

        private Line2D CreateScarLine(string name, float width, Color color, int z, bool additive)
        {
            var line = new Line2D
            {
                Name = name,
                Width = width,
                DefaultColor = color,
                ZIndex = z,
                Antialiased = true,
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            if (additive)
                line.Material = AdditiveMat();

            _host!.AddChild(line);
            return line;
        }

        private static Line2D AttachSeam(Sprite2D slice, float regionW, float regionH, bool innerOnRight)
        {
            var x = innerOnRight ? regionW * 0.5f - 0.5f : -regionW * 0.5f + 0.5f;
            var halfH = regionH * 0.5f;
            var seam = new Line2D
            {
                Width = Juice.SeamWidth,
                DefaultColor = new Color(1f, 0.97f, 0.82f, 1f),
                Antialiased = true,
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Points = [new Vector2(x, -halfH), new Vector2(x, halfH)],
                ZIndex = 2,
            };
            slice.AddChild(seam);
            return seam;
        }

        private void AdvanceScar(float y)
        {
            var span = Mathf.Max(_scarBottom - _scarTop, 1f);
            var progress = Mathf.Clamp((_scarBottom - y) / span, 0f, 1f);
            var bow = Mathf.Sin(progress * Mathf.Pi) * Juice.ArcBowPx * _arcLean;
            var sway = Mathf.Sin(progress * Juice.ArcSwayTurns * Mathf.Tau) * Juice.ArcSwayPx * _arcLean;
            var point = new Vector2(_scarX + bow + sway, y);
            if (_arcPoints.Count == 0)
            {
                _arcPoints.Add(point);
                _arcPoints.Add(point);
            }
            else
            {
                var committed = _arcPoints[^2];
                _arcPoints[^1] = point;
                if (Mathf.Abs(committed.Y - point.Y) > Juice.ArcPointSpacing)
                    _arcPoints.Add(point);
            }

            var trail = _arcPoints.ToArray();
            if (_slashArcGlow != null && GodotObject.IsInstanceValid(_slashArcGlow))
                _slashArcGlow.Points = trail;

            if (_slashArc != null && GodotObject.IsInstanceValid(_slashArc))
                _slashArc.Points = trail;

            var bottom = new Vector2(_scarX, _scarBottom);
            var columnTop = new Vector2(_scarX, y);
            if (_scarGlow != null && GodotObject.IsInstanceValid(_scarGlow))
                _scarGlow.Points = [bottom, columnTop];

            if (_scarCore != null && GodotObject.IsInstanceValid(_scarCore))
                _scarCore.Points = [bottom, columnTop];
        }

        private void ApplyAftermathAlpha(float alpha) => ApplyScarLook(alpha);

        private void ApplyScarLook(float fade)
        {
            var linger = _afterglow * Mathf.Clamp(fade, 0f, 1f);
            if (_scarGlow != null && GodotObject.IsInstanceValid(_scarGlow))
            {
                _scarGlow.Modulate = new Color(1f, 0.74f, 0.22f, Juice.ScarGlowAlpha * linger);
                _scarGlow.Width = Juice.ScarGlowWidth * (1f + 0.05f * Mathf.Sin(_clock * 8f));
            }

            if (_scarCore != null && GodotObject.IsInstanceValid(_scarCore))
                _scarCore.Modulate = new Color(1f, 0.96f, 0.88f, Juice.ScarCoreAlpha * linger);

            if (_slashArcGlow != null && GodotObject.IsInstanceValid(_slashArcGlow))
            {
                _slashArcGlow.Modulate = Colors.White with { A = linger };
                _slashArcGlow.Width = Juice.ArcGlowWidth * (1f + 0.06f * Mathf.Sin(_clock * 7f));
            }

            if (_slashArc != null && GodotObject.IsInstanceValid(_slashArc))
                _slashArc.Modulate = Colors.White with { A = linger };

            if (_cutHead == null || !GodotObject.IsInstanceValid(_cutHead))
                return;

            _cutHead.Visible = linger > 0.02f && _arcPoints.Count > 0;
            if (_arcPoints.Count > 0)
                _cutHead.Position = _arcPoints[^1];

            var pulse = Juice.CutHeadScale + 0.06f * Mathf.Sin(_clock * 18f);
            _cutHead.Scale = Vector2.One * pulse;
            _cutHead.Modulate = new Color(1f, 0.95f, 0.72f, Juice.CutHeadAlpha * linger);
        }

        private void ClearBursts()
        {
            foreach (var mote in _motes)
            {
                if (mote.Node != null && GodotObject.IsInstanceValid(mote.Node))
                    mote.Node.QueueFree();
            }

            _motes.Clear();
            foreach (var wave in _waves)
            {
                if (wave.Node != null && GodotObject.IsInstanceValid(wave.Node))
                    wave.Node.QueueFree();
            }

            _waves.Clear();
        }

        private void SpringCue(float pressTarget, float arrowTarget, float dt)
        {
            var step = Mathf.Max(dt, 0.0001f);
            _cuePressVel += ((pressTarget - _cuePress) * Juice.KeySpring - _cuePressVel * Juice.KeyDamp) * step;
            _cuePress += _cuePressVel * step;
            _cueArrowVel += ((arrowTarget - _cueArrow) * Juice.ArrowSpring - _cueArrowVel * Juice.ArrowDamp) * step;
            _cueArrow += _cueArrowVel * step;
            _cuePress = Mathf.Clamp(_cuePress, -0.2f, 1.35f);
            _cueArrow = Mathf.Clamp(_cueArrow, -0.15f, 1.25f);

            if (_cuePress < Juice.KeyImpactRearm)
                _cueImpactArmed = true;

            if (_cueImpactArmed && _cuePress > Juice.KeyImpactAt && _cuePressVel > 0f)
            {
                _cueImpactArmed = false;
                OnKeyImpact();
            }
        }

        private void OnKeyImpact()
        {
            if (_impactCooldown > 0f || _prompt == null)
                return;

            _impactCooldown = Juice.KeyImpactCooldown;
            _keyFlash = 1f;
            SpawnKeyWave();
            SpawnKeyPuff();
        }

        private void SpawnKeyWave()
        {
            if (_prompt == null)
                return;

            SpawnRing(_prompt, Vector2.Zero, 0.26f, 1.55f, Juice.KeyWaveLife, new Color(1f, 0.93f, 0.5f, 0.92f));
        }

        private void SpawnKeyPuff()
        {
            if (_prompt == null)
                return;

            for (var i = 0; i < Juice.KeyPuffCount; i++)
            {
                var ang = -Mathf.Pi * 0.5f + (float)GD.RandRange(-1.15, 1.15);
                var speed = (float)GD.RandRange(70, 190);
                var life = (float)GD.RandRange(0.16, 0.32);
                SpawnMote(_prompt, Vector2.Zero, Vector2.FromAngle(ang) * speed, life, (float)GD.RandRange(0.28, 0.7), new Color(1f, 0.94f, 0.62f, 0.95f));
            }
        }

        private void SpawnLocalFlash(Vector2 localPos, float startScale, float alpha, float life)
        {
            if (_host == null)
                return;

            var tint = new Color(1f, 0.93f, 0.62f, alpha);
            var end = startScale * Juice.KnockGlowExpand;
            var sprite = new Sprite2D
            {
                Texture = DiscTex(),
                Centered = true,
                Position = localPos,
                Scale = Vector2.One * startScale,
                Modulate = tint,
                ZIndex = 7,
                Material = AdditiveMat(),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            _host.AddChild(sprite);
            _waves.Add(new Wave
            {
                Node = sprite,
                Life = life,
                Max = Mathf.Max(life, 0.001f),
                StartScale = startScale,
                EndScale = end,
                Tint = tint,
            });
        }

        private void Burst(Vector2 localPos, int count, float speed, bool horizontal, float life, Node? parent)
        {
            if (parent == null)
                return;

            for (var i = 0; i < count; i++)
            {
                float ang;
                if (horizontal)
                {
                    var side = GD.Randf() < 0.5f ? 0f : Mathf.Pi;
                    ang = side + (float)GD.RandRange(-Juice.SparkSpread, Juice.SparkSpread);
                }
                else
                {
                    ang = (float)GD.RandRange(0, Mathf.Tau);
                }

                var spd = speed * (float)GD.RandRange(Juice.SparkVelMin, Juice.SparkVelMax);
                var gravity = (float)GD.RandRange(Juice.SparkGravityMin, Juice.SparkGravityMax);
                if (GD.Randf() < Juice.SparkLiftChance)
                    gravity = -Mathf.Abs(gravity) * (float)GD.RandRange(0.15f, 0.7f);

                var tint = new Color(1f, (float)GD.RandRange(0.78, 0.98), (float)GD.RandRange(0.35, 0.75), 0.95f);
                SpawnMote(
                    parent,
                    localPos,
                    Vector2.FromAngle(ang) * spd,
                    life * (float)GD.RandRange(0.75, 1.1),
                    (float)GD.RandRange(0.35, 0.95),
                    tint,
                    gravity);
            }
        }

        private void SpawnMote(Node parent, Vector2 localPos, Vector2 velocity, float life, float scale, Color tint, float gravity = Juice.MoteGravity)
        {
            while (_motes.Count >= Juice.MoteCap)
            {
                var old = _motes[0];
                if (old.Node != null && GodotObject.IsInstanceValid(old.Node))
                    old.Node.QueueFree();
                _motes.RemoveAt(0);
            }

            var sprite = new Sprite2D
            {
                Texture = DiscTex(),
                Centered = true,
                Position = localPos,
                Scale = Vector2.One * scale,
                Modulate = tint,
                ZIndex = 8,
                Material = AdditiveMat(),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            parent.AddChild(sprite);
            _motes.Add(new Mote
            {
                Node = sprite,
                Vel = velocity,
                Life = life,
                Max = Mathf.Max(life, 0.001f),
                StartScale = scale,
                Tint = tint,
                Spin = (float)GD.RandRange(-7, 7),
                Gravity = gravity,
            });
        }

        private void SpawnRing(Node? parent, Vector2 localPos, float startScale, float endScale, float life, Color tint)
        {
            if (parent == null)
                return;

            var sprite = new Sprite2D
            {
                Texture = RingTex(),
                Centered = true,
                Position = localPos,
                Scale = Vector2.One * startScale,
                Modulate = tint,
                ZIndex = 7,
                Material = AdditiveMat(),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            parent.AddChild(sprite);
            _waves.Add(new Wave
            {
                Node = sprite,
                Life = life,
                Max = Mathf.Max(life, 0.001f),
                StartScale = startScale,
                EndScale = endScale,
                Tint = tint,
            });
        }

        private void TickMotes(float dt)
        {
            for (var i = _motes.Count - 1; i >= 0; i--)
            {
                var mote = _motes[i];
                if (mote.Node == null || !GodotObject.IsInstanceValid(mote.Node))
                {
                    _motes.RemoveAt(i);
                    continue;
                }

                mote.Life -= dt;
                if (mote.Life <= 0f)
                {
                    mote.Node.QueueFree();
                    _motes.RemoveAt(i);
                    continue;
                }

                mote.Vel *= Mathf.Exp(-Juice.MoteDrag * dt);
                mote.Vel.Y += mote.Gravity * dt;
                mote.Node.Position += mote.Vel * dt;
                mote.Node.Rotation += mote.Spin * dt;
                var u = Mathf.Clamp(mote.Life / mote.Max, 0f, 1f);
                mote.Node.Scale = Vector2.One * Mathf.Lerp(mote.StartScale * 0.2f, mote.StartScale, u);
                mote.Node.Modulate = new Color(mote.Tint.R, mote.Tint.G, mote.Tint.B, mote.Tint.A * u * u);
            }
        }

        private void TickWaves(float dt)
        {
            for (var i = _waves.Count - 1; i >= 0; i--)
            {
                var wave = _waves[i];
                if (wave.Node == null || !GodotObject.IsInstanceValid(wave.Node))
                {
                    _waves.RemoveAt(i);
                    continue;
                }

                wave.Life -= dt;
                if (wave.Life <= 0f)
                {
                    wave.Node.QueueFree();
                    _waves.RemoveAt(i);
                    continue;
                }

                var u = 1f - Mathf.Clamp(wave.Life / wave.Max, 0f, 1f);
                var scale = Mathf.Lerp(wave.StartScale, wave.EndScale, EaseOutCubic(u));
                wave.Node.Scale = Vector2.One * scale;
                var fade = (1f - u) * (1f - u);
                wave.Node.Modulate = new Color(wave.Tint.R, wave.Tint.G, wave.Tint.B, wave.Tint.A * fade);
            }
        }

        private void PunchFlash(float alpha, Color tint, float chroma)
        {
            if (alpha >= _flashA)
            {
                _flashA = alpha;
                _flashTint = tint;
            }

            _chromaAmt = Mathf.Max(_chromaAmt, chroma);
        }

        private void TickFlash(float dt)
        {
            _flashA = Mathf.Max(0f, _flashA - dt * Juice.FlashDecay);
            if (_flash != null && GodotObject.IsInstanceValid(_flash))
                _flash.Modulate = new Color(_flashTint.R, _flashTint.G, _flashTint.B, _flashA);

            _chromaAmt = Mathf.Max(0f, _chromaAmt - dt * Juice.ChromaDecay);
            var showChroma = _chromaAmt > 0.0008f;
            if (_chromaMaterial != null)
                _chromaMaterial.SetShaderParameter("amount", _chromaAmt);

            if (_chroma != null && GodotObject.IsInstanceValid(_chroma))
                _chroma.Visible = showChroma;

            if (_chromaCopy != null && GodotObject.IsInstanceValid(_chromaCopy))
                _chromaCopy.Visible = showChroma;
        }

        private Vector2 BoltBottomLocal()
        {
            var origin = _bolt != null && GodotObject.IsInstanceValid(_bolt) ? _bolt.Position : _boltRest;
            return origin + new Vector2(0f, BoltTextureHeight() * 0.5f);
        }

        private float BoltTextureHeight()
        {
            var texture = _bolt?.Texture;
            return texture == null ? 0f : (float)texture.GetHeight();
        }

        private static void TintSeam(Line2D? seam, float alpha)
        {
            if (seam == null || !GodotObject.IsInstanceValid(seam))
                return;

            seam.Modulate = new Color(1.15f, 1.05f, 0.75f, alpha);
        }

        private static Texture2D DiscTex()
        {
            if (_discTex != null && GodotObject.IsInstanceValid(_discTex))
                return _discTex;

            const int size = 32;
            var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
            var center = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var d = new Vector2(x - center, y - center).Length() / center;
                    var a = Mathf.Clamp(1f - d, 0f, 1f);
                    image.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }

            _discTex = ImageTexture.CreateFromImage(image);
            return _discTex;
        }

        private static Texture2D RingTex()
        {
            if (_ringTex != null && GodotObject.IsInstanceValid(_ringTex))
                return _ringTex;

            const int size = 64;
            var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
            var center = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var d = new Vector2(x - center, y - center).Length() / center;
                    var ring = Mathf.Clamp(1f - Mathf.Abs(d - 0.72f) / 0.12f, 0f, 1f);
                    var halo = Mathf.Clamp(1f - Mathf.Abs(d - 0.72f) / 0.28f, 0f, 1f) * 0.35f;
                    var a = Mathf.Clamp(Mathf.Max(ring * ring, halo), 0f, 1f);
                    image.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }

            _ringTex = ImageTexture.CreateFromImage(image);
            return _ringTex;
        }

        private static CanvasItemMaterial AdditiveMat() =>
            _additive ??= new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };

        private static Shader ChromaShader { get; } = new()
        {
            Code =
                """
                shader_type canvas_item;
                render_mode unshaded;
                uniform sampler2D screen_texture : hint_screen_texture, filter_linear, repeat_disable;
                uniform float amount = 0.0;
                void fragment() {
                    float a = clamp(amount, 0.0, 0.08);
                    vec2 shift = vec2(a, 0.0);
                    float r = texture(screen_texture, SCREEN_UV + shift).r;
                    float g = texture(screen_texture, SCREEN_UV).g;
                    float b = texture(screen_texture, SCREEN_UV - shift).b;
                    vec3 col = vec3(r, g, b);
                    float white = smoothstep(0.0, 0.004, a) * (1.0 - smoothstep(0.006, 0.02, a));
                    col = mix(col, vec3(1.0), white);
                    COLOR = vec4(col, a > 0.0008 ? 1.0 : 0.0);
                }
                """,
        };

        private sealed class Mote
        {
            internal Sprite2D? Node;

            internal Vector2 Vel;

            internal float Life;

            internal float Max;

            internal float StartScale;

            internal float Spin;

            internal float Gravity = Juice.MoteGravity;

            internal Color Tint;
        }

        private sealed class Wave
        {
            internal Sprite2D? Node;

            internal float Life;

            internal float Max;

            internal float StartScale;

            internal float EndScale;

            internal Color Tint;
        }
    }
}
