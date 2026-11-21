using System.Threading.Tasks;
using BBT_STR.Combat;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

internal static partial class DanmakuCeremonialBeastPlowPattern
{
    /// <summary>
    /// id=62 difficulty 1. Same roar, whiten, half-scale slide, rest alpha, fog, and bone
    /// hitboxes as id=61 difficulty 3+. The real body stays at that half scale. Five extra
    /// phantoms (six total) sit on a regular hex around it. Six short flashes, then charges.
    /// A dash into a body uses the difficulty 3+ parry. Every charge, parried or a clean exit
    /// past the box, throws two immediate-seek death stars from behind the real body, same
    /// anchor as difficulty 4+. A parry sends them once the hitstop and repel are over.
    /// </summary>
    internal static Task RunCryCloneFieldAsync(MonsterModel enemy, int starDamage) =>
        RunPhantomAsync(enemy, feintFinale: false, starDamage: starDamage, cryClones: true);

    private sealed partial class PhantomRun
    {
        private const int CryPhantomCount = 6;

        private const int CryChargeCount = 6;

        private const int CryStarsPerExit = 2;

        /// <summary>One flash, same length as a difficulty 3+ telegraph pulse. Then the charge starts.</summary>
        private const int CryFlashFrames = 8;

        /// <summary>No idle beat between charges. The next flash starts the frame the body is home.</summary>
        private const int CryReadFrames = 0;

        /// <summary>
        /// Home ease for this fight only. Difficulty 3+ still uses <c>ReturnSec</c> (16 frames).
        /// Four frames keeps the return visible and the next flash immediate.
        /// </summary>
        private const int CryReturnFrames = 4;

        /// <summary>Same exit pad the locked id=62 rule used: right edge past the box's left edge.</summary>
        private const float CryExitPadPx = 12f;

        /// <summary>Just enough to separate the pair. Same projectile as one difficulty 4+ rear star.</summary>
        private const float CryStarPairGapPx = 36f;

        private const float CryStarHoldSec = 3.2f;

        /// <summary>Matches <see cref="DanmakuCeremonialBeastRig"/> seat margin.</summary>
        private const float CrySeatMarginPx = 16f;

        private readonly List<DanmakuCeremonialBeastRig> _cry = [];

        private readonly List<Vector2> _crySep = [];

        private readonly List<Vector2> _cryOtc = [];

        private bool _cryClones;

        private bool _cryIntroPlayed;

        private bool _crySpawned;

        private int _crySpawnTries;

        private float _crySplitFrom;

        private int _cryCharges;

        private DanmakuCeremonialBeastRig? _cryMover;

        private float _cryFlashStart = -1f;

        private float _cryNextFlashAt;

        private bool _cryStruck;

        private bool _cryStarsSent;

        private bool _cryEnteredLane;

        private bool _cryWantStars;

        private float _cryLastStarAt = -1f;

        private bool _cryHold;

        private void TickCryIntro()
        {
            if (!_cryIntroPlayed)
            {
                _cryIntroPlayed = true;
                _real.PlayCry();
                SfxCmd.Play(CrySfx);
                Log($"cry intro t={_time:0.00}");
            }

            var whiteSec = ChainFrameSec(IntroWhiteFrames);
            var shrinkSec = ChainFrameSec(IntroShrinkFrames);
            var splitSec = ChainFrameSec(IntroSplitFrames);
            var whiteU = Smooth01(whiteSec <= 0.0001f ? 1f : _time / whiteSec);
            whiteU = Mathf.Clamp(whiteU * 1.15f, 0f, 1f);
            var shrinkU = Smooth01(shrinkSec <= 0.0001f ? 1f : _time / shrinkSec);

            if (!_crySpawned)
            {
                _real.SetVisualScale(Mathf.Lerp(1f, PhantomScale, shrinkU));
                _real.SetFogAlpha(whiteU);
                _real.SetTelegraphFlash(whiteU);
                _real.SetGhostAlpha(1f);
                AlignRealToSoulHeight();
                _real.Place(0f, 0f);
                _real.UpdateShape();
                if (shrinkU < 0.999f)
                    return;

                _real.SetVisualScale(PhantomScale);
                AlignRealToSoulHeight();
                _real.UpdateShape();
                if (_real.Bounds.Size.X < 8f || _real.Bounds.Size.Y < 8f || !TrySpawnCryPhantoms() || !PrepareCrySeats())
                {
                    ReleaseCryPhantoms();
                    _crySpawnTries++;
                    if (_crySpawnTries == 1 || _crySpawnTries % 30 == 0)
                        Log($"cry spawn wait tries={_crySpawnTries}");
                    return;
                }

                _crySpawned = true;
                _crySplitFrom = _time;
                Log($"cry spawned n={_cry.Count} scale={PhantomScale:0.00} rest={PhantomRestAlpha:0.00}");
            }

            var splitT = Mathf.Max(0f, _time - _crySplitFrom);
            var splitU = Smooth01(splitSec <= 0.0001f ? 1f : splitT / splitSec);
            ApplyCrySplit(splitU);
            if (splitU >= 0.999f)
                FinishCryIntro();
        }

