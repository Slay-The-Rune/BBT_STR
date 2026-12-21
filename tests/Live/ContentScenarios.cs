using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Unlocks;

public static partial class LiveCombatProbe
{
    private static void CheckContent()
    {
        GD.Print("BBT_SMOKE saved properties " + string.Join("|",
            Enumerable.Range(0, ModelIdSerializationCache.MaxPropertyId + 1)
                .Select(ModelIdSerializationCache.GetPropertyNameForNetId)));
        var ours = ModelDb.All.Where(m => m.GetType().Assembly == _mod).OrderBy(m => m.Id.Entry).ToArray();
        Check(ours.Length == 34 && ours.Select(m => m.Id).Distinct().Count() == 34, "model inventory");
        foreach (var item in ours)
        {
            var id = item.Id;
            var index = ModelIdSerializationCache.GetNetIdForEntry(id.Entry);
            Check(id.Entry.StartsWith("BBT_STR_", StringComparison.Ordinal) && ModelDb.GetId(item.GetType()) == id
                && ModelDb.GetEntry(item.GetType()) == id.Entry && ModelIdSerializationCache.GetEntryForNetId(index) == id.Entry,
                "identity " + item.GetType().Name);
            GD.Print($"BBT_SMOKE identity {item.GetType().Name} {id} {index}");
        }
        static string Entries(IEnumerable<AbstractModel> models) =>
            string.Join(",", models.Where(m => m.GetType().Assembly == _mod).Select(m => m.Id.Entry));
        Check(ModelDb.AllCards.Count(c => c.GetType().Assembly == _mod) == 5, "five cards");
        Check(ModelDb.AllRelics.Count(c => c.GetType().Assembly == _mod) == 15, "fifteen relics");
        Check(ModelDb.AllSharedEvents.Count(e => e.GetType().Assembly == _mod) == 2, "two shared events");
        Check(ModelDb.AllEncounters.All(e => e.GetType().Assembly != _mod), "test encounter leaked into pools");
        foreach (var act in ModelDb.Acts)
        {
            Check(act.AllEvents.Count(e => e.Id.Entry == "BBT_STR_EVENT_PROPHECY") ==
                (act is Overgrowth or Underdocks ? 1 : 0), "prophecy eligibility in " + act.Id);
            Check(act.GetUnlockedAncients(UnlockState.all).Count(e => e.Id.Entry == "BBT_STR_EVENT_FLOWERY") ==
                (act is Glory ? 1 : 0), "ancient pool " + act.Id);
        }
        GD.Print($"BBT_SMOKE pool cards {Entries(ModelDb.AllCards)}");
        GD.Print($"BBT_SMOKE pool relics {Entries(ModelDb.AllRelics)}");
        GD.Print($"BBT_SMOKE pool shared events {Entries(ModelDb.AllSharedEvents)}");
        GD.Print($"BBT_SMOKE pool encounters {Entries(ModelDb.AllEncounters)}");
        GD.Print($"BBT_SMOKE pool monsters {Entries(ModelDb.Monsters)}");
        foreach (var act in ModelDb.Acts)
            GD.Print($"BBT_SMOKE pool {act.Id.Entry} events {Entries(act.AllEvents)} ancients {Entries(act.GetUnlockedAncients(UnlockState.all))}");
    }

    private static T Model<T>(string name) where T : AbstractModel =>
        ModelDb.All.OfType<T>().Single(m => m.GetType().Assembly == _mod && m.GetType().Name == name);

