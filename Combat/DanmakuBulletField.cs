using BBT_STR.Powers;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕容器：逻辑边界对齐可玩区，但 <b>不裁剪</b> 框外精灵（见 <see cref="DanmakuArena.BulletCoordinateBounds"/>）。
/// </summary>
internal sealed class DanmakuBulletField
{
    private readonly List<(DanmakuBullet Data, Control Node)> _entries = [];

    private readonly DanmakuRubyRaiderBolts _rubyRaiderBolts = new();

    private readonly List<DanmakuGrazeTarget> _grazeTargets = [];

    private Callable? _processFrameCallable;

    private SceneTree? _processFrameTree;

    private bool _simulationActive;

    private bool _simulationPaused;
    internal Func<bool>? BlockSimulation { get; set; }

    /// <summary>并行 pattern 共用一场 simulation；仅首启/末关做全量清场。</summary>
    private int _simulationLeaseCount;

    private MonsterModel? _attacker;

    private DanmakuSoul? _soul;

    private readonly Dictionary<DanmakuBulletKey, DanmakuBullet> _networkReplicas = [];
    private readonly Dictionary<MonsterModel, DanmakuBulletNetworkState.Emission> _fallbackEmissions = [];

    private ulong _lastSignalTickMsec;

    internal Control Node { get; }
    internal CyanTargets? PracticeTargets { get; set; }
    internal bool CyanLesson => PracticeTargets?.Lesson == true;

    internal void SamplePracticeTargets(float frame, bool freeze)
    {
        if (PracticeTargets is not { } targets) return;
        targets.SetFrame(frame, freeze);
        foreach (var (data, node) in _entries)
        {
            if (data.Consumed || data.CyanReserved || data.TypeId != CyanTargets.Pearl) continue;
            targets.Sample(data);
            if (freeze) DanmakuBulletVisual.SyncFromData(node, data);
        }
    }

    private DanmakuBulletField(Control node) => Node = node;

    internal static DanmakuBulletField Create()
    {
        var node = new Control
        {
            Name = "BulletField",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = false,
            ZIndex = 0,
        };
        return new DanmakuBulletField(node);
    }

    internal bool HasActiveBullets => _entries.Count > 0;

    internal bool IsSimulationActive => _simulationActive;

    internal int SimulationGeneration { get; private set; }

    internal bool IsSimulationLive(int generation) =>
        _simulationActive && SimulationGeneration == generation
        && GodotObject.IsInstanceValid(Node) && Node.IsInsideTree();

    internal bool AnyUnconsumed(Func<DanmakuBullet, bool> match)
    {
        foreach (var (data, _) in _entries)
        {
            if (!data.Consumed && !data.CyanReserved && match(data))
                return true;
        }

        return false;
    }

    internal void ForEachUnconsumed(Action<DanmakuBullet> action)
    {
        foreach (var (data, _) in _entries)
        {
            if (!data.Consumed && !data.CyanReserved)
                action(data);
        }
    }

    internal void CollectDebugHitboxes(Action<Rect2> add, Action<Vector2, Vector2, float>? addOriented = null)
    {
        foreach (var (data, _) in _entries)
        {
            if (data.Consumed || data.CyanReserved)
                continue;

            if (data.SpinyToadSpike is { } spike)
            {
                if (data.Damage > 0)
                {
                    if (addOriented != null)
                    {
                        var (spikeCenter, spikeSize, spikeAngle) = spike.GetSweptHitbox(data);
                        addOriented(spikeCenter, spikeSize, spikeAngle);
                    }
                    else
                        add(data.GetHitbox());
                }

                continue;
            }

            if (addOriented != null
                && DanmakuRubyRaiderBullets.TryGetOrientedHitbox(data, out var center, out var size, out var rotation))
            {
                addOriented(center, size, rotation);
                continue;
            }

            data.CollectDebugHitboxes(add);
        }

        DanmakuPhrogInfectionHost.CollectDebugHitboxes(add);
        DanmakuPhrogUnderCoverHost.CollectDebugHitboxes(add);
    }

    /// <summary>可玩区逻辑边界（碰撞 / 渐隐判定）；位置可超出此矩形。</summary>
    internal Rect2 PlayableBounds { get; private set; }

    internal void ConfigureBounds(Rect2 playableBounds)
    {
        PlayableBounds = playableBounds;
        Node.Position = Vector2.Zero;
        // 节点尺寸仅作参考；未开启 ClipContents，框外弹幕仍可绘制。
        Node.Size = playableBounds.Size;
    }

