using System.Globalization;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 仪式兽横冲直撞 <c>id=61</c>。<c>d=0</c> 把红魂教成橙魂；<c>d=1</c> 开场就是橙魂，冲前白闪一次。
/// 慢动作只放慢鹿和骨骼，不改 <see cref="Engine.TimeScale"/>，蓄力仍按真实时间走。
/// </summary>
internal static class DanmakuCeremonialBeastPlowPattern
{
    internal const int PatternId = 61;

    private const float Step = 1f / DanmakuOrangeSoulGameplay.LogicFps;

    private const float SlowScale = 0.022f;

    private const float TriggerGapDr = 131f;

    /// <summary>DR <c>minimumdistance 40 + chargedistance 60</c>。</summary>
    private const float DashDistanceDr = 100f;

    private const float ChargeSpeedDr = 20f;

    /// <summary>冲刺每帧打一行。先开着，方便对局失败时把输出贴回来。</summary>
    private const bool ChargeDebugLog = true;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        new Charge(enemy, damagePerBullet, tutorial: true).RunAsync();

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        new Charge(enemy, damagePerBullet, tutorial: false).RunAsync();

    private sealed class Charge
    {
        private readonly MonsterModel _enemy;

        private readonly int _damage;

        private readonly bool _tutorial;

        private readonly RandomNumberGenerator _rng = new();

        private readonly DanmakuCeremonialBeastHitFx _hits = new();

        private readonly DanmakuSoulCloseup _closeup = new();

        private readonly DanmakuZKeyPrompt _prompt = new();

        private DanmakuCeremonialBeastActor? _actor;

        private DanmakuArena? _arena;

        private DanmakuSoul? _soul;

        private Node? _room;

        private Phase _phase = Phase.Windup;

        private float _worldScale = 1f;

        private float _slowAge;

        private bool _slow;

        private bool _shine;

        private bool _dashed;

        private bool _fogOff;

        private bool _strong;

        private float _additional;

        private bool _expanding;

        private bool _linesSpawned;

        private bool _promptBuilt;

        private bool _wasShoot;

        private int _windup;

        private int _warn = -1;

        private int _hitstop;

        private int _flash;

        private int _expand = -1;

        private int _return = -1;

        private int _tail = -1;

        private int _hurt = -1;

        private float _idle;

        private float _clock;

        private float _safety;

        private Vector2 _recoil;

        private float _friction;

        private Vector2 _hurtOrigin;

        private Vector2 _boxStart;

        private Vector2 _soulStartGlobal;

        private Task? _hurtTask;

        private bool _plowEnded;

        private bool _poseReady;

        private bool _gated;

        /// <summary>闪耀演完、输入打开。在这之前大门不放，时钟也不许回到 1。</summary>
        private bool _control;

        private bool _closeupFailed;

        private float _headLeftPx;

        private float _headY;

        private float _homeHeadLeft;

        private float _homeHeadY;

        private Vector2 _returnFromHead;

        private Vector2 _hitstopJitter;

        internal Charge(MonsterModel enemy, int damagePerBullet, bool tutorial)
        {
            _enemy = enemy;
            _damage = damagePerBullet;
            _tutorial = tutorial;
        }

        internal async Task RunAsync()
        {
            _arena = DanmakuArenaHost.Arena;
            _soul = _arena?.LocalSoul;
            _room = NCombatRoom.Instance;
            if (_arena == null || _soul == null || _room == null)
                return;

            var field = _arena.BulletField;
            field.ConfigureBounds(_arena.BulletCoordinateBounds);
            field.BeginSimulation(_enemy, _soul);
            _actor = DanmakuCeremonialBeastActor.TryCapture(_enemy);
            _actor?.Lift();
            _actor?.BeginOwnedMotion();
            EnsurePose();
            _actor?.SetChargeTarget(_poseReady, _headLeftPx, _headY, 1f);
            if (_soul != null)
                _soul.SetDrawAboveWorldVfx(true);

            try
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                await LoopAsync();
            }
            finally
            {
                _closeup.Free();
                _prompt.Free();
                _actor?.FreeWindupLines();
                try
                {
                    FinishPlow();
                }
                catch (Exception)
                {
                    // 收招失败也要把特写清掉，上面已经先放了。
                }

                _hits.Clear();
                _actor?.RestoreImmediate();
                DanmakuOrangeSoulGameplay.Hitstop = false;
                DanmakuOrangeSoulGameplay.PreserveScrollHold = false;
                DanmakuOrangeSoulGameplay.SetImageAngleDegrees(0f);
                if (_soul != null && GodotObject.IsInstanceValid(_soul.Node))
                {
                    _soul.ScriptedMotion = false;
                    _soul.SetSpriteRotation(0f);
                    _soul.SetDrawAboveWorldVfx(false);
                }

                if (_hurtTask != null)
                    await _hurtTask;

                if (IsBulletFieldActive(field))
                    field.EndSimulation();
            }
        }

