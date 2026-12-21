using System.Reflection;
using BBT_STR.Achievements;
using BBT_STR.Combat;
using BBT_STR.Compatibility;
using BBT_STR.Patches;
using BBT_STR.Equipments;
using BBT_STR.Events;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using STS2RitsuLib;
using STS2RitsuLib.Data;
using STS2RitsuLib.Interop;
using STS2RitsuLib.Utils.Persistence;

namespace BBT_STR;

[ModInitializer(nameof(Initialize))]
public partial class MainFile : Node
{
    public const string ModId = "BBT_STR";

    public static MegaCrit.Sts2.Core.Logging.Logger Logger { get; } =
        new(ModId, MegaCrit.Sts2.Core.Logging.LogType.Generic);

    public static void Initialize()
    {
        var assembly = Assembly.GetExecutingAssembly();
        RitsuLibFramework.EnsureGodotScriptsRegistered(assembly, Logger);

        using (RitsuLibFramework.BeginModDataRegistration(ModId))
        {
            ModDataStore.For(ModId).Register<DanmakuTutorialPersistenceDto>(
                DanmakuTutorialState.ModDataKey,
                DanmakuTutorialState.ModDataKey,
                SaveScope.Profile,
                () => new DanmakuTutorialPersistenceDto(),
                autoCreateIfMissing: true);
            DanmakuSettingsRegistration.RegisterData();
            ModDataStore.For(ModId).Register<StrAchievementStateDto>(
                StrAchievementService.DataKey,
                StrAchievementService.FileName,
                SaveScope.Global,
                () => new StrAchievementStateDto(),
                autoCreateIfMissing: true);
            SoulEquipmentDebug.RegisterData();
        }

        DanmakuSettingsRegistration.RegisterUi();

        ModTypeDiscoveryHub.RegisterModAssembly(ModId, assembly);

        if (!DanmakuParallelEnemyTurnPatch.Supported)
            Logger.Warn("原版敌人回合接口不受支持，已保留原版回合流程。");
        if (PauseMenuApi.SaveAndQuit == null || PauseMenuApi.CloseToMenu == null)
            Logger.Warn("原版暂停退出接口不完整，依赖缺失接口的模组补丁已停用。");

        var harmony = new Harmony(ModId);
        harmony.PatchAll(assembly);
        StrLocalization.Register();
        RubyRaiderDanmakuMoves.Apply(harmony);
        SlitheringStranglerDanmakuMoves.Apply(harmony);

        StrAudio.Register();
        DanmakuCombatSounds.Register();
        DanmakuYellowSoulSounds.Register();
        DanmakuTutorialSounds.Register();
        DanmakuBlueSoulSounds.Register();
        DanmakuCeremonialBeastDeathStarSounds.Register();
        DanmakuTimeStopSounds.Register();
        DanmakuTimeStopController.Register();
        DanmakuPhase.Register();
        DanmakuArenaHost.Register();
        DanmakuPatternRegistry.Register();
        DanmakuStrengthenCounter.Register();
        BBT_STR.Combat.Patterns.DanmakuMyteProjectiles.Register();
        DanmakuBygoneEffigySlashSchedule.Register();
        DanmakuCubexRepeaterSchedule.Register();
        DanmakuCubexExpelSchedule.Register();
        DanmakuPhrogInfectionHost.Register();
        BBT_STR.Combat.Patterns.DanmakuBowlbugBiteBox.Register();
        DanmakuDebugOverride.Register();
        DanmakuCelesteSession.Register();
        DanmakuSoulColorOverride.Register();
        DanmakuGreenSoulTurn.Register();
        DanmakuGreenSoulGameplay.Register();
        DanmakuDeathSource.Register();
        DanmakuDeathHandler.Register();
        DanmakuMultiplayerNetRegistration.RegisterLifecycle();
        DanmakuTpBarHost.Register();
        DanmakuTutorialState.Register();
        StrAchievementService.Register();
        MossRoomRunState.Register();
        MossEggTreeMusic.Register();
        SoulEquipmentRunState.Register();
        RitsuLibFramework.RegisterRelicVisibilityRule(
            ModId,
            relic => relic is not SoulEquipmentRelic);

        Logger.Info("BBT_STR: Slay the Rune danmaku combat loaded.");
    }
}
