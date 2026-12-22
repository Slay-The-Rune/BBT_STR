using System.Text;
using Godot;

namespace BBT_STR.Combat;

/// <summary>Temporary, local diagnostics. Do not retain game logs, text, player IDs or custom labels.</summary>
internal static class TouchLog
{
    private const int Capacity = 1024;
    private static readonly Queue<string> Rows = new(Capacity);
    private static int _dropped;
    private static ulong _lastMove;
    private static int _lastId;
    private static Vector2 _lastDirection;
    private static TouchAction _lastHeld;

    internal static void Pointer(string scope, DanmakuTouchPad pad, string source, string kind, int id,
        Vector2 position, string from)
    {
        var now = Time.GetTicksMsec();
        var to = pad.Target(id);
        // Keep all edges and changes of direction. Sample continuous drags at most every 50 ms.
        if (kind == "drag" && from == to && _lastId == id && _lastDirection == pad.Direction &&
            _lastHeld == pad.Held && now - _lastMove < 50) return;
        _lastMove = now;
        _lastId = id;
        _lastDirection = pad.Direction;
        _lastHeld = pad.Held;
        State(scope, pad, $"{source} {kind} id={id} at={position.Round()} {from}->{to}");
    }

    internal static void State(string scope, DanmakuTouchPad pad, string message)
    {
        if (Rows.Count == Capacity)
        {
            Rows.Dequeue();
            _dropped++;
        }
        Rows.Enqueue($"{Time.GetTicksMsec()} {scope}/{pad.Layout.Scheme.Mode} {message} " +
            $"pointers={pad.PointerCount} stick={pad.StickDown} dir={pad.Direction} held=[{pad.Held}] output=[{pad.Output}]");
    }

    internal static string Snapshot()
    {
        var lines = new StringBuilder();
        lines.AppendLine($"BBT_STR retouch | {OS.GetName()} | Godot {Engine.GetVersionInfo()["string"]}");
        lines.AppendLine($"Uptime ms | retained={Rows.Count} dropped={_dropped} | id=-1 mouse | coordinates=viewport");
        foreach (var row in Rows) lines.AppendLine(row);
        return lines.ToString();
    }

    internal static string Export()
    {
        var name = $"BBT_STR-touch-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.txt";
        var text = Snapshot();
        if (OS.HasFeature("android"))
        {
            // Newer Android versions may restrict the public Download directory.
            try
            {
                var downloads = OS.GetSystemDir(OS.SystemDir.Downloads);
                if (Path.IsPathFullyQualified(downloads))
                {
                    Write(Path.Combine(downloads, name), text);
                    return "Download/" + name;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Write(ProjectSettings.GlobalizePath("user://" + name), text);
        return "user://" + name;
    }

    private static void Write(string path, string text)
    {
        using var file = new FileStream(path, FileMode.CreateNew, System.IO.FileAccess.Write);
        using var writer = new StreamWriter(file, new UTF8Encoding(false));
        writer.Write(text);
    }
}
