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
    private const float PackedSize = 72f;
    private const float WrapSeconds = 0.28f;
    private const float WarnSeconds = 0.72f;
    private const float ControlSeconds = 0.9f;

    internal static async Task RunAsync(Vantom boss)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
        {
            await ApplyFirstCutAsync(boss);
            return;
        }

        arena.SetSoulsInputEnabled(false);
        DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Red);
        arena.BindSoulsToPlayers();
        arena.ClearFrameOverrides();
        arena.SetOrangeFrame(false);
        arena.SetOuterSize(DanmakuSplitSoulSession.OuterSize(DanmakuSplitSoulSession.BattleGap));
        arena.ApplyLayoutOffset(Vector2.Zero);
        arena.SetDefaultChromeVisible(false);

        var center = arena.BulletCoordinateBounds.GetCenter();
        var fullBox = CenteredBox(center, DanmakuArena.ArenaSize);
        var packedBox = CenteredBox(center, PackedSize);
        foreach (var soul in arena.Souls)
        {
            soul.ClearSpriteRotation();
            soul.ResetArenaScale();
            soul.Node.Position = center - soul.GetVisibleHeartBoundsInNode().GetCenter();
        }

        var box = new DanmakuSplitSoulFrame(arena.Interior, isLeft: true);
        box.Node.ZIndex = -1;
        using var slash = new DanmakuVantomBoxSplitHost(arena, center.X, -90f, 1f);
        try
        {
            box.SetRect(fullBox, DanmakuArena.FrameBorderWidth);
            if (!await WaitAsync(arena, boss, WrapSeconds, t =>
                box.SetRect(CenteredBox(center, Mathf.Lerp(DanmakuArena.ArenaSize, PackedSize, t)),
                    DanmakuArena.FrameBorderWidth)))
                return;

            slash.BeginWarning();
            if (!await WaitAsync(arena, boss, WarnSeconds, tick: slash.Tick))
                return;

            DanmakuVantomDismemberPattern.PlaySlashPresentation(
                boss, settleChargedIdle: true, setClimaxMusic: true, slash.Slash);
            DanmakuCombatSounds.PlayKnightBoxBreak();
            box.Node.Hide();
            var split = new DanmakuSplitSoulSession(arena, boss.Creature, persistent: true);
            var open = split.OpenFromCutAsync(packedBox);
            var hit = ApplyFirstCutAsync(boss);
            // 刀落地的短暂特效继续播放，伤口与分离动画同时结算。
            await WaitAsync(arena, boss, 0.2f, tick: slash.Tick);
            await Task.WhenAll(open, hit);
            if (split.DeathPlayback is { } playback)
            {
                await playback;
                return;
            }

            if (DanmakuArenaHost.Arena == arena && boss.Creature.IsAlive && !DanmakuDeathPresentationGate.IsBlocking)
            {
                arena.SetSoulsInputEnabled(true);
                await WaitAsync(arena, boss, ControlSeconds);
            }

            if (split.DeathPlayback is { } death)
                await death;
        }
        finally
        {
            if (GodotObject.IsInstanceValid(box.Node))
                box.Node.QueueFree();
            if (DanmakuArenaHost.Arena == arena && arena.SplitSouls == null)
                arena.SetDefaultChromeVisible(true);
            DanmakuVantomScytheAim.Release(boss.Creature);
        }
    }

    private static async Task ApplyFirstCutAsync(Vantom boss)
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
            await DamageCmd.Attack(VantomDanmakuMoves.FirstDismemberDamage)
                .FromMonster(boss)
                .WithNoAttackerAnim()
                .Execute(null);
        }
        finally
        {
            DanmakuDeathSource.EndDanmakuDamage(damageGeneration);
        }

        await CardPileCmd.AddToCombatAndPreview<Wound>(
            players, PileType.Discard, VantomDanmakuMoves.FirstDismemberWounds, null);
    }

    private static Rect2 CenteredBox(Vector2 center, float size) =>
        new(center - Vector2.One * size * 0.5f, Vector2.One * size);

    private static async Task<bool> WaitAsync(
        DanmakuArena arena, Vantom boss, float seconds, Action<float>? progress = null, Action<float>? tick = null)
    {
        var elapsed = 0f;
        while (DanmakuArenaHost.Arena == arena && boss.Creature.IsAlive && !DanmakuDeathPresentationGate.IsBlocking)
        {
            var t = Mathf.Min(1f, elapsed / seconds);
            progress?.Invoke(t * t * (3f - 2f * t));
            if (t >= 1f)
                return true;

            var delta = await DanmakuFrameWait.NextClampedDeltaAsync();
            if (DanmakuArenaHost.Arena != arena)
                return false;
            DanmakuVantomScytheAim.PinToArenaX(boss.Creature);
            tick?.Invoke(delta);
            elapsed += delta;
        }
        return false;
    }
}
