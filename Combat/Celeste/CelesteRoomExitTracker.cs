using Godot;

namespace BBT_STR.Combat.Celeste;

internal enum CelesteRoomExitResult
{
    None,
    NextRoom,
    Void,
}

/// <summary>本次开框的出口宽限和玩家离场状态。跨回合进度由 <see cref="CelesteRoomProgress"/> 保存。</summary>
internal sealed class CelesteRoomExitTracker(CelesteRoom room, float scale)
{
    private const float ExitSlopPx = 8f;
    private const float VoidSlopPx = 48f;

    private readonly Vector2 _scaledSize = new(room.Width * scale, room.Height * scale);
    private readonly HashSet<ulong> _exited = [];
    private float _enterGrace = 0.5f;

    internal void Advance(float dt) => _enterGrace = Mathf.Max(0f, _enterGrace - dt);

    internal bool HasExited(ulong player) => _exited.Contains(player);

    internal CelesteRoomExitResult Check(ulong player, Vector2 center, CelesteRoomProgress? progress)
    {
        if (_enterGrace > 0f || HasExited(player) || !IsOutside(center, ExitSlopPx))
            return CelesteRoomExitResult.None;

        var world = room.Origin + center / scale;
        if (progress != null && progress.TryResolveExit(room, world, out var next, out var local))
        {
            progress.RememberExit(player, next.Name, local);
            _exited.Add(player);
            return CelesteRoomExitResult.NextRoom;
        }

        return IsOutside(center, VoidSlopPx) ? CelesteRoomExitResult.Void : CelesteRoomExitResult.None;
    }

    private bool IsOutside(Vector2 center, float margin) =>
        center.X < -margin || center.Y < -margin
        || center.X > _scaledSize.X + margin || center.Y > _scaledSize.Y + margin;
}
