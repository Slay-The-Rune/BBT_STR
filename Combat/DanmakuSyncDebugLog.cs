using System.Text.Json;

namespace BBT_STR.Combat;

/// <summary>Debug session 66af82：多人弹幕 Resolve 同步诊断。</summary>
internal static class DanmakuSyncDebugLog
{
    private const string LogPath = @"D:\BBT_STRmod\debug-66af82.log";

    internal static void Write(string location, string message, object? data, string hypothesisId)
    {
        #region agent log
        try
        {
            var payload = new Dictionary<string, object?>
            {
                ["sessionId"] = "66af82",
                ["timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                ["location"] = location,
                ["message"] = message,
                ["hypothesisId"] = hypothesisId,
                ["data"] = data,
            };
            File.AppendAllText(LogPath, JsonSerializer.Serialize(payload) + "\n");
        }
        catch
        {
            // ignore logging failures
        }
        #endregion
    }
}
