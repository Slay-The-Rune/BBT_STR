using BBT_STR.Combat;
using Godot;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Settings;
using MegaCrit.Sts2.Core.TestSupport;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Events;

[RegisterActEvent(typeof(Overgrowth))]
[RegisterActEvent(typeof(Underdocks))]
public sealed class Prophecy : ModEventTemplate
{
    private const string Portrait = "res://BBT_STR/images/events/prophecy.png";
    private const int Cost = ProphecyRules.Cost;
    private const float CrackHold = 20f / 30f;
    private const float FallTime = 1.1f;
    private bool _chosen;

    internal ProphecyPage Page { get; private set; }
    internal ProphecyReading? Reading { get; private set; }
    internal float FreezeSeconds { get; private set; }

    public override bool IsShared => false;
    public override string? CustomInitialPortraitPath => Portrait;
    public override EventAssetProfile AssetProfile => new(InitialPortraitPath: Portrait);
    protected override bool SuppliesCustomEventVfx => true;
    protected override Node2D? TryCreateEventVfx() => ProphecyGlass.Create(this);

    public override IEnumerable<string> GetAssetPaths(IRunState runState) =>
        TestMode.IsOn ? [] : base.GetAssetPaths(runState)
            .Where(path => !path.Contains(Id.Entry, StringComparison.OrdinalIgnoreCase)).Append(Portrait).Distinct();

    public override bool IsAllowed(IRunState runState) =>
        runState.CurrentActIndex == 0
        && runState.Players.Any(p => p.Creature.IsAlive)
        && runState.Players.All(p => p.Creature.IsDead || CanEnter(p));

    private static bool CanEnter(Player p) =>
        ProphecyRules.MeetsHealthThreshold(p.Creature.CurrentHp, p.Creature.MaxHp)
        && (CanListen(p) || CanShatter(p));

    private static bool CanListen(Player p) => ProphecyRules.CanListen(p.Creature.MaxHp);
    private static bool CanShatter(Player p) => ProphecyRules.CanShatter(p.Creature.CurrentHp,
        p.Deck.Cards.Any(c => c.Type != CardType.Quest && c.IsTransformable));

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        var listen = CanListen(Owner!);
        var shatter = CanShatter(Owner!);
        if (!listen && !shatter)
            return [LeaveOption()];

        return [
            listen
                ? new EventOption(this, Listen, InitialOptionKey("LISTEN")).ThatDecreasesMaxHp(Cost)
                : new EventOption(this, null, InitialOptionKey("NO_LISTEN")),
            shatter
                ? new EventOption(this, Shatter, InitialOptionKey("SHATTER"), HoverTipFactory.Static(StaticHoverTip.Transform))
                    .ThatDoesDamage(Cost)
                : new EventOption(this, null, InitialOptionKey(Owner!.Creature.CurrentHp <= Cost ? "NO_HP" : "NO_CARD"))
        ];
    }

    private async Task Listen()
    {
        var player = Owner!;
        if (_chosen || IsFinished)
            return;
        if (!CanListen(player))
        {
            SetEventState(InitialDescription, GenerateInitialOptions());
            return;
        }

        _chosen = true;
        await CreatureCmd.LoseMaxHp(new ThrowingPlayerChoiceContext(), player.Creature, Cost, null);
        if (player.Creature.IsDead)
        {
            Finish();
            return;
        }

        // The choice and page indices are synchronized. All preview data stays on the viewing client.
        if (LocalContext.IsMe(player))
            Reading = ProphecyReading.Capture(player);
        Show(ProphecyPage.Hand);
    }

    private async Task Shatter()
    {
        var player = Owner!;
        if (_chosen || IsFinished)
            return;
        if (!CanShatter(player))
        {
            SetEventState(InitialDescription, GenerateInitialOptions());
            return;
        }

        _chosen = true;
        bool local = LocalContext.IsMe(player) && TestMode.IsOff;
        var speed = TestMode.IsOn ? FastModeType.Instant : SaveManager.Instance.PrefsSave.FastMode;
        FreezeSeconds = speed == FastModeType.Fast ? 0.55f : 1.1f;
        Page = ProphecyPage.Freezing;
        await Cmd.Wait(FreezeSeconds, ignoreCombatEnd: true);
        Page = ProphecyPage.Cracked;
        if (local && speed != FastModeType.Instant)
            DanmakuCombatSounds.PlaySoulBreak();
        await Cmd.CustomScaledWait(CrackHold / 2, CrackHold, ignoreCombatEnd: true);
        Page = ProphecyPage.Shattered;
        if (local)
            DanmakuCombatSounds.PlayProphecyShatter();
        await Cmd.CustomScaledWait(FallTime / 2, FallTime, ignoreCombatEnd: true);
        var selection = await CardSelectCmd.FromDeckForTransformation(player,
            new CardSelectorPrefs(CardSelectorPrefs.TransformSelectionPrompt, 1));
        var target = selection.SingleOrDefault();
        if (target == null)
        {
            _chosen = false;
            Page = ProphecyPage.Sealed;
            SetEventState(InitialDescription, GenerateInitialOptions());
            return;
        }

        await CardCmd.TransformToRandom(target, Rng, CardPreviewStyle.EventLayout);
        await CreatureCmd.Damage(new ThrowingPlayerChoiceContext(), player.Creature, Cost,
            ValueProp.Unblockable | ValueProp.Unpowered, null, null, null);
        Finish();
    }

    private void Show(ProphecyPage page)
    {
        if (IsFinished)
            return;
        Page = page;
        var description = PageDescription(page.ToString().ToUpperInvariant());
        description.Add("Vision", Reading?.Describe(page) ?? Text("UNKNOWN"));
        var forward = page switch
        {
            ProphecyPage.Hand => ProphecyPage.Encounters,
            ProphecyPage.Encounters => ProphecyPage.Ancients,
            _ => ProphecyPage.Hand
        };
        var options = new List<EventOption> { Turn(page == ProphecyPage.Ancients ? "AGAIN" : "NEXT", forward) };
        if (page != ProphecyPage.Hand)
            options.Add(Turn("BACK", page == ProphecyPage.Ancients ? ProphecyPage.Encounters : ProphecyPage.Hand));
        options.Add(LeaveOption());
        SetEventState(description, options);
    }

    private EventOption Turn(string name, ProphecyPage next) =>
        new EventOption(this, () => { Show(next); return Task.CompletedTask; }, ModOptionKey("READ", name))
            .ThatWontSaveToChoiceHistory();

    private EventOption LeaveOption() =>
        new EventOption(this, () => { Finish(); return Task.CompletedTask; }, ModOptionKey("READ", "LEAVE"))
            .ThatWontSaveToChoiceHistory();

    private void Finish()
    {
        var broken = Page == ProphecyPage.Shattered;
        Page = broken ? ProphecyPage.Shattered : ProphecyPage.Departed;
        SetEventFinished(PageDescription(broken ? "BROKEN" : "DONE"));
    }

    internal static string Text(string key) =>
        new LocString("events", "BBT_STR_EVENT_PROPHECY.glass." + key).GetFormattedText();
}
