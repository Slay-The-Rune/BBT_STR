using BBT_STR.Patches;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat.Patterns;

/// <summary>首次肢解：紧框、必中长刀、固定伤口，切开后进入战斗级双半魂。</summary>
internal static class DanmakuVantomFirstDismemberPattern
{
    private const float WrapSeconds = 0.28f;
    private const float WarnSeconds = 0.72f;
    private const float DropSeconds = 0.70f;
    private const float ReturnSeconds = 0.81f;
    private const float OutwardPx = 78f;
    private const float InitialDropPx = 30f;
    private const float AcceleratedDropPx = 270f;
    private const float EdgeStartSeconds = 0.17f;
    private const float EdgeEndSeconds = 0.48f;

    internal static async Task RunAsync(Vantom boss, int damage)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
        {
            await ApplyFirstCutAsync(boss, damage);
            return;
        }

        arena.SetSoulsInputEnabled(false);
        DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Red);
        arena.BindSoulsToPlayers();
        arena.ClearFrameOverrides();
        arena.SetOrangeFrame(false);
        arena.SetOuterSize(DanmakuSplitSoulSession.OuterSize);
        arena.ApplyLayoutOffset(Vector2.Zero);
        arena.SetDefaultChromeVisible(false);

        var center = arena.BulletCoordinateBounds.GetCenter();
        var fullSize = Vector2.One * DanmakuArena.ArenaSize;
        var packedBorder = DanmakuSplitSoulSession.PackedBorder;
        var heartSize = Vector2.Zero;
        foreach (var soul in arena.Souls)
        {
            soul.ClearSpriteRotation();
            soul.ResetArenaScale();
            var heart = soul.GetVisibleHeartBoundsInNode();
            soul.Node.Position = center - heart.GetCenter();
            soul.ConfigurePlayableBounds(CenteredBox(center, heart.Size));
            heartSize = heartSize.Max(heart.Size);
        }
        if (heartSize == Vector2.Zero)
            heartSize = DanmakuSoul.HitboxSize;
        var packedSize = heartSize + Vector2.One * (packedBorder * 2f);

        var box = new DanmakuSplitSoulFrame(arena.Interior, isLeft: true);
        box.Node.ZIndex = -1;
        using var slash = new DanmakuVantomBoxSplitHost(arena, center.X, -90f, 1f);
        arena.SoulInputLocked = true;
        try
        {
            if (!await WaitAsync(arena, boss, WrapSeconds, t =>
                {
                    var wrap = Mathf.SmoothStep(0f, 1f, t);
                    box.SetRect(CenteredBox(center, fullSize.Lerp(packedSize, wrap)),
                        Mathf.Lerp(DanmakuArena.FrameBorderWidth, packedBorder, wrap));
                }))
                return;

            slash.BeginWarning();
            if (!await WaitAsync(arena, boss, WarnSeconds, tick: slash.Tick))
                return;

            DanmakuVantomDismemberPattern.PlaySlashPresentation(
                boss, settleChargedIdle: true, setClimaxMusic: true, () => slash.SlashPackedBox(packedSize.Y));
            DanmakuCombatSounds.PlayKnightBoxBreak();
            box.Node.Hide();
            var split = new DanmakuSplitSoulSession(arena, boss.Creature);
            var halfHeight = split.BeginFirstCutDrop(center, DropOffset(1f));
            var exitVelocity = new Vector2(OutwardPx, InitialDropPx + 2f * AcceleratedDropPx) / DropSeconds;
            var flight = WaitAsync(arena, boss, DropSeconds + ReturnSeconds, t =>
            {
                var elapsed = t * (DropSeconds + ReturnSeconds);
                var offset = DropOffset(Mathf.Min(elapsed / DropSeconds, 1f));
                if (elapsed <= DropSeconds)
                    split.DrawFirstCutDrop(offset, Mathf.SmoothStep(EdgeStartSeconds, EdgeEndSeconds, elapsed));
                else
                    split.DrawFirstCutReturn(exitVelocity, ReturnSeconds, Mathf.Min((elapsed - DropSeconds) / ReturnSeconds, 1f));
                slash.DrawPackedCutFlames(offset, halfHeight, 1f - Mathf.SmoothStep(0.27f, 0.52f, elapsed));
            }, slash.Tick, aimSeconds: 0.52f);
            var hit = ApplyFirstCutAsync(boss, damage, flight);
            await Task.WhenAll(flight, hit);
            if (split.DeathPlayback is { } death)
                await death;
        }
        finally
        {
            arena.SoulInputLocked = false;
            if (GodotObject.IsInstanceValid(box.Node))
                box.Node.QueueFree();
            if (DanmakuArenaHost.Arena == arena && arena.SplitSouls == null)
            {
                arena.SetDefaultChromeVisible(true);
                arena.ResetOuterSize();
            }
            DanmakuVantomScytheAim.Release(boss.Creature);
        }
    }

    private static async Task ApplyFirstCutAsync(Vantom boss, int damage, Task? flight = null)
    {
        VantomDanmakuMoves.MarkDismembered(boss);
        var players = boss.CombatState?.Players
            .Select(player => player.Creature).Where(creature => creature.IsAlive).ToArray();
        if (players is not { Length: > 0 })
            return;

        var damageGeneration = DanmakuDeathSource.BeginDanmakuDamage();
        try
        {
            // 单次普通攻击结算，绕开躲弹／擦弹判定，仍让力量、虚弱、格挡等照常生效。
            await DamageCmd.Attack(damage)
                .FromMonster(boss)
                .WithNoAttackerAnim()
                .Execute(null);
        }
        finally
        {
            DanmakuDeathSource.EndDanmakuDamage(damageGeneration);
        }

        // 伤口卡预览占据画面中央，等小框飞回头顶再弹出。
        if (flight != null)
            await flight;
        await CardPileCmd.AddToCombatAndPreview<Wound>(
            players, PileType.Discard, VantomDanmakuMoves.FirstDismemberWounds, null);
    }

    private static Rect2 CenteredBox(Vector2 center, Vector2 size) =>
        new(center - size * 0.5f, size);

    // Godot 的 Y 轴向下，二次项让小框越落越快。
    private static Vector2 DropOffset(float t) =>
        new(OutwardPx * t, InitialDropPx * t + AcceleratedDropPx * t * t);

    private static async Task<bool> WaitAsync(
        DanmakuArena arena, Vantom boss, float seconds, Action<float>? progress = null, Action<float>? tick = null,
        float aimSeconds = float.PositiveInfinity)
    {
        var elapsed = 0f;
        while (DanmakuArenaHost.Arena == arena && boss.Creature.IsAlive && !DanmakuDeathPresentationGate.IsBlocking)
        {
            var t = Mathf.Min(1f, elapsed / seconds);
            progress?.Invoke(t);
            if (t >= 1f)
                return true;

            var delta = await DanmakuFrameWait.NextClampedDeltaAsync();
            if (DanmakuArenaHost.Arena != arena)
                return false;
            if (elapsed < aimSeconds)
                DanmakuVantomScytheAim.PinToArenaX(boss.Creature);
            tick?.Invoke(delta);
            elapsed += delta;
        }
        return false;
    }
}
