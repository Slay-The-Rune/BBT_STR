using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Cards.Danmaku;

// Retain the MODEL_CAPABILITY category and its existing serialization slot.
// The effect itself lives on ActAccumulateEnergyCard and has no hook here.
internal abstract class ModelCapability : AbstractModel
{
    public override bool ShouldReceiveCombatHooks => false;
}

internal sealed class ReturnToHandPlayResultCapability : ModelCapability;
