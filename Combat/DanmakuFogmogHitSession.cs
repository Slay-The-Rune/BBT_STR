using System.Runtime.CompilerServices;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>
/// 雾菇每次弹场的命中结算。会话属于战斗状态，不属于可被清掉的 BulletField；
/// 正常结算须等待结束动作和全部命中；取消或协议失败仍清理渲染并传播异常。
/// </summary>
internal sealed class DanmakuFogmogHitSession
{
    private sealed class CombatSessions
    {
        internal readonly Dictionary<uint, uint> Next = [];
        internal readonly Dictionary<(uint Source, uint Sequence), DanmakuFogmogHitSession> Sessions = [];
    }

    internal readonly record struct Hit(MonsterModel Source, Creature Target, int Damage, bool ApplyDamage);

    private static readonly ConditionalWeakTable<ICombatState, CombatSessions> ByCombat = new();
    // 27 号最多 9 撞，28,3 最多 11 撞；假动作不是接触。上限来自本地设计，不接受网络扩张。
    internal const int MaximumContacts = 11;
    private static readonly TimeSpan DefaultWaitLimit = TimeSpan.FromSeconds(30);
    private static ICombatState? _activeCombat;
    private static CombatManager? _registeredManager;
    private readonly ICombatState _combat;
    private readonly TimeSpan _waitLimit;
    private Exception? _failure;
    private bool _bound;
    private bool _endSent;
    private int _baseDamage;
    private int _contactLimit;
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly DanmakuFogmogAcceptedHits<Hit> _hits = new();
    private readonly List<Contact> _contacts = [];
    private MonsterModel? _source;
    private Player? _owner;
    private Creature? _target;
    private int _submitted;
    private bool _closed;

    internal uint SourceId { get; }
    internal uint Sequence { get; }

    /// <summary>已接受的命中数（含无敌帧内的接触）。结算完成后各端一致。</summary>
    internal int AcceptedHitCount => _hits.Count;

    private DanmakuFogmogHitSession(ICombatState combat, uint sourceId, uint sequence, TimeSpan waitLimit)
    {
        _combat = combat;
        _waitLimit = waitLimit;
        SourceId = sourceId;
        Sequence = sequence;
    }

    internal static DanmakuFogmogHitSession Get(ICombatState combat, uint sourceId, uint sequence,
        TimeSpan? waitLimit = null)
    {
        CheckCombat(combat);
        ObserveCombat(combat);
        var registry = ByCombat.GetValue(combat, static _ => new CombatSessions());
        var key = (sourceId, sequence);
        if (registry.Sessions.TryGetValue(key, out var session))
        {
            session.ThrowIfFailed();
            return session;
        }
        // 仅允许实际存在的怪物及它的下一个本地调用；不缓存任意未来序号。
        if (!combat.Enemies.Any(c => c.CombatId == sourceId && c.Monster != null && !c.IsDead)
            || sequence != registry.Next.GetValueOrDefault(sourceId))
        {
            var error = new InvalidOperationException("雾菇网络动作的来源或会话序号不可能在本地绑定。");
            MainFile.Logger.Error(error.Message);
            throw error;
        }
        var limit = waitLimit ?? DefaultWaitLimit;
        if (limit <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(waitLimit));
        registry.Sessions.Add(key, session = new DanmakuFogmogHitSession(combat, sourceId, sequence, limit));
        return session;
    }

    private static void ObserveCombat(ICombatState combat)
    {
        var manager = CombatManager.Instance!;
        if (!ReferenceEquals(_registeredManager, manager))
        {
            if (_registeredManager != null)
                _registeredManager.CombatEnded -= OnCombatEnded;
            manager.CombatEnded += OnCombatEnded;
            _registeredManager = manager;
        }
        if (!ReferenceEquals(_activeCombat, combat))
            CancelCurrentCombat();
        _activeCombat = combat;
    }

    private static void OnCombatEnded(CombatRoom _) => CancelCurrentCombat();

    internal static void CancelCurrentCombat()
    {
        if (_activeCombat != null && ByCombat.TryGetValue(_activeCombat, out var registry))
            foreach (var session in registry.Sessions.Values)
                session.Abort(new OperationCanceledException("雾菇会话所属战斗已结束或正在清理。"));
    }