    /// <param name="soul">本地参与判定的 soul；为 null 时仅播弹幕（旁观、不碰撞/擦弹）。</param>
    internal void BeginSimulation(MonsterModel attacker, DanmakuSoul? soul)
    {
        _simulationLeaseCount++;
        if (_simulationLeaseCount == 1)
        {
            _simulationActive = true;
            SetFrameSignalConnected(true);
            _rubyRaiderBolts.Restore(this);
        }

        _attacker = attacker;
        if (DanmakuBulletResolveAction.UsesActionQueue || DanmakuCyanSoulGameplay.IsActive)
        {
            if (DanmakuBulletResolveAction.UsesActionQueue)
                DanmakuBulletResolveAction.EnsureActionHook();
            if (DanmakuBulletNetworkState.PatternEmission == null
                && DanmakuBulletNetworkState.BeginEmission(attacker, -1, 0) is { } fallback)
                _fallbackEmissions[attacker] = fallback;
        }
        if (soul != null)
            _soul = soul;

        DanmakuPhrogInfectionHost.OnSimulationBegan(this, attacker);
        DanmakuPhrogUnderCoverHost.OnSimulationBegan(this, attacker);
    }

    /// <summary>死亡演出结束后从 arena 移除 soul 时，避免每帧访问已释放节点。</summary>
    internal void DetachSoulIfMatches(DanmakuSoul soul)
    {
        if (_soul == soul)
            _soul = null;
    }

    internal void PauseSimulation() => _simulationPaused = true;

    internal void EndSimulation()
    {
        if (_simulationLeaseCount <= 0)
            return;

        _simulationLeaseCount--;
        if (_simulationLeaseCount > 0)
            return;

        _rubyRaiderBolts.Capture(this);
        ForceEndSimulation();
    }

    /// <summary>强制清场（开框重置 / 战斗结束）；忽略租约。</summary>
    internal void ForceEndSimulation()
    {
        SimulationGeneration++;
        _simulationLeaseCount = 0;
        _simulationActive = false;
        _simulationPaused = false;
        BlockSimulation = null;

        if (_soul != null && GodotObject.IsInstanceValid(_soul.Node))
            _soul.GrazeAppear.Reset();

        _attacker = null;
        _soul = null;
        _networkReplicas.Clear();
        _fallbackEmissions.Clear();
        _grazeTargets.Clear();

        if (GodotObject.IsInstanceValid(Node))
        {
            SetFrameSignalConnected(false);
            Clear();
        }

        // 上下蛆虫堆挂在框上，不走弹列表。并行招式共用租约时，须等最后一场结束再拆。
        DanmakuPhrogUnderCoverHost.Dispose();
    }

    internal void Clear()
    {
        foreach (var (_, bulletNode) in _entries)
        {
            if (GodotObject.IsInstanceValid(bulletNode))
                bulletNode.QueueFree();
        }

        _entries.Clear();
        _networkReplicas.Clear();
        _grazeTargets.Clear();
        DanmakuSoulPushSolids.Clear();
    }

    internal void RegisterGrazeTarget(DanmakuGrazeTarget target)
    {
        if (!_grazeTargets.Contains(target))
            _grazeTargets.Add(target);
    }

    internal void UnregisterGrazeTarget(DanmakuGrazeTarget target) =>
        _grazeTargets.Remove(target);

    internal DanmakuBullet? Spawn(DanmakuBullet bullet, MonsterModel? damageSource, string site) =>
        SpawnCore(bullet, damageSource, site, null);

    internal DanmakuBullet? SpawnAt(DanmakuBullet bullet, MonsterModel source, string site, uint ordinal) =>
        SpawnCore(bullet, source, site, ordinal);

    private DanmakuBullet? SpawnCore(
        DanmakuBullet bullet, MonsterModel? damageSource, string site, uint? ordinal)
    {
        if (!_simulationActive || !GodotObject.IsInstanceValid(Node))
            return null;

        var emission = DanmakuBulletNetworkState.PatternEmission;
        bullet.DamageSource ??= damageSource ?? emission?.Source ?? _attacker;
        if ((DanmakuBulletResolveAction.UsesActionQueue || DanmakuCyanSoulGameplay.IsActive) && bullet.FogmogContact == null
            && bullet.DamageSource is { } source && source.Creature.CombatState is { } combat)
        {
            var network = DanmakuBulletNetworkState.For(combat);
            network.RememberSource(source);
            emission ??= _fallbackEmissions.GetValueOrDefault(source);
            bullet.NetworkKey ??= ordinal is uint planned
                ? emission?.At(site, planned, bullet)
                : emission?.Next(site, bullet);
            if (bullet.NetworkKey is { } key && network.IsConsumed(key))
                bullet.Consumed = true;
        }

        // 先对这次发射尝试编号，使时停时跳过绘制的弹也占自己的序号。
        if (_simulationPaused || DanmakuTimeStopController.IsActive)
            return null;

        if (bullet.Consumed)
            return bullet;

        var bulletNode = DanmakuBulletVisual.Create(bullet);
        Node.AddChildSafely(bulletNode);
        _entries.Add((bullet, bulletNode));
        if (bullet.NetworkKey is { } replicaKey)
            _networkReplicas[replicaKey] = bullet;
        return bullet;
    }

    internal DanmakuBullet? TryGetReplica(DanmakuBulletKey key) => _networkReplicas.GetValueOrDefault(key);

    // The practice viewport has its own field, no combat, collisions or frame subscription.
    internal void AddPracticeTarget(DanmakuBullet data, uint ordinal)
    {
        if (!SoulSimulation.IsPractice) return;
        data.NetworkKey = new DanmakuBulletKey(default, 0, ordinal);
        var node = DanmakuBulletVisual.Create(data);
        Node.AddChild(node);
        _entries.Add((data, node));
    }

