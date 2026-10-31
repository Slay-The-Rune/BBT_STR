using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=46</c> <c>d=0</c> 甩动。规格 tip <c>3769a39b741a317559859b104e7100a2eeb189e7</c>。
/// 有伙伴：伙伴立刻向上飞出屏幕，然后红色蛇尾在框角贴边扫 90°，伙伴勾在尾尖上跟着走。
/// 没有伙伴：只做这一扫，不飞人，也不把人勾在尾尖。
/// 顺时针还是逆时针由贴着的那一角（那条边）决定，两支共用同一次扫尾。
/// </summary>
internal static class DanmakuSlitheringStranglerLashPattern
{
    internal const int PatternId = 46;

    /// <summary>tip 写立刻向上飞出屏幕，没写秒数。起飞没有前摇，这段只是飞出画面的时间。</summary>
    private const float PartnerFlySeconds = 0.35f;

    /// <summary>身体原点要高过画面顶边这么多。立绘多半从原点往下画，留够整只离开屏幕。</summary>
    private const float PartnerClearancePx = 480f;

    internal static async Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            DanmakuSlitheringStrangler.PlayAttack(enemy, "Attack");
            var self = DanmakuRubyRaiderAnchors.TryCenterField(enemy);
            var damage = Math.Max(0, damagePerBullet);
            if (DanmakuSlitheringStrangler.HasLivingPartner(enemy))
                await RunWithPartnerAsync(field, bounds, enemy, self, damage);
            else
                await RunSweepAsync(field, bounds, enemy, self, damage, followTip: null);
        }
        finally
        {
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task RunWithPartnerAsync(
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        Vector2? selfField,
        int damage)
    {
        var partner = DanmakuSlitheringStrangler.NearestLivingPartner(enemy, selfField);
        var ride = partner == null ? null : PartnerRide.TryBind(partner);
        try
        {
            if (ride != null)
                await ride.FlyUpOffScreenAsync();

            await RunSweepAsync(
                field,
                bounds,
                enemy,
                selfField,
                damage,
                ride == null ? null : ride.PlaceCenter);
        }
        finally
        {
            ride?.Restore();
        }
    }

    private static async Task RunSweepAsync(
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        Vector2? selfField,
        int damage,
        Action<Vector2>? followTip)
    {
        DanmakuSlitheringStranglerBullets.PlanCornerSweep(
            bounds,
            selfField,
            out var pivot,
            out var start,
            out var sweep,
            out var length);
        var tail = DanmakuSlitheringStranglerBullets.CreateTail(pivot, start, sweep, length, damage);
        if (field.Spawn(tail, enemy) == null)
            return;

        if (DanmakuSlitheringStranglerBullets.TryGetTip(tail, out var tip))
            followTip?.Invoke(tip);

        var timeout = DanmakuSlitheringStranglerBullets.TailWindupSeconds
            + DanmakuSlitheringStranglerBullets.TailSweepSeconds
            + DanmakuSlitheringStranglerBullets.TailRecoverSeconds
            + 0.35f;
        var elapsed = 0f;
        while (elapsed < timeout)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            if (!field.AnyUnconsumed(bullet => ReferenceEquals(bullet, tail)))
                return;

            if (DanmakuSlitheringStranglerBullets.TryGetTip(tail, out tip))
                followTip?.Invoke(tip);

            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    private static bool IsFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }

    /// <summary>把伙伴立绘先送出画面，再让身体中心贴着蛇尾尖端。</summary>
    private sealed class PartnerRide
    {
        private readonly NCreature _creature;
        private readonly Node2D _visuals;
        private readonly Vector2 _home;
        private readonly Vector2 _centerOffsetScreen;
        private readonly int _homeZ;
        private bool _restored;

        private PartnerRide(NCreature creature, Node2D visuals, Vector2 home, Vector2 centerOffsetScreen)
        {
            _creature = creature;
            _visuals = visuals;
            _home = home;
            _centerOffsetScreen = centerOffsetScreen;
            _homeZ = creature.ZIndex;
        }

        internal static PartnerRide? TryBind(Creature partner)
        {
            if (partner.Monster == null)
                return null;

            var creature = NCombatRoom.Instance?.GetCreatureNode(partner);
            var visuals = creature?.Visuals as Node2D;
            if (creature == null || visuals == null
                || !GodotObject.IsInstanceValid(creature)
                || !GodotObject.IsInstanceValid(visuals))
                return null;

            Node2D? marker = creature.GetNodeOrNull<Node2D>("%CenterPos")
                ?? creature.FindChild("CenterPos", recursive: true, owned: false) as Node2D;
            var centerScreen = marker != null && GodotObject.IsInstanceValid(marker)
                ? marker.GetGlobalTransformWithCanvas().Origin
                : visuals.GetGlobalTransformWithCanvas().Origin;
            var originScreen = visuals.GetGlobalTransformWithCanvas().Origin;
            return new PartnerRide(creature, visuals, visuals.Position, centerScreen - originScreen);
        }

        internal async Task FlyUpOffScreenAsync()
        {
            if (!Alive())
                return;

            // 框画在房间末尾、同级 Z 为 0。抬一层，飞出和勾在尾尖时才不会被框盖住。
            _creature.ZIndex = _homeZ + 1;
            var parentToScreen = _creature.GetGlobalTransformWithCanvas();
            var start = parentToScreen * _visuals.Position;
            var view = _visuals.GetViewportRect();
            var target = new Vector2(start.X, view.Position.Y - PartnerClearancePx);
            var elapsed = 0f;
            while (elapsed < PartnerFlySeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!Alive())
                    return;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                elapsed += dt;
                var t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(elapsed / PartnerFlySeconds, 0f, 1f));
                PlaceScreen(start.Lerp(target, t));
            }
        }

        internal void PlaceCenter(Vector2 fieldTip)
        {
            if (!Alive())
                return;

            var centerScreen = DanmakuCoordBridge.TryBulletFieldToGlobal(fieldTip);
            if (centerScreen is not { } screen)
                return;

            _creature.ZIndex = _homeZ + 1;
            PlaceScreen(screen - _centerOffsetScreen);
        }

        internal void Restore()
        {
            if (_restored)
                return;

            _restored = true;
            if (GodotObject.IsInstanceValid(_visuals))
                _visuals.Position = _home;

            if (GodotObject.IsInstanceValid(_creature))
                _creature.ZIndex = _homeZ;
        }

        private void PlaceScreen(Vector2 screen)
        {
            if (!Alive())
                return;

            _visuals.Position = _creature.GetGlobalTransformWithCanvas().AffineInverse() * screen;
        }

        private bool Alive() =>
            GodotObject.IsInstanceValid(_creature) && GodotObject.IsInstanceValid(_visuals);
    }
}
