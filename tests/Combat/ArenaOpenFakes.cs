using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;

// 开框测试使用生产配置、选择器、布局应用与阶段协调器；节点和具体招式的几何计算使用替身。
namespace BBT_STR.Combat
{
    internal static class DanmakuVantomInkArena
    {
        internal static DanmakuArenaOpenConfig OpeningConfig() => new() { Layout = DanmakuArenaLayout.VantomInk };
        internal static void ApplyTo(DanmakuArena arena, Creature? creature)
        {
            arena.SetOuterSize(new(504, 504));
            arena.ApplyLayoutOffset(new(0, 64));
        }
    }
}
namespace BBT_STR.Combat.Patterns
{
    internal static class DanmakuCeremonialBeastCrushPattern
    {
        internal const int PatternId = 64;
        internal static DanmakuArenaOpenConfig OpeningConfig() =>
            DanmakuArenaOpenConfig.Custom(new(864, 576), layoutOffset: new(0, 32)) with
            { SoulColor = DanmakuSoulColor.Orange, OrangeMode = DanmakuOrangeMode.Dive, OrangeParameter = 60 };
    }
    internal static partial class DanmakuCeremonialBeastCryPattern
    {
        internal static DanmakuArenaOpenConfig BellOpeningConfig() =>
            DanmakuArenaOpenConfig.Custom(new(864, 576), layoutOffset: new(0, 64)) with
            { SoulColor = DanmakuSoulColor.Orange, OrangeMode = DanmakuOrangeMode.FreeFlight, OrangeParameter = -16 };
    }
    internal static class DanmakuCeremonialBeastStompPattern { internal const int PatternId = 63; }
    internal static class DanmakuBlueSoulTestPattern { internal const int PatternId = 999; }
    internal static class SeapunkScore { internal const int Kick = 93, Spin = 94; }
    internal static class SeapunkPattern
    {
        internal static DanmakuArenaOpenConfig Opening() => new() { SoulColor = DanmakuSoulColor.Cyan };
    }
    internal static class DanmakuVineShamblerSwipePattern { internal const int PatternId = 48; }
    internal static class DanmakuVantomInkBlotPattern { internal const int PatternId = 58; }
    internal static class DanmakuVantomDismemberPattern { internal const int PatternId = 60; }
    internal static class DanmakuCelesteMapPattern
    {
        internal static bool InstantSpawn;
        internal static bool IsMapPattern(int id) => id is 56 or 998;
    }
}
