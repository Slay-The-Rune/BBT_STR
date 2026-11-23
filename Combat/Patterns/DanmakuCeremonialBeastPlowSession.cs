using System.Runtime.ExceptionServices;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>一次横冲直撞或咆哮分身的弹场引用、接触命中和演出资源。</summary>
internal sealed class DanmakuCeremonialBeastPlowSession(
    DanmakuArena arena, DanmakuSoul soul, MonsterModel enemy, DanmakuCeremonialBeastRig rig) : IDisposable
{
    private static DanmakuCeremonialBeastPlowSession? _hitstopOwner;
    private static DanmakuCeremonialBeastPlowSession? _hitShiftOwner;

    private readonly List<DanmakuCeremonialBeastRig> _clones = [];
    private readonly Dictionary<DanmakuCeremonialBeastRig, float> _spineSpeeds = [];
    private readonly HashSet<DanmakuBullet> _stars = [];
    private readonly List<Task> _contacts = [];
    private Action<bool>? _restorePresentation;
    private int? _fieldGeneration;
    private bool _disposed;

    internal DanmakuArena Arena { get; } = arena;
    internal DanmakuSoul Soul { get; } = soul;
    internal DanmakuCeremonialBeastRig Rig { get; } = rig;
    internal DanmakuCeremonialBeastHitFx HitFx { get; } = new();

    private DanmakuBulletField Field => Arena.BulletField;
    private bool OwnsLiveField => _fieldGeneration is int generation
        && DanmakuArenaHost.IsAttachedArena(Arena) && Field.IsSimulationLive(generation);

    internal void BeginSimulation(Action<bool>? restorePresentation = null)
    {
        Field.ConfigureBounds(Arena.BulletCoordinateBounds);
        // BeginSimulation 先增加引用再连接回调。连接失败时也要归还已取得的引用。
        _fieldGeneration = Field.SimulationGeneration;
        Field.BeginSimulation(enemy, Soul);
        _restorePresentation = restorePresentation;
    }

    internal void QueueContact(Creature player, int damage, string site, uint ordinal) =>
        _contacts.Add(DanmakuBulletResolveAction.ResolveContactAsync(player, enemy, damage, site, ordinal));

    internal async Task WaitForContactsAsync()
    {
        var contacts = Task.WhenAll(_contacts);
        try
        {
            await contacts.WaitAsync(DanmakuPhase.WorkCancellation);
            _contacts.Clear();
        }
        catch when (contacts.IsFaulted)
        {
            _ = contacts.Exception;
            _contacts.Clear();
            throw;
        }
    }

    internal bool IsCurrentSimulation => OwnsLiveField && DanmakuArenaHost.IsCurrentArena(Arena);

    internal bool SpawnStar(DanmakuBullet bullet, string site, uint ordinal)
    {
        if (!IsCurrentSimulation || Field.SpawnAt(bullet, enemy, site, ordinal) is not { } spawned)
            return false;

        _stars.Add(spawned);
        return true;
    }

    internal bool HasStars => OwnsLiveField && Field.AnyUnconsumed(_stars.Contains);

    internal DanmakuCeremonialBeastRig? OwnClone(DanmakuCeremonialBeastRig? clone)
    {
        if (clone == null)
            return null;

        if (clone.IsValid)
        {
            _clones.Add(clone);
            return clone;
        }

        clone.Restore();
        return null;
    }

    internal void ReleaseClone(DanmakuCeremonialBeastRig clone)
    {
        if (!_clones.Remove(clone))
            return;

        try
        {
            if (_spineSpeeds.Remove(clone, out var speed))
                clone.SetSpineTimeScale(speed);
        }
        finally
        {
            clone.Restore();
        }
    }

    internal void SetSpineTimeScale(DanmakuCeremonialBeastRig target, float speed)
    {
        if (!_spineSpeeds.ContainsKey(target) && target.GetSpineTimeScale() is float original)
            _spineSpeeds.Add(target, original);

        target.SetSpineTimeScale(speed);
    }

    internal void SetHitstop(bool active)
    {
        if (active)
        {
            _hitstopOwner = this;
            DanmakuOrangeSoulGameplay.Hitstop = true;
        }
        else if (_hitstopOwner == this)
        {
            _hitstopOwner = null;
            if (OwnsLiveField)
                DanmakuOrangeSoulGameplay.Hitstop = false;
        }
    }

    internal void SetHitShiftX(float pixels)
    {
        if (pixels != 0f)
        {
            _hitShiftOwner = this;
            DanmakuOrangeSoulGameplay.SetHitShiftX(Soul, pixels);
        }
        else if (_hitShiftOwner == this)
        {
            _hitShiftOwner = null;
            if (OwnsLiveField)
                DanmakuOrangeSoulGameplay.SetHitShiftX(Soul, 0f);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        ExceptionDispatchInfo? failure = null;
        void Cleanup(Action action)
        {
            try { action(); }
            catch (Exception ex) { failure ??= ExceptionDispatchInfo.Capture(ex); }
        }

        if (_restorePresentation is { } restore)
            Cleanup(() => restore(IsCurrentSimulation));
        Cleanup(() => SetHitstop(false));
        Cleanup(() => SetHitShiftX(0f));
        foreach (var (target, speed) in _spineSpeeds)
            Cleanup(() => target.SetSpineTimeScale(speed));
        _spineSpeeds.Clear();

        // 先移除自己发出的星弹，再释放分身和真身的绘制资源。
        if (_stars.Count != 0 && OwnsLiveField)
            Cleanup(() => Field.RemoveBulletsWhere(_stars.Contains));
        _stars.Clear();
        foreach (var clone in _clones)
            Cleanup(clone.Restore);
        _clones.Clear();
        Cleanup(Rig.Restore);
        Cleanup(HitFx.Clear);
        if (OwnsLiveField)
            Cleanup(Field.EndSimulation);
        _fieldGeneration = null;

        foreach (var contact in _contacts)
            _ = ObserveContactAsync(contact);
        failure?.Throw();
    }

    private static async Task ObserveContactAsync(Task contact)
    {
        try { await contact; }
        catch (OperationCanceledException) { }
        catch (Exception ex) { MainFile.Logger.Warn($"仪式兽接触结算退出时发生异常：{ex}"); }
    }
}
