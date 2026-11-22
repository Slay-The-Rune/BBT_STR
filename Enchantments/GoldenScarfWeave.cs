using BBT_STR.Relics;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Enchantments;

/// <summary>
/// 保存未升级的新基础值。读档时先写回基础值，再重放升级，因此升级仍叠在改写后的数值上。
/// </summary>
[RegisterEnchantment]
public sealed class GoldenScarfWeave : ModEnchantmentTemplate
{
    private const string IconTexture = "res://BBT_STR/images/relics/golden_scarf.png";
    private string _payload = "";

    public override EnchantmentAssetProfile AssetProfile => new(IconTexture);

    [SavedProperty]
    public string Payload
    {
        get => _payload;
        set
        {
            AssertMutable();
            _payload = value ?? "";
        }
    }

    public static bool CanRewrite(CardModel card) =>
        ModelDb.Enchantment<GoldenScarfWeave>().CanEnchant(card);

    protected override void OnEnchant()
    {
        if (!GoldenScarfMath.TryRead(Payload, out var values, out var energyCost))
            return;

        foreach (var (name, value) in values)
        {
            foreach (var pair in Card.DynamicVars)
            {
                if (pair.Key != name)
                    continue;
                pair.Value.BaseValue = value;
                break;
            }
        }

        if (energyCost is int cost && !Card.EnergyCost.CostsX)
            Card.EnergyCost.SetCustomBaseCost(cost);
    }
}