        private async Task LoopAsync()
        {
            if (_actor == null)
                return;

            var logicAcc = 0f;
            while (_phase != Phase.Done && _safety < 45f)
            {
                if (_enemy.Creature is { IsDead: true })
                    break;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                _safety += dt;
                var frozen = _phase == Phase.Hitstop;
                if (!frozen)
                {
                    TickReal(dt);
                    EnsurePose();
                    if (_poseReady && _phase is Phase.Windup or Phase.Warn or Phase.Charge)
                        AdvanceCharge(dt);
                }

                logicAcc += dt;
                while (logicAcc >= Step)
                {
                    logicAcc -= Step;
                    StepLogic();
                }

                var clock = frozen ? 0f : _worldScale;
                var drawX = _headLeftPx;
                var drawY = _headY;
                if (frozen)
                {
                    drawX += _hitstopJitter.X;
                    drawY += _hitstopJitter.Y;
                }

                if (_actor == null)
                    break;

                _actor.SetChargeTarget(_poseReady, drawX, drawY, clock);
                if (_phase is Phase.Windup or Phase.Warn or Phase.Charge)
                    LogCharge(clock);
                KeepSoulAboveDeer();
            }
        }

        private void TickReal(float dt)
        {
            _clock += dt;
            if (_slow && _phase == Phase.Charge && !_dashed)
            {
                _slowAge += dt;
                var u = Mathf.Clamp(_slowAge / (4f * Step), 0f, 1f);
                _worldScale = Mathf.Lerp(1f, SlowScale, u);
            }

            if (_closeup.NeedsTick)
                _closeup.Advance(dt, OnShine, OnRotate);
            if (_shine && !_control && (_closeupFailed || _closeup.Finished))
                GrantControl();

            TickPrompt(dt);
            if (_room != null)
                _hits.Tick(_room, dt);

            if (_control && !_dashed && _tutorial)
            {
                var held = DanmakuInput.IsShootHeld();
                if (!held)
                    _idle += dt;
            }
        }

        private void StepLogic()
        {
            switch (_phase)
            {
                case Phase.Windup:
                    StepWindup();
                    break;
                case Phase.Warn:
                    StepWarn();
                    break;
                case Phase.Hitstop:
                    StepHitstop();
                    break;
                case Phase.Recoil:
                    StepRecoil();
                    break;
                case Phase.Return:
                    StepReturn();
                    break;
                case Phase.Tail:
                    if (++_tail >= 15)
                        _phase = Phase.Done;
                    break;
            }

            if (_expanding)
                StepExpand();
            if (_flash > 0)
                StepDamageFlash();
            if (_hurt >= 0)
                StepHurtSoul();
            UpdateFog();
        }

        private void StepWindup()
        {
            _windup++;
            if (_windup == 15 && _actor != null && !_linesSpawned)
            {
                _linesSpawned = true;
                _actor.SpawnWindupLines();
            }

            if (_windup < 30)
                return;

            if (_tutorial)
            {
                _phase = Phase.Charge;
                return;
            }

            _phase = Phase.Warn;
            _warn = 0;
            _actor?.SetFog(Colors.White, 0.8f);
        }

        private void StepWarn()
        {
            _warn++;
            if (_warn <= 8)
            {
                _actor?.SetFog(Colors.White, Mathf.Lerp(0.8f, 0f, _warn / 8f));
                return;
            }

            if (_warn == 9)
                _actor?.ClearFog();

            if (_warn >= 10)
                _phase = Phase.Charge;
        }

