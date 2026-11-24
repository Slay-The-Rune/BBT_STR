using BBT_STR.Combat;
using BBT_STR.Powers;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.SetCurrentHp))]
internal static class FreezeSetCurrentHpPatch
{
    private static void Postfix(Creature creature, ref Task __result)
    {
        if (creature.HasPower<FreezePower>())
            __result = CheckAfterHpSet(__result, creature);
    }

    // SetCurrentHp performs its own death check at the end of the original command.
    private static async Task CheckAfterHpSet(Task original, Creature creature)
    {
        await original;
        await FreezePower.TryExecute(creature);
    }
}

[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.SetMaxHp))]
internal static class FreezeSetMaxHpPatch
{
    private static void Postfix(Creature creature, ref Task<decimal> __result)
    {
        if (creature.HasPower<FreezePower>())
            __result = CheckAfterMaxHpSet(__result, creature);
    }

    private static async Task<decimal> CheckAfterMaxHpSet(Task<decimal> original, Creature creature)
    {
        var change = await original;
        await FreezePower.TryExecute(creature);
        return change;
    }
}

[HarmonyPatch(typeof(NCreature), nameof(NCreature.StartDeathAnim))]
internal static class FreezeDeathAnimationPatch
{
    private static void Prefix(NCreature __instance, bool shouldRemove)
    {
        if (!FreezePower.IsExecuting(__instance.Entity))
            return;

        var presentation = IceShockVfx.TryStart(__instance, shouldRemove);
        if (presentation is null)
            return;

        FreezePower.AttachPresentation(__instance.Entity, presentation);
        if (shouldRemove)
        {
            // A pending animation keeps the original interaction cleanup and takes the place of the normal death VFX.
            __instance.DeathAnimationTask = presentation;
            __instance.AnimateOutStateDisplay();
        }
    }
}

[HarmonyPatch(typeof(NHealthBar), nameof(NHealthBar.RefreshValues))]
internal static class FreezeHealthBarPatch
{
    private const string FillNodeName = "BBTFreezeForeground";
    private static Shader? _fillShader;

    private static void Postfix(NHealthBar __instance, Creature ____creature)
    {
        if (____creature == null || __instance.GetNodeOrNull<Control>("%Mask") is not { } mask)
            return;

        var fill = mask.GetNodeOrNull<ColorRect>(FillNodeName);
        if (fill == null)
        {
            if (____creature.GetPowerAmount<FreezePower>() <= 0)
                return;

            _fillShader ??= new Shader
            {
                Code = """
                    shader_type canvas_item;
                    void fragment() {
                        vec3 snow = vec3(0.957, 0.988, 1.0);
                        vec3 cyan = vec3(0.337, 0.804, 0.894);
                        vec3 deep = vec3(0.137, 0.553, 0.655);
                        COLOR.rgb = mix(mix(snow, cyan, smoothstep(0.18, 0.46, UV.y)),
                            deep, smoothstep(0.70, 1.0, UV.y));
                    }
                    """
            };
            fill = new ColorRect
            {
                Name = FillNodeName,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Material = new ShaderMaterial { Shader = _fillShader }
            };
            mask.AddChild(fill);
            mask.Resized += () => Update(fill, mask, ____creature);
        }

        Update(fill, mask, ____creature);
    }

    private static void Update(ColorRect fill, Control mask, Creature creature)
    {
        int amount = creature.GetPowerAmount<FreezePower>();
        int hp = creature.CurrentHp;
        int maxHp = creature.MaxHp;
        fill.Visible = hp > 0 && maxHp > 0 && amount > 0 && !creature.HpDisplay.IsInfinite();
        if (!fill.Visible)
            return;

        float width = mask.Size.X;
        // Match the current-HP edge even when poison has shortened the native HpForeground.
        float right = Math.Min(width, Math.Max(12f, width * hp / maxHp));
        float length = right * Math.Min(amount, hp) / hp;
        fill.Position = new Vector2(right - length, 0f);
        fill.Size = new Vector2(length, mask.Size.Y);
    }
}
