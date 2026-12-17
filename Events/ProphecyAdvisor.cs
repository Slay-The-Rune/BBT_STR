using System.Collections;
using System.Reflection;
using System.Text.Json.Nodes;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Events;

// Optional, read-only bridge. Only the installed advisor's current, post-cost Event decision is eligible.
internal sealed class ProphecyAdvisor(FieldInfo entry, object loop, long generation, ulong hash)
{
    private const BindingFlags Public = BindingFlags.Public | BindingFlags.Instance;
    private readonly object? _previousReply = Read(loop, "AskReply");
    private int _attempts;

    private static object? Read(object obj, string member) =>
        obj.GetType().GetProperty(member, Public)?.GetValue(obj) ??
        obj.GetType().GetField(member, Public)?.GetValue(obj);

    internal static ProphecyAdvisor? Observe()
    {
        try
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!string.Equals(assembly.GetName().Name, "SpireAdvisor", StringComparison.OrdinalIgnoreCase))
                    continue;
                var field = assembly.GetType("SpireAdvisor.Entry")?.GetField("Loop", BindingFlags.Static | BindingFlags.Public);
                if (field?.GetValue(null) is { } current && Read(current, "ScanGeneration") is long scan
                    && Read(current, "DecisionHash") is ulong previous)
                    return new ProphecyAdvisor(field, current, scan, previous);
            }
        }
        catch (Exception e)
        {
            MainFile.Logger.Warn($"Prophecy: optional advisor unavailable ({e.GetType().Name}).");
        }
        return null;
    }

    internal bool TryRead(Prophecy ev, out int? percent)
    {
        percent = null;
        try
        {
            if (++_attempts > 100 || ev.IsFinished || ev.Owner?.RunState is not { Players.Count: 1 } run
                || !ReferenceEquals(RunManager.Instance.DebugOnlyGetState(), run)
                || run.CurrentRoom is not EventRoom room || !ReferenceEquals(room.LocalMutableEvent, ev)
                || !ReferenceEquals(entry.GetValue(null), loop))
                return true;
            if (Read(loop, "ScanGeneration") is not long now || now <= generation
                || Read(loop, "DecisionHash") is not ulong current || current == 0 || current == hash
                || Read(loop, "AskDecision") is not { } decision || Read(decision, "Kind")?.ToString() != "Event"
                || Read(decision, "Context") is not { } context || !ReferenceEquals(Read(context, "Event"), ev)
                || Read(context, "Options") is not IList buttons || buttons.Count != ev.CurrentOptions.Count)
                return false;
            for (int i = 0; i < buttons.Count; i++)
                if (buttons[i] is not { } button || !ReferenceEquals(Read(button, "Option"), ev.CurrentOptions[i]))
                    return false;

            if (Read(loop, "AskReply") is not JsonObject reply || ReferenceEquals(reply, _previousReply)
                || reply["pwin"] is not JsonValue node || !node.TryGetValue<double>(out var value)
                || !double.IsFinite(value) || value < 0 || value > 1)
                return false;
            percent = (int)Math.Round(value * 100, MidpointRounding.AwayFromZero);
            return true;
        }
        catch (Exception e)
        {
            MainFile.Logger.Warn($"Prophecy: ignoring an incompatible advisor response ({e.GetType().Name}).");
            return true;
        }
    }
}