        private void EnsurePose()
        {
            if (_poseReady || _actor == null)
                return;

            if (!_actor.TryLockHead(out var headLeft, out var headY))
                return;

            _headLeftPx = headLeft;
            _headY = headY;
            _homeHeadLeft = headLeft;
            _homeHeadY = headY;
            _poseReady = true;
        }

        /// <summary>
        /// 鹿头左缘是图案唯一的位移。画布像素，和 <see cref="SoulGlobal"/> 同一套
        /// <c>GetGlobalTransformWithCanvas</c>。鹿朝左，所以头坐标每帧减少。
        /// 间距 DR px = (头左缘 − 魂判定框右缘) / <see cref="DanmakuOrangeSoulAssets.PixelScale"/>。
        /// 起手停在进场站位。只有冲刺阶段头第一次到达 131 DR 才慢放。
        /// 慢放之后、玩家能操作之前，头左缘不得小于魂右缘 + 100 DR px。
        /// </summary>
        private void AdvanceCharge(float dt)
        {
            if (_actor == null || _soul == null || _arena == null)
                return;

            var prevX = _headLeftPx;
            var prevY = _headY;
            var scale = DanmakuOrangeSoulAssets.PixelScale;
            if (_phase == Phase.Charge)
            {
                var frames = dt / Step * _worldScale;
                if (frames > 0f)
                {
                    _headLeftPx -= ChargeSpeedDr * scale * frames;
                    var remain = Mathf.Pow(0.6f, frames);
                    var targetY = SoulGlobal().GetCenter().Y;
                    _headY = targetY + (_headY - targetY) * remain;
                }
            }

            var soul = SoulGlobal();
            var soulRight = soul.End.X;
            _gated = false;
            if (_phase == Phase.Charge && _tutorial && !_dashed)
            {
                var triggerX = soulRight + TriggerGapDr * scale;
                if (!_slow && _headLeftPx <= triggerX)
                {
                    _headLeftPx = triggerX;
                    BeginSlow();
                }

                // 起手不夹。慢放开始后才把身子按在一个冲刺距离外，直到闪耀结束、输入打开。
                if (_slow && !_control)
                {
                    var gateX = soulRight + DashDistanceDr * scale;
                    if (_headLeftPx < gateX)
                    {
                        _headLeftPx = gateX;
                        _gated = true;
                    }
                }
            }

            if (_phase == Phase.Charge)
                ResolveContact(prevX, prevY, soul);
        }

        /// <summary>
        /// 40×40 DR 的头判定沿本帧位移扫过魂。钟回到 1 时一步能跨过 16px 的魂，单帧相交会漏。
        /// </summary>
        private void ResolveContact(float prevX, float prevY, Rect2 soul)
        {
            // 慢放前头还在 131 以外。松手冲刺会清掉 _slow，这一帧和之后仍要检测。
            if (_tutorial && !_slow && !_dashed)
                return;

            var size = 40f * DanmakuOrangeSoulAssets.PixelScale;
            // 被大门或 131 线拉回去的那一下不算穿过去，避免起手测到魂。
            var left = _headLeftPx;
            var right = _headLeftPx + size;
            if (_headLeftPx < prevX)
                right = prevX + size;
            var top = Mathf.Min(prevY, _headY) - size * 0.5f;
            var bottom = Mathf.Max(prevY, _headY) + size * 0.5f;
            var swept = new Rect2(left, top, Mathf.Max(0f, right - left), Mathf.Max(0f, bottom - top));
            if (swept.Intersects(soul) && left <= soul.End.X)
            {
                if (DanmakuOrangeSoulGameplay.IsDashing && (!_tutorial || _control))
                    BeginDeflect();
                else
                    BeginPlayerHit();
                return;
            }

            if (right < soul.Position.X)
                BeginPlayerHit();
        }