    internal static DanmakuFogmogHitSession Begin(MonsterModel source, ulong ownerId, int baseDamage, int contactLimit)
    {
        if (baseDamage < 0 || contactLimit < 0 || contactLimit > MaximumContacts)
            throw new ArgumentOutOfRangeException(nameof(contactLimit), "雾菇本地招式配置超出设计范围。");
        var combat = source.CombatState;
        var registry = ByCombat.GetValue(combat, static _ => new CombatSessions());
        var sourceId = source.Creature.CombatId
            ?? throw new InvalidOperationException("雾菇弹场缺少战斗内怪物编号。");
        var sequence = registry.Next.GetValueOrDefault(sourceId);
        var session = Get(combat, sourceId, sequence);
        try
        {
            session._source = source;
            session._owner = combat.Players.Single(player => player.NetId == ownerId);
            session._target = session._owner.Creature;
            session._baseDamage = baseDamage;
            session._contactLimit = contactLimit;
            session._bound = true;
            registry.Next[sourceId] = checked(sequence + 1);
            session._ready.TrySetResult();
        }
        catch (Exception error) { session.Abort(error); throw; }
        return session;
    }

    private static void CheckCombat(ICombatState combat)
    {
        if (CombatManager.Instance is not { IsInProgress: true }
            || !ReferenceEquals(CombatManager.Instance.DebugOnlyGetState(), combat))
            throw new OperationCanceledException("雾菇动作所属战斗已卸载，不能借用下一场战斗。");
    }

    private void ThrowIfFailed()
    {
        if (_failure != null)
            ExceptionDispatchInfo.Capture(_failure).Throw();
    }

    internal void Abort(Exception error)
    {
        if (_failure != null)
            return;
        _failure = error;
        _closed = true;
        foreach (var contact in _contacts)
            contact.Retire();
        _ready.TrySetException(error);
        _hits.Fail(error);
        MainFile.Logger.Error($"雾菇会话 {SourceId}/{Sequence} 终止：{error.Message}");
    }