    internal CyanProjectile?[] ReserveCyanRoute(CyanLink[] path)
    {
        var targets = new CyanProjectile?[path.Length];
        foreach (var (data, node) in _entries)
        {
            if (data.Consumed || data.NetworkKey is not { } key) continue;
            for (var i = 0; i < path.Length; i++)
            {
                if (key != path[i].Target.Key) continue;
                data.CyanReserved = true;
                targets[i] = new CyanProjectile(data, node, (int)key.Ordinal);
                break;
            }
        }
        return targets;
    }

    internal void ReadCutTargets(List<CyanTarget> targets, DanmakuBulletNetworkState? network)
    {
        targets.Clear();
        foreach (var (data, node) in _entries)
        {
            if (data.NetworkKey is not { } key || !DanmakuBulletParticipation.CanCut(data)
                || network?.CanCut(key) == false || !node.Visible || node.Modulate.A <= 0) continue;
            var center = data.GetHitbox().GetCenter();
            if (PlayableBounds.HasPoint(center))
                targets.Add(new CyanTarget(key, center));
        }
    }

    internal void CollectLandingHazards(DanmakuSoul soul, Rect2 hitbox, List<Rect2> hazards)
    {
        hazards.Clear();
        foreach (var (b, _) in _entries)
        {
            if (b.Consumed || (soul.BoundPlayerNetId is ulong id &&
                (b.HitPlayerNetIds.Contains(id) || b.SharedHitPlayers?.Contains(id) == true))) continue;
            if ((DanmakuBulletParticipation.CanDealDamage(b) && TouchesSoul(b, hitbox))
                || (DanmakuBulletParticipation.CanShrinkSoul(b) && DanmakuShrinkWaveBullet.TouchesSoul(b, hitbox)))
                hazards.Add(b.GetHitbox());
        }
    }

    private void OnProcessFrameSignal()
    {
        if (!GodotObject.IsInstanceValid(Node))
        {
            SetFrameSignalConnected(false);
            return;
        }

        var now = Time.GetTicksMsec();
        var delta = _lastSignalTickMsec == 0 ? 1.0 / 60.0 : Math.Min(0.1, (now - _lastSignalTickMsec) / 1000.0);
        _lastSignalTickMsec = now;
        var impactScale = DanmakuCyanSoulGameplay.ImpactScale();
        if (impactScale == 0) return;
        delta *= impactScale;
        // Match NextClampedDeltaAsync while the chain owns part of the wave.
        // Quantised millisecond deltas would slowly separate the two sets of pearls.
        if (PracticeTargets != null && DanmakuCyanSoulGameplay.Cuts is { Finishing: true })
            delta = Math.Min(DanmakuFrameWait.MaxDeltaSeconds,
                DanmakuTimingLock.ToUnscaledDelta((float)Node.GetProcessDeltaTime()) * impactScale);
        var deltaF = (float)delta;

        if (_simulationActive && !DanmakuTimeStopController.IsActive
            && !DanmakuDeathPresentationGate.IsBlocking
            && !DanmakuBlueSoulGameplay.IsDashFreezeActive)
            DanmakuArenaShift.Tick(DanmakuArenaHost.Arena, deltaF);

        if (!_simulationActive
            || _simulationPaused || BlockSimulation?.Invoke() == true
            || DanmakuTimeStopController.IsActive
            || DanmakuDeathPresentationGate.IsBlocking
            || DanmakuBlueSoulGameplay.IsDashFreezeActive)
            return;

        if (DanmakuCyanSoulGameplay.IsActive)
            DanmakuCyanSoulGameplay.Cuts?.TickTail(deltaF);
        DanmakuPhrogInfectionHost.Tick(this, deltaF);
        DanmakuPhrogUnderCoverHost.Tick(this);

        if (_entries.Count > 0)
        {
            TickMovement(delta);
            if (_soul != null)
                _soul.ResolvePushSolids();
            DanmakuGreenSoulGameplay.DestroyBlockedBullets(this);
            TickCollisions();
            TickShrinkContacts();
            TickMaggotXContacts(deltaF);
        }

        TickGraze();
    }