        private void LogCharge(float clock)
        {
            if (!ChargeDebugLog || _soul == null || _arena == null)
                return;

            var scale = DanmakuOrangeSoulAssets.PixelScale;
            var soulRight = _poseReady ? SoulGlobal().End.X : 0f;
            var gapDr = _poseReady ? (_headLeftPx - soulRight) / scale : 0f;
            var mesh = _actor?.LastMeshX ?? float.NaN;
            var state = _phase.ToString();
            if (_slow)
                state += "/slow";
            if (_shine)
                state += "/shine";
            if (_gated)
                state += "/gate";
            if (_control)
                state += "/ready";
            if (!_poseReady)
                state += "/nomeasure";

            GD.Print(
                "[BBT plow] headX=" + F(_headLeftPx)
                + " soulX=" + F(soulRight)
                + " gapDr=" + F(gapDr)
                + " clock=" + clock.ToString("0.000", CultureInfo.InvariantCulture)
                + " state=" + state
                + " meshX=" + (float.IsNaN(mesh) ? "na" : F(mesh))
                + " via=" + (_actor?.MeasureNote ?? "none"));
        }

        private static string F(float value) => value.ToString("0.0", CultureInfo.InvariantCulture);

        private void BeginSlow()
        {
            _slow = true;
            _slowAge = 0f;
            _worldScale = 1f;
            _actor?.FreeWindupLines();
            _actor?.SetWorldTimeScale(1f);
            _soul?.SetInputEnabled(false);
            DanmakuTutorialSounds.PlayNoise();
            BeginCloseup();
        }

        private void BeginCloseup()
        {
            if (_soul == null || _room == null)
                return;

            var heart = RedHeart();
            var shine = DanmakuOrangeSoulAssets.HeartWhite(0);
            if (heart == null || shine == null)
            {
                _closeupFailed = true;
                OnShine();
                return;
            }

            var visual = 40f;
            if (_soul.TryGetSpritePose(out _, out var spriteScale, out var size))
                visual = Mathf.Max(8f, size.X * Mathf.Abs(spriteScale.X));

            if (!_closeup.TryBegin(_room, _soul, heart, visual, shine, DanmakuOrangeSoulAssets.GmOrange))
            {
                _closeupFailed = true;
                OnShine();
            }
        }

        private void OnRotate(float radians) => _soul?.SetSpriteRotation(radians);

