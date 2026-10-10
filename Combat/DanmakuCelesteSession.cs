using System.Reflection;
using BBT_STR.Combat.Celeste;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 跨回合记住当前房间、出口落地坐标、钥匙与已收集蛋。
/// </summary>
internal static class DanmakuCelesteSession
{
    internal const float HitInvulnSeconds = 2f;

    internal const int EggMaxHpBonus = 2;

    /// <summary>蔚蓝一屏（设计像素）。战斗框可玩区对齐此尺寸 × <see cref="DanmakuBlueSoulGameplay.WorldScale"/>。</summary>
    internal const float CameraWidth = 320f;

    internal const float CameraHeight = 180f;

    private static CelesteMap? _map;

    private static string _roomName = "";

    private static string _previousRoom = "";

    internal static string PreviousRoom => _previousRoom;

    private static readonly Dictionary<ulong, Vector2> SpawnLocalByNetId = [];

    private static readonly HashSet<int> CollectedEntityIds = [];

    private static readonly HashSet<int> OpenedLockIds = [];

    private static int _keys;

    internal static CelesteMap? Map => _map;

    internal static int Keys
    {
        get => _keys;
        set => _keys = Math.Max(0, value);
    }

    internal static bool HasMap => _map != null;

    internal static CelesteRoom? CurrentRoom =>
        _map == null ? null : _map.FindRoom(_roomName) ?? _map.FirstRoom();

    internal static void Register()
    {
        CombatManager.Instance!.CombatSetUp += OnCombatSetUp;
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    private static void OnCombatSetUp(CombatState state)
    {
        foreach (var enemy in state.Enemies)
        {
            if (enemy.Monster is not Byrdonis)
                continue;

            DanmakuCelesteAssets.Preload();
            return;
        }
    }

    internal static void Clear()
    {
        _map = null;
        _roomName = "";
        _previousRoom = "";
        SpawnLocalByNetId.Clear();
        CollectedEntityIds.Clear();
        OpenedLockIds.Clear();
        _keys = 0;
        DanmakuBlueSoulGameplay.IgnoreArenaBounds = false;
        DanmakuBlueSoulGameplay.ResetWorldScale();
        DanmakuInvulnerability.ResetHitDuration();
    }

    internal static bool IsCollected(int entityId) => CollectedEntityIds.Contains(entityId);

    internal static void MarkCollected(int entityId) => CollectedEntityIds.Add(entityId);

    internal static bool IsLockOpen(int entityId) => OpenedLockIds.Contains(entityId);

    internal static void MarkLockOpen(int entityId) => OpenedLockIds.Add(entityId);

    internal static CelesteMap EnsureTestMap()
    {
        if (_map != null)
            return _map;

        var bytes = ReadMapBytes();
        using var stream = new MemoryStream(bytes, writable: false);
        var root = CelesteBinaryPacker.Read(stream);
        _map = CelesteMap.FromRoot(root, "A.bin");
        _roomName = _map.FindRoom("A")?.Name ?? _map.FirstRoom().Name;
        SpawnLocalByNetId.Clear();
        return _map;
    }

    internal static void EnterRoom(string name)
    {
        if (_map?.FindRoom(name) == null)
            return;

        _roomName = name;
    }

    internal static void RememberExit(ulong netId, string nextRoom, Vector2 localCeleste)
    {
        if (!string.Equals(_roomName, nextRoom, StringComparison.Ordinal))
            _previousRoom = _roomName;

        EnterRoom(nextRoom);
        SpawnLocalByNetId[netId] = localCeleste;
    }

    internal static bool TryGetSpawnLocal(ulong netId, out Vector2 localCeleste) =>
        SpawnLocalByNetId.TryGetValue(netId, out localCeleste);

    internal static void ClearSpawns() => SpawnLocalByNetId.Clear();

    internal static float PickWorldScale(Vector2 viewport)
    {
        EnsureTestMap();
        var availW = Mathf.Max(64f, viewport.X - 32f);
        var availH = Mathf.Max(
            64f,
            viewport.Y - DanmakuArena.HandReservedBottomPx - DanmakuArena.LargeArenaVerticalOffsetPx);
        foreach (var scale in (ReadOnlySpan<float>)[2.5f, 2f, 1f])
        {
            var outer = ComputeOuterSize(scale);
            if (outer.X <= availW + 8f && outer.Y <= availH + 8f)
                return scale;
        }

        return DanmakuBlueSoulGameplay.FeelScale;
    }

    internal static Vector2 ComputeOuterSize(float scale)
    {
        var bw = DanmakuArena.FrameBorderWidth * 2f;
        return new Vector2(CameraWidth * scale + bw, CameraHeight * scale + bw);
    }

    internal static Vector2 CameraViewSize(float scale) =>
        new(CameraWidth * scale, CameraHeight * scale);

    internal static void BroadcastExit(ulong netId)
    {
        _ = netId;
    }

    private static byte[] ReadMapBytes()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(DanmakuCelesteAssets.EmbeddedMapName);
        if (stream != null)
        {
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }

        if (Godot.FileAccess.FileExists(DanmakuCelesteAssets.ResMapPath))
        {
            using var file = Godot.FileAccess.Open(DanmakuCelesteAssets.ResMapPath, Godot.FileAccess.ModeFlags.Read);
            if (file != null)
                return file.GetBuffer((long)file.GetLength());
        }

        throw new FileNotFoundException($"Celeste test map '{DanmakuCelesteAssets.EmbeddedMapName}' was not embedded.");
    }

    /// <summary>保存并退出不会走 <see cref="OnCombatEnded"/>，同进程再读档会接着上次的房间。</summary>
    internal static void ClearIfInByrdonisCombat()
    {
        var state = CombatManager.Instance?.DebugOnlyGetState();
        if (state == null)
            return;

        foreach (var enemy in state.Enemies)
        {
            if (enemy.Monster is not Byrdonis)
                continue;

            Clear();
            return;
        }
    }

    private static void OnCombatEnded(CombatRoom _) => Clear();
}

/// <summary>兼容已有出口广播调用。</summary>
internal static class DanmakuByrdonisSession
{
    internal static void BroadcastExit(ulong netId) => DanmakuCelesteSession.BroadcastExit(netId);
}
