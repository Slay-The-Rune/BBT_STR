using System.Reflection;
using BBT_STR.Combat.Celeste;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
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

    private static CelesteRoomProgress? _progress;

    internal static CelesteMap? Map => _progress?.Map;

    internal static int Keys
    {
        get => _progress?.Keys ?? 0;
        set
        {
            if (_progress != null)
                _progress.Keys = value;
        }
    }

    internal static bool HasMap => _progress != null;

    internal static CelesteRoomProgress? CurrentProgress => _progress;

    internal static void Register()
    {
        CombatManager.Instance!.CombatSetUp += OnCombatSetUp;
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    private static void OnCombatSetUp(CombatState state)
    {
        // A guest can leave a lobby without receiving CombatEnded or using the pause menu.
        if (_progress != null)
            Clear();
        foreach (var enemy in state.Enemies)
        {
            if (enemy.Monster is not Byrdonis)
                continue;

            EnsureTestMap();
            DanmakuCelesteAssets.Preload();
            return;
        }
    }

    internal static void Clear()
    {
        _progress = null;
        DanmakuBlueSoulGameplay.IgnoreArenaBounds = false;
        DanmakuBlueSoulGameplay.ResetWorldScale();
        DanmakuInvulnerability.ResetHitDuration();
    }

    internal static Task AwardEggAsync(Creature target, int entityId)
    {
        if (target.IsDead || target.Player is not { } player || _progress == null
            || !_progress.TryBankEgg(player.NetId, entityId))
            return Task.CompletedTask;

        return CreatureCmd.GainMaxHp(target, EggMaxHpBonus);
    }

    internal static bool IsCollected(int entityId) => _progress?.IsCollected(entityId) == true;

    internal static void ConfirmDashWall(int entityId)
    {
        if (_progress != null && _progress.TryBreakWall(entityId))
            DanmakuCelesteRoomHost.Active?.ConfirmDashWall(_progress.Room, entityId);
    }

    internal static void MarkCollected(int entityId) => _progress?.MarkCollected(entityId);

    internal static bool IsLockOpen(int entityId) => _progress?.IsLockOpen(entityId) == true;

    internal static void MarkLockOpen(int entityId) => _progress?.MarkLockOpen(entityId);

    internal static CelesteMap EnsureTestMap()
    {
        if (_progress != null)
            return _progress.Map;

        var bytes = ReadMapBytes();
        using var stream = new MemoryStream(bytes, writable: false);
        var root = CelesteBinaryPacker.Read(stream);
        var map = CelesteMap.FromRoot(root, "A.bin");
        _progress = new CelesteRoomProgress(map);
        return map;
    }

    internal static void EnterRoom(string name) => _progress?.EnterRoom(name);

    internal static bool TryGetSpawnLocal(ulong netId, out Vector2 localCeleste)
    {
        localCeleste = default;
        return _progress?.TryGetSpawnLocal(netId, out localCeleste) == true;
    }

    internal static void ClearSpawns() => _progress?.ClearSpawns();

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
