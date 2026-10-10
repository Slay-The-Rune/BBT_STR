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
        string? loadedFrom = null;

        foreach (var (path, source) in new (string Path, string Source)[]
                 {
                     (string.Format(ModIconPathFormat, id), "mod"),
                     (string.Format(VanillaIconPathFormat, id), "vanilla"),
                 })
        {
            if (!ResourceLoader.Exists(path))
                continue;

            texture = GD.Load<Texture2D>(path);
            if (texture != null)
            {
                loadedFrom = source;
                break;
            }
        }

        if (texture == null)
        {
            try
            {
                texture = player.Character.IconTexture;
                loadedFrom = "character";
            }
            catch
            {
                loadedFrom = "failed";
            }
        }

        #region agent log
        DanmakuSyncDebugLog.Write(
            "DanmakuDeathDecisionCharacterIcons.cs:TryLoad",
            "character icon load",
            new
            {
                charId = id,
                playerNetId = player.NetId,
                modExists = ResourceLoader.Exists(string.Format(ModIconPathFormat, id)),
                vanillaExists = ResourceLoader.Exists(string.Format(VanillaIconPathFormat, id)),
                loadedFrom,
                hasTexture = texture != null,
            },
            "J");
        #endregion

        return texture;
    }
}
