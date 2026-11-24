using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Data;

namespace BBT_STR.Achievements;

/// <summary>成就解锁 / 进度 / 持久化。绑定 Steam 账号（Global + 云同步），不跟单局存档走。</summary>
internal static class StrAchievementService
{
    internal const string DataKey = "str_achievements";

    internal const string FileName = "str_achievements.json";

    internal static event Action? Changed;

    internal static void Register()
    {
        StrAchievementRuntime.Ensure();
        StrAchievementTracker.Register();
        StrAchievementSounds.Register();
        MigratePersistedKeys();
    }

    internal static StrAchievementStateDto State
    {
        get
        {
            try
            {
                var dto = ModDataStore.For(MainFile.ModId).Get<StrAchievementStateDto>(DataKey);
                dto.UnlockedUnix ??= new Dictionary<string, long>();
                return dto;
            }
            catch (Exception ex)
            {
                MainFile.Logger.Warn($"BBT_STR achievements: read failed: {ex.Message}");
                return new StrAchievementStateDto();
            }
        }
    }

    internal static bool IsUnlocked(StrAchievementId id) =>
        State.UnlockedUnix.ContainsKey(Key(id));

    internal static int TotalCount => StrAchievementCatalog.All.Length;

    internal static int UnlockedCount
    {
        get
        {
            var n = 0;
            foreach (var def in StrAchievementCatalog.All)
            {
                if (IsUnlocked(def.Id))
                    n++;
            }

            return n;
        }
    }

    internal static DateTimeOffset? UnlockTimeUtc(StrAchievementId id)
    {
        if (!State.UnlockedUnix.TryGetValue(Key(id), out var unix))
            return null;

        return DateTimeOffset.FromUnixTimeSeconds(unix);
    }

    internal static int GetProgress(StrAchievementId id)
    {
        var dto = State;
        return id switch
        {
            StrAchievementId.WithYourPowersCombined => BitCount(dto.UsedSoulColorsMask),
            StrAchievementId.TensionMax => Math.Clamp(dto.MaxTpPercent, 0, 100),
            StrAchievementId.ATrueTactician => Math.Clamp(dto.MaxIFrameMs, 0, StrAchievementCatalog.TacticianTargetMs),
            _ => IsUnlocked(id) ? 1 : 0,
        };
    }

    internal static bool Unlock(StrAchievementId id, bool showToast = true, bool ignoreGameModeLock = false)
    {
        if (!StrAchievementCatalog.TryGet(id, out var def))
            return false;

        if (!ignoreGameModeLock && IsGameModeLocked())
            return false;

        if (IsUnlocked(id))
            return false;

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Modify(dto => dto.UnlockedUnix[Key(id)] = now);
        Changed?.Invoke();

        if (showToast)
            StrAchievementToastHost.Enqueue(def);

        MainFile.Logger.Info($"BBT_STR achievement unlocked: {id}");
        return true;
    }

    internal static bool Revoke(StrAchievementId id)
    {
        var changed = false;
        Modify(dto =>
        {
            changed = dto.UnlockedUnix.Remove(Key(id));
            switch (id)
            {
                case StrAchievementId.WithYourPowersCombined:
                    dto.UsedSoulColorsMask = 0;
                    break;
                case StrAchievementId.TensionMax:
                    dto.MaxTpPercent = 0;
                    break;
                case StrAchievementId.ATrueTactician:
                    dto.MaxIFrameMs = 0;
                    break;
            }
        });

        if (changed)
            Changed?.Invoke();

        return changed;
    }

    internal static void RevokeAll()
    {
        Modify(dto =>
        {
            dto.UnlockedUnix.Clear();
            dto.UsedSoulColorsMask = 0;
            dto.MaxTpPercent = 0;
            dto.MaxIFrameMs = 0;
        });
        Changed?.Invoke();
    }

    internal static void UnlockAll(bool showToast = true)
    {
        foreach (var def in StrAchievementCatalog.All)
            Unlock(def.Id, showToast, ignoreGameModeLock: true);
    }

    internal static void MarkSoulColor(int colorIndex)
    {
        if (colorIndex < 0)
            return;

        var bit = 1 << colorIndex;
        var dto = State;
        if ((dto.UsedSoulColorsMask & bit) != 0)
        {
            if (BitCount(dto.UsedSoulColorsMask) >= StrAchievementCatalog.SoulColorCount)
                Unlock(StrAchievementId.WithYourPowersCombined);
            return;
        }

        var shouldUnlock = false;
        Modify(s =>
        {
            s.UsedSoulColorsMask |= bit;
            shouldUnlock = BitCount(s.UsedSoulColorsMask) >= StrAchievementCatalog.SoulColorCount;
        });
        Changed?.Invoke();
        if (shouldUnlock)
            Unlock(StrAchievementId.WithYourPowersCombined);
    }

    internal static void NoteTpPercent(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        if (percent <= State.MaxTpPercent)
            return;

        var shouldUnlock = false;
        Modify(dto =>
        {
            if (percent <= dto.MaxTpPercent)
                return;

            dto.MaxTpPercent = percent;
            shouldUnlock = dto.MaxTpPercent >= 100;
        });
        Changed?.Invoke();
        if (shouldUnlock)
            Unlock(StrAchievementId.TensionMax);
    }

    internal static void NoteIFrameMs(int milliseconds)
    {
        if (milliseconds <= 0 || milliseconds <= State.MaxIFrameMs)
            return;

        var shouldUnlock = false;
        Modify(dto =>
        {
            if (milliseconds <= dto.MaxIFrameMs)
                return;

            dto.MaxIFrameMs = milliseconds;
            shouldUnlock = dto.MaxIFrameMs >= StrAchievementCatalog.TacticianTargetMs;
        });
        Changed?.Invoke();
        if (shouldUnlock)
            Unlock(StrAchievementId.ATrueTactician);
    }

    /// <summary>隐藏成就 Don't Forget：找到 ??? 时调用。</summary>
    internal static void NotifySecretFound() => Unlock(StrAchievementId.DontForget);

    internal static void SaveRunTracking(Action<StrAchievementStateDto> mutate) => Modify(mutate);

    internal static void Modify(Action<StrAchievementStateDto> mutate)
    {
        try
        {
            var store = ModDataStore.For(MainFile.ModId);
            store.Modify<StrAchievementStateDto>(DataKey, mutate);
            store.Save(DataKey);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"BBT_STR achievements: save failed: {ex.Message}");
        }
    }

    internal static bool IsGameModeLocked()
    {
        try
        {
            var run = RunManager.Instance?.DebugOnlyGetState();
            return run != null && GameModeHelper.AreAchievementsAndEpochsLockedForRun(run);
        }
        catch
        {
            return false;
        }
    }

    internal static string Key(StrAchievementId id) => id.ToString();

    private static readonly (string Old, string New)[] UnlockedKeyRenames =
    [
        ("WithYourPowerCombined", "WithYourPowersCombined"),
        ("Undyning", "Undying"),
    ];

    private static void MigratePersistedKeys()
    {
        Modify(dto =>
        {
            foreach (var (oldKey, newKey) in UnlockedKeyRenames)
            {
                if (!dto.UnlockedUnix.Remove(oldKey, out var unix))
                    continue;

                if (!dto.UnlockedUnix.ContainsKey(newKey))
                    dto.UnlockedUnix[newKey] = unix;
            }
        });
    }

    private static int BitCount(int value)
    {
        var n = 0;
        while (value != 0)
        {
            n += value & 1;
            value >>= 1;
        }

        return n;
    }
}
