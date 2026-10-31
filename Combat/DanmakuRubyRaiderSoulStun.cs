using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 拳头命中后的短僵直：沿击打方向再偏向一侧合成速度，心形跟着倾斜。
/// </summary>
internal static class DanmakuRubyRaiderSoulStun
{
    private const float DurationSeconds = 0.55f;

    private sealed class State
    {
        internal Vector2 Velocity;

        internal float Side;

        internal float Elapsed;
    }

    private static readonly Dictionary<DanmakuSoul, State> Active = [];

    internal static void Apply(ulong playerNetId, Vector2 punchDirection, Vector2 fistCenter)
    {
        var soul = DanmakuArenaHost.Arena?.TryGetSoulForNetId(playerNetId);
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return;

        var soulCenter = soul.GetHitbox().GetCenter();
        float side = Mathf.Sign(soulCenter.X - fistCenter.X);
        if (Mathf.IsZeroApprox(side))
            side = GD.Randf() < 0.5f ? -1f : 1f;

        var direction = punchDirection.LengthSquared() > 0.01f ? punchDirection.Normalized() : Vector2.Up;
        Active[soul] = new State
        {
            Velocity = direction * 640f + new Vector2(side * 380f, 0f),
            Side = side,
        };
    }

    internal static bool TryMove(DanmakuSoul soul, double delta)
    {
        if (!Active.TryGetValue(soul, out var state))
            return false;

        if (!GodotObject.IsInstanceValid(soul.Node))
        {
            Active.Remove(soul);
            return false;
        }

        var dt = (float)delta;
        state.Elapsed += dt;
        if (state.Elapsed >= DurationSeconds)
        {
            Active.Remove(soul);
            soul.ClearSpriteRotation();
            return false;
        }

        state.Velocity *= Mathf.Exp(-4.2f * dt);
        soul.Node.Position += state.Velocity * dt;
        soul.ClampIntoPlayable();
        var tilt = state.Side * 0.62f * Mathf.Sin(state.Elapsed / DurationSeconds * Mathf.Pi);
        soul.SetSpriteRotation(tilt);
        return true;
    }

    internal static void ClearAll()
    {
        foreach (var soul in Active.Keys)
        {
            if (GodotObject.IsInstanceValid(soul.Node))
                soul.ClearSpriteRotation();
        }

        Active.Clear();
    }
}
