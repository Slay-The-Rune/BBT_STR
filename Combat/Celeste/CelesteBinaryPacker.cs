using System.Text;

namespace BBT_STR.Combat.Celeste;

/// <summary>蔚蓝 / Lönn <c>.bin</c>（BinaryPacker，含 lookup 与 RLE 字符串）。</summary>
internal static class CelesteBinaryPacker
{
    internal sealed class Element
    {
        internal string Name = "";

        internal readonly Dictionary<string, object> Attributes = new(StringComparer.Ordinal);

        internal readonly List<Element> Children = [];

        internal IEnumerable<Element> ChildrenNamed(string name)
        {
            foreach (var child in Children)
            {
                if (child.Name == name)
                    yield return child;
            }
        }

        internal Element? Child(string name)
        {
            foreach (var child in Children)
            {
                if (child.Name == name)
                    return child;
            }

            return null;
        }

        internal string AttrString(string key, string fallback = "")
        {
            if (!Attributes.TryGetValue(key, out var value) || value == null)
                return fallback;

            return value as string ?? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? fallback;
        }

        internal bool AttrBool(string key, bool fallback = false)
        {
            if (!Attributes.TryGetValue(key, out var value) || value == null)
                return fallback;

            return value switch
            {
                bool b => b,
                byte n => n != 0,
                string s => s is "true" or "True" or "1",
                IConvertible c => Convert.ToInt32(c, System.Globalization.CultureInfo.InvariantCulture) != 0,
                _ => fallback,
            };
        }

        internal int AttrInt(string key, int fallback = 0)
        {
            if (!Attributes.TryGetValue(key, out var value) || value == null)
                return fallback;

            try
            {
                return value switch
                {
                    int i => i,
                    short s => s,
                    byte b => b,
                    float f => (int)MathF.Round(f),
                    string text when int.TryParse(text, out var parsed) => parsed,
                    IConvertible c => Convert.ToInt32(c, System.Globalization.CultureInfo.InvariantCulture),
                    _ => fallback,
                };
            }
            catch
            {
                return fallback;
            }
        }

        internal float AttrFloat(string key, float fallback = 0f)
        {
            if (!Attributes.TryGetValue(key, out var value) || value == null)
                return fallback;

            try
            {
                return value switch
                {
                    float f => f,
                    int i => i,
                    short s => s,
                    byte b => b,
                    string text when float.TryParse(
                        text,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out var parsed) => parsed,
                    IConvertible c => Convert.ToSingle(c, System.Globalization.CultureInfo.InvariantCulture),
                    _ => fallback,
                };
            }
            catch
            {
                return fallback;
            }
        }
    }

    internal static Element Read(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        var header = reader.ReadString();
        if (header != "CELESTE MAP")
            throw new InvalidDataException($"Not a Celeste map (header '{header}').");

        reader.ReadString();
        var lookupCount = reader.ReadInt16();
        if (lookupCount < 0)
            throw new InvalidDataException("Invalid BinaryPacker lookup count.");

        var lookup = new string[lookupCount];
        for (var i = 0; i < lookupCount; i++)
            lookup[i] = reader.ReadString();

        return ReadElement(reader, lookup);
    }

    private static Element ReadElement(BinaryReader reader, string[] lookup)
    {
        var element = new Element { Name = ReadLookup(reader, lookup) };
        var attrCount = reader.ReadByte();
        for (var i = 0; i < attrCount; i++)
        {
            var key = ReadLookup(reader, lookup);
            var type = reader.ReadByte();
            element.Attributes[key] = type switch
            {
                0 => reader.ReadBoolean(),
                1 => (int)reader.ReadByte(),
                2 => (int)reader.ReadInt16(),
                3 => reader.ReadInt32(),
                4 => reader.ReadSingle(),
                5 => ReadLookup(reader, lookup),
                6 => reader.ReadString(),
                7 => ReadRleString(reader),
                _ => throw new InvalidDataException($"Unknown BinaryPacker attr type {type}."),
            };
        }

        var childCount = reader.ReadInt16();
        for (var i = 0; i < childCount; i++)
            element.Children.Add(ReadElement(reader, lookup));

        return element;
    }

    private static string ReadLookup(BinaryReader reader, string[] lookup)
    {
        var index = reader.ReadUInt16();
        if (index >= lookup.Length)
            throw new InvalidDataException($"BinaryPacker lookup index {index} out of range.");

        return lookup[index];
    }

    private static string ReadRleString(BinaryReader reader)
    {
        var byteCount = reader.ReadInt16();
        if (byteCount <= 0)
            return "";

        var builder = new StringBuilder();
        var remaining = byteCount;
        while (remaining >= 2)
        {
            var run = reader.ReadByte();
            var ch = (char)reader.ReadByte();
            builder.Append(ch, run);
            remaining -= 2;
        }

        if (remaining == 1)
            reader.ReadByte();

        return builder.ToString();
    }
}
