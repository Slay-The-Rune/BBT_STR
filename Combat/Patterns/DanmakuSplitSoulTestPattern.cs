using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat.Patterns;

/// <summary>双半灵魂空场测试：dm 6767 0，两个方框各半颗心，同步移动。</summary>
internal static class DanmakuSplitSoulTestPattern
{
    internal const int PatternId = 6767;

    // double 保证 999999999 秒精确可表示，且逐帧累加不会像 float 一样提前停滞。
    internal const double PatternSeconds = 999999999d;

    private const float FrameGapPx = 48f;

    internal static async Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        _ = damagePerBullet;
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        using var halves = new SplitSoulFrames(arena, enemy as Vantom);
        field.BeginSimulation(enemy, arena.LocalSoul);
        try
        {
            double elapsed = 0d;
            while (elapsed < PatternSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (DanmakuArenaHost.Arena != arena
                    || halves.DeathMerge?.Playback != null
                    || !field.IsSimulationActive
                    || !GodotObject.IsInstanceValid(field.Node)
                    || !field.Node.IsInsideTree()
                    || field.Node.IsQueuedForDeletion())
                    return;

                elapsed += await DanmakuFrameWait.NextDeltaAsync();
            }
        }
        finally
        {
            // 敌人回合也等合魂结束，避免退场和胜利结算抢在演出前面。
            if (halves.DeathMerge?.Playback is { } playback)
                await playback;

            field.EndSimulation();
        }
    }

    private sealed class SplitSoulFrames : IDisposable
    {
        private readonly DanmakuArena _arena;
        private readonly Vector2 _savedSize;
        private readonly Vector2 _savedOffset;
        private readonly Control _root;
        private readonly List<(DanmakuSoul Left, DanmakuSoul Right)> _souls = [];
        private readonly Vector2 _rightOffset = new(DanmakuArena.ArenaSize + FrameGapPx, 0f);

        internal DanmakuVantomDeathMerge? DeathMerge { get; }

        internal SplitSoulFrames(DanmakuArena arena, Vantom? vantom)
        {
            _arena = arena;
            _savedSize = arena.OuterSize;
            _savedOffset = arena.LayoutOffset;
            arena.SetOuterSize(DanmakuArena.ArenaSize * 2f + FrameGapPx, DanmakuArena.ArenaSize);
            arena.ResetLayoutOffset();
            arena.SyncLayoutToViewport();
            arena.SetDefaultChromeVisible(false);

            var border = DanmakuArena.FrameBorderWidth;
            _root = new Control
            {
                Name = "SplitSoulTestFrames",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Position = -Vector2.One * border,
                Size = arena.OuterSize,
                ZIndex = -1,
            };
            arena.Interior.AddChild(_root);
            var frameSize = Vector2.One * DanmakuArena.ArenaSize;
            var leftFrame = new DanmakuSplitSoulFrame(_root, isLeft: true);
            leftFrame.SetRect(new Rect2(Vector2.Zero, frameSize), border);
            var rightFrame = new DanmakuSplitSoulFrame(_root, isLeft: false);
            rightFrame.SetRect(new Rect2(_rightOffset, frameSize), border);

            var playable = new Rect2(Vector2.Zero, Vector2.One * (DanmakuArena.ArenaSize - border * 2f));
            foreach (var soul in arena.Souls)
            {
                if (!GodotObject.IsInstanceValid(soul.Node))
                    continue;

                var right = DanmakuSoul.Create();
                right.Node.Name = $"RightHalf_{soul.BoundPlayerNetId}";
                // 作为原魂的子节点，自动共用输入结果、联机插值、显隐与受击闪烁。
                // 原魂死亡隐藏或移除时，右半也同步隐藏或移除。
                soul.Node.AddChild(right.Node);
                if (soul.TryGetSpriteTexture(out var texture) && texture != null)
                    right.ApplyExternalSoulTexture(texture);
                right.ConfigurePlayableBounds(new Rect2(_rightOffset, playable.Size));
                right.SetHorizontalHalf(DanmakuSoulHalf.Right);
                right.Node.Position = _rightOffset;
                _souls.Add((soul, right));

                soul.ConfigurePlayableBounds(playable);
                soul.SetHorizontalHalf(DanmakuSoulHalf.Left);
                soul.ResetToCenter();
            }

            if (vantom != null)
            {
                DeathMerge = new DanmakuVantomDeathMerge(
                    vantom.Creature, arena.GetSoulTransitionParent(), leftFrame, rightFrame, _souls,
                    () =>
                    {
                        DanmakuArenaHost.Hide();
                        arena.BulletField.ForceEndSimulation();
                    });
                arena.VantomDeathMerge = DeathMerge;
            }
        }

        public void Dispose()
        {
            if (DeathMerge != null && _arena.VantomDeathMerge == DeathMerge)
                _arena.VantomDeathMerge = null;

            foreach (var (_, right) in _souls)
            {
                if (GodotObject.IsInstanceValid(right.Node))
                    right.Node.QueueFree();
            }

            if (GodotObject.IsInstanceValid(_root))
                _root.QueueFree();
            if (!GodotObject.IsInstanceValid(_arena.Node))
                return;

            _arena.SetOuterSize(_savedSize);
            _arena.ApplyLayoutOffset(_savedOffset);
            _arena.SetDefaultChromeVisible(true);
            foreach (var (left, _) in _souls)
            {
                if (!GodotObject.IsInstanceValid(left.Node))
                    continue;

                left.SetHorizontalHalf(null);
                left.ResetToCenter();
            }
        }
    }
}
