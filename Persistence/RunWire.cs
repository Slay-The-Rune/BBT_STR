using System.Buffers.Binary;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace BBT_STR.Persistence;

/// <summary>
/// A bounded, versioned block inside SerializableRun, before any fields of the
/// enclosing load/rejoin/replay message. No settings, profile IDs or JSON travel here.
/// </summary>
internal static class RunWire
{
    private static ReadOnlySpan<byte> Marker => "BBT_STR!"u8;
    private const byte Version = 1;
    private const int HeaderBytes = 10;
    private const int BodyBytes = 15;
    private const int PacketBytes = HeaderBytes + BodyBytes;

    // Protocol codes are explicit and independent of enum declaration order.
    private static readonly string[] Names = ["", "Blue", "Cyan", "Yellow", "Green", "Orange", "Purple"];

    private static byte Code(string value)
    {
        var index = Array.IndexOf(Names, value);
        if (index < 0)
            throw new InvalidDataException("Unknown SOUL equipment type");
        return (byte)index;
    }

    internal static void Write(PacketWriter writer, RunProgress data)
    {
        var bytes = new byte[PacketBytes];
        Marker.CopyTo(bytes);
        bytes[8] = Version;
        bytes[9] = BodyBytes;
        var moss = data.Moss;
        var gear = data.Equipment;
        bytes[10] = (byte)((moss.EggTreeUnlocked ? 1 : 0) | (moss.AwaitingChoice ? 2 : 0)
            | (moss.EggTreePianoBgmLocked ? 4 : 0) | (gear.SeekUsed ? 8 : 0) | (gear.ArchitectCgUnlocked ? 16 : 0));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(11), moss.EggTreeBgmRollIndex);
        bytes[15] = Code(gear.EliteKind);
        bytes[16] = Code(gear.RestKind);
        bytes[17] = Code(gear.ChestKind);
        if (gear.CollectedKinds.Count > 6)
            throw new InvalidDataException("Too many SOUL equipment types");
        bytes[18] = (byte)gear.CollectedKinds.Count;
        for (int i = 0; i < gear.CollectedKinds.Count; i++)
            bytes[19 + i] = Code(gear.CollectedKinds[i]);
        writer.WriteBytes(bytes, bytes.Length);
    }

    internal static RunProgress? Read(PacketReader reader)
    {
        // Older recordings do not have the extension. Peek without consuming the
        // following combat-state flag, player count or replay event count.
        var remaining = (long)reader.Buffer.Length * 8 - reader.BitPosition;
        if (remaining < Marker.Length * 8)
            return null;
        var start = reader.BitPosition / 8;
        var shift = reader.BitPosition % 8;
        for (var i = 0; i < Marker.Length; i++)
        {
            var value = reader.Buffer[start + i] >> shift;
            if (shift != 0)
                value |= reader.Buffer[start + i + 1] << (8 - shift);
            if ((byte)value != Marker[i])
                return null;
        }

        if (remaining < HeaderBytes * 8)
            throw new InvalidDataException("Truncated Slay the Rune header");
        reader.ReadULong();
        var version = reader.ReadByte();
        var length = reader.ReadByte();
        if (version != Version || length != BodyBytes || remaining < PacketBytes * 8)
            throw new InvalidDataException($"Unsupported or incomplete Slay the Rune snapshot v{version}");

        var body = new byte[BodyBytes];
        reader.ReadBytes(body, body.Length);
        var flags = body[0];
        var rolls = BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(1));
        var count = body[8];
        if ((flags & ~31) != 0 || rolls < 0 || count > 6)
            throw new InvalidDataException("Invalid Slay the Rune flags, music index or equipment count");
        var order = body.AsSpan(5, 3);
        var empty = order[0] == 0 && order[1] == 0 && order[2] == 0;
        if (!empty && (order[0] is < 1 or > 6 || order[1] is < 1 or > 6 || order[2] is < 1 or > 6
            || order[0] == order[1] || order[1] == order[2] || order[0] == order[2]))
            throw new InvalidDataException("Invalid SOUL equipment sequence");

        var progress = new RunProgress { HasEquipment = !empty || count > 0 };
        var moss = progress.Moss;
        var gear = progress.Equipment;
        moss.EggTreeUnlocked = (flags & 1) != 0;
        moss.AwaitingChoice = (flags & 2) != 0;
        moss.EggTreePianoBgmLocked = (flags & 4) != 0;
        moss.EggTreeBgmRollIndex = rolls;
        gear.SeekUsed = (flags & 8) != 0;
        gear.ArchitectCgUnlocked = (flags & 16) != 0;
        gear.EliteKind = Names[order[0]];
        gear.RestKind = Names[order[1]];
        gear.ChestKind = Names[order[2]];
        foreach (var code in body.AsSpan(9, count))
        {
            if (code is < 1 or > 6 || gear.CollectedKinds.Contains(Names[code]))
                throw new InvalidDataException("Invalid SOUL equipment list");
            gear.CollectedKinds.Add(Names[code]);
        }
        return progress;
    }
}
