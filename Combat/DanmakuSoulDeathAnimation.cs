using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// 玩家死亡灵魂碎裂演出：黑屏悬停 → 两半 → 6 碎片重力崩解。
/// </summary>
internal static partial class DanmakuSoulDeathAnimation
{
    internal const string HeartBreakTexturePath = "res://BBT_STR/images/danmaku/soul/death/heartbreak.png";

    internal const float SoulHoverSeconds = 1.0f;

    internal const float HeartBreakHoldSeconds = 1.0f;

    internal const int ShardCount = 6;

    internal const float GravityPxPerSecSq = 520f;

    internal const float ShardMinLifetimeSeconds = 0.9f;

    internal const float ShardMaxLifetimeSeconds = 1.8f;

    private static readonly string[] ShardTexturePaths =
    [
        "res://BBT_STR/images/danmaku/soul/death/heartshards_0.png",
        "res://BBT_STR/images/danmaku/soul/death/heartshards_1.png",
        "res://BBT_STR/images/danmaku/soul/death/heartshards_2.png",
        "res://BBT_STR/images/danmaku/soul/death/heartshards_3.png",
    ];

    internal enum PresentationMode
    {
        /// <summary>全员死亡 / 单机：黑屏悬停 + 碎裂。</summary>
        FullWithBlackScreen,

        /// <summary>多人部分死亡：仅碎裂，无黑屏。</summary>
        FragmentOnly,
    }

    internal static async Task PlaySplitAsync(
        DanmakuSoul left, DanmakuSoul right, Player? player, PresentationMode mode)
    {
        var leftCenter = left.Node.GetGlobalTransform() * left.GetVisibleHeartBoundsInNode().GetCenter();
        var rightCenter = right.Node.GetGlobalTransform() * right.GetVisibleHeartBoundsInNode().GetCenter();
        left.SetInputEnabled(false);
        left.SetDanmakuParticipation(false);
        left.SetSoulVisible(false);
        var parent = ResolveAnimationParent(mode);
        if (parent == null)
            return;

        DanmakuTimeStopController.ForceEnd();
        DanmakuSoulTexture.BeginDeathRedPresentation();
        var shards = new List<ShardEffect>();
        try
        {
            if (mode == PresentationMode.FullWithBlackScreen)
                DanmakuDeathPresentationHost.ShowBlackScreen();

            DanmakuCombatSounds.PlaySoulApart();
            shards.AddRange(SpawnShards(parent, leftCenter, player, ShardCount / 2));
            shards.AddRange(SpawnShards(parent, rightCenter, player, ShardCount / 2));
            await AnimateShardsAsync(parent, shards);
        }
        finally
        {
            foreach (var shard in shards)
                if (GodotObject.IsInstanceValid(shard.Node))
                    shard.Node.QueueFree();
            DanmakuSoulTexture.EndDeathRedPresentation();
        }
    }

    internal static async Task PlayAsync(
        DanmakuSoul soul,
        Player? player,
        PresentationMode mode,
        Vector2? shatterCenterGlobal = null)
    {
        if (!GodotObject.IsInstanceValid(soul.Node))
            return;

        soul.SetInputEnabled(false);
        PrepareRedDeathAppearance(soul);

        DanmakuSoulTexture.BeginDeathRedPresentation();
        try
        {
            var animationParent = ResolveAnimationParent(mode);
            if (animationParent == null)
                return;

            var centerGlobal = shatterCenterGlobal ?? soul.GetGlobalHitboxCenter();
            ReparentSoulForPresentation(soul, animationParent, centerGlobal);

            if (mode == PresentationMode.FullWithBlackScreen)
            {
                DanmakuDeathPresentationHost.ShowBlackScreen();
                await animationParent.AwaitProcessFrame();
            }

            await WaitSeconds(animationParent, SoulHoverSeconds);

            soul.SetSoulVisible(false);

            var heartBreak = CreateHeartBreakSprite(centerGlobal, player);
            animationParent.AddChildSafely(heartBreak);
            DanmakuCombatSounds.PlaySoulBreak();

            await WaitSeconds(animationParent, HeartBreakHoldSeconds);

            if (GodotObject.IsInstanceValid(heartBreak))
                heartBreak.QueueFree();

            DanmakuCombatSounds.PlaySoulApart();

            var shards = SpawnShards(animationParent, centerGlobal, player);
            await AnimateShardsAsync(animationParent, shards);

            foreach (var shard in shards)
            {
                if (GodotObject.IsInstanceValid(shard.Node))
                    shard.Node.QueueFree();
            }

            if (GodotObject.IsInstanceValid(soul.Node))
                soul.SetSoulVisible(false);
        }
        finally
        {
            DanmakuSoulTexture.EndDeathRedPresentation();
        }
    }

    /// <summary>
    /// 蓝/青/黄等专用贴图会破坏碎裂素材匹配；死亡开演前统一红心并清掉附属特效。
    /// </summary>
    private static void PrepareRedDeathAppearance(DanmakuSoul soul)
    {
        DanmakuTimeStopController.ForceEnd();
        DanmakuCyanSoulGameplay.ClearTimeStopIntroGhosts();
        DanmakuYellowSoulGameplay.ClearVisualsForDeath();
        DanmakuOrangeSoulGameplay.ClearVisualsForDeath();
        DanmakuBlueSoulDashFx.Reset();
        DanmakuGraze.SetTipRadians(0f);
        DanmakuGraze.SetLyingFlat(false);
        soul.GrazeAppear.SetTipRadians(0f);
        soul.GrazeAppear.SetLyingFlat(false);
        soul.ShowBuiltinSoulSprite();
        soul.SetSpriteSelfModulate(Colors.White);
        soul.ApplyExternalSoulTexture(DanmakuSoulTexture.GetBaseSoulTexture());
    }