        private bool TrySpawnCryPhantoms()
        {
            ReleaseCryPhantoms();
            for (var i = 0; i < CryPhantomCount; i++)
            {
                var spawned = _real.SpawnPhantom(Vector2.Zero);
                if (spawned == null || !spawned.IsValid)
                    return false;

                spawned.Lift(DanmakuCeremonialBeastCryPattern.BeastDrawZ);
                spawned.SustainAboveBox();
                spawned.SetVisualScale(PhantomScale);
                spawned.SetFogAlpha(0f);
                spawned.SetGhostAlpha(1f);
                spawned.AttachPhantomLook();
                spawned.SetTelegraphFlash(1f);
                spawned.Place(0f, 0f);
                spawned.UpdateShape();
                _cry.Add(spawned);
                if (spawned.Bounds.Size.X < 8f || spawned.Bounds.Size.Y < 8f)
                    return false;
            }

            return _cry.Count == CryPhantomCount;
        }

        /// <summary>
        /// Regular hexagon centered on the half-size real body. Radius is the sum of the
        /// two longer-side half-extents, so each copy sits just outside the real deer.
        /// Not scaled up to the full-size body, and not pulled into the box (that collapses the hex).
        /// </summary>
        private bool PrepareCrySeats()
        {
            if (_cry.Count != CryPhantomCount)
                return false;

            _real.SetVisualScale(PhantomScale);
            AlignRealKeepingPhantoms();
            _real.Place(0f, 0f);
            _real.UpdateShape();
            var body = _real.Bounds.Size;
            if (body.X < 8f || body.Y < 8f)
                return false;

            var phantomSize = _cry[0].Bounds.Size;
            var radius = 0.5f * Mathf.Max(body.X, body.Y) + 0.5f * Mathf.Max(phantomSize.X, phantomSize.Y);
            _crySep.Clear();
            _cryOtc.Clear();
            for (var i = 0; i < _cry.Count; i++)
            {
                var angle = -Mathf.Pi * 0.5f + i * (Mathf.Tau / CryPhantomCount);
                var delta = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                _crySep.Add(delta);
                var phantom = _cry[i];
                phantom.Place(0f, 0f);
                phantom.UpdateShape();
                _cryOtc.Add(phantom.Bounds.GetCenter() - phantom.BodyGlobal);
                Log($"cry hex {i} delta=({delta.X:0.0},{delta.Y:0.0}) r={radius:0.0}");
            }

            return _crySep.Count == CryPhantomCount && _cryOtc.Count == CryPhantomCount;
        }

        private void ApplyCrySplit(float splitU)
        {
            _real.SetVisualScale(PhantomScale);
            _real.SetGhostAlpha(1f);
            var fade = 1f - splitU;
            _real.SetFogAlpha(fade);
            _real.SetTelegraphFlash(fade);
            AlignRealKeepingPhantoms();
            _real.Place(0f, 0f);
            _real.UpdateShape();
            for (var i = 0; i < _cry.Count; i++)
            {
                var phantom = _cry[i];
                if (!phantom.IsValid)
                    continue;

                var nodeDelta = CryNodeDelta(i, splitU);
                phantom.Place(nodeDelta.X, nodeDelta.Y);
                phantom.SetVisualScale(PhantomScale);
                phantom.SetFogAlpha(0f);
                phantom.SetGhostAlpha(Mathf.Lerp(1f, PhantomRestAlpha, splitU));
                phantom.SetTelegraphFlash(fade);
                phantom.UpdateShape();
            }
        }

        private Vector2 CryNodeDelta(int index, float splitU)
        {
            var originToCenter = _real.Bounds.GetCenter() - _real.BodyGlobal;
            return originToCenter + _crySep[index] * splitU - _cryOtc[index];
        }

