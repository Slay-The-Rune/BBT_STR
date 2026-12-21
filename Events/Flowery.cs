using BBT_STR.Combat;
using BBT_STR.Relics;
using Godot;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ancients;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace BBT_STR.Events;

/// <summary>第三幕的先古之民，从四件专属遗物中随机提供三件。</summary>
public sealed class Flowery : AncientEventModel
{
    internal const string PlaceholderIcon = "res://BBT_STR/images/relics/golden_scarf.png";
    internal const string PortraitPath = "res://BBT_STR/images/ancient/flowery_old.png";
    internal const string BackgroundPath = "res://BBT_STR/scenes/flowery_stage.tscn";
    private const string VoiceDirectory = "res://BBT_STR/audios/sounds/Flowery/";
    private const double StandardGoodbyeChance = 1d / 8;
    private const double HighDifficultyGoodbyeBonus = 0.15d;

    private static readonly string[] OtherRelicClips =
        ["allaccordingtoplant", "givetoyou", "greatstyle", "itsallyours", "thatsgreat", "yes", "wow"];

    private AudioStreamPlayer? _voicePlayer;

    protected override AncientDialogueSet DefineDialogues() => new()
    {
        FirstVisitEverDialogue = new AncientDialogue(""),
        CharacterDialogues = [],
        AgnosticDialogues = [new AncientDialogue("") { IsRepeating = true }],
    };

    public override IEnumerable<string> GetAssetPaths(IRunState runState) =>
        base.GetAssetPaths(runState).Where(path => !path.Contains(Id.Entry, StringComparison.OrdinalIgnoreCase))
            .Append(BackgroundPath).Append(PortraitPath).Append(PlaceholderIcon).Distinct();

    public override void ConfigureBackgroundScene(Control backgroundScene)
    {
        _voicePlayer = backgroundScene.GetNode<AudioStreamPlayer>("Voice");
        backgroundScene.GetNode<TextureButton>("Face").Pressed += () => PlayVoice("glue");
        backgroundScene.GetNode<TextureButton>("Chest").Pressed += () => PlayVoice("nonono");
        backgroundScene.GetNode<TextureButton>("LowerBody").Pressed += () => PlayVoice("nonono");

        backgroundScene.Ready += () =>
        {
            if (backgroundScene.GetParent().GetParent() is not NAncientEventLayout layout)
                return;

            if (layout.VfxContainer is { } vfxContainer)
                vfxContainer.MouseFilter = Control.MouseFilterEnum.Ignore;

            // Keep the centered dialogue and relic buttons clear of the portrait's click targets.
            var content = layout.GetNode<Control>("%ContentContainer");
            content.OffsetLeft -= 250f;
            content.OffsetRight -= 250f;
            content.MouseFilter = Control.MouseFilterEnum.Ignore;
            layout.GetNode<Control>("%Content").MouseFilter = Control.MouseFilterEnum.Ignore;
        };
    }

    internal void PlayGreeting()
    {
        var firstVisit = (SaveManager.Instance.Progress.GetStatsForAncient(Id)?.TotalVisits ?? 0) == 0;
        var useLadyGreeting = Owner?.Character is Silent or Necrobinder;
        var clip = (firstVisit, useLadyGreeting) switch
        {
            (true, false) => "itsmeflowery",
            (true, true) => "sorrytokeepaladyinwaiting",
            (false, false) => "smileagain",
            (false, true) => "imsorryonceagainikeptaladyinwaiting",
        };
        PlayVoice(clip);
    }

    public override IEnumerable<EventOption> AllPossibleOptions => RelicOptions();

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        var options = AllowedOptions(RelicOptions());
        while (options.Count > 3)
            options.RemoveAt(Rng.NextInt(options.Count));

        return options;
    }

    private IEnumerable<EventOption> RelicOptions() =>
    [
        VoicedRelicOption<ScarletRibbon>(),
        VoicedRelicOption<WindChime>(),
        VoicedRelicOption<LightBulb>(),
        VoicedRelicOption<GoldenScarf>(),
    ];

    private EventOption VoicedRelicOption<T>() where T : RelicModel
    {
        var relic = ModelDb.Relic<T>().ToMutable();
        if (Owner != null)
            relic.Owner = Owner;
        var option = EventOption.FromRelic(relic, this, async () =>
        {
            await RelicCmd.Obtain(relic, Owner!);
            Done();
        }, $"{Id.Entry}.pages.INITIAL.options.{relic.Id.Entry}");
        option.BeforeChosen += PlayRelicChoiceVoice;
        return option;
    }

    private Task PlayRelicChoiceVoice(EventOption _)
    {
        // Only the local player's event has a stage. Audio uses its own RNG.
        if (_voicePlayer != null && Owner?.RunState is { } runState)
            PlayVoice(ChooseRelicClip(runState.GameMode, runState.AscensionLevel));

        return Task.CompletedTask;
    }

    private static string ChooseRelicClip(GameMode gameMode, int ascensionLevel)
    {
        var goodbyeChance = StandardGoodbyeChance;
        if (gameMode == GameMode.Dread || ascensionLevel >= (int)AscensionLevel.DoubleBoss)
            goodbyeChance += HighDifficultyGoodbyeBonus;

        return Random.Shared.NextDouble() < goodbyeChance
            ? "goodbye"
            : OtherRelicClips[Random.Shared.Next(OtherRelicClips.Length)];
    }

    private void PlayVoice(string clip)
    {
        if (_voicePlayer is not { } player || !GodotObject.IsInstanceValid(player) || !player.IsInsideTree())
            return;

        var stream = GD.Load<AudioStream>($"{VoiceDirectory}f_{clip}.wav");
        if (stream == null)
            return;

        player.Stream = stream;
        player.VolumeLinear = DanmakuCombatSounds.GetEffectiveSfxVolume();
        player.Play();
    }
}