    private async Task WaitForAsync(Task task, CancellationToken cancellationToken = default)
    {
        var elapsed = Stopwatch.StartNew();
        try
        {
            while (!task.IsCompleted)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ThrowIfFailed();
                CheckCombat(_combat);
                if (!_bound && !_combat.Enemies.Any(c => c.CombatId == SourceId && c.Monster != null && !c.IsDead))
                    throw new InvalidOperationException("雾菇等待绑定的来源已经不存在。");
                if (elapsed.Elapsed >= _waitLimit)
                    throw new TimeoutException("雾菇绑定或结算等待超过期限，不能视作成功。");
                // 使用真实时间，战斗框被销毁或暂停时也能观察取消，不依赖弹场帧时钟。
                await Task.WhenAny(task, Task.Delay(25));
            }
            cancellationToken.ThrowIfCancellationRequested();
            await task;
            ThrowIfFailed();
            CheckCombat(_combat);
        }
        catch (Exception error)
        {
            Abort(error);
            throw;
        }
    }

    internal Contact CreateContact(int damage, Func<bool> sourceEnabled, Action? onImpact = null)
    {
        ThrowIfFailed();
        if (!_bound || damage != _baseDamage || _contacts.Count >= _contactLimit)
        {
            var error = new InvalidOperationException("雾菇本地接触不符合已绑定的招式。");
            Abort(error);
            throw error;
        }
        var contact = new Contact(this, damage, sourceEnabled, onImpact);
        _contacts.Add(contact);
        return contact;
    }

    internal sealed class Contact(DanmakuFogmogHitSession session, int damage, Func<bool> sourceEnabled, Action? onImpact)
    {
        private bool _expired;
        private bool _accepted;

        internal bool CanCollide => !_expired && !_accepted && !session._closed && sourceEnabled();

        // 到期／眼睛死亡只撤销尚未接受的碰撞，绝不修改已接受的账本记录。
        internal void Retire() => _expired = true;

        internal void NotifyBlocked()
        {
            if (!CanCollide)
                return;
            _expired = true;
            onImpact?.Invoke();
        }

        internal void TryAccept(DanmakuBullet bullet, ulong playerId, Creature target)
        {
            if (!CanCollide || bullet.Consumed || target.IsDead || !ReferenceEquals(target, session._target)
                || session._owner?.NetId != playerId
                || (DanmakuBulletResolveAction.UsesActionQueue && LocalContext.NetId != playerId))
                return;

            _accepted = true;
            onImpact?.Invoke();
            var hit = new Hit(session._source!, target, damage,
                damage > 0 && !DanmakuInvulnerability.IsInvulnerable(target));
            var index = session._submitted++;
            session._hits.Accept(index, hit);
            BBT_STR.Achievements.StrAchievementTracker.NotifyBulletCollision(playerId);
            if (hit.ApplyDamage)
                DanmakuInvulnerability.BeginAfterHit(target);

            if (DanmakuBulletResolveAction.UsesActionQueue)
                RunManager.Instance!.ActionQueueSynchronizer.RequestEnqueue(
                    new DanmakuFogmogResolveGameAction(session._owner!, session, (uint)index, (uint)damage, hit.ApplyDamage));
            else
                TaskHelper.RunSafely(session.ApplyHitAsync(session._owner!, (uint)index, (uint)damage, hit.ApplyDamage));
        }
    }

    private async Task AdmitAsync(Player owner, uint index, uint damage, bool applyDamage, bool end)
    {
        await WaitForAsync(_ready.Task);
        try
        {
            CheckOwner(owner);
            if (end ? index > _contactLimit || damage != 0 || applyDamage
                : index >= _contactLimit || damage != (uint)_baseDamage || (applyDamage && _baseDamage == 0))
                throw new InvalidOperationException("雾菇网络载荷的编号、基础伤害或结束数量不符合本地招式。");
        }
        catch (Exception error)
        {
            Abort(error);
            throw;
        }
    }

    internal async Task ApplyHitAsync(Player owner, uint index, uint damage, bool applyDamage)
    {
        await AdmitAsync(owner, index, damage, applyDamage, end: false);
        var hit = new Hit(_source!, _target!, _baseDamage, applyDamage);
        try
        {
            await _hits.ApplyOnceAsync((int)index, hit, async accepted =>
            {
                CheckCombat(_combat);
                ThrowIfFailed();
                if (accepted.ApplyDamage)
                    await DanmakuBulletHit.TryApplyHitAsync(accepted.Target, accepted.Source, accepted.Damage,
                        trustNetworkApplyDamage: true);
            });
        }
        catch (Exception error)
        {
            Abort(error);
            throw;
        }
    }

    internal async Task MarkEndAsync(Player owner, uint count, uint damage = 0, bool applyDamage = false)
    {
        await AdmitAsync(owner, count, damage, applyDamage, end: true);
        try { _hits.Seal((int)count); }
        catch (Exception error) { Abort(error); throw; }
    }

    private void CheckOwner(Player owner)
    {
        if (owner.NetId != _owner!.NetId)
            throw new InvalidOperationException("雾菇命中与结束标记必须来自本轮独战玩家。");
    }

    internal static async Task WaitBeforeArenaExitAsync(ICombatState combat, CancellationToken cancellationToken)
    {
        if (!ByCombat.TryGetValue(combat, out var registry))
            return;
        foreach (var session in registry.Sessions.Values.Where(s => s._bound).ToArray())
            await session.WaitForAsync(session._hits.Settled, cancellationToken);
    }

    internal async Task SettleAsync()
    {
        ThrowIfFailed();
        _closed = true;
        foreach (var contact in _contacts)
            contact.Retire();
        try
        {
            CheckCombat(_combat);
            if (!_endSent)
            {
                _endSent = true;
                if (!DanmakuBulletResolveAction.UsesActionQueue)
                    _hits.Seal(_submitted);
                else if (LocalContext.NetId == _owner!.NetId)
                    RunManager.Instance!.ActionQueueSynchronizer.RequestEnqueue(
                        new DanmakuFogmogResolveGameAction(_owner, this, (uint)_submitted, 0, false, end: true));
            }
            await WaitForAsync(_hits.Settled);
        }
        catch (Exception error) { Abort(error); throw; }
    }

    /// <summary>正常结算与失败终止都释放本模式的渲染租约；失败仍向外传播。</summary>
    internal async Task FinishPatternAsync(Action releaseSimulation)
    {
        try { await SettleAsync(); }
        finally { releaseSimulation(); }
    }
}
