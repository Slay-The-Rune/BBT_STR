using BBT_STR.Events;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Nodes.HoverTips;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(NHoverTipSet), nameof(NHoverTipSet.CreateAndShow),
    typeof(Control), typeof(IEnumerable<IHoverTip>), typeof(HoverTipAlignment))]
internal static class FloweryHoverTipPatch
{
    private const float ScreenMargin = 12f;

    private static void Prefix(Control owner, ref HoverTipAlignment alignment)
    {
        if (alignment == HoverTipAlignment.Left
            && owner is NEventOptionButton { Event: Flowery }
            && owner.GlobalPosition.X < NHoverTipSet.hoverTipWidth + ScreenMargin)
        {
            alignment = HoverTipAlignment.Right;
        }
    }
}