    private static Control? ResolveAnimationParent(PresentationMode mode)
    {
        if (mode == PresentationMode.FullWithBlackScreen)
            return EnsurePresentationAnimationLayer();

        return DanmakuArenaHost.Arena?.GetSoulTransitionParent()
            ?? EnsurePresentationAnimationLayer();
    }

    private static Control? EnsurePresentationAnimationLayer()
    {
        DanmakuDeathPresentationHost.EnsureAttached();
        return DanmakuDeathPresentationHost.HasInstance
            ? DanmakuDeathPresentationHost.Instance.AnimationLayer
            : null;
    }

    private static void ReparentSoulForPresentation(DanmakuSoul soul, Control animationParent, Vector2 centerGlobal)
    {
        soul.ReparentTo(animationParent);
        soul.Node.ZIndex = DanmakuDeathPresentationHost.AnimationZIndex + 1;
        soul.SetGlobalHitboxCenter(centerGlobal);
        soul.SetScriptHidden(false);
        soul.SetSoulVisible(true);
    }

    private static TextureRect CreateHeartBreakSprite(Vector2 centerGlobal, Player? player)
    {
        var texture = DanmakuSoulTexture.GetForPlayer(player, HeartBreakTexturePath);
        var textureSize = texture.GetSize();
        var sprite = new TextureRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            Size = textureSize,
            ZIndex = DanmakuDeathPresentationHost.AnimationZIndex + 2,
        };
        sprite.GlobalPosition = centerGlobal - textureSize * 0.5f;
        return sprite;
    }

    private static List<ShardEffect> SpawnShards(Control parent, Vector2 centerGlobal, Player? player, int count = ShardCount)
    {
        var rng = new Random();
        var shards = new List<ShardEffect>(count);
        var upwardCount = count == ShardCount ? rng.Next(2, 4) : rng.Next(1, count);

        for (var i = 0; i < count; i++)
        {
            var texturePath = ShardTexturePaths[rng.Next(ShardTexturePaths.Length)];
            if (!ResourceLoader.Exists(texturePath))
                continue;

            var texture = DanmakuSoulTexture.GetForPlayer(player, texturePath);
            var textureSize = texture.GetSize();
            var goLeft = rng.Next(2) == 0;
            var horizontalSpeed = rng.Next(90, 170) * (goLeft ? -1f : 1f);
            var launchUpward = i < upwardCount;
            var verticalSpeed = launchUpward ? -rng.Next(110, 220) : rng.Next(-30, 40);

            var shard = new ShardEffect(texture, textureSize)
            {
                Velocity = new Vector2(horizontalSpeed, verticalSpeed),
                AngularVelocity = Mathf.DegToRad(rng.Next(-240, 240)),
                LifetimeSeconds = Mathf.Lerp(ShardMinLifetimeSeconds, ShardMaxLifetimeSeconds, (float)rng.NextDouble()),
            };
            shard.Node.ZIndex = DanmakuDeathPresentationHost.AnimationZIndex + 3;
            parent.AddChildSafely(shard.Node);
            shard.Node.GlobalPosition = centerGlobal - textureSize * 0.5f
                + new Vector2(rng.Next(-6, 7), rng.Next(-6, 7));
            shards.Add(shard);
        }

        return shards;
    }

    private static async Task AnimateShardsAsync(Control parent, IReadOnlyList<ShardEffect> shards)
    {
        if (shards.Count == 0)
            return;

        var elapsed = 0f;
        var maxDuration = shards.Max(s => s.LifetimeSeconds) + 0.25f;

        while (elapsed < maxDuration)
        {
            var delta = await parent.AwaitProcessFrame();
            elapsed += delta;

            var allDone = true;
            foreach (var shard in shards)
            {
                if (!GodotObject.IsInstanceValid(shard.Node))
                    continue;

                if (shard.Tick((float)delta, GravityPxPerSecSq))
                    continue;

                allDone = false;
            }

            if (allDone)
                break;
        }
    }

    private static async Task WaitSeconds(Control parent, float seconds)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            var delta = await parent.AwaitProcessFrame();
            elapsed += delta;
        }
    }

    private sealed class ShardEffect
    {
        internal readonly Control Node;

        private float _elapsed;

        internal Vector2 Velocity;

        internal float AngularVelocity { get; init; }

        internal float LifetimeSeconds { get; init; }

        internal ShardEffect(Texture2D texture, Vector2 textureSize)
        {
            Node = new Control
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                CustomMinimumSize = textureSize,
                Size = textureSize,
                PivotOffset = textureSize * 0.5f,
            };

            Node.AddChildSafely(new TextureRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep,
                Size = textureSize,
            });
        }

        internal bool Tick(float delta, float gravity)
        {
            _elapsed += delta;
            Velocity = new Vector2(Velocity.X, Velocity.Y + gravity * delta);
            Node.Position += Velocity * delta;
            Node.Rotation += AngularVelocity * delta;

            var fadeStart = LifetimeSeconds * 0.65f;
            if (_elapsed > fadeStart)
            {
                var fadeT = Mathf.Clamp((_elapsed - fadeStart) / (LifetimeSeconds - fadeStart), 0f, 1f);
                Node.Modulate = Colors.White with { A = 1f - fadeT };
            }

            return _elapsed >= LifetimeSeconds;
        }
    }
}
