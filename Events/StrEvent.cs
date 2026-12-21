using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;

namespace BBT_STR.Events;

public abstract class StrEvent : EventModel
{
    internal abstract string Art { get; }
    internal virtual IEnumerable<string> Layers => [];
    internal virtual Node2D? CreateIllustration() => null;

    // Native option helpers derive the key from the CLR name rather than the saved entry.
    protected string StrOption(string page, string choice) => $"{Id.Entry}.pages.{page}.options.{choice}";
    protected LocString PageDescription(string page) => L10NLookup($"{Id.Entry}.pages.{page}.description");

    public override IEnumerable<string> GetAssetPaths(IRunState runState) =>
        TestMode.IsOn ? [] : base.GetAssetPaths(runState)
            .Where(path => !path.Contains(Id.Entry, StringComparison.OrdinalIgnoreCase))
            .Append(Art).Concat(Layers).Distinct();
}
