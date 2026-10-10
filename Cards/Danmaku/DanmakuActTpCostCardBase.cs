using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Context;

namespace BBT_STR.Cards.Danmaku;

/// <summary>鎵撳嚭鏃舵秷鑰?TP 鐨?ACT 琛嶇敓鐗屻€?/summary>
public abstract class DanmakuActTpCostCardBase : DanmakuActCardBase
{
    protected abstract float TpCostPercent { get; }

    protected override bool IsPlayable
    {
        get
        {
            if (!base.IsPlayable || !DanmakuTpCardSupport.IsTpBarActive)
                return false;

            if (DanmakuTpCardSupport.IsMultiplayerCombat && Owner != null && !LocalContext.IsMe(Owner))
                return true;

            return DanmakuTpCardSupport.HasEnoughTp(TpCostPercent, Owner);
        }
    }

    protected void SpendTpCost() => DanmakuTpCardSupport.SpendTpPercent(TpCostPercent, Owner);
}
