using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib;

namespace BBT_STR.Achievements;

internal static class StrAchievementTracker
{
    private static bool _combatBulletHit;

    private static bool _combatHadDanmaku;

    private static bool _localParticipated;

    private static int _hpBeforeRevive = -1;

    private static bool _runBulletHit;

    private static bool _runHadDanmaku;

    private static bool _actBulletHit;

    private static bool _actHadDanmaku;

    private static int _actIndex = -1;

    private static bool _diedThisLife;

    private static string? _fingerprint;

    internal static void Register()
    {
        CombatManager.Instance!.CombatSetUp += OnCombatSetUp;
        CombatManager.Instance.CombatWon += OnCombatWon;
        RitsuLibFramework.SubscribeLifecycle<RunStartedEvent>(_ => OnNewRun(), replayCurrentState: false);
        RitsuLibFramework.SubscribeLifecycle<RunLoadedEvent>(_ => OnRunLoaded(), replayCurrentState: true);
        RitsuLibFramework.SubscribeLifecycle<RunEndedEvent>(OnRunEnded, replayCurrentState: false);
    }

    internal static void OnNewRun()
    {
        var fp = TryFingerprint();
        if (fp == null)
            return;

        _combatBulletHit = false;
        _combatHadDanmaku = false;
        _localParticipated = false;
        _hpBeforeRevive = -1;
        _runBulletHit = false;
        _runHadDanmaku = false;
        _actBulletHit = false;
        _actHadDanmaku = false;
        _diedThisLife = false;
        _actIndex = CurrentActIndex();
        _fingerprint = fp;
        PersistRunFlags();
    }

    internal static void OnRunLoaded()
    {
        var dto = StrAchievementService.State;
        var fp = TryFingerprint();
        if (fp != null && dto.RunFingerprint == fp)
        {
            _runBulletHit = dto.RunBulletHit;
            _runHadDanmaku = dto.RunHadDanmaku;
            _actBulletHit = dto.ActBulletHit;
            _actHadDanmaku = dto.ActHadDanmaku;
            _diedThisLife = dto.DiedThisLife;
            _actIndex = dto.RunActIndex;
            _fingerprint = fp;
            return;
        }

        OnNewRun();
    }

    internal static void NotifyBulletCollision(ulong playerNetId)
    {
        if (!IsLocal(playerNetId))
            return;

        _combatBulletHit = true;
        _actBulletHit = true;
        _runBulletHit = true;
        PersistRunFlags();
    }

    internal static void NotifyPlayerDeath(Creature target)
    {
        if (target.Player == null || !IsLocal(target.Player.NetId))
            return;

        _diedThisLife = true;
        PersistRunFlags();
        StrAchievementService.Unlock(StrAchievementId.FaintCourage);
    }

    internal static void NotifyGaveUp()
    {
        // 灵魂碎裂后点「放弃」即算。不要依赖 _diedThisLife：
        // 原版 Kill 会先调 OnEnded，RitsuLib 仍发 RunEndedEvent，旗标可能已被清掉。
        StrAchievementService.Unlock(StrAchievementId.DarknessFalls);
        _diedThisLife = false;
        PersistRunFlags();
    }

    internal static void NotifyRetried()
    {
        StrAchievementService.Unlock(StrAchievementId.ButItRefused);
        _diedThisLife = false;
        PersistRunFlags();
    }

    internal static void NotifySoulColorInUse()
    {
        if (!LocalParticipates())
            return;

        var color = DanmakuSoulColor.Red;
        if (DanmakuSoulColorOverride.TryGetActive(out var overrideColor))
            color = overrideColor;

        StrAchievementService.MarkSoulColor((int)color);
    }

    internal static void SnapshotLocalHpBeforeRevive(Creature? creature)
    {
        if (creature?.Player == null || !IsLocal(creature.Player.NetId))
            return;

        _hpBeforeRevive = creature.CurrentHp;
    }

    private static void OnCombatSetUp(CombatState state)
    {
        SyncActIndex();
        _combatBulletHit = false;
        _combatHadDanmaku = false;
        _localParticipated = false;
        _hpBeforeRevive = -1;

        if (DanmakuCombatGate.IsDanmakuCombat(state) || DanmakuCombatGate.IsDanmakuCombatInProgress())
            NoteDanmakuParticipation();
    }

    internal static void OnDanmakuCombatStarted()
    {
        NoteDanmakuParticipation();
    }