        private void FinishCryIntro()
        {
            ApplyCrySplit(1f);
            for (var i = 0; i < _cry.Count; i++)
            {
                var phantom = _cry[i];
                if (!phantom.IsValid)
                    continue;

                phantom.ShiftHome(CryNodeDelta(i, 1f));
                phantom.Place(0f, 0f);
                phantom.SetVisualScale(PhantomScale);
                phantom.SetFogAlpha(0f);
                phantom.SetGhostAlpha(PhantomRestAlpha);
                phantom.SetTelegraphFlash(0f);
                phantom.UpdateShape();
            }

            _real.SetVisualScale(PhantomScale);
            _real.SetFogAlpha(0f);
            _real.SetTelegraphFlash(0f);
            _real.SetGhostAlpha(1f);
            _real.PlayStand();
            _real.Place(0f, 0f);
            _real.UpdateShape();
            _x = 0f;
            _y = 0f;
            _motion = _real;
            _time = 0f;
            _phase = Phase.Telegraph;
            _phaseTime = 0f;
            _cryCharges = 0;
            _cryMover = null;
            _cryFlashStart = -1f;
            _cryNextFlashAt = ChainFrameSec(CryReadFrames);
            var phantomSize = _cry.Count > 0 && _cry[0].IsValid ? _cry[0].Bounds.Size : Vector2.Zero;
            Log($"cry intro done real=({_real.Bounds.Size.X:0.0}x{_real.Bounds.Size.Y:0.0}) phantom=({phantomSize.X:0.0}x{phantomSize.Y:0.0}) scale={PhantomScale:0.00}");
        }

        private void TickCryTelegraph()
        {
            if (_time + 0.0001f < _cryNextFlashAt)
                return;

            if (_cryMover == null || !_cryMover.IsValid)
            {
                _cryMover = PickCryPhantom();
                if (_cryMover == null)
                {
                    _phase = Phase.Done;
                    return;
                }

                _cryFlashStart = _time;
                _motion = _cryMover;
                _x = 0f;
                _y = 0f;
                Log($"cry flash phantom={CryIndex(_cryMover)} t={_time:0.00}");
                return;
            }

            var fade = ChainFrameSec(CryFlashFrames);
            var u = fade <= 0.0001f ? 1f : (_time - _cryFlashStart) / fade;
            if (u < 1f)
                return;

            _cryCharges++;
            _cryStruck = false;
            _cryStarsSent = false;
            _cryWantStars = false;
            _cryEnteredLane = false;
            _motion.PlayCharge();
            SfxCmd.Play(PlowSfx);
            _phase = Phase.Charge;
            _phaseTime = 0f;
            _prevX = _x;
            Log($"cry charge {_cryCharges}/{CryChargeCount} phantom={CryIndex(_motion)} t={_time:0.00}");
        }

        private void TickCryCharge(float dt, Rect2 heart)
        {
            if (!_motion.IsValid)
            {
                _phase = Phase.Done;
                return;
            }

            _prevX = _x;
            _x -= (ChargeSpeedPx + DashPushPxPerSec()) * dt;
            TrackY(dt, heart);
            PlaceAll();
            if (CryTryParry(heart))
                return;

            CryTryDamage(heart);
            if (!CryPassedBox())
                return;

            _cryWantStars = true;
            SpawnCryStars();
            if (_motion.IsValid)
                _motion.PlayStand();

            BeginReturnHome(thenWindup: false);
        }

        /// <summary>Keeps trying the two rear stars until they exist, after a clean exit or a parry.</summary>
        private void TickCryReturnStars()
        {
            if (_cryWantStars && !_cryStarsSent)
                SpawnCryStars();
        }

        /// <summary>
        /// Dash contact uses the difficulty 3+ parry (hitstop, repel, return, no damage).
        /// A body that is only standing there still counts, same as an idle clash.
        /// </summary>
        private bool CryTryParry(Rect2 heart)
        {
            if (!DanmakuOrangeSoulGameplay.IsDashing)
                return false;

            var step = _prevX - _x;
            var swept = step > 0f ? new Rect2(heart.Position, heart.Size + new Vector2(step, 0f)) : heart;
            if (_motion.Overlaps(swept))
            {
                _x += FirstContactBackoff(heart, step);
                PlaceAll();
                _cryWantStars = true;
                BeginParry(ContactPoint(heart), DanmakuOrangeSoulGameplay.DashPushDr);
                return true;
            }

            var idle = FirstIdleCry(heart);
            if (idle == null)
                return false;

            var aborted = _motion;
            _x = 0f;
            _y = 0f;
            _motion = idle;
            aborted.PlayStand();
            PlaceAll();
            Log($"cry clash idle phantom={CryIndex(idle)} aborted={CryIndex(aborted)}");
            _cryWantStars = true;
            BeginParry(ContactPoint(heart), DanmakuOrangeSoulGameplay.DashPushDr);
            return true;
        }

