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

            internal static readonly float[] KnockFlashA = [0.2f, 0.32f, 0.46f];

            internal static readonly float[] KnockChroma = [0.0035f, 0.006f, 0.009f];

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

            internal const float ReleaseFlashA = 0.72f;

            internal const float ReleaseChroma = 0.006f;

            internal const float SlashHitstopSec = 0.09f;

            internal const float SlashSlowScale = 0.3f;

            internal const float SlashSlowMaxSec = 1.35f;

            internal const float SlashLingerSec = 0.68f;

            internal const float SlashMissHoldSec = 0.28f;

            internal const float SlashFadeSec = 0.48f;

            internal const float SlashShakePx = 16f;

            internal const float SlashFlashA = 0.94f;

            internal const float SlashChroma = 0.009f;

            internal const float SlashSoulRecoil = 110f;

            internal const int SlashSparkCount = 22;

            internal const float SlashSparkSpeed = 380f;

            internal const float SlashSparkLife = 0.42f;

            internal const float SlashRingEndScale = 2.8f;

            internal const float SlashRingLife = 0.36f;

            internal const float SliceOpenSec = 0.26f;

            internal const float SliceGapPx = 118f;

            internal const float SlicePeelRadians = 0.42f;

            internal const float SliceFallPx = 16f;

            internal const float SliceStretch = 0.14f;

            internal const float SliceHotSec = 0.16f;

            internal const float SliceHotR = 1.35f;

            internal const float SliceHotG = 0.95f;

            internal const float SliceHotB = 0.35f;

            internal const int SliceSparkCount = 8;

            internal const float SliceSparkSpeed = 260f;

            internal const float SliceSparkLife = 0.34f;

            internal const float SeamWidth = 5f;

            internal const float SeamFadeSec = 0.45f;

            internal const float SeamRemain = 0.22f;

            internal const float ScarGlowWidth = 18f;

            internal const float ScarCoreWidth = 3.2f;

            internal const float SparkInterval = 0.028f;

            internal const float TrailSparkSpeed = 180f;

            internal const float TrailSparkLife = 0.24f;

            internal const float ShakeDecayPxPerSec = 46f;

            internal const float ShakeStepSec = 0.028f;

            internal const float FlashDecay = 16f;

            internal const float ChromaDecay = 0.055f;

            internal const float MoteDrag = 2.6f;

            internal const float MoteGravity = 70f;

            internal const int MoteCap = 72;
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

        private float _slashHitstop;

        private float _slashSlow;

        private bool _slashSlowing;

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
        /// 顿帧把子弹 delta 压成 0（输入沿仍会进 gameplay）。斩击命中后先停，再慢放，直到闪电被撕开。
        /// </summary>
        private float ConsumeMotionScale(float dt, out bool frozen)
        {
            frozen = _knockFreeze > 0f || _slashHitstop > 0f;
            if (_knockFreeze > 0f)
            {
                _knockFreeze = Mathf.Max(0f, _knockFreeze - dt);
            }
            else if (_slashHitstop > 0f)
            {
                _slashHitstop = Mathf.Max(0f, _slashHitstop - dt);
            }
            else if (_slashSlowing)
            {
                if (AllSlicesSplit() || _slashSlow <= 0f)
                {
                    _slashSlowing = false;
                }
                else
                {
                    _slashSlow = Mathf.Max(0f, _slashSlow - dt);
                    return dt * Juice.SlashSlowScale;
                }
            }

            return frozen ? 0f : dt;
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
            _soulFlash = Mathf.Max(_soulFlash, 0.35f + 0.18f * knock);
            PunchFlash(Juice.KnockFlashA[i], new Color(1f, 0.97f, 0.75f), Juice.KnockChroma[i]);
            _keyFlash = 1f;
            var tip = BoltTipLocal();
            Burst(tip, Juice.KnockSparkCount + knock, Juice.KnockSparkSpeed, horizontal: true, Juice.KnockSparkLife, _host);
            SpawnRing(_host, tip, 0.22f, 0.65f + 0.28f * knock, 0.22f, new Color(1f, 0.92f, 0.48f, 0.85f));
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
            _shake = Mathf.Max(_shake, 6.5f);
            _soulFlash = Mathf.Max(_soulFlash, 0.5f);
            _keyFlash = 1f;
            PunchFlash(0.22f, new Color(1f, 0.9f, 0.42f), 0.0045f);
        }

        private void OnBoltCleaved()
        {
            _slashHitstop = Juice.SlashHitstopSec;
            _slashSlow = Juice.SlashSlowMaxSec;
            _slashSlowing = true;
            _shake = Mathf.Max(_shake, Juice.SlashShakePx);
            _soulKickVel.Y += Juice.SlashSoulRecoil;
            _soulFlash = 1f;
            PunchFlash(Juice.SlashFlashA, Colors.White, Juice.SlashChroma);
            var bottom = BoltBottomLocal();
            Burst(bottom, Juice.SlashSparkCount, Juice.SlashSparkSpeed, horizontal: true, Juice.SlashSparkLife, _host);
            Burst(bottom, 8, Juice.SlashSparkSpeed * 0.55f, horizontal: false, Juice.SlashSparkLife, _host);
            SpawnRing(_host, bottom, 0.3f, Juice.SlashRingEndScale, Juice.SlashRingLife, new Color(1f, 0.96f, 0.78f, 0.95f));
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

        private void TickParting(Vector2 shotGlobal, float dt)
        {
            if (_host == null || _slices.Count == 0)
                return;

            var shotY = _host.ToLocal(shotGlobal).Y;
            foreach (var slice in _slices)
            {
                if (!slice.Split && shotY <= slice.CenterY)
                {
                    slice.Split = true;
                    DanmakuTutorialSounds.PlayBomb();
                    Burst(
                        new Vector2(_scarX, slice.CenterY),
                        Juice.SliceSparkCount,
                        Juice.SliceSparkSpeed,
                        horizontal: true,
                        Juice.SliceSparkLife,
                        _host);
                }

                if (!slice.Split || slice.Left == null || slice.Right == null)
                    continue;

                slice.Age += dt;
                var u = Mathf.Clamp(slice.Age / Juice.SliceOpenSec, 0f, 1f);
                var open = EaseOutBack(u);
                var gap = Juice.SliceGapPx * open;
                var rot = Juice.SlicePeelRadians * Mathf.Min(open, 1.15f);
                var fall = Juice.SliceFallPx * u;
                slice.Left.Position = slice.LeftRest + new Vector2(-gap, fall);
                slice.Right.Position = slice.RightRest + new Vector2(gap, fall);
                slice.Left.Rotation = -rot;
                slice.Right.Rotation = rot;
                var stretch = Mathf.Sin(Mathf.Clamp(u, 0f, 1f) * Mathf.Pi);
                var scale = new Vector2(1f - 0.07f * stretch, 1f + Juice.SliceStretch * stretch);
                slice.Left.Scale = scale;
                slice.Right.Scale = scale;
                var hot = Mathf.Clamp(1f - slice.Age / Juice.SliceHotSec, 0f, 1f);
                var flash = new Color(
                    1f + hot * Juice.SliceHotR,
                    1f + hot * Juice.SliceHotG,
                    1f + hot * Juice.SliceHotB,
                    1f);
                slice.Left.Modulate = flash;
                slice.Right.Modulate = flash;
                var seamA = Mathf.Lerp(1f, Juice.SeamRemain, Mathf.Clamp(slice.Age / Juice.SeamFadeSec, 0f, 1f));
                TintSeam(slice.LeftSeam, seamA);
                TintSeam(slice.RightSeam, seamA);
            }

            var cutY = Mathf.Clamp(shotY, _scarTop, _scarBottom);
            AdvanceScar(cutY);
            if (dt <= 0f)
                return;

            _sparkTimer -= dt;
            if (_sparkTimer > 0f)
                return;

            _sparkTimer = Juice.SparkInterval;
            Burst(new Vector2(_scarX, cutY), 2, Juice.TrailSparkSpeed, horizontal: true, Juice.TrailSparkLife, _host);
        }

        private void EnsureScar(float height)
        {
            if (_host == null || _bolt == null)
                return;

            _scarX = _bolt.Position.X;
            _scarBottom = _bolt.Position.Y + height * 0.5f;
            _scarTop = _bolt.Position.Y - height * 0.5f;
            _scarGlow = CreateScarLine(
                "BoltScarGlow",
                Juice.ScarGlowWidth,
                new Color(1f, 0.72f, 0.18f, 0.62f),
                3,
                additive: true);
            _scarCore = CreateScarLine(
                "BoltScarCore",
                Juice.ScarCoreWidth,
                new Color(1f, 0.98f, 0.92f, 1f),
                6,
                additive: false);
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
            var top = new Vector2(_scarX, y);
            var bottom = new Vector2(_scarX, _scarBottom);
            if (_scarGlow != null && GodotObject.IsInstanceValid(_scarGlow))
            {
                _scarGlow.Points = [bottom, top];
                _scarGlow.Width = Juice.ScarGlowWidth * (1f + 0.16f * Mathf.Sin(_clock * 42f));
            }

            if (_scarCore != null && GodotObject.IsInstanceValid(_scarCore))
            {
                _scarCore.Points = [bottom, top];
                _scarCore.Width = Juice.ScarCoreWidth;
            }

            if (_cutHead == null || !GodotObject.IsInstanceValid(_cutHead))
                return;

            _cutHead.Visible = true;
            _cutHead.Position = top;
            var pulse = 0.7f + 0.22f * Mathf.Sin(_clock * 54f);
            _cutHead.Scale = Vector2.One * pulse;
            _cutHead.Modulate = new Color(1f, 0.95f, 0.7f, 0.9f);
        }

        private void ApplyAftermathAlpha(float alpha)
        {
            var a = Mathf.Clamp(alpha, 0f, 1f);
            if (_scarGlow != null && GodotObject.IsInstanceValid(_scarGlow))
                _scarGlow.Modulate = new Color(1f, 0.78f, 0.28f, 0.62f * a);

            if (_scarCore != null && GodotObject.IsInstanceValid(_scarCore))
                _scarCore.Modulate = Colors.White with { A = a };

            if (_cutHead != null && GodotObject.IsInstanceValid(_cutHead))
            {
                _cutHead.Modulate = new Color(1f, 0.95f, 0.7f, 0.9f * a);
                _cutHead.Visible = a > 0.02f;
            }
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
                    ang = side + (float)GD.RandRange(-0.7, 0.7);
                }
                else
                {
                    ang = (float)GD.RandRange(0, Mathf.Tau);
                }

                var spd = speed * (float)GD.RandRange(0.4, 1f);
                var tint = new Color(1f, (float)GD.RandRange(0.78, 0.98), (float)GD.RandRange(0.35, 0.75), 0.95f);
                SpawnMote(parent, localPos, Vector2.FromAngle(ang) * spd, life * (float)GD.RandRange(0.75, 1.1), (float)GD.RandRange(0.35, 0.95), tint);
            }
        }

        private void SpawnMote(Node parent, Vector2 localPos, Vector2 velocity, float life, float scale, Color tint)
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
                mote.Vel.Y += Juice.MoteGravity * dt;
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

        private Vector2 BoltTipLocal()
        {
            var origin = _bolt != null && GodotObject.IsInstanceValid(_bolt) ? _bolt.Position : _boltRest;
            return origin + new Vector2(0f, -BoltTextureHeight() * 0.5f);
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

        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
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
