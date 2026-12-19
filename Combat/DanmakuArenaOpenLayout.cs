namespace BBT_STR.Combat;

/// <summary>将阶段快照应用到场地，所有开框路径共用同一入口。</summary>
internal static class DanmakuArenaOpenLayout
{
    internal static void Apply(DanmakuArena arena, DanmakuArenaOpenConfig config)
    {
        arena.ResetLayoutOffset();
        arena.ClearFrameOverrides();
        arena.SetOrangeFrame(config.Layout == DanmakuArenaLayout.Orange);
        switch (config.Layout)
        {
            case DanmakuArenaLayout.Custom:
                arena.SetOuterSize(config.OuterSize, config.AllowThinHeight, config.AllowTight);
                if (config.ClampVerticalOffset)
                    arena.ApplyVerticalOffset(config.LayoutOffset.Y);
                else
                    arena.ApplyLayoutOffset(config.LayoutOffset);
                break;
            case DanmakuArenaLayout.Orange:
                arena.SetOuterSize(arena.ComputeOrangeSoulOuterSize());
                arena.ApplyOrangeSoulDownOffset();
                break;
            case DanmakuArenaLayout.BlueTest:
                arena.SetOuterSize(arena.ComputeBlueSoulTestOuterSize());
                break;
            case DanmakuArenaLayout.HunterKiller:
                arena.SetOuterSize(arena.ComputeHunterOuterSize());
                break;
            case DanmakuArenaLayout.Celeste:
                arena.SetOuterSize(arena.ComputeCelesteMapOuterSize());
                break;
            case DanmakuArenaLayout.VantomInk:
                DanmakuVantomInkArena.ApplyTo(arena, config.AlignCreature);
                break;
            default:
                arena.ResetOuterSize();
                break;
        }
    }
}