        private void CryTryDamage(Rect2 heart)
        {
            if (_cryStruck || DanmakuOrangeSoulGameplay.IsDashing)
                return;

            if (DanmakuInvulnerability.IsInvulnerable(_player))
                return;

            var step = _prevX - _x;
            var swept = step > 0f ? new Rect2(heart.Position, heart.Size + new Vector2(step, 0f)) : heart;
            if (!_motion.Overlaps(swept))
                return;

            _cryStruck = true;
            var damage = CryDamage();
            _hits.Add(DanmakuBulletResolveAction.ResolveContactAsync(
                _player, _enemy, damage, "beast.cry-clones.contact", (uint)_cryCharges));
            Log($"cry touch phantom={CryIndex(_motion)} damage={damage} t={_time:0.00}");
        }

        private bool CryPassedBox()
        {
            if (!TryCryBox(out var box, margin: false))
                return false;

            var endX = _motion.Bounds.End.X;
            if (endX >= box.Position.X - CryExitPadPx)
            {
                _cryEnteredLane = true;
                return false;
            }

            return _cryEnteredLane || new Vector2(_x, _y).Length() > 24f;
        }

        private void SpawnCryStars()
        {
            if (_cryStarsSent || !_real.IsValid)
                return;

            var field = _arena.BulletField;
            if (!IsFieldActive(field))
                return;

            var locals = new Vector2[CryStarsPerExit];
            if (!TryCryStarLocals(locals))
                return;

            var damage = CryDamage();
            var spawned = 0;
            for (var i = 0; i < locals.Length; i++)
            {
                var serial = (_cryCharges - 1) * CryStarsPerExit + i;
                var bullet = DanmakuCeremonialBeastDeathStarBullet.CreateImmediateSeek(
                    locals[i],
                    serial,
                    PixelScale,
                    damage);
                if (field.SpawnAt(bullet, _enemy, "beast.cry-clones.star", (uint)serial) != null)
                    spawned++;
            }

            if (spawned <= 0)
                return;

            _cryStarsSent = true;
            _cryLastStarAt = _time;
            Log($"cry exit stars {spawned}/{CryStarsPerExit} phantom={CryIndex(_motion)} t={_time:0.00}");
        }

        private bool TryCryStarLocals(Vector2[] locals)
        {
            if (locals.Length != CryStarsPerExit || !_real.IsValid)
                return false;

            // Same interior-local rear point difficulty 4+ uses for one star. Bone world
            // positions were landing off the bullet field, so the pair never showed up.
            _real.UpdateShape();
            if (!TryBehindLocal(_real, out var behindLocal))
                return false;

            var half = CryStarPairGapPx * 0.5f;
            locals[0] = behindLocal + new Vector2(0f, -half);
            locals[1] = behindLocal + new Vector2(0f, half);
            return true;
        }

        private void FinishCryCharge()
        {
            TickCryReturnStars();
            _x = 0f;
            _y = 0f;
            if (_cryCharges >= CryChargeCount)
            {
                _cryHold = true;
                _phase = Phase.Return;
                _phaseTime = 0f;
                _returnThenWindup = false;
                return;
            }

            _cryMover = null;
            _cryFlashStart = -1f;
            _motion = _real;
            _cryNextFlashAt = _time + ChainFrameSec(CryReadFrames);
            _phase = Phase.Telegraph;
            _phaseTime = 0f;
        }

        private bool CryHoldDone()
        {
            if (_cryLastStarAt < 0f)
                return true;

            var field = _arena.BulletField;
            if (!IsFieldActive(field))
                return true;

            if (!field.AnyUnconsumed(bullet => bullet.TypeId == DanmakuCeremonialBeastDeathStarBullet.TypeId))
                return true;

            return _time + 0.0001f >= _cryLastStarAt + CryStarHoldSec;
        }

        private void MaintainCryLooks()
        {
            if (_real.IsValid)
            {
                _real.SetVisualScale(PhantomScale);
                _real.SetFogAlpha(0f);
                _real.SetGhostAlpha(1f);
                _real.SetTelegraphFlash(0f);
            }

            var weight = CryFlashWeight();
            foreach (var phantom in _cry)
            {
                if (!phantom.IsValid)
                    continue;

                phantom.SetVisualScale(PhantomScale);
                phantom.SetFogAlpha(0f);
                var flash = weight > 0f && ReferenceEquals(phantom, _cryMover) ? weight : 0f;
                phantom.SetGhostAlpha(Mathf.Lerp(PhantomRestAlpha, 1f, flash));
                phantom.SetTelegraphFlash(flash);
            }
        }

