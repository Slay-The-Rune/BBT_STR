using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Relics;

/// <summary>All three native icon sizes use the original mod texture.</summary>
public abstract class StrRelic : RelicModel
{
    protected abstract string Art { get; }
    public sealed override string PackedIconPath => Art;
    protected sealed override string PackedIconOutlinePath => Art;
    protected sealed override string BigIconPath => Art;
}
