using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=30</c> <c>d=0</c> 墨宝刺击「墨花」。两波各两滴大墨滴落下，触地后绽一朵三瓣压力花和一滩墨渍。
/// 花瓣点不碰撞。大墨滴按波结算：首次 <c>damagePerBullet</c>（普通 3 / 高进阶 4），之后
/// <see cref="DanmakuInkletConstants.FollowHitDamage"/>。
/// </summary>
internal static class DanmakuInkletJabPattern
{
    internal const int PatternId = 30;

    /// <summary>
    /// 原版 <c>JabMove</c> 的 <c>WithAttackerAnim("Attack", 0.75f)</c>。
    /// 整段招被替换后仍播这一下，不等它结束，避免把弹幕时间轴整体往后推。
    /// </summary>
    internal const string AttackAnim = "Attack";

    private const float Wave1WarnSeconds = 0.30f;

    private const float Wave1LandSeconds = 0.75f;

    private const float Wave2WarnSeconds = 1.90f;

    private const float Wave2LandSeconds = 2.35f;

    private const float PatternEndSeconds = 3.60f;

    private const float MarkerDiameter = 20f;

    private const float HalfGapFraction = 0.18f;

    private const float RoseRadiusFraction = 0.16f;

    private const float PuddleRxFraction = 0.12f;

    private const float PuddleLifetimeSeconds = 1.2f;

    private const float Wave1YFraction = 0.30f;

    private const float Wave2YFraction = 0.05f;

    private const float Wave2RotationDegrees = 60f;

