using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 仪式兽全场规则：真身和假身离橙魂不超过三次冲撞距离（3 × 100 DR）时叠 DR 式蓝雾，远了就卸。
/// 白雾（预告闪白）开着时白雾优先，白雾收回 0 时再按距离决定蓝不蓝。
/// 每帧统一量一次，不用每个 runner 自己调。
/// </summary>
internal sealed partial class DanmakuCeremonialBeastRig
{
    /// <summary>满蓄冲刺 100 DR（<c>minimumdistance</c> 40 + <c>chargedistance</c> 60），三次，乘像素比。</summary>
    private const float NearSoulFogEnterPx = 3f * 100f * DanmakuOrangeSoulAssets.PixelScale;

    /// <summary>出圈多给一点，站在边上不会每帧开关材质。</summary>
    private const float NearSoulFogExitPx = NearSoulFogEnterPx + 30f;

    private static readonly HashSet<DanmakuCeremonialBeastRig> NearFogLive = new();

    private static bool _nearFogHooked;

    private bool _nearSoulBlue;

    /// <summary>pattern 最近一次要的白雾浓度。大于 0 时蓝雾让位。</summary>
    private float _whiteAlpha;

    /// <summary>可冲撞物件用的同一层蓝雾材质（钟等）。每次新建，调用方自己持有。</summary>
    internal static ShaderMaterial CreateDashableFogMaterial()
    {
        var material = new ShaderMaterial { Shader = SharedFogShader() };
        material.SetShaderParameter("fog_color", BoxFogBlue);
        material.SetShaderParameter("fog_alpha", BoxFogAlpha);
        return material;
    }

    /// <summary>
    /// 这一招鹿站在框外，冲不到（id=63/64）。不按距离上蓝雾，已经上了就卸掉。<see cref="Restore"/> 之后照旧。
    /// </summary>
    internal void SuppressNearSoulFog()
    {
        UntrackNearSoulFog();
        if (_boxFog && IsValid)
            ClearFog();
    }

    private void TrackNearSoulFog()
    {
        NearFogLive.Add(this);
        if (_nearFogHooked || Engine.GetMainLoop() is not SceneTree tree)
            return;

        tree.ProcessFrame += OnNearFogFrame;
        _nearFogHooked = true;
    }

    private void UntrackNearSoulFog()
    {
        NearFogLive.Remove(this);
        _nearSoulBlue = false;
        _whiteAlpha = 0f;
    }

    private static void OnNearFogFrame()
    {
        if (NearFogLive.Count == 0)
        {
            if (_nearFogHooked && Engine.GetMainLoop() is SceneTree tree)
                tree.ProcessFrame -= OnNearFogFrame;
            _nearFogHooked = false;
            return;
        }

        var soul = NearFogSoulCenter();
        foreach (var rig in NearFogLive.ToArray())
            rig.SyncNearSoulFog(soul);
    }

    private static Vector2? NearFogSoulCenter()
    {
        if (!DanmakuOrangeSoulGameplay.IsActive)
            return null;

        var soul = DanmakuArenaHost.Arena?.LocalSoul;
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node) || !soul.ParticipatesInDanmaku)
            return null;

        return soul.Node.GetGlobalTransform() * (DanmakuSoul.HitboxSize * 0.5f);
    }

    private void SyncNearSoulFog(Vector2? soulCenter)
    {
        if (_restored || !IsValid)
        {
            NearFogLive.Remove(this);
            return;
        }

        var near = false;
        if (soulCenter is Vector2 center && TryNearFogRect(out var rect))
        {
            var dx = Mathf.Max(0f, Mathf.Max(rect.Position.X - center.X, center.X - rect.End.X));
            var dy = Mathf.Max(0f, Mathf.Max(rect.Position.Y - center.Y, center.Y - rect.End.Y));
            var limit = _nearSoulBlue ? NearSoulFogExitPx : NearSoulFogEnterPx;
            near = dx * dx + dy * dy <= limit * limit;
        }

        if (near == _nearSoulBlue)
            return;

        _nearSoulBlue = near;
        if (_whiteAlpha > 0.0008f)
            return;

        if (near)
            ApplyBlueFog();
        else if (_boxFog)
            ClearFog();
    }

    private bool TryNearFogRect(out Rect2 rect)
    {
        if (_shapeValid && _bounds.Size.X >= 1f && _bounds.Size.Y >= 1f)
        {
            rect = _bounds;
            return true;
        }

        return TryVisualGlobalRect(out rect);
    }
}
