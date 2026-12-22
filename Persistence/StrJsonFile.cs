using System.Text.Json;

namespace BBT_STR.Persistence;

internal interface IStrFiles
{
    // Only an absent file returns null. Read errors must not lead to a default overwrite.
    string? Read(string name, bool legacy);
    void Write(string name, string text);
}

/// <summary>One account- or profile-relative document. Legacy sources are read-only.</summary>
internal sealed class StrJsonFile<T>(IStrFiles files, string name, Action<string> warn, Action<T>? validate = null)
    where T : class, new()
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private T? _current;
    private string? _lastGood;
    private bool _blocked;

    internal T Value => _current ??= Load();
    internal T Copy() => Decode(JsonSerializer.Serialize(Value, Options));

    private T Decode(string json)
    {
        var value = JsonSerializer.Deserialize<T>(json, Options) ?? throw new JsonException("Empty document");
        validate?.Invoke(value);
        return value;
    }

    private T Load()
    {
        foreach (var legacy in new[] { false, true })
        {
            foreach (var path in new[] { name, name + ".backup" })
            {
                try
                {
                    if (files.Read(path, legacy) is not { } json)
                        continue;
                    var value = Decode(json);
                    _lastGood = json;
                    if (legacy || path != name)
                    {
                        try
                        {
                            files.Write(name, json);
                        }
                        catch (Exception ex)
                        {
                            warn($"Cannot copy {name} to mod storage: {ex.Message}");
                        }
                    }
                    _blocked = false;
                    return value;
                }
                catch (InvalidDataException ex)
                {
                    // A future version is valid data, never replace it with an older backup.
                    _blocked = true;
                    warn($"Cannot use {path}: {ex.Message}");
                    return new T();
                }
                catch (Exception ex)
                {
                    _blocked = true;
                    warn($"Cannot read {path}: {ex.Message}");
                }
            }
            // A damaged native save must never be replaced by an older legacy file.
            if (_blocked)
                break;
        }
        return new T();
    }

    internal void Save(T next)
    {
        _ = Value;
        if (_blocked)
            throw new IOException($"Preserving unreadable {name} and its backup");
        validate?.Invoke(next);
        var json = JsonSerializer.Serialize(next, Options);
        if (json != _lastGood)
        {
            if (_lastGood != null)
                files.Write(name + ".backup", _lastGood);
            files.Write(name, json);
            _lastGood = json;
        }
        _current = next;
    }

    internal void Change(Action<T> mutate)
    {
        var next = Copy();
        mutate(next);
        Save(next);
    }
}