    private static void CheckAssets(RunState run, Player player)
    {
        static bool OwnAsset(string path) => path.StartsWith("res://BBT_STR/") && ResourceLoader.Exists(path);
        foreach (var item in ModelDb.All.Where(m => m.GetType().Assembly == _mod))
        {
            switch (item)
            {
                case CardModel card:
                    Check(card.HasPortrait && OwnAsset(card.PortraitPath) && card.Portrait != null
                        && card.TitleLocString.Exists(), "card art/text " + card.Id);
                    Check(CardModel.FromSerializable(card.ToMutable().ToSerializable()).Id == card.Id,
                        "card round trip " + card.Id);
                    break;
                case RelicModel relic:
                    Check(OwnAsset(relic.IconPath) && relic.Icon != null && relic.IconOutline != null
                        && relic.Title.Exists(), "relic art/text " + relic.Id);
                    Check(RelicModel.FromSerializable(relic.ToMutable().ToSerializable()).Id == relic.Id,
                        "relic round trip " + relic.Id);
                    break;
                case PowerModel power:
                    Check(OwnAsset(power.IconPath) && power.Icon != null && OwnAsset(power.ResolvedBigIconPath)
                        && power.Title.Exists(), "power art/text " + power.Id);
                    break;
                case AncientEventModel ancient:
                    Check(ancient.MapNodeAssetPaths.All(OwnAsset) && ancient.MapIcon != null &&
                        ancient.RunHistoryIcon != null && ancient.DialogueSet.GetAllDialogues().Count() == 2,
                        "ancient icons and dialogue");
                    Check(ancient.AllPossibleOptions.Count() == 4 && ancient.CreateBackgroundScene() != null,
                        "ancient options and scene");
                    break;
                case EventModel ev:
                    Check(ev.Title.Exists() && ev.CreateInitialPortrait() != null
                        && ev.GetAssetPaths(run).All(ResourceLoaderExists), "event assets " + ev.Id);
                    Check(ev.HasVfx == (ev.GetType().Name is "MossEggTree" or "Prophecy"), "illustration " + ev.Id);
                    break;
                case AfflictionModel affliction:
                    Check(affliction.HasOverlay && ResourceLoader.Exists(affliction.OverlayPath), "affliction overlay");
                    break;
                case EnchantmentModel enchantment:
                    Check(OwnAsset(enchantment.IconPath), "enchantment art");
                    break;
            }
        }

        static bool ResourceLoaderExists(string path) => ResourceLoader.Exists(path);
        void RoundTrip<T>(AbstractModel mutable, string key, T value, Func<AbstractModel> restore)
        {
            var field = mutable.GetType().GetProperty(key)!;
            field.SetValue(mutable, value);
            var id = ModelIdSerializationCache.GetNetIdForPropertyName(key);
            Check(ModelIdSerializationCache.GetPropertyNameForNetId(id) == key
                && Equals(field.GetValue(restore()), value), "saved property " + key);
        }
        var weave = Model<EnchantmentModel>("GoldenScarfWeave").ToMutable();
        RoundTrip(weave, "Payload", "roundtrip", () => EnchantmentModel.FromSerializable(weave.ToSerializable()));
        foreach (var (relic, key) in new[] { ("CdBagel", "PayoutIndex"), ("ScarletRibbon", "TurnsSeen") })
        {
            var mutable = Model<RelicModel>(relic).ToMutable();
            RoundTrip(mutable, key, 2, () => RelicModel.FromSerializable(mutable.ToSerializable()));
        }
        var seek = (RestSiteOption)Activator.CreateInstance(_mod.GetType("BBT_STR.Equipments.SeekRestSiteOption", true)!,
            player)!;
        Check(seek.Title.Exists() && seek.Description.Exists() && seek.AssetPaths.All(OwnAsset)
            && seek.Icon != null, "campfire option");
        GD.Print("BBT_SMOKE native model assets and serialization passed");
    }

    private static async Task CheckCardHooks(Player player)
    {
        var state = CombatManager.Instance!.DebugOnlyGetState()!;
        var context = new ThrowingPlayerChoiceContext();
        var energy = state.CreateCard(Model<CardModel>("ActAccumulateEnergyCard"), player);
        await CardPileCmd.AddGeneratedCardToCombat(energy, PileType.Hand, player);
        var keyword = (CardKeyword)0x6E8B7760;
        var title = new LocString("card_keywords", "BBT_STR_KEYWORD_EVANESCENT.title").GetFormattedText();
        Check(energy.Keywords.Contains(keyword) && energy.GetDescriptionForPile(PileType.Hand).Contains(title)
            && energy.GetDescriptionForUpgradePreview().Contains(title)
            && energy.HoverTips.Any(t => t.Id == HoverTipFactory.FromKeyword(keyword).Id),
            "evanescent description and hover tip");
        ModType("DanmakuTpCardSupport").GetMethod("GainTpPercent", Static)!.Invoke(null, [40f, player]);
        var before = player.PlayerCombatState!.Energy;
        await CardCmd.AutoPlay(context, energy, null);
        Check(energy.Pile?.Type == PileType.Hand && player.PlayerCombatState.Energy == before + 1,
            "accumulation did not grant energy and return to hand");
        energy.ExhaustOnNextPlay = true;
        await CardCmd.AutoPlay(context, energy, null);
        Check(energy.Pile?.Type == PileType.Hand && !energy.ExhaustOnNextPlay,
            "temporary exhaust changed the original return-to-hand rule");
        var act = state.CreateCard(Model<CardModel>("ActCard"), player);
        await CardPileCmd.AddGeneratedCardToCombat(act, PileType.Discard, player);
        Check(state.IterateHookListeners().Count(m => m.GetType().Name == "EvanescentKeywordSingleton") == 1,
            "expected one end-of-turn listener");
        await Hook.BeforeFlush(state, player);
        Check(energy.Pile?.Type == PileType.Exhaust && act.Pile?.Type == PileType.Exhaust,
            "evanescent cards were not exhausted from hand and discard");
        GD.Print("BBT_SMOKE native card return, tooltip and end-of-turn exhaustion passed");
    }
}
