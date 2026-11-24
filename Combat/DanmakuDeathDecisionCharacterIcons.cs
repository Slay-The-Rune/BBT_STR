using Godot;
using MegaCrit.Sts2.Core.Entities.Players;

namespace BBT_STR.Combat;

/// <summary>全员死亡投票 UI 使用的角色头像。</summary>
internal static class DanmakuDeathDecisionCharacterIcons
{
    private const string ModIconPathFormat = "res://BBT_STR/images/ui/character_icon_{0}.png";

    private const string VanillaIconPathFormat = "res://images/ui/top_panel/character_icon_{0}.png";

    internal static Texture2D? TryLoad(Player player)
    {
        var id = player.Character.Id.Entry.ToLowerInvariant();
        Texture2D? texture = null;
        foreach (var path in new[]
                 {
                     string.Format(ModIconPathFormat, id),
                     string.Format(VanillaIconPathFormat, id),
                 })
        {
            if (!ResourceLoader.Exists(path))
                continue;

            texture = GD.Load<Texture2D>(path);
            if (texture != null)
                break;
        }

        if (texture == null)
        {
            try
            {
                texture = player.Character.IconTexture;
            }
            catch
            {
                return null;
            }
        }

        return texture;
    }
}