    private static void OnCombatWon(CombatRoom room)
    {
        SyncActIndex();

        if (_combatHadDanmaku && _localParticipated && !_combatBulletHit)
            StrAchievementService.Unlock(StrAchievementId.Cough);

        StrAchievementService.Unlock(StrAchievementId.RudeBuster);

        if (room.RoomType == RoomType.Boss)
            StrAchievementService.Unlock(StrAchievementId.VioleNtTactics);

        if (IsEliteOrBoss(room) && HpAtCombatEnd() == 1)
            StrAchievementService.Unlock(StrAchievementId.Undying);

        if (room.RoomType == RoomType.Boss && !_actBulletHit && _actHadDanmaku)
        {
            switch (_actIndex)
            {
                case 0:
                    StrAchievementService.Unlock(StrAchievementId.HyperDeath);
                    break;
                case 1:
                    StrAchievementService.Unlock(StrAchievementId.UltraDeath);
                    break;
                case 2:
                    StrAchievementService.Unlock(StrAchievementId.WoW);
                    break;
            }
        }

        PersistRunFlags();
    }

    private static int HpAtCombatEnd()
    {
        if (_hpBeforeRevive >= 0)
            return _hpBeforeRevive;

        try
        {
            var me = LocalContext.GetMe(CombatManager.Instance?.DebugOnlyGetState());
            return me?.Creature?.CurrentHp ?? -1;
        }
        catch
        {
            return -1;
        }
    }

    private static bool IsEliteOrBoss(CombatRoom room) =>
        room.RoomType is RoomType.Elite or RoomType.Boss;

    private static void OnRunEnded(RunEndedEvent ev)
    {
        if (DanmakuDeathSource.IsPrematureRunEndedEvent())
            return;

        if (ev.IsVictory)
        {
            StrAchievementService.Unlock(StrAchievementId.UntilNextTime);
            if (!_runBulletHit && _runHadDanmaku)
                StrAchievementService.Unlock(StrAchievementId.ThanksForPlaying);
        }

        StrAchievementService.Modify(dto =>
        {
            dto.RunFingerprint = null;
            dto.RunBulletHit = false;
            dto.RunHadDanmaku = false;
            dto.ActBulletHit = false;
            dto.ActHadDanmaku = false;
            dto.DiedThisLife = false;
        });
        _fingerprint = null;
        _diedThisLife = false;
    }

    private static void NoteDanmakuParticipation()
    {
        _combatHadDanmaku = true;
        if (LocalParticipates())
        {
            _localParticipated = true;
            _actHadDanmaku = true;
            _runHadDanmaku = true;
            PersistRunFlags();
        }
    }

    private static void SyncActIndex()
    {
        var act = CurrentActIndex();
        if (act < 0)
            return;

        if (_actIndex < 0)
        {
            _actIndex = act;
            return;
        }

        if (act == _actIndex)
            return;

        _actIndex = act;
        _actBulletHit = false;
        _actHadDanmaku = false;
        PersistRunFlags();
    }

    private static int CurrentActIndex()
    {
        try
        {
            return RunManager.Instance?.DebugOnlyGetState()?.CurrentActIndex ?? -1;
        }
        catch
        {
            return -1;
        }
    }

    private static string? TryFingerprint()
    {
        try
        {
            var run = RunManager.Instance?.DebugOnlyGetState();
            if (run == null)
                return null;

            return $"{run.Rng.StringSeed}:{run.GameMode}:{run.AscensionLevel}";
        }
        catch
        {
            return null;
        }
    }

    private static void PersistRunFlags()
    {
        var fp = _fingerprint ?? TryFingerprint();
        StrAchievementService.SaveRunTracking(dto =>
        {
            dto.RunFingerprint = fp;
            dto.RunActIndex = _actIndex;
            dto.RunBulletHit = _runBulletHit;
            dto.RunHadDanmaku = _runHadDanmaku;
            dto.ActBulletHit = _actBulletHit;
            dto.ActHadDanmaku = _actHadDanmaku;
            dto.DiedThisLife = _diedThisLife;
        });
    }

    private static bool LocalParticipates()
    {
        var netId = LocalContext.NetId;
        if (netId is not ulong id)
            return false;

        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return true;

        foreach (var soul in arena.Souls)
        {
            if (soul.BoundPlayerNetId == id)
                return soul.ParticipatesInDanmaku;
        }

        return false;
    }

    private static bool IsLocal(ulong playerNetId) =>
        LocalContext.NetId is ulong id && id == playerNetId;
}