    private void TickMovement(double delta)
    {
        var fieldBounds = PlayableBounds;
        var deltaF = (float)delta;
        DanmakuInkletBallBullet.TickAll(this, deltaF);

        for (var i = _entries.Count - 1; i >= 0; i--)
        {
            var (data, bulletNode) = _entries[i];
            if (data.CyanReserved) continue;
            if (data.Consumed || data.FogmogContact?.CanCollide == false)
            {
                RemoveAt(i, bulletNode);
                continue;
            }

            if (data.Knowledge != null) continue; // the room-space path compensates for the moving frame
            if (data.TypeId == CyanTargets.Pearl)
            {
                DanmakuBulletVisual.SyncFromData(bulletNode, data);
                continue;
            }

            if (data.FogmogContact != null)
            {
                // 雾菇从框外开始冲撞，位置由 runner 搬移；不得被普通弹的越界规则提前清掉。
                // 命中、格挡、动作结束和眼睛死亡均由 Contact 控制回收。
                DanmakuBulletVisual.SyncFromData(bulletNode, data);
                continue;
            }

            if (Patterns.DanmakuMyteProjectiles.TryTick(this, data, deltaF, fieldBounds, _soul, out var removeMyte))
            {
                if (removeMyte)
                    RemoveAt(i, bulletNode);
                else
                    DanmakuBulletVisual.SyncFromData(bulletNode, data);
                continue;
            }

            if (data.SpinyToadSpike is { } spike)
            {
                if (spike.Tick(data, deltaF, fieldBounds))
                    RemoveAt(i, bulletNode);
                else
                    spike.SyncVisual(bulletNode, data);

                continue;
            }

            if (data.TypeId == DanmakuInkletBallBullet.TypeId)
            {
                DanmakuInkletBallBullet.SyncVisual(bulletNode, data);
                continue;
            }

            if (data.TypeId == DanmakuKnifeFanBullet.TypeId)
            {
                DanmakuKnifeFanBullet.TickMotion(data, deltaF);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuKnifeFanBullet.TickLifetime(data, fieldBounds, deltaF))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.TypeId == DanmakuShrinkWaveBullet.TypeId)
            {
                DanmakuShrinkWaveBullet.TickMotion(data, fieldBounds, deltaF);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuShrinkWaveBullet.TickLifetime(data, deltaF))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.TypeId == DanmakuAcidGoopBullet.TypeId)
            {
                DanmakuAcidGoopBullet.TickMotion(data, deltaF);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuAcidGoopBullet.TickLifetime(data, fieldBounds, deltaF))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.TypeId == DanmakuNibbitScratchBullet.TypeId)
            {
                DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuNibbitScratchBullet.TickLifetime(data, deltaF))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.TypeId == DanmakuEffigyZSleepBullet.TypeId)
            {
                if (DanmakuEffigyZSleepBullet.TickLifetime(data, deltaF))
                {
                    RemoveAt(i, bulletNode);
                    continue;
                }

                DanmakuBulletVisual.SyncFromData(bulletNode, data);
                continue;
            }

            if (data.TypeId == DanmakuRotatingSlashBeamBullet.TypeId)
            {
                if (DanmakuRotatingSlashBeamBullet.TickLifetime(data, deltaF))
                {
                    data.RotatingSlashRuntime?.Visual?.Dispose();
                    RemoveAt(i, bulletNode);
                    continue;
                }

                continue;
            }

            if (data.TypeId == DanmakuCubexLaserBullet.TypeId)
            {
                if (DanmakuCubexLaserBullet.ShouldExpire(data))
                {
                    RemoveAt(i, bulletNode);
                    continue;
                }

                DanmakuCubexLaserBullet.TickMotion(data);
                continue;
            }

            if (data.TypeId == DanmakuSlimeTackleBullet.TypeId)
            {
                DanmakuSlimeTackleBullet.TickMotion(data);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);
                continue;
            }

            if (data.TypeId == DanmakuSlimeTwigBullet.TypeId)
                continue;

            if (data.TypeId == DanmakuSlimeGoopBullet.TypeId)
            {
                DanmakuSlimeGoopBullet.TickMotion(data, deltaF, fieldBounds);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuSlimeGoopBullet.ShouldSplit(data, fieldBounds))
                {
                    DanmakuSlimeGoopBullet.SpawnSplitPieces(this, data, fieldBounds);
                    data.Consumed = true;
                    RemoveAt(i, bulletNode);
                    continue;
                }

                if (DanmakuSlimeGoopBullet.TickLifetime(data))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.TypeId == DanmakuMaggotBullet.TypeId)
            {
                DanmakuMaggotBullet.TickMotion(data, deltaF);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuMaggotBullet.TickLifetime(data, fieldBounds, deltaF))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.TypeId == DanmakuMaggotSurgeBullet.TypeId
                || data.TypeId == DanmakuMaggotSurgeBullet.VolumeTypeId)
            {
                DanmakuMaggotSurgeBullet.TickMotion(data, deltaF);
                if (data.TypeId == DanmakuMaggotSurgeBullet.TypeId)
                    DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuMaggotSurgeBullet.TickLifetime(data, fieldBounds, deltaF))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.TypeId == DanmakuMaggotXBullet.TypeId)
            {
                DanmakuMaggotXBullet.TickMotion(data, deltaF);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuMaggotXBullet.TickLifetime(data, fieldBounds, deltaF))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.TypeId == DanmakuJaxEnergyBallBullet.TypeId)
            {
                if (DanmakuJaxEnergyBallBullet.TickMotion(data, deltaF, fieldBounds))
                {
                    RemoveAt(i, bulletNode);
                    continue;
                }

                DanmakuBulletVisual.SyncFromData(bulletNode, data);
                continue;
            }

            if (data.TypeId == DanmakuFlyconidSporeBullet.TypeId)
            {
                DanmakuFlyconidSporeBullet.TickMotion(data, deltaF);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuFlyconidSporeBullet.TickLifetime(data, fieldBounds, deltaF))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.TypeId == DanmakuCeremonialBeastDeathStarBullet.TypeId)
            {
                DanmakuSoul? deathStarSoul = null;
                if (data.DeathStarRuntime?.HeartPath == null && _soul != null && TryPrepareSoulForTick())
                    deathStarSoul = _soul;
                DanmakuCeremonialBeastDeathStarBullet.TickMotion(data, deltaF, deathStarSoul);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuCeremonialBeastDeathStarBullet.TickLifetime(data, fieldBounds, deltaF))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.TypeId == DanmakuCeremonialBeastCryStarBullet.TypeId)
            {
                // 中带星回卷时仍需保留；边框星沿当前框边循环滚动，参与伤害判定。
                DanmakuCeremonialBeastCryStarBullet.TickMotion(data, deltaF, fieldBounds);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);
                continue;
            }

            if (data.TypeId == DanmakuCeremonialBeastRubbleBullet.TypeId)
            {
                if (DanmakuCeremonialBeastRubbleBullet.TickMotion(data, deltaF, fieldBounds))
                {
                    data.Consumed = true;
                    RemoveAt(i, bulletNode);
                    continue;
                }

                DanmakuBulletVisual.SyncFromData(bulletNode, data);
                continue;
            }

            if (data.TypeId == DanmakuWrigglerWalkerBullet.TypeId)
            {
                DanmakuWrigglerWalkerBullet.TickMotion(data, deltaF);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);
                continue;
            }

            if (data.TypeId == DanmakuMawlerStrikeBullet.TypeId)
            {
                DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuMawlerStrikeBullet.TickLifetime(data, deltaF))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.TypeId == DanmakuVineShamblerGraspingVinesBullet.TypeId)
            {
                if (DanmakuVineShamblerGraspingVinesBullet.TickMotion(data, deltaF))
                {
                    RemoveAt(i, bulletNode);
                    continue;
                }

                DanmakuBulletVisual.SyncFromData(bulletNode, data);
                continue;
            }

            if (data.TypeId == DanmakuSlitheringStranglerBullets.TailTypeId)
            {
                if (DanmakuSlitheringStranglerBullets.Tick(data, deltaF))
                {
                    RemoveAt(i, bulletNode);
                    continue;
                }

                DanmakuBulletVisual.SyncFromData(bulletNode, data);
                continue;
            }

            if (data.TypeId == DanmakuSlitheringStranglerPiston.TypeId)
            {
                if (DanmakuSlitheringStranglerPiston.Tick(data, deltaF))
                {
                    RemoveAt(i, bulletNode);
                    continue;
                }

                DanmakuBulletVisual.SyncFromData(bulletNode, data);
                continue;
            }

            if (data.TypeId == DanmakuVantomInkDotBullet.TypeId)
            {
                DanmakuVantomInkDotBullet.TickMotion(data, deltaF);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuVantomInkDotBullet.TickLifetime(data, fieldBounds))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.TypeId == DanmakuVantomLanceBullet.TypeId)
            {
                DanmakuVantomLanceBullet.TickMotion(data, deltaF);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuVantomLanceBullet.TickLifetime(data, deltaF))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.TypeId == DanmakuRubyRaiderAimBullet.TypeId)
            {
                DanmakuRubyRaiderAimBullet.Tick(data, deltaF, _soul);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);
                continue;
            }

            if (data.TypeId == DanmakuRubyRaiderHoundBullet.TypeId)
            {
                Vector2? soulCenter = null;
                if (_soul != null && GodotObject.IsInstanceValid(_soul.Node))
                    soulCenter = SoulRectInField().GetCenter();

                if (DanmakuRubyRaiderHoundBullet.Tick(data, deltaF, soulCenter))
                    RemoveAt(i, bulletNode);
                else
                    DanmakuBulletVisual.SyncFromData(bulletNode, data);

                continue;
            }

            if (DanmakuRubyRaiderBullets.IsRuby(data.TypeId))
            {
                if (DanmakuRubyRaiderBullets.Tick(data, deltaF))
                    RemoveAt(i, bulletNode);
                else
                    DanmakuBulletVisual.SyncFromData(bulletNode, data);

                continue;
            }

            if (data.TypeId == DanmakuKnightToothBullet.TypeId)
            {
                DanmakuKnightToothBullet.TickMotion(data, deltaF);
                DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuKnightToothBullet.TickLifetime(data, fieldBounds, deltaF))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.TypeId == DanmakuEffigyMiniBullet.TypeId)
            {
                DanmakuBulletVisual.SyncFromData(bulletNode, data);
                continue;
            }

            if (data.TypeId == DanmakuShrinkerEaterBullet.TypeId)
                continue;

            if (data.OutOfBoundsFadeSeconds.HasValue)
            {
                data.Position += data.Velocity * deltaF;
                DanmakuBulletVisual.SyncFromData(bulletNode, data);

                if (DanmakuBulletOutOfBoundsLifetime.Tick(data, fieldBounds, deltaF))
                    RemoveAt(i, bulletNode);

                continue;
            }

            if (data.BowlbugSpitRuntime != null)
                data.BowlbugSpitRuntime.Elapsed += deltaF;

            var velocityChange = data.Acceleration * deltaF;
            data.Position += (data.Velocity + velocityChange * 0.5f) * deltaF;
            data.Velocity += velocityChange;
            if (data.BowlbugHoney?.Tick(data, deltaF) == true)
            {
                data.Consumed = true;
                RemoveAt(i, bulletNode);
                continue;
            }
            DanmakuBulletVisual.SyncFromData(bulletNode, data);

            if (IsOffScreen(data))
                RemoveAt(i, bulletNode);
        }

        if (deltaF <= 0 || PracticeTargets != null || !DanmakuCyanSoulGameplay.IsActive || DanmakuCyanSoulGameplay.Charges == 0)
            return;
        foreach (var (data, _) in _entries)
        {
            if (data.Velocity == Vector2.Zero && data.CyanPreviousPosition is { } previous)
                data.CyanTangent = (data.Position - previous) / deltaF;
            data.CyanPreviousPosition = data.Position;
        }
    }

    private void TickCollisions()
    {
        if (_soul == null || !TryPrepareSoulForTick())
            return;

        var playerNetId = _soul.BoundPlayerNetId;
        if (playerNetId is not ulong netId)
            return;

        var creature = TryGetCreature(netId);
        if (creature == null)
            return;

        var soulHitbox = SoulRectInField();

        for (var i = _entries.Count - 1; i >= 0; i--)
        {
            var (data, bulletNode) = _entries[i];
            if (data.Consumed)
                continue;

            if (DanmakuGreenSoulGameplay.IntersectsShield(data))
                continue;

            if (!DanmakuBulletParticipation.CanDealDamage(data))
                continue;

            if (!TouchesSoul(data, soulHitbox))
                continue;

            var attacker = data.DamageSource ?? _attacker;
            if (attacker == null)
                continue;

            DanmakuBulletCollision.TryResolveHit(data, netId, creature, attacker);

            if (data.Consumed)
                RemoveAt(i, bulletNode);
        }
    }

    private static bool TouchesSoul(DanmakuBullet data, Rect2 hitbox) => data.TypeId switch
    {
        DanmakuRotatingSlashBeamBullet.TypeId => DanmakuRotatingSlashBeamBullet.TouchesSoul(data, hitbox),
        DanmakuMaggotSurgeBullet.VolumeTypeId => DanmakuMaggotSurgeBullet.TouchesSoul(data, hitbox),
        DanmakuVineShamblerGraspingVinesBullet.TypeId => DanmakuVineShamblerGraspingVinesBullet.TouchesSoul(data, hitbox),
        DanmakuSlimeTwigBullet.TypeId => DanmakuSlimeTwigBullet.TouchesSoul(data, hitbox),
        DanmakuSlitheringStranglerBullets.TailTypeId => DanmakuSlitheringStranglerBullets.TouchesSoul(data, hitbox),
        DanmakuInkletBallBullet.TypeId when DanmakuInkletRain.UsesPreciseHit(data) => DanmakuInkletRain.Touches(data, hitbox),
        _ => DanmakuBulletCollision.Intersects(data, hitbox),
    };

    private void TickShrinkContacts()
    {
        if (_soul == null || !TryPrepareSoulForTick())
            return;

        var playerNetId = _soul.BoundPlayerNetId;
        if (playerNetId is not ulong netId)
            return;

        var soulHitbox = SoulRectInField();

        foreach (var (data, _) in _entries)
        {
            if (data.Consumed || !DanmakuBulletParticipation.CanShrinkSoul(data))
                continue;

            if (DanmakuShrinkWaveBullet.TouchesSoul(data, soulHitbox))
                DanmakuShrinkWaveBullet.TryApplyShrinkTouch(data, _soul.ActiveHalf, netId, soulHitbox);
            else
                DanmakuShrinkWaveBullet.EndShrinkTouch(data, netId);
        }
    }

    private void TickMaggotXContacts(float delta)
    {
        if (_soul == null || !TryPrepareSoulForTick())
            return;

        var playerNetId = _soul.BoundPlayerNetId;
        if (playerNetId is not ulong netId)
            return;

        var creature = TryGetCreature(netId);
        if (creature == null)
            return;

        foreach (var (data, bulletNode) in _entries)
        {
            if (data.Consumed || data.TypeId != DanmakuMaggotXBullet.TypeId)
                continue;

            var attacker = data.DamageSource ?? _attacker;
            if (attacker == null)
                continue;

            DanmakuMaggotXBullet.TickAttach(data, _soul.ActiveHalf, creature, attacker, delta);
            DanmakuBulletVisual.SyncFromData(bulletNode, data);
        }
    }

    private void TickGraze()
    {
        if (_soul == null || !TryPrepareSoulForTick())
            return;

        var playerNetId = _soul.BoundPlayerNetId;
        if (playerNetId is not ulong netId)
            return;

        var activeSoul = _soul.ActiveHalf;
        if (DanmakuInvulnerability.IsInvulnerable(netId, Time.GetTicksMsec()))
        {
            activeSoul.GrazeAppear.NotifyGrazing(false);
            return;
        }

        var maskHitbox = DanmakuGraze.GetMaskHitbox(SoulRectInField());
        var isGrazing = false;
        var totalAwarded = 0f;
        var anyFirstGraze = false;

        foreach (var (data, _) in _entries)
        {
            if (!DanmakuBulletParticipation.CanGraze(data))
                continue;

            if (!TouchesGraze(data, maskHitbox))
                continue;

            isGrazing = true;

            if (!data.HasEnteredGrazeMask)
            {
                data.HasEnteredGrazeMask = true;
                totalAwarded += DanmakuGraze.FirstEntryTp(data.GrazePoints);
                anyFirstGraze = true;
                if (data.Knowledge is { } word) word.GrazeCue();
                else DanmakuCombatSounds.PlayGraze();
            }
            else
            {
                totalAwarded += DanmakuGraze.PerFrameTp(data.GrazePoints);
            }
        }

        Rect2? parentMask = null;
        foreach (var target in _grazeTargets)
        {
            if (target.GrazePoints <= 0f)
                continue;

            var mask = target.InSoulParentSpace
                ? (parentMask ??= DanmakuGraze.GetMaskHitbox(activeSoul.GetHitbox()))
                : maskHitbox;
            if (!DanmakuBulletCollision.Intersects(mask, target.GetHitbox()))
                continue;

            isGrazing = true;

            if (!target.HasEnteredGrazeMask)
            {
                target.HasEnteredGrazeMask = true;
                totalAwarded += DanmakuGraze.FirstEntryTp(target.GrazePoints);
                anyFirstGraze = true;
                if (target.OnFirstGraze is { } cue) cue();
                else DanmakuCombatSounds.PlayGraze();
            }
            else
            {
                totalAwarded += DanmakuGraze.PerFrameTp(target.GrazePoints);
            }
        }

        if (totalAwarded > 0f)
        {
            totalAwarded = BetPower.ApplyGrazeBonus(totalAwarded, netId);
            DanmakuTensionPoints.AddInternal(totalAwarded, netId);
        }

        activeSoul.GrazeAppear.NotifyGrazing(isGrazing);

        if (anyFirstGraze)
            activeSoul.GrazeAppear.NotifyFirstGrazeReward();
    }

    private static bool TouchesGraze(DanmakuBullet data, Rect2 mask) => data.TypeId switch
    {
        DanmakuShrinkWaveBullet.TypeId => DanmakuShrinkWaveBullet.TouchesSoul(data, mask),
        DanmakuRotatingSlashBeamBullet.TypeId => DanmakuRotatingSlashBeamBullet.TouchesGraze(data, mask),
        DanmakuMaggotSurgeBullet.VolumeTypeId => DanmakuMaggotSurgeBullet.TouchesSoul(data, mask),
        DanmakuVineShamblerGraspingVinesBullet.TypeId => DanmakuVineShamblerGraspingVinesBullet.TouchesGraze(data, mask),
        DanmakuSlimeTwigBullet.TypeId => DanmakuSlimeTwigBullet.TouchesGraze(data, mask),
        DanmakuSlitheringStranglerBullets.TailTypeId => DanmakuSlitheringStranglerBullets.TouchesGraze(data, mask),
        DanmakuSlitheringStranglerPiston.TypeId => DanmakuSlitheringStranglerPiston.TouchesGraze(data, mask),
        DanmakuInkletBallBullet.TypeId when DanmakuInkletRain.UsesPreciseHit(data) => DanmakuInkletRain.Touches(data, mask),
        _ => DanmakuBulletCollision.Intersects(data, mask),
    };

    /// <summary>
    /// Soul hitbox in bullet-field space. Same numbers as <see cref="DanmakuSoul.GetHitbox"/>
    /// while the soul and the field share the interior. After Cry's close-up reparent the soul
    /// can sit on another host; mapping through the canvas keeps graze and hits on the heart
    /// when FakeCam flips and the wide arena comes back.
    /// </summary>
    private Rect2 SoulRectInField() => SoulRectInField(_soul!.ActiveHalf);

    internal Rect2 SoulRectInField(DanmakuSoul soul)
    {
        var local = soul.GetHitbox();
        var soulParent = soul.Node.GetParent() as CanvasItem;
        if (soulParent == null || !GodotObject.IsInstanceValid(soulParent) || !GodotObject.IsInstanceValid(Node))
            return local;

        var fieldParent = Node.GetParent() as CanvasItem;
        if (soulParent == fieldParent
            && Mathf.IsZeroApprox(Node.Position.X)
            && Mathf.IsZeroApprox(Node.Position.Y)
            && Mathf.IsZeroApprox(Node.Rotation)
            && Node.Scale.IsEqualApprox(Vector2.One))
            return local;

        try
        {
            var soulXf = soulParent.GetGlobalTransformWithCanvas();
            var toField = Node.GetGlobalTransformWithCanvas().AffineInverse();
            var p0 = toField * (soulXf * local.Position);
            var p1 = toField * (soulXf * new Vector2(local.End.X, local.Position.Y));
            var p2 = toField * (soulXf * local.End);
            var p3 = toField * (soulXf * new Vector2(local.Position.X, local.End.Y));
            var min = p0;
            var max = p0;
            Include(p1, ref min, ref max);
            Include(p2, ref min, ref max);
            Include(p3, ref min, ref max);
            var size = max - min;
            if (size.X < 1f || size.Y < 1f)
                return local;

            return new Rect2(min, size);
        }
        catch (Exception)
        {
            return local;
        }
    }

    private static void Include(Vector2 point, ref Vector2 min, ref Vector2 max)
    {
        min.X = Mathf.Min(min.X, point.X);
        min.Y = Mathf.Min(min.Y, point.Y);
        max.X = Mathf.Max(max.X, point.X);
        max.Y = Mathf.Max(max.Y, point.Y);
    }

    private float? TryGetSoulCenterX()
    {
        if (_soul == null || !TryPrepareSoulForTick())
            return null;

        return _soul.ActiveHalf.GetTrailSampleCenter().X;
    }

    private bool TryPrepareSoulForTick()
    {
        if (_soul == null)
            return false;

        if (!CanSoulParticipate(_soul))
        {
            if (!GodotObject.IsInstanceValid(_soul.Node))
                _soul = null;
            return false;
        }

        return true;
    }

    private static bool CanSoulParticipate(DanmakuSoul soul)
    {
        if (!soul.ParticipatesInDanmaku)
            return false;

        if (!GodotObject.IsInstanceValid(soul.Node) || !soul.Node.Visible)
            return false;

        if (soul.BoundPlayerNetId is not ulong netId)
            return false;

        var creature = TryGetCreature(netId);
        return creature is { IsDead: false };
    }

    private static Creature? TryGetCreature(ulong playerNetId)
    {
        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        var player = combatState?.Players.FirstOrDefault(p => p.NetId == playerNetId);
        return player?.Creature;
    }

    private bool IsOffScreen(DanmakuBullet bullet)
    {
        var bounds = PlayableBounds;
        var margin = Mathf.Max(bullet.VisualSize.X, bullet.CullMargin);
        return bullet.Position.X > bounds.Size.X + margin
            || bullet.Position.X + bullet.VisualSize.X < -margin
            || bullet.Position.Y > bounds.Size.Y + margin
            || bullet.Position.Y + bullet.VisualSize.Y < -margin;
    }

    /// <summary>黄魂射击等：摧毁与矩形相交且可消的敌弹。</summary>
    internal int DestroyBulletsIntersecting(Rect2 hitbox, bool allowIndestructible = false) =>
        DestroyBulletsWhere(
            data => (allowIndestructible || !data.Indestructible) && data.GetHitbox().Intersects(hitbox));

    internal int DestroyBulletsWhere(Func<DanmakuBullet, bool> match, Action<DanmakuBullet>? onDestroyed = null)
    {
        var destroyed = 0;
        for (var i = _entries.Count - 1; i >= 0; i--)
        {
            var (data, bulletNode) = _entries[i];
            if (data.Consumed || data.CyanReserved)
                continue;

            if (!match(data))
                continue;

            onDestroyed?.Invoke(data);
            data.Consumed = true;
            RemoveAt(i, bulletNode);
            destroyed++;
        }

        return destroyed;
    }

    /// <summary>清掉指定类型的弹（并行招式尚未 EndSimulation 时，只收自己的弹）。</summary>
    internal int RemoveByTypeId(string typeId) => RemoveBulletsWhere(data => data.TypeId == typeId);

    /// <summary>移除匹配的弹及节点，包括刚结算、尚未移除的弹。</summary>
    internal int RemoveBulletsWhere(Func<DanmakuBullet, bool> match)
    {
        var removed = 0;
        for (var i = _entries.Count - 1; i >= 0; i--)
        {
            var (data, bulletNode) = _entries[i];
            if (!match(data))
                continue;

            data.Consumed = true;
            RemoveAt(i, bulletNode);
            removed++;
        }

        return removed;
    }

    private void RemoveAt(int index, Control bulletNode)
    {
        if ((uint)index < (uint)_entries.Count)
        {
            var data = _entries[index].Data;
            if (data.NetworkKey is { } key)
                _networkReplicas.Remove(key);
        }

        _entries.RemoveAt(index);
        if (GodotObject.IsInstanceValid(bulletNode))
            bulletNode.QueueFree();
    }

    private void SetFrameSignalConnected(bool connected)
    {
        if (connected)
        {
            if (!GodotObject.IsInstanceValid(Node) || !Node.IsInsideTree())
                return;

            var tree = Node.GetTree();
            if (tree == null)
                return;

            _processFrameTree = tree;
            _processFrameCallable ??= Callable.From(OnProcessFrameSignal);

            _lastSignalTickMsec = 0;
            if (!tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
                tree.Connect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
            return;
        }

        var disconnectTree = _processFrameTree;
        _processFrameTree = null;
        if (disconnectTree == null || !_processFrameCallable.HasValue)
            return;

        if (disconnectTree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
            disconnectTree.Disconnect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
    }
}