        private float CryFlashWeight()
        {
            if (_phase != Phase.Telegraph || _cryMover == null || _cryFlashStart < 0f)
                return 0f;

            var fade = ChainFrameSec(CryFlashFrames);
            if (fade <= 0.0001f)
                return 0f;

            var u = (_time - _cryFlashStart) / fade;
            if (u < 0f || u >= 1f)
                return 0f;

            return 1f - u;
        }

        private DanmakuCeremonialBeastRig? PickCryPhantom()
        {
            var living = 0;
            foreach (var phantom in _cry)
            {
                if (phantom.IsValid)
                    living++;
            }

            if (living == 0)
                return null;

            var pick = (int)_rng.RandiRange(0, living - 1);
            foreach (var phantom in _cry)
            {
                if (!phantom.IsValid)
                    continue;

                if (pick == 0)
                    return phantom;

                pick--;
            }

            return null;
        }

        private DanmakuCeremonialBeastRig? FirstIdleCry(Rect2 heart)
        {
            foreach (var phantom in _cry)
            {
                if (!phantom.IsValid || ReferenceEquals(phantom, _motion))
                    continue;

                if (phantom.Overlaps(heart))
                    return phantom;
            }

            return null;
        }

        private bool CryRosterAlive()
        {
            if (!_crySpawned)
                return true;

            if (_cry.Count != CryPhantomCount)
                return false;

            foreach (var phantom in _cry)
            {
                if (!phantom.IsValid)
                    return false;
            }

            return true;
        }

        private void ReleaseCryPhantoms()
        {
            foreach (var phantom in _cry)
            {
                phantom.SetSpineTimeScale(1f);
                phantom.SetTelegraphFlash(0f);
                phantom.SetFogAlpha(0f);
                phantom.Restore();
            }

            _cry.Clear();
            _crySep.Clear();
            _cryOtc.Clear();
        }

        private void AlignRealKeepingPhantoms()
        {
            if (!_real.IsValid)
                return;

            _real.Place(0f, 0f);
            _real.UpdateShape();
            if (_real.Bounds.Size.Y < 8f)
                return;

            var dy = HeartRect().GetCenter().Y - _real.Bounds.GetCenter().Y;
            if (Mathf.Abs(dy) < 0.5f)
                return;

            var lift = new Vector2(0f, dy);
            _real.ShiftHome(lift);
            foreach (var phantom in _cry)
            {
                if (phantom.IsValid)
                    phantom.ShiftHome(lift);
            }
        }

        private bool TryCryBox(out Rect2 box, bool margin = true)
        {
            box = default;
            var interior = _arena.Interior;
            if (!GodotObject.IsInstanceValid(interior))
                return false;

            var raw = interior.GetGlobalRect();
            if (raw.Size.X < 64f || raw.Size.Y < 64f)
                return false;

            if (!margin || raw.Size.X <= CrySeatMarginPx * 2f + 32f || raw.Size.Y <= CrySeatMarginPx * 2f + 32f)
            {
                box = raw;
                return true;
            }

            box = new Rect2(
                raw.Position + new Vector2(CrySeatMarginPx, CrySeatMarginPx),
                raw.Size - new Vector2(CrySeatMarginPx * 2f, CrySeatMarginPx * 2f));
            return true;
        }

        private Vector2 ContactPoint(Rect2 heart)
        {
            var center = heart.GetCenter();
            var lead = _motion.IsValid ? _motion.Bounds.Position.X : center.X;
            return new Vector2((lead + 20f * PixelScale + center.X) * 0.5f, center.Y);
        }

        private int CryDamage() =>
            Math.Max(1, _starDamage > 0 ? _starDamage : DanmakuCeremonialBeastCryPattern.StarContactDamage);

        private int CryIndex(DanmakuCeremonialBeastRig? rig)
        {
            if (rig == null)
                return -1;

            for (var i = 0; i < _cry.Count; i++)
            {
                if (ReferenceEquals(_cry[i], rig))
                    return i;
            }

            return -1;
        }

        private static float Smooth01(float u)
        {
            u = Mathf.Clamp(u, 0f, 1f);
            return u * u * (3f - 2f * u);
        }
    }
}
