using System.Reflection;
using BBT_STR.Equipments;
using BBT_STR.Events;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

internal static class RunWireScenarios
{
    internal static void Run(Assembly mod)
    {
        const BindingFlags member = BindingFlags.NonPublic | BindingFlags.Instance;
        var type = mod.GetType("BBT_STR.Persistence.RunProgress", throwOnError: true)!;
        var wire = mod.GetType("BBT_STR.Persistence.RunWire", throwOnError: true)!;
        var write = wire.GetMethod("Write", BindingFlags.Static | BindingFlags.NonPublic)!;
        var read = wire.GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic)!;
        MossRoomRunDataDto Moss(object o) => (MossRoomRunDataDto)type.GetProperty("Moss", member)!.GetValue(o)!;
        SoulEquipmentRunDataDto Gear(object o) => (SoulEquipmentRunDataDto)type.GetProperty("Equipment", member)!.GetValue(o)!;

        var source = Activator.CreateInstance(type, nonPublic: true)!;
        var moss = Moss(source);
        var gear = Gear(source);
        gear.EliteKind = "Purple";
        gear.RestKind = "Blue";
        gear.ChestKind = "Cyan";
        string[] colors = ["Orange", "Blue", "Green", "Purple", "Yellow", "Cyan"];
        var writer = new PacketWriter();
        var reader = new PacketReader();
        for (int offset = 0; offset < 8; offset++)
        {
            // An old save has no extension. Leave the next value entirely unread.
            writer.Reset();
            if (offset != 0) writer.WriteByte(1, offset);
            writer.WriteUInt(0xDEADBEEF);
            writer.WriteULong(123);
            reader.Reset(writer.Buffer[..writer.BytePosition]);
            if (offset != 0) reader.ReadByte(offset);
            if (read.Invoke(null, [reader]) != null || reader.BitPosition != offset || reader.ReadUInt() != 0xDEADBEEF)
                throw new InvalidOperationException("Non-extension data was consumed");

            for (int flags = 0; flags < 32; flags++)
            {
                moss.EggTreeUnlocked = (flags & 1) != 0;
                moss.AwaitingChoice = (flags & 2) != 0;
                moss.EggTreePianoBgmLocked = (flags & 4) != 0;
                moss.EggTreeBgmRollIndex = int.MaxValue - flags;
                gear.SeekUsed = (flags & 8) != 0;
                gear.ArchitectCgUnlocked = (flags & 16) != 0;
                gear.CollectedKinds = colors.Take(flags % 7).ToList();
                writer.Reset();
                if (offset != 0) writer.WriteByte(1, offset);
                write.Invoke(null, [writer, source]);
                writer.WriteUInt(0xCAFEBABE);
                reader.Reset(writer.Buffer[..writer.BytePosition]);
                if (offset != 0) reader.ReadByte(offset);
                var copy = read.Invoke(null, [reader])!;
                var m = Moss(copy);
                var e = Gear(copy);
                if (reader.ReadUInt() != 0xCAFEBABE || reader.BitPosition != writer.BitPosition ||
                    moss.EggTreeUnlocked != m.EggTreeUnlocked || moss.AwaitingChoice != m.AwaitingChoice ||
                    moss.EggTreePianoBgmLocked != m.EggTreePianoBgmLocked || moss.EggTreeBgmRollIndex != m.EggTreeBgmRollIndex ||
                    gear.EliteKind != e.EliteKind || gear.ChestKind != e.ChestKind || gear.RestKind != e.RestKind ||
                    e.SeekUsed != gear.SeekUsed || e.ArchitectCgUnlocked != gear.ArchitectCgUnlocked ||
                    !gear.CollectedKinds.SequenceEqual(e.CollectedKinds))
                    throw new InvalidOperationException($"Run progress mismatch at bit {offset} flags {flags}");
            }
        }
        writer.Reset();
        write.Invoke(null, [writer, source]);
        var full = writer.Buffer[..writer.BytePosition];
        void Reject(byte[] input)
        {
            reader.Reset(input);
            try { read.Invoke(null, [reader]); }
            catch (TargetInvocationException ex) when (ex.InnerException is InvalidDataException) { return; }
            throw new InvalidOperationException("Invalid extension was accepted");
        }
        for (var length = 8; length < full.Length; length++)
            Reject(full[..length]);
        foreach (var index in new int[] { 8, 9, 10, 14, 15, 16, 17, 18, 19 })
        {
            var bad = full.ToArray();
            bad[index] = 255;
            Reject(bad);
        }
        var duplicate = full.ToArray();
        duplicate[20] = duplicate[19];
        Reject(duplicate);
        Console.WriteLine("PASS run extension: 256 flag/alignment round trips, old packets and malformed data");
    }
}
