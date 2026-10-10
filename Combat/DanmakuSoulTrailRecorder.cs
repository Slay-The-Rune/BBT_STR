using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>灵魂移动轨迹：每 20px 采样逻辑点并生成视觉 trace。</summary>
internal sealed class DanmakuSoulTrailRecorder
{
    internal const float SampleSpacingPx = 40f;

    private readonly record struct TrailVisual(Control Node, float PathDistance);

    private readonly List<Vector2> _logicPoints = [];

    private readonly List<TrailVisual> _visuals = [];

    private Vector2 _lastSamplePosition;

    private float _carryDistance;

    private Texture2D? _traceTexture;

    private Vector2 _arenaCenter;

    internal IReadOnlyList<Vector2> LogicPoints => _logicPoints;

    internal void Begin(DanmakuSoul soul, Control visualParent, Vector2 arenaCenter)
    {
        Clear();

        _arenaCenter = arenaCenter;
        _traceTexture = ResourceLoader.Exists(DanmakuBulletAssets.ShrinkerTrace)
            ? GD.Load<Texture2D>(DanmakuBulletAssets.ShrinkerTrace)
            : null;

        var start = soul.GetTrailSampleCenter();
        _logicPoints.Add(start);
        _lastSamplePosition = start;
        _carryDistance = 0f;
        SpawnVisual(visualParent, start);
    }

    internal void Tick(DanmakuSoul soul, Control visualParent)
    {
        var target = soul.GetTrailSampleCenter();
        var segment = target - _lastSamplePosition;
        var segmentLength = segment.Length();
        if (segmentLength <= 0.0001f)
            return;

        var direction = segment / segmentLength;
        _carryDistance += segmentLength;

        while (_carryDistance >= SampleSpacingPx)
        {
            _carryDistance -= SampleSpacingPx;
            var point = target - direction * _carryDistance;
            _logicPoints.Add(point);
            SpawnVisual(visualParent, point);
        }

        _lastSamplePosition = target;
    }

    internal List<Vector2> BuildBeetlePath(Vector2 arenaCenter) =>
        BuildBeetlePath(arenaCenter, _logicPoints);

    internal void ConsumeVisualsPassed(float beetlePathDistance)
    {
        for (var i = _visuals.Count - 1; i >= 0; i--)
        {
            var visual = _visuals[i];
            if (beetlePathDistance < visual.PathDistance)
                continue;

            if (GodotObject.IsInstanceValid(visual.Node))
                visual.Node.QueueFree();

            _visuals.RemoveAt(i);
        }
    }

    internal void Clear()
    {
        _logicPoints.Clear();
        _carryDistance = 0f;

        foreach (var visual in _visuals)
        {
            if (GodotObject.IsInstanceValid(visual.Node))
                visual.Node.QueueFree();
        }

        _visuals.Clear();
    }

    private static List<Vector2> BuildBeetlePath(Vector2 arenaCenter, IReadOnlyList<Vector2> logicPoints)
    {
        var path = new List<Vector2>(1 + logicPoints.Count) { arenaCenter };
        path.AddRange(logicPoints);
        return path;
    }

    private float GetPathDistanceForPoint(Vector2 point)
    {
        _ = point;
        return DanmakuPolylinePath.GetLength(BuildBeetlePath(_arenaCenter, _logicPoints));
    }

    private void SpawnVisual(Control parent, Vector2 center)
    {
        if (_traceTexture == null)
            return;

        var pathDistance = GetPathDistanceForPoint(center);
        var size = _traceTexture.GetSize();
        var node = new Control
        {
            Name = "SoulTrace",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = center - size * 0.5f,
            Size = size,
            ZIndex = 0,
        };

        node.AddChildSafely(new TextureRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = _traceTexture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            Size = size,
        });

        parent.AddChildSafely(node);
        _visuals.Add(new TrailVisual(node, pathDistance));
    }
}