    private const float BaseAxisDegrees = -90f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet);

    private static async Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        DanmakuInkletColumns.Claim(enemy, PatternId);

        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
        {
            DanmakuInkletColumns.Release(enemy);
            return;
        }

        var field = arena.BulletField;
        var layout = DanmakuInkletColumns.Resolve(enemy, arena.BulletCoordinateBounds, arena.LocalSoul);
        var markers = new List<Control>();
        var simulating = false;

        try
        {
            field.BeginSimulation(enemy, arena.LocalSoul);
            simulating = true;
            if (!enemy.Creature.IsDead)
                _ = CreatureCmd.TriggerAnim(enemy.Creature, AttackAnim, 0.75f);

            var firstHit = Math.Max(0, damagePerBullet);
            var elapsed = 0f;
            if (await AdvanceAsync(field, enemy, elapsed, Wave1WarnSeconds) is not float atWarn1)
                return;

            elapsed = atWarn1;
            SpawnWave(field, enemy, layout, wave: 1, firstHit, markers);

            if (await AdvanceAsync(field, enemy, elapsed, Wave1LandSeconds) is not float atLand1)
                return;

            elapsed = atLand1;
            LandWave(field, arena, enemy, layout, wave: 1, markers);

            if (await AdvanceAsync(field, enemy, elapsed, Wave2WarnSeconds) is not float atWarn2)
                return;

            elapsed = atWarn2;
            SpawnWave(field, enemy, layout, wave: 2, firstHit, markers);

            if (await AdvanceAsync(field, enemy, elapsed, Wave2LandSeconds) is not float atLand2)
                return;

            elapsed = atLand2;
            LandWave(field, arena, enemy, layout, wave: 2, markers);

            await AdvanceAsync(field, enemy, elapsed, PatternEndSeconds);
        }
        finally
        {
            FreeMarkers(markers);
            if (GodotObject.IsInstanceValid(field.Node))
            {
                field.DestroyBulletsWhere(bullet =>
                    bullet.InkletDropRuntime?.Owner == enemy || bullet.InkletPetalRuntime?.Owner == enemy);
            }

            if (simulating && IsFieldActive(field))
                field.EndSimulation();

            DanmakuInkletColumns.Release(enemy);
        }
    }

    private static void SpawnWave(
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuInkletColumnLayout layout,
        int wave,
        int firstHit,
        List<Control> markers)
    {
        DanmakuCombatSounds.PlayAlert();
        var group = new DanmakuSettlementGroup(firstHit, DanmakuInkletConstants.FollowHitDamage);
        foreach (var point in LandingPoints(layout, wave))
        {
            markers.Add(CreateMarker(field, point.Landing));
            field.Spawn(
                DanmakuInkletDropBullet.Create(point.Start, point.Landing, wave, enemy, group),
                enemy);
        }
    }

    private static void LandWave(
        DanmakuBulletField field,
        DanmakuArena arena,
        MonsterModel enemy,
        DanmakuInkletColumnLayout layout,
        int wave,
        List<Control> markers)
    {
        field.DestroyBulletsWhere(bullet =>
            bullet.InkletDropRuntime is { } drop && drop.Owner == enemy && drop.Wave == wave);
        FreeMarkers(markers);

        var axis0 = wave == 1 ? BaseAxisDegrees : BaseAxisDegrees + Wave2RotationDegrees;
        var roseRadius = RoseRadiusFraction * layout.PlayableWidth * layout.Scale;
        var puddleRx = PuddleRxFraction * layout.PlayableWidth * layout.Scale;
        foreach (var point in LandingPoints(layout, wave))
        {
            foreach (var petal in DanmakuInkletPetalBullet.CreateFlower(point.Landing, roseRadius, axis0, enemy))
                field.Spawn(petal, enemy);

            DanmakuInkSlip.Spawn(arena, point.Landing, puddleRx, PuddleLifetimeSeconds);
        }
    }

    private static IEnumerable<(Vector2 Start, Vector2 Landing)> LandingPoints(DanmakuInkletColumnLayout layout, int wave)
    {
        var yFraction = wave == 1 ? Wave1YFraction : Wave2YFraction;
        var dx = HalfGap(layout);
        var y = yFraction * layout.PlayableHeight;
        var startY = -layout.PlayableHeight * 0.5f - DanmakuInkletDropBullet.SpawnAbovePlayablePx;
        yield return (
            layout.ToArena(layout.CenterX - dx, startY),
            layout.ToArena(layout.CenterX - dx, y));
        yield return (
            layout.ToArena(layout.CenterX + dx, startY),
            layout.ToArena(layout.CenterX + dx, y));
    }

    /// <summary>
    /// 永远两滴、左右镜像。<c>dx = max(0.18·Wc, D+6)</c>，再夹到 <c>Wc/2 − 9</c>，大墨滴不出列。
    /// </summary>
    private static float HalfGap(DanmakuInkletColumnLayout layout)
    {
        var corridor = DanmakuGuaranteedPath.MinHalfSpacing(
            DanmakuInkletDropBullet.HitDiameter,
            layout.SoulDiameter);
        var dx = Mathf.Max(HalfGapFraction * layout.ColumnWidth, corridor);
        var maxDx = layout.ColumnWidth * 0.5f - DanmakuInkletDropBullet.VisualDiameter * 0.5f;
        if (maxDx < 0f)
            return 0f;

        return Mathf.Min(dx, maxDx);
    }

    private static Control CreateMarker(DanmakuBulletField field, Vector2 center)
    {
        var size = new Vector2(MarkerDiameter, MarkerDiameter);
        var texture = ResourceLoader.Exists(DanmakuRotatingSlashAssets.Marker)
            ? GD.Load<Texture2D>(DanmakuRotatingSlashAssets.Marker)
            : null;
        var marker = new TextureRect
        {
            Name = "InkletMarker",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Size = size,
            Position = center - size * 0.5f,
            ZIndex = 1,
        };
        field.Node.AddChild(marker);
        return marker;
    }

    private static void FreeMarkers(List<Control> markers)
    {
        foreach (var marker in markers)
        {
            if (GodotObject.IsInstanceValid(marker))
                marker.QueueFree();
        }

        markers.Clear();
    }

    private static async Task<float?> AdvanceAsync(
        DanmakuBulletField field,
        MonsterModel enemy,
        float elapsed,
        float target)
    {
        while (elapsed < target)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return null;

            elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
        }

        return elapsed;
    }

    private static bool IsFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
