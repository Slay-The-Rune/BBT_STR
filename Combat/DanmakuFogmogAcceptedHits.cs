namespace BBT_STR.Combat;

/// <summary>雾菇已接受命中的账本。快照、幂等标记和完成任务均独立于弹体及弹场。</summary>
internal sealed class DanmakuFogmogAcceptedHits<T> where T : notnull
{
    private sealed class Entry(T snapshot)
    {
        internal readonly T Snapshot = snapshot;
        internal readonly TaskCompletionSource Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Started;
    }

    private readonly Dictionary<int, Entry> _hits = [];
    private readonly TaskCompletionSource _settled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int? _expected;
    private Exception? _failure;

    internal Task Settled => _settled.Task;

    internal int Count => _hits.Count;

    internal void Accept(int index, T snapshot)
    {
        if (_failure != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(_failure).Throw();
        if (index < 0 || (_expected is int count && index >= count))
            throw new InvalidOperationException("雾菇命中序号超出结束标记的范围。");
        if (_hits.TryGetValue(index, out var existing))
        {
            if (!EqualityComparer<T>.Default.Equals(existing.Snapshot, snapshot))
                throw new InvalidOperationException("同一雾菇命中的不可变快照发生冲突。");
            return;
        }
        _hits.Add(index, new Entry(snapshot));
    }

    internal Task ApplyOnceAsync(int index, T snapshot, Func<T, Task> apply)
    {
        Accept(index, snapshot);
        var entry = _hits[index];
        if (!entry.Started)
        {
            // 在第一次 await 前占用；重复动作只等待同一个完成任务。
            entry.Started = true;
            _ = Apply(entry, apply);
        }
        return entry.Done.Task;
    }

    private async Task Apply(Entry entry, Func<T, Task> apply)
    {
        try
        {
            await apply(entry.Snapshot);
            entry.Done.TrySetResult();
            TrySettle();
        }
        catch (Exception error)
        {
            entry.Done.TrySetException(error);
            Fail(error);
        }
    }

    internal void Seal(int expected)
    {
        if (_failure != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(_failure).Throw();
        if (expected < 0 || (_expected.HasValue && _expected != expected)
            || _hits.Keys.Any(index => index >= expected))
            throw new InvalidOperationException("雾菇结束标记与已接受的命中不一致。");
        _expected = expected;
        TrySettle();
    }

    /// <summary>协议错误或战斗取消是终止失败，绝不通过补齐数量伪装为成功。</summary>
    internal void Fail(Exception error)
    {
        _failure ??= error;
        _settled.TrySetException(_failure);
        foreach (var hit in _hits.Values)
            hit.Done.TrySetException(_failure);
    }

    private void TrySettle()
    {
        if (_expected is int count && _hits.Count == count
            && _hits.Values.All(hit => hit.Done.Task.IsCompletedSuccessfully))
            _settled.TrySetResult();
    }
}
