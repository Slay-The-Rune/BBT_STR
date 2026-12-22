using System.Runtime.CompilerServices;
using BBT_STR.Afflictions;
using BBT_STR.Cards;
using BBT_STR.Cards.Danmaku;
using BBT_STR.Enchantments;
using BBT_STR.Encounters;
using BBT_STR.Equipments;
using BBT_STR.Events;
using BBT_STR.Keywords;
using BBT_STR.Monsters;
using BBT_STR.Powers;
using BBT_STR.Relics;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.RelicPools;

namespace BBT_STR;

internal static class StrContent
{
    // Serialized entries are stable even if a CLR class is renamed. Categories
    // come from the native model base, just like the unmodified game.
    internal static readonly IReadOnlyDictionary<Type, string> Entries = new Dictionary<Type, string>
    {
        [typeof(OppressionAffliction)] = "BBT_STR_AFFLICTION_OPPRESSION_AFFLICTION",
        [typeof(ActAccumulateEnergyCard)] = "BBT_STR_CARD_ACT_ACCUMULATE_ENERGY_CARD",
        [typeof(ActBetCard)] = "BBT_STR_CARD_ACT_BET_CARD",
        [typeof(ActCard)] = "BBT_STR_CARD_ACT_CARD",
        [typeof(ActItemCard)] = "BBT_STR_CARD_ACT_ITEM_CARD",
        [typeof(EggCard)] = "BBT_STR_CARD_EGG_CARD",
        [typeof(GoldenScarfWeave)] = "BBT_STR_ENCHANTMENT_GOLDEN_SCARF_WEAVE",
        [typeof(TestDanmakuEncounter)] = "BBT_STR_ENCOUNTER_TEST_DANMAKU_ENCOUNTER",
        [typeof(Flowery)] = "BBT_STR_EVENT_FLOWERY",
        [typeof(MossEggTree)] = "BBT_STR_EVENT_MOSS_EGG_TREE",
        [typeof(MossRoom)] = "BBT_STR_EVENT_MOSS_ROOM",
        [typeof(Prophecy)] = "BBT_STR_EVENT_PROPHECY",
        [typeof(ReturnToHandPlayResultCapability)] = "BBT_STR_MODEL_CAPABILITY_RETURN_TO_HAND_PLAY_RESULT_CAPABILITY",
        [typeof(TestDanmakuEnemy)] = "BBT_STR_MONSTER_TEST_DANMAKU_ENEMY",
        [typeof(ActPower)] = "BBT_STR_POWER_ACT_POWER",
        [typeof(BetPower)] = "BBT_STR_POWER_BET_POWER",
        [typeof(FreezePower)] = "BBT_STR_POWER_FREEZE_POWER",
        [typeof(TPSuppressPower)] = "BBT_STR_POWER_TP_SUPPRESS_POWER",
        [typeof(BalletShoes)] = "BBT_STR_RELIC_BALLET_SHOES",
        [typeof(BlackShard)] = "BBT_STR_RELIC_BLACK_SHARD",
        [typeof(BurntPan)] = "BBT_STR_RELIC_BURNT_PAN",
        [typeof(CdBagel)] = "BBT_STR_RELIC_CD_BAGEL",
        [typeof(ConcaveLens)] = "BBT_STR_RELIC_CONCAVE_LENS",
        [typeof(EmptyGun)] = "BBT_STR_RELIC_EMPTY_GUN",
        [typeof(GoldenScarf)] = "BBT_STR_RELIC_GOLDEN_SCARF",
        [typeof(LightBulb)] = "BBT_STR_RELIC_LIGHT_BULB",
        [typeof(PendantBox)] = "BBT_STR_RELIC_PENDANT_BOX",
        [typeof(ScarletRibbon)] = "BBT_STR_RELIC_SCARLET_RIBBON",
        [typeof(ThornRing)] = "BBT_STR_RELIC_THORN_RING",
        [typeof(TornNotebook)] = "BBT_STR_RELIC_TORN_NOTEBOOK",
        [typeof(ToughGloves)] = "BBT_STR_RELIC_TOUGH_GLOVES",
        [typeof(ToyKnife)] = "BBT_STR_RELIC_TOY_KNIFE",
        [typeof(WindChime)] = "BBT_STR_RELIC_WIND_CHIME",
        [typeof(EvanescentKeywordSingleton)] = "BBT_STR_RUN_EVANESCENT_KEYWORD_SINGLETON",
    };

    private static readonly ConditionalWeakTable<CombatState, AbstractModel[]> CombatHooks = new();

    internal static void Register()
    {
        // ModelDb discovers concrete models in loaded mods. Only pool membership
        // and the end-of-turn listener require explicit native registration.
        ModHelper.AddModelToPool<TokenCardPool, ActAccumulateEnergyCard>();
        ModHelper.AddModelToPool<TokenCardPool, ActBetCard>();
        ModHelper.AddModelToPool<TokenCardPool, ActCard>();
        ModHelper.AddModelToPool<TokenCardPool, ActItemCard>();
        ModHelper.AddModelToPool<TokenCardPool, EggCard>();
        ModHelper.AddModelToPool<EventRelicPool, BalletShoes>();
        ModHelper.AddModelToPool<EventRelicPool, BurntPan>();
        ModHelper.AddModelToPool<EventRelicPool, EmptyGun>();
        ModHelper.AddModelToPool<EventRelicPool, TornNotebook>();
        ModHelper.AddModelToPool<EventRelicPool, ToughGloves>();
        ModHelper.AddModelToPool<EventRelicPool, ToyKnife>();
        ModHelper.AddModelToPool<EventRelicPool, BlackShard>();
        ModHelper.AddModelToPool<SharedRelicPool, CdBagel>();
        ModHelper.AddModelToPool<SharedRelicPool, ConcaveLens>();
        ModHelper.AddModelToPool<EventRelicPool, GoldenScarf>();
        ModHelper.AddModelToPool<EventRelicPool, LightBulb>();
        ModHelper.AddModelToPool<EventRelicPool, PendantBox>();
        ModHelper.AddModelToPool<EventRelicPool, ScarletRibbon>();
        ModHelper.AddModelToPool<EventRelicPool, ThornRing>();
        ModHelper.AddModelToPool<EventRelicPool, WindChime>();

        ModHelper.SubscribeForCombatStateHooks(MainFile.ModId, state =>
            CombatHooks.GetValue(state, static _ => [ModelDb.RunModel<EvanescentKeywordSingleton>().MutableClone()]));
    }
}
