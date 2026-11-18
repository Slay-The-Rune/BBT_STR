using BBT_STR.Equipments;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;

namespace MegaCrit.Sts2.Core.Runs
{
    public sealed class RunState
    {
        public bool Used { get; set; }
        public bool Recorded { get; set; }
    }
}

namespace MegaCrit.Sts2.Core.Entities.Players
{
    public sealed class Player
    {
        public object RunState { get; set; } = null!;
        public List<SoulEquipmentRelic> Relics { get; } = [];
    }
}

namespace MegaCrit.Sts2.Core.Localization
{
    public sealed record LocString(string Table, string Key);
}

namespace MegaCrit.Sts2.Core.Commands
{
    public static class RelicCmd
    {
        public static Func<SoulEquipmentRelic, Player, Task> Grant { get; set; } = null!;
        public static Task Obtain(SoulEquipmentRelic relic, Player player) => Grant(relic, player);
    }
}

namespace STS2RitsuLib.Scaffolding.Content
{
    public sealed record RestSiteOptionAssetProfile(string Path);
    public abstract class ModRestSiteOptionTemplate(Player owner)
    {
        protected Player Owner { get; } = owner;
        public abstract string OptionId { get; }
        public abstract LocString CustomTitle { get; }
        public abstract LocString Description { get; }
        public abstract string? CustomIconPath { get; }
        public abstract RestSiteOptionAssetProfile AssetProfile { get; }
        public abstract Task<bool> OnSelect();
    }
}

namespace BBT_STR.Equipments
{
    using MegaCrit.Sts2.Core.Runs;

    public enum SoulEquipmentKind { Blue, Green }
    public static class SoulEquipmentKinds
    {
        public static string ImagePath(SoulEquipmentKind kind) => kind.ToString();
    }
    public sealed record SoulEquipmentRelic(SoulEquipmentKind Kind)
    {
        public Player? Owner { get; set; }
    }
    public static class SoulEquipmentRunState
    {
        public static bool Enabled { get; set; } = true;
        public static bool ShouldOfferRest(RunState state) => Enabled && !state.Used;
        public static bool TryGetRestKind(RunState state, out SoulEquipmentKind kind)
        {
            kind = SoulEquipmentKind.Green;
            return true;
        }
        public static bool PlayerHas(Player owner, SoulEquipmentKind kind) =>
            owner.Relics.Any(relic => relic.Kind == kind);
        public static object MutableRelic(SoulEquipmentKind kind) => new SoulEquipmentRelic(kind);
        public static void OnObtained(SoulEquipmentRelic relic) =>
            ((RunState)relic.Owner!.RunState).Recorded = true;
        public static void MarkSeekUsed(RunState state) => state.Used = true;
    }
}

namespace BBT_STR
{
    public static class MainFile
    {
        public static Log Logger { get; } = new();
        public sealed class Log { public void Error(string message) { } }
    }
}
