using BBT_STR.Achievements;
using BBT_STR.Combat;
using BBT_STR.Equipments;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Saves;

namespace BBT_STR.Persistence;

internal static class StrData
{
    private static readonly Lazy<StrFiles> Files = new(() => new StrFiles());
    private static StrJsonFile<DanmakuTutorialPersistenceDto>? _tutorial;
    private static int? _profile;

    internal static StrJsonFile<DanmakuSettingsDto> Controls { get; } =
        FileFor<DanmakuSettingsDto>("danmaku_settings.json", dto => dto.Validate());

    internal static StrJsonFile<StrAchievementStateDto> Achievements { get; } =
        FileFor<StrAchievementStateDto>("str_achievements.json", dto =>
        {
            if (dto.Version > 1)
                throw new InvalidDataException("Newer achievement data");
            dto.UnlockedUnix ??= [];
        });

    internal static StrJsonFile<SoulEquipmentDebugDto> EquipmentDebug { get; } =
        FileFor<SoulEquipmentDebugDto>("soul_equipment_debug.json");

    internal static StrJsonFile<DanmakuTutorialPersistenceDto> Tutorial
    {
        get
        {
            int id = SaveManager.Instance.CurrentProfileId;
            if (_tutorial == null || _profile != id)
            {
                _tutorial = FileFor<DanmakuTutorialPersistenceDto>(
                    $"{UserDataPathProvider.GetProfileDir(id)}/danmaku_tutorial", dto =>
                    {
                        if (dto.Version > 3)
                            throw new InvalidDataException("Newer tutorial data");
                    });
                _profile = id;
            }
            return _tutorial;
        }
    }

    private static StrJsonFile<T> FileFor<T>(string name, Action<T>? validate = null) where T : class, new() =>
        new(Files.Value, name, message => MainFile.Logger.Warn("Slay the Rune: " + message), validate);
}

/// <summary>Use the game’s account-scoped storage. Older hosts only expose the save I/O API.</summary>
internal sealed class StrFiles : IStrFiles
{
    private readonly GodotFileIo _account = new(UserDataPathProvider.GetAccountScopedBasePath("mod_data"));
    private const string Legacy = MainFile.ModId + "/";
    private const string EarlierHost = Legacy + "standalone/";
    private readonly Func<string, string?>? _read;
    private readonly Func<string, bool>? _exists;
    private readonly Func<string, string, bool>? _write;

    internal StrFiles()
    {
        // Avoid a hard type reference on the 0.114 compatibility baseline.
        var type = typeof(ModManager).Assembly.GetType("MegaCrit.Sts2.Core.Modding.ModStorage");
        if (type == null)
            return;
        var storage = type.GetMethod("For", [typeof(string)])!.Invoke(null, [MainFile.ModId]);
        _read = type.GetMethod("ReadText", [typeof(string)])!.CreateDelegate<Func<string, string?>>(storage);
        _exists = type.GetMethod("Exists", [typeof(string)])!.CreateDelegate<Func<string, bool>>(storage);
        _write = type.GetMethod("WriteText", [typeof(string), typeof(string)])!
            .CreateDelegate<Func<string, string, bool>>(storage);
    }

    public string? Read(string name, bool legacy)
    {
        if (legacy)
            return ReadOld(EarlierHost + name) ?? ReadOld(Legacy + name);
        if (_read == null)
            return ReadOld(EarlierHost + name);
        return !_exists!(name) ? null : _read(name) ?? throw new IOException($"Could not read {name}");
    }

    private string? ReadOld(string path) => !_account.FileExists(path) ? null :
        _account.ReadFile(path) ?? throw new IOException($"Could not read {path}");

    public void Write(string name, string text)
    {
        if (_write == null)
            _account.WriteFile(EarlierHost + name, text);
        else if (!_write(name, text))
            throw new IOException($"Could not save {name}");
    }
}
