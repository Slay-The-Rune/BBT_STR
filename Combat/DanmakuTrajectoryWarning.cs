using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// 轨迹预警（红线）：<b>0.2s</b> 红线 + 音效；无感叹号。供 <c>id=2</c> 井字格等 pattern。
/// </summary>
internal static class DanmakuTrajectoryWarning
{
    internal const float DurationSeconds = 0.2f;

    internal const float LineWidth = 2f;

    private static readonly Color LineColor = Colors.Red;

    /// <summary>线段预警：起点、终点、持续时长（默认 0.2s）。</summary>
    internal readonly record struct Spec(Vector2 Start, Vector2 End, float DurationSeconds = DurationSeconds);

    internal static Spec HorizontalLine(float y, Rect2 bounds, float durationSeconds = DurationSeconds) =>
        new(
            new Vector2(bounds.Position.X, y),
            new Vector2(bounds.Position.X + bounds.Size.X, y),
            durationSeconds);

    internal static Spec VerticalLine(float x, Rect2 bounds, float durationSeconds = DurationSeconds) =>
        new(
            new Vector2(x, bounds.Position.Y),
            new Vector2(x, bounds.Position.Y + bounds.Size.Y),
            durationSeconds);

    internal static Task PlayAsync(Control parent, Spec spec) =>
        PlayAllAsync(parent, [spec]);

    internal static Task PlayInArenaAsync(Spec spec)
    {
        var interior = DanmakuArenaHost.Arena?.Interior;
        return interior == null ? Task.CompletedTask : PlayAsync(interior, spec);
    }

    internal static async Task PlayAllAsync(Control parent, IReadOnlyList<Spec> specs)
    {
        if (specs.Count == 0 || !GodotObject.IsInstanceValid(parent))
            return;

        var active = new List<ActiveLine>(specs.Count);
        foreach (var spec in specs)
        {
            if (spec.DurationSeconds <= 0f)
                continue;

            active.Add(CreateActiveLine(parent, spec));
        }

        if (active.Count == 0)
            return;

        DanmakuCombatSounds.PlayAlert();

        try
        {
            while (active.Count > 0)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                if (!GodotObject.IsInstanceValid(parent))
                    return;

                var delta = await parent.AwaitProcessFrame();
                if (DanmakuDeathPresentationGate.IsBlocking)
                    continue;

                for (var i = active.Count - 1; i >= 0; i--)
                {
                    if (!active[i].Tick(delta))
                        active.RemoveAt(i);
                }
            }
        }
        finally
        {
            foreach (var line in active)
                line.Dispose();
        }
    }

    /// <summary>
    /// 和 <see cref="PlayAllAsync"/> 同一条红线，端点可以跟着改。
    /// 出现时播放 <c>alert.wav</c>，和井字格直线预警是同一声。
    /// </summary>
    internal sealed class LiveLine : IDisposable
    {
        private readonly Line2D _line;

        private LiveLine(Line2D line) => _line = line;

        internal static LiveLine? TryShow(Control parent)
        {
            if (!GodotObject.IsInstanceValid(parent))
                return null;

            var line = MakeLine();
            parent.AddChildSafely(line);
            DanmakuCombatSounds.PlayAlert();
            return new LiveLine(line);
        }

        internal void Set(Vector2 start, Vector2 end)
        {
            if (GodotObject.IsInstanceValid(_line))
                _line.Points = [start, end];
        }

        public void Dispose()
        {
            if (GodotObject.IsInstanceValid(_line))
                _line.QueueFree();
        }
    }

    private static ActiveLine CreateActiveLine(Control parent, Spec spec)
    {
        var line = MakeLine();
        line.Points = [spec.Start, spec.End];
        parent.AddChildSafely(line);
        return new ActiveLine(line, spec.DurationSeconds);
    }

    private static Line2D MakeLine() =>
        new()
        {
            Name = "TrajectoryWarning",
            ZIndex = 3,
            Position = Vector2.Zero,
            Width = LineWidth,
            DefaultColor = LineColor,
            Antialiased = true,
        };

    private sealed class ActiveLine
    {
        private readonly Line2D _line;
        private readonly float _durationSeconds;
        private float _elapsed;

        internal ActiveLine(Line2D line, float durationSeconds)
        {
            _line = line;
            _durationSeconds = durationSeconds;
        }

        internal bool Tick(float delta)
        {
            _elapsed += delta;
            if (_elapsed >= _durationSeconds)
            {
                Dispose();
                return false;
            }

            return true;
        }

        internal void Dispose()
        {
            if (GodotObject.IsInstanceValid(_line))
                _line.QueueFree();
        }
    }
}
