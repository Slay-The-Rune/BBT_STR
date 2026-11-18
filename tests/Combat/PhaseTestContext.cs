using System.Collections.Concurrent;

/// <summary>Runs phase continuations on one thread, as the game scene does.</summary>
internal sealed class PhaseTestContext : SynchronizationContext
{
    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();

    public override void Post(SendOrPostCallback callback, object? state) => _queue.Add((callback, state));

    internal static void Run(Func<Task> scenario)
    {
        var previous = Current;
        var context = new PhaseTestContext();
        SetSynchronizationContext(context);
        try
        {
            var work = scenario();
            while (!work.IsCompleted)
            {
                if (!context._queue.TryTake(out var next, TimeSpan.FromSeconds(10)))
                    throw new InvalidOperationException("No phase test continuation was posted.");
                next.Callback(next.State);
            }
            work.GetAwaiter().GetResult();
        }
        finally
        {
            SetSynchronizationContext(previous);
        }
    }
}
