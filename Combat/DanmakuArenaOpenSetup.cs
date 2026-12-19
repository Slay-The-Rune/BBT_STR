using BBT_STR.Combat.Patterns;

namespace BBT_STR.Combat;

/// <summary>把调试覆盖与招式请求合成为阶段快照，只在首个招式开框前执行一次。</summary>
internal static class DanmakuArenaOpenSetup
{
    internal static DanmakuArenaOpenConfig Capture(DanmakuArenaOpenConfig requested)
    {
        var config = requested;
        DanmakuSoulColor? activeColor = DanmakuSoulColorOverride.TryGetActive(out var color) ? color : null;
        if (DanmakuDebugOverride.TryPeekConsumed(out var id, out var difficulty))
        {
            config = id switch
            {
                DanmakuCeremonialBeastPlowPattern.PatternId when difficulty == 0 =>
                    DanmakuCeremonialBeastPlowPattern.OpeningConfig(),
                DanmakuCeremonialBeastPlowPattern.PatternId => Orange(),
                DanmakuCeremonialBeastCrushPattern.PatternId => DanmakuCeremonialBeastCrushPattern.OpeningConfig(),
                DanmakuCeremonialBeastCryPattern.PatternId when difficulty == 1 =>
                    DanmakuCeremonialBeastCryPattern.BellOpeningConfig(),
                DanmakuCeremonialBeastCryPattern.PatternId or DanmakuCeremonialBeastStompPattern.PatternId => Orange(),
                >= 65 and <= 69 or >= 81 and <= 92 => DanmakuKinTurn.PreviewOpening(id),
                DanmakuBlueSoulTestPattern.PatternId => new() { Layout = DanmakuArenaLayout.BlueTest },
                DanmakuExoskeletonScore.SkitterId or DanmakuExoskeletonScore.MandiblesId => requested with
                {
                    SoulColor = DanmakuSoulColor.Purple,
                    PurpleMode = difficulty == 0 ? DanmakuPurpleSoulMode.Rails : DanmakuPurpleSoulMode.Grid,
                },
                DanmakuMawlerClawPattern.PatternId or DanmakuMawlerRipPattern.PatternId
                    or DanmakuVineShamblerSwipePattern.PatternId =>
                    DanmakuArenaOpenConfig.Custom(DanmakuMawlerCorridor.ComputeOuterSize(), allowThinHeight: true),
                DanmakuVantomInkBlotPattern.PatternId => DanmakuVantomInkArena.OpeningConfig(),
                DanmakuVantomDismemberPattern.PatternId when difficulty == 1 =>
                    new() { Layout = DanmakuArenaLayout.VantomSpin },
                >= 114 and <= 116 => DanmakuArenaOpenConfig.Hunt with { HunterMove = id },
                _ when DanmakuCelesteMapPattern.IsMapPattern(id) => new()
                    { Layout = DanmakuArenaLayout.Celeste, SoulColor = DanmakuSoulColor.Blue, InstantCeleste = true },
                _ => requested with
                {
                    Layout = requested.Layout == DanmakuArenaLayout.VantomSpin
                        ? DanmakuArenaLayout.Default
                        : requested.Layout,
                    SoulColor = activeColor ?? requested.SoulColor
                }
            };
        }

        if (config.SoulColor == null && (activeColor ?? requested.SoulColor) is { } inheritedColor)
            config = config with { SoulColor = inheritedColor };
        if (config.SoulColor == DanmakuSoulColor.Orange && config.OrangeMode == DanmakuOrangeMode.Scroll)
            config = config with { Layout = DanmakuArenaLayout.Orange };
        return config;
    }

    internal static DanmakuArenaOpenConfig Orange() => new()
        { Layout = DanmakuArenaLayout.Orange, SoulColor = DanmakuSoulColor.Orange };

    internal static void Activate(DanmakuArenaOpenConfig config)
    {
        DanmakuOrangeSoulGameplay.Reset();
        if (config.SoulColor is { } color)
            DanmakuSoulColorOverride.Activate(color);
        if (config.SoulColor == DanmakuSoulColor.Purple && config.PurpleMode is { } purpleMode)
            DanmakuPurpleSoulGameplay.SetMode(purpleMode);
        DanmakuCelesteMapPattern.InstantSpawn = config.InstantCeleste;
        if (config.OrangeMode == DanmakuOrangeMode.FreeFlight)
            DanmakuOrangeSoulGameplay.BeginFreeFlight(config.OrangeParameter);
        else if (config.OrangeMode == DanmakuOrangeMode.Dive)
            DanmakuOrangeSoulGameplay.BeginDive(config.OrangeParameter);
    }
}