        private void OnShine()
        {
            if (_shine || _soul == null)
                return;

            _shine = true;
            _soul.SetSpriteRotation(0f);
            _closeup.FadeDim(0.45f);
            DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Orange);
            _soul.SetDrawAboveWorldVfx(true);
        }

        /// <summary>闪耀播完才给操作。Z 提示的 2.15 秒空闲从这个时刻起算。</summary>
        private void GrantControl()
        {
            if (_control || _soul == null)
                return;

            _control = true;
            _idle = 0f;
            DanmakuOrangeSoulGameplay.EnterSquareTutorial(_soul);
            _soul.SetInputEnabled(true);
            _soul.SetDrawAboveWorldVfx(true);
            EnsurePrompt();
        }

        private void TickPrompt(float dt)
        {
            if (!_control || _soul == null)
                return;

            EnsurePrompt();
            var held = DanmakuInput.IsShootHeld();
            var edge = held && !_wasShoot;
            _wasShoot = held;
            if (DanmakuOrangeSoulGameplay.IsDashing && !_dashed)
                NoteDash();

            var due = _idle >= DanmakuZKeyPrompt.IdleDelaySec || _prompt.Visible;
            var idle = _tutorial && !_dashed && !held && due;
            var charge = _tutorial && !_dashed && held && due;
            _prompt.Tick(
                dt,
                _clock,
                idle,
                charge,
                fading: false,
                edge && (idle || charge),
                allowEcho: true,
                DanmakuOrangeSoulGameplay.Charge01,
                held,
                released: _dashed);
        }

        private void NoteDash()
        {
            if (_dashed || !_control)
                return;

            _dashed = true;
            _slow = false;
            _worldScale = 1f;
            if (_soul != null && _arena != null)
                _headY = SoulGlobal().GetCenter().Y;
            _closeup.BeginFade(6f * Step);
        }

        private void BeginDeflect()
        {
            if (_actor == null || _soul == null || _room == null)
                return;

            var soul = SoulGlobal();
            _headLeftPx = soul.End.X;
            _additional = DanmakuOrangeSoulGameplay.Additional;
            _strong = Mathf.Abs(_additional) > 13f;
            DanmakuOrangeSoulGameplay.ClearDash();
            DanmakuOrangeSoulSounds.PlayCue("snd_swing", 1f, 1f);
            _actor.Trigger("PlowHit");
            _fogOff = true;
            _actor.ClearFog();
            _actor.FreeWindupLines();
            DanmakuTensionPoints.AddInternal(12f, _soul.BoundPlayerNetId);
            var hit = (new Vector2(_headLeftPx, _headY) + soul.GetCenter()) * 0.5f;
            _hits.Play(_room, hit, _strong);
            NGame.Instance?.ScreenShake(_strong ? ShakeStrength.Medium : ShakeStrength.Weak, ShakeDuration.Short);
            _hitstop = _strong ? 8 : 6;
            _hitstopJitter = Vector2.Zero;
            _phase = Phase.Hitstop;
            DanmakuOrangeSoulGameplay.Hitstop = true;
            _worldScale = 0f;
            _closeup.BeginFade(6f * Step);
        }

        private void StepHitstop()
        {
            var jitter = 4f * DanmakuOrangeSoulAssets.PixelScale;
            _hitstopJitter = new Vector2(_rng.RandfRange(-jitter, jitter), _rng.RandfRange(-jitter, jitter));
            _hitstop--;
            if (_hitstop > 0)
                return;

            DanmakuOrangeSoulGameplay.Hitstop = false;
            _hitstopJitter = Vector2.Zero;
            _flash = 8;
            DanmakuOrangeSoulSounds.PlayCue("snd_punchheavythunder", 1f, 1.2f);
            if (_strong)
            {
                DanmakuOrangeSoulSounds.PlayCue("snd_parry_fast_nodelay", 1f, 1f);
                DanmakuTensionPoints.AddInternal(10f, _soul?.BoundPlayerNetId);
            }

            var scale = DanmakuOrangeSoulAssets.PixelScale;
            _recoil = new Vector2(
                (26f + Mathf.Abs(_additional) * 0.41f + _rng.Randf() * 3f) * scale,
                _rng.RandfRange(-5f, 5f) * scale);
            _friction = 2f * scale;
            _phase = Phase.Recoil;
            _worldScale = 1f;
            if (_tutorial)
                BeginExpand();
        }

        private void BeginPlayerHit()
        {
            if (_soul == null || _actor == null)
                return;

            _phase = Phase.Recoil;
            _slow = false;
            _worldScale = 1f;
            _fogOff = true;
            _actor.ClearFog();
            _actor.FreeWindupLines();
            _closeup.BeginFade(6f * Step);
            _dashed = true;
            DanmakuOrangeSoulGameplay.ClearDash();
            DanmakuOrangeSoulGameplay.Hitstop = false;
            var applied = false;
            var player = LocalContext.GetMe(_enemy.CombatState)?.Creature;
            if (player != null)
            {
                applied = !DanmakuInvulnerability.IsInvulnerable(player);
                _hurtTask = DanmakuBulletHit.TryApplyHitAsync(player, _enemy, _damage);
            }

            DanmakuOrangeSoulSounds.PlayCue("snd_punchmed", 1f, 0.75f);
            if (applied)
                NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Short);

            DanmakuOrangeSoulGameplay.SetHeartShake(14);
            _hurt = 0;
            _hurtOrigin = _soul.Node.Position;
            _soul.ScriptedMotion = true;
            if (_room != null)
                _hits.PlayHurtMotes(_room, _soul.GetGlobalHitboxCenter());

            var scale = DanmakuOrangeSoulAssets.PixelScale;
            var lower = _actor.BodyGlobalRect.GetCenter().Y > InteriorGlobal().GetCenter().Y;
            _recoil = new Vector2(
                (18f + _rng.Randf() * 1.5f) * scale,
                (lower ? _rng.RandfRange(-5f, -1f) : _rng.RandfRange(1f, 5f)) * scale);
            _friction = 0.65f * scale;
            _actor.Trigger("PlowHit");
        }

        private void StepHurtSoul()
        {
            if (_soul == null)
                return;

            _hurt++;
            float xOffset;
            float angle;
            if (_hurt <= 6)
            {
                var t = EaseOut(_hurt / 6f);
                xOffset = -80f * DanmakuOrangeSoulAssets.PixelScale * t;
                angle = Mathf.Lerp(0f, 30f, t);
            }
            else if (_hurt <= 18)
            {
                var t = EaseIn((_hurt - 6) / 12f);
                xOffset = Mathf.Lerp(-80f * DanmakuOrangeSoulAssets.PixelScale, 0f, t);
                angle = Mathf.Lerp(30f, 0f, t);
            }
            else
            {
                _soul.ScriptedMotion = false;
                _soul.Node.Position = _hurtOrigin;
                _soul.SetSpriteRotation(0f);
                DanmakuOrangeSoulGameplay.SetLogicPosition(_soul, _hurtOrigin);
                DanmakuOrangeSoulGameplay.SetImageAngleDegrees(0f);
                _hurt = -1;
                return;
            }

            var pos = _hurtOrigin + new Vector2(xOffset, 0f);
            _soul.Node.Position = pos;
            _soul.SetSpriteRotation(Mathf.DegToRad(angle));
            DanmakuOrangeSoulGameplay.SetLogicPosition(_soul, pos);
            DanmakuOrangeSoulGameplay.SetImageAngleDegrees(angle);
        }

        private void StepRecoil()
        {
            if (_actor == null)
                return;

            _headLeftPx += _recoil.X;
            _headY += _recoil.Y;
            var speed = _recoil.Length();
            var next = Mathf.Max(0f, speed - _friction);
            _recoil = speed <= 0.001f ? Vector2.Zero : _recoil / speed * next;
            if (next > 0.5f)
                return;

            _return = 0;
            _returnFromHead = new Vector2(_headLeftPx, _headY);
            _phase = Phase.Return;
        }

        private void StepReturn()
        {
            if (_actor == null)
                return;

            _return++;
            var t = EaseOut(Mathf.Clamp(_return / 30f, 0f, 1f));
            _headLeftPx = Mathf.Lerp(_returnFromHead.X, _homeHeadLeft, t);
            _headY = Mathf.Lerp(_returnFromHead.Y, _homeHeadY, t);

            if (_return < 30)
                return;

            _headLeftPx = _homeHeadLeft;
            _headY = _homeHeadY;
            FinishPlow();
            _tail = 0;
            _phase = Phase.Tail;
        }

        private void BeginExpand()
        {
            if (_arena == null || _soul == null || _expanding)
                return;

            _expanding = true;
            _expand = 0;
            _boxStart = new Vector2(_arena.Node.Size.X, _arena.Node.Size.Y);
            _soulStartGlobal = _soul.GetGlobalHitboxCenter();
            _soul.ScriptedMotion = true;
            _arena.SetOrangeFrame(true);
            DanmakuArenaHost.RefreshOrangeLayer();
            DanmakuOrangeSoulScroll.SetPresentation(0f, 0f);
        }

        private void StepExpand()
        {
            if (_arena == null || _soul == null)
                return;

            _expand++;
            var target = _arena.ComputeOrangeSoulOuterSize();
            var widthT = EaseOut(Mathf.Clamp(_expand / 12f, 0f, 1f));
            var width = Mathf.Lerp(_boxStart.X, target.X, widthT);
            float height;
            if (_expand <= 12)
                height = Mathf.Lerp(_boxStart.Y, target.Y * 1.1f, EaseOut(_expand / 12f));
            else
                height = Mathf.Lerp(target.Y * 1.1f, target.Y, EaseIn((_expand - 12) / 4f));

            _arena.SetOrangeFrame(true);
            _arena.SetOuterSize(width, height);
            var down = _arena.OrangeSoulDownPx() * widthT;
            _arena.ApplyLayoutOffset(new Vector2(0f, down));

            var travel = EaseOut(Mathf.Clamp(_expand / 12f, 0f, 1f));
            var locked = DanmakuOrangeSoulGameplay.GetLockedNodePosition(_soul);
            var interior = _arena.Interior;
            var targetGlobal = interior.GetGlobalTransformWithCanvas() * (locked + DanmakuSoul.HitboxSize * 0.5f);
            _soul.SetGlobalHitboxCenter(_soulStartGlobal.Lerp(targetGlobal, travel));
            DanmakuOrangeSoulGameplay.SetLogicPosition(_soul, _soul.Node.Position);

            var rod = _expand <= 12
                ? Mathf.Lerp(0f, 1.1f, EaseOut(_expand / 12f))
                : Mathf.Lerp(1.1f, 1f, EaseIn(Mathf.Clamp((_expand - 12) / 4f, 0f, 1f)));
            var alpha = _expand < 16 ? 0f : Mathf.Clamp((_expand - 16) / 30f, 0f, 1f);
            DanmakuOrangeSoulScroll.SetPresentation(alpha, rod);

            if (_expand == 16)
            {
                DanmakuOrangeSoulGameplay.ArmScroll(DanmakuOrangeSoulGameplay.CameraBaseDr);
                _soul.ScriptedMotion = false;
                DanmakuOrangeSoulGameplay.SetLogicPosition(_soul, DanmakuOrangeSoulGameplay.GetLockedNodePosition(_soul));
            }

            if (_expand >= 46)
                _expanding = false;
        }

        private void StepDamageFlash()
        {
            _flash--;
            var alpha = Mathf.Clamp(_flash / 8f, 0f, 1f);
            if (alpha <= 0.001f)
                _actor?.ClearFog();
            else
                _actor?.SetFog(Colors.White, alpha);
        }

        private void UpdateFog()
        {
            if (_actor == null || _arena == null)
                return;

            if (_fogOff || _phase == Phase.Warn || _flash > 0)
                return;

            var interior = InteriorGlobal();
            if (_actor.VisualGlobalRect.Intersects(interior))
                _actor.SetBlueFog();
            else if (_phase != Phase.Hitstop)
                _actor.ClearFog();
        }

        private void FinishPlow()
        {
            if (_plowEnded)
                return;

            _plowEnded = true;
            DanmakuCeremonialBeastPresentation.SetInMidCharge(_enemy, false);
            DanmakuCeremonialBeastPresentation.PlayPlowEnd();
            _actor?.Trigger("EndPlow");
        }

        private void EnsurePrompt()
        {
            if (_promptBuilt || _room == null)
                return;

            _promptBuilt = true;
            _prompt.Anchor = PromptAnchor;
            var parent = _closeup.OverlayRoot ?? _room;
            _prompt.Build(parent, 20, zAsRelative: true);
        }

        private Vector2 PromptAnchor()
        {
            if (_arena != null && GodotObject.IsInstanceValid(_arena.Node))
            {
                var rect = _arena.Node.GetGlobalRect();
                return new Vector2(rect.GetCenter().X, rect.Position.Y - 52f - 24f);
            }

            return _soul?.GetGlobalHitboxCenter() ?? Vector2.Zero;
        }

        private void KeepSoulAboveDeer()
        {
            if (_soul != null && GodotObject.IsInstanceValid(_soul.Node))
                _soul.SetDrawAboveWorldVfx(true);
        }

        private Rect2 SoulGlobal()
        {
            if (_soul == null || _arena == null)
                return new Rect2();

            var local = _soul.GetHitbox();
            var xf = _arena.Interior.GetGlobalTransformWithCanvas();
            var position = xf * local.Position;
            var size = xf.BasisXform(local.Size).Abs();
            return new Rect2(position, size);
        }

        private Rect2 InteriorGlobal() =>
            _arena != null && GodotObject.IsInstanceValid(_arena.Interior)
                ? _arena.Interior.GetGlobalRect()
                : new Rect2();

        private Texture2D? RedHeart()
        {
            if (_soul != null && _soul.TryGetSpriteTexture(out var texture) && texture != null)
                return texture;

            return DanmakuSoulTexture.GetBaseSoulTexture();
        }

        private static bool IsBulletFieldActive(DanmakuBulletField field)
        {
            if (DanmakuArenaHost.Arena?.BulletField != field)
                return false;

            var node = field.Node;
            return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
        }

        private static float EaseOut(float t)
        {
            t = Mathf.Clamp(t, 0f, 1f);
            return 1f - Mathf.Pow(1f - t, 3f);
        }

        private static float EaseIn(float t)
        {
            t = Mathf.Clamp(t, 0f, 1f);
            return t * t * t;
        }

        private enum Phase
        {
            Windup,
            Warn,
            Charge,
            Hitstop,
            Recoil,
            Return,
            Tail,
            Done,
        }
    }
}
