namespace BBT_STR.Combat;

/// <summary>
/// Real combat owns the default state. An editor frame runs synchronously on the
/// main thread with its own state for each controller, including all of its effects.
/// Nothing is copied from combat or restored into it. Never flow a preview into
/// deferred callbacks, network handlers, or tasks.
/// </summary>
internal sealed partial class SoulSimulation
{
    [ThreadStatic] private static SoulSimulation? _current;
    private readonly Dictionary<Type, object> _controllers = new();

    internal static SoulSimulation? Practice => _current;
    internal static bool IsPractice => _current != null;

    internal static T State<T>() where T : class, new()
    {
        if (_current is not { } preview) return Live<T>.Value;
        if (!preview._controllers.TryGetValue(typeof(T), out var controller))
            preview._controllers.Add(typeof(T), controller = new T());
        return (T)controller;
    }

    private static class Live<T> where T : class, new()
    {
        internal static readonly T Value = new();
    }

    internal Scope Enter() => new(this);

    internal readonly ref struct Scope
    {
        private readonly SoulSimulation? _previous;
        internal Scope(SoulSimulation simulation)
        {
            _previous = _current;
            _current = simulation;
        }

        public void Dispose() => _current = _previous;
    }
}
