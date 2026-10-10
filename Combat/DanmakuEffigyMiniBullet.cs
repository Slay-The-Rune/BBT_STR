using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 旧日雕像沉睡小像：框底中点，0 伤害、不可消弹、可擦弹。
/// </summary>
internal static class DanmakuEffigyMiniBullet
{
    internal const string TypeId = "effigy_mini";

    internal const float DefaultGrazePoints = 2f;

    private static readonly Vector2 FallbackVisualSize = new(64f, 121f);

    internal static DanmakuBullet CreateSleep(Rect2 playableBounds) =>
        Create(playableBounds, DanmakuBulletAssets.EffigySleepMini);

    internal static DanmakuBullet CreateWake(Rect2 playableBounds) =>
        Create(playableBounds, DanmakuBulletAssets.EffigyWakeMini);

    private static DanmakuBullet Create(Rect2 playableBounds, string texturePath)
    {
        var visualSize = TryGetTextureSize(texturePath) ?? FallbackVisualSize;
        var centerX = playableBounds.Position.X + playableBounds.Size.X * 0.5f;
        var bottomY = playableBounds.Position.Y + playableBounds.Size.Y;
        var position = new Vector2(centerX - visualSize.X * 0.5f, bottomY - visualSize.Y);

        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = position,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = visualSize,
            TexturePath = texturePath,
            FlipHorizontal = false,
            GrazePoints = DefaultGrazePoints,
            Indestructible = true,
            Damage = 0,
        };
    }

    private static Vector2? TryGetTextureSize(string texturePath)
    {
        if (!ResourceLoader.Exists(texturePath))
            return null;

        return GD.Load<Texture2D>(texturePath)?.GetSize();
    }
}
