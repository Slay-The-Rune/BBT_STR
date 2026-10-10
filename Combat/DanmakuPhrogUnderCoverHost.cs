using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

internal enum MaggotBedEdge
{
    Top,
    Bottom,
}

/// <summary>战斗框顶/底蛆虫覆盖循环（<c>under_0</c>～<c>8</c>，横向三份重叠拼接）。</summary>
internal static class DanmakuPhrogUnderCoverHost
{
    internal const int FrameCount = 9;

    internal const int TileCount = 3;

    /// <summary>相邻两份重叠比例（相对单份宽度）。贴图左右有空边，不重叠会露出竖缝。</summary>
    private const float TileOverlap = 0.38f;

    /// <summary>略高出覆盖区，让堆顶更密、接缝被盖住。</summary>
    private const float TileHeightScale = 1.08f;

    private const int FrameStagger = 3;

    internal const float Fps = 12f;

    internal const int Damage = 5;

    internal const float GrazePoints = 2f;

    private const string NodeNamePrefix = "PhrogUnderCover";

    private static readonly List<Bed> Beds = [];

    private static Texture2D[]? _frames;

    private static float _elapsed;

    private static Callable? _processCallable;

    private static SceneTree? _processTree;

    private static ulong _lastTickMsec;

    private static MonsterModel? _attacker;

    internal static bool IsAttached =>
        Beds.Count > 0 && Beds.Exists(static b => b.IsValid);

    internal static void EnsureAttached(DanmakuArena arena, MonsterModel attacker) =>
        EnsureBottom(arena, attacker, arena.Interior.Size.Y / 3f);

    internal static void EnsureBottom(DanmakuArena arena, MonsterModel attacker, float heightPx)
    {
        if (Beds.Count == 1
            && Beds[0].Edge == MaggotBedEdge.Bottom
            && Beds[0].IsValid
            && Beds[0].Root.GetParent() == arena.Interior)
        {
            _attacker = attacker;
            Beds[0].Height = heightPx;
            SyncBed(arena, Beds[0]);
            return;
        }

        Dispose();
        _attacker = attacker;
        AddBed(arena, MaggotBedEdge.Bottom, heightPx);
    }

    internal static void EnsureTopAndBottom(DanmakuArena arena, MonsterModel attacker, float heightPx)
    {
        Dispose();
        _attacker = attacker;
        AddBed(arena, MaggotBedEdge.Top, heightPx);
        AddBed(arena, MaggotBedEdge.Bottom, heightPx);
    }

    internal static void OnSimulationBegan(DanmakuBulletField field, MonsterModel? attacker = null)
    {
        if (attacker != null)
            _attacker = attacker;

        if (!IsAttached)
            return;

        foreach (var bed in Beds)
        {
            if (!bed.IsValid)
                continue;

            field.UnregisterGrazeTarget(bed.Graze);
            bed.Graze.HasEnteredGrazeMask = false;
            field.RegisterGrazeTarget(bed.Graze);
        }
    }

    internal static void Tick(DanmakuBulletField field)
    {
        _ = field;
        if (!IsAttached || _attacker == null)
            return;

        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var soul = arena.LocalSoul;
        if (soul == null || !soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node))
            return;

        if (soul.BoundPlayerNetId is not ulong netId)
            return;

        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        var creature = combatState?.Players.FirstOrDefault(p => p.NetId == netId)?.Creature;
        if (creature == null || creature.IsDead)
            return;

        if (DanmakuInvulnerability.IsInvulnerable(creature))
            return;

        var soulHitbox = soul.GetHitbox();
        foreach (var bed in Beds)
        {
            if (!bed.IsValid)
                continue;

            var hitbox = bed.GetHitbox();
            if (hitbox.Size.X <= 0f || hitbox.Size.Y <= 0f)
                continue;

            if (!DanmakuBulletCollision.Intersects(soulHitbox, hitbox))
                continue;

            TaskHelper.RunSafely(DanmakuBulletHit.TryApplyHitAsync(creature, _attacker, Damage));
            return;
        }
    }

    internal static void CollectDebugHitboxes(Action<Rect2> add)
    {
        foreach (var bed in Beds)
        {
            if (!bed.IsValid)
                continue;

            var rect = bed.GetHitbox();
            if (rect.Size.X > 0f && rect.Size.Y > 0f)
                add(rect);
        }
    }

    internal static void Dispose()
    {
        var field = DanmakuArenaHost.Arena?.BulletField;
        SetProcessConnected(false);
        foreach (var bed in Beds)
        {
            if (field != null)
                field.UnregisterGrazeTarget(bed.Graze);

            if (bed.Root != null && GodotObject.IsInstanceValid(bed.Root))
                bed.Root.QueueFree();
        }

        Beds.Clear();
        _elapsed = 0f;
        _attacker = null;
    }

    private static void AddBed(DanmakuArena arena, MaggotBedEdge edge, float heightPx)
    {
        LoadFrames();
        var interior = arena.Interior;
        var size = new Vector2(interior.Size.X, heightPx);
        var root = new Control
        {
            Name = $"{NodeNamePrefix}_{edge}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = false,
            ZIndex = 1,
            Position = CoverPosition(interior, edge, heightPx),
            Size = size,
        };
        interior.AddChildSafely(root);

        var sprites = new TextureRect[TileCount];
        for (var i = 0; i < TileCount; i++)
        {
            var sprite = new TextureRect
            {
                Name = $"Sprite_{i}",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                FlipH = i % 2 == 1,
                FlipV = edge == MaggotBedEdge.Top,
                ZIndex = i,
            };
            root.AddChildSafely(sprite);
            sprites[i] = sprite;
        }

        var bed = null as Bed;
        bed = new Bed
        {
            Edge = edge,
            Height = heightPx,
            Root = root,
            Sprites = sprites,
            Graze = new DanmakuGrazeTarget
            {
                GrazePoints = GrazePoints,
                GetHitbox = () => bed!.GetHitbox(),
            },
        };
        LayoutTiles(bed, size);
        Beds.Add(bed);
        ApplyFrames();
        SetProcessConnected(true);
    }

    private static Vector2 CoverPosition(Control interior, MaggotBedEdge edge, float heightPx) =>
        edge == MaggotBedEdge.Top
            ? Vector2.Zero
            : new Vector2(0f, interior.Size.Y - heightPx);

    private static Rect2 HitboxFor(MaggotBedEdge edge, float heightPx)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return default;

        var bounds = arena.BulletCoordinateBounds;
        var height = Mathf.Min(heightPx, bounds.Size.Y);
        return edge == MaggotBedEdge.Top
            ? new Rect2(bounds.Position.X, bounds.Position.Y, bounds.Size.X, height)
            : new Rect2(bounds.Position.X, bounds.End.Y - height, bounds.Size.X, height);
    }

    private static void SyncBed(DanmakuArena arena, Bed bed)
    {
        if (!bed.IsValid)
            return;

        var interior = arena.Interior;
        var size = new Vector2(interior.Size.X, bed.Height);
        bed.Root.Position = CoverPosition(interior, bed.Edge, bed.Height);
        bed.Root.Size = size;
        LayoutTiles(bed, size);
    }

    private static void LayoutTiles(Bed bed, Vector2 coverSize)
    {
        var overlap = Mathf.Clamp(TileOverlap, 0.05f, 0.7f);
        var tileW = coverSize.X / (TileCount - (TileCount - 1) * overlap);
        var step = tileW * (1f - overlap);
        var tileH = coverSize.Y * TileHeightScale;
        var y = bed.Edge == MaggotBedEdge.Top ? 0f : coverSize.Y - tileH;
        for (var i = 0; i < TileCount; i++)
        {
            var sprite = bed.Sprites[i];
            if (sprite == null || !GodotObject.IsInstanceValid(sprite))
                continue;

            sprite.Position = new Vector2(i * step, y);
            sprite.Size = new Vector2(tileW, tileH);
        }
    }

    private static void LoadFrames()
    {
        if (_frames != null)
            return;

        _frames = new Texture2D[FrameCount];
        for (var i = 0; i < FrameCount; i++)
        {
            var path = DanmakuBulletAssets.PhrogUnderFrame(i);
            if (ResourceLoader.Exists(path))
                _frames[i] = GD.Load<Texture2D>(path);
        }
    }

    private static void ApplyFrames()
    {
        if (_frames == null)
            return;

        var baseIndex = (int)(_elapsed * Fps) % FrameCount;
        if (baseIndex < 0)
            baseIndex = 0;

        foreach (var bed in Beds)
        {
            if (!bed.IsValid)
                continue;

            for (var i = 0; i < TileCount; i++)
            {
                var sprite = bed.Sprites[i];
                if (sprite == null || !GodotObject.IsInstanceValid(sprite))
                    continue;

                var frameIndex = (baseIndex + i * FrameStagger) % FrameCount;
                var frame = _frames[frameIndex];
                if (frame != null)
                    sprite.Texture = frame;
            }
        }
    }

    private static void OnProcess()
    {
        if (!IsAttached)
            return;

        if (DanmakuTimeStopController.IsActive)
            return;

        var now = Time.GetTicksMsec();
        var delta = _lastTickMsec == 0 ? 1f / 60f : Mathf.Min(0.1f, (now - _lastTickMsec) / 1000f);
        _lastTickMsec = now;
        _elapsed += delta;
        ApplyFrames();
    }

    private static void SetProcessConnected(bool connected)
    {
        if (connected)
        {
            var tree = ResolveTree();
            if (tree == null)
                return;

            _processTree = tree;
            _processCallable ??= Callable.From(OnProcess);
            _lastTickMsec = 0;
            if (!tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processCallable.Value))
                tree.Connect(SceneTree.SignalName.ProcessFrame, _processCallable.Value);
            return;
        }

        var disconnectTree = _processTree;
        _processTree = null;
        if (disconnectTree == null || !_processCallable.HasValue)
            return;

        if (disconnectTree.IsConnected(SceneTree.SignalName.ProcessFrame, _processCallable.Value))
            disconnectTree.Disconnect(SceneTree.SignalName.ProcessFrame, _processCallable.Value);
    }

    private static SceneTree? ResolveTree()
    {
        foreach (var bed in Beds)
        {
            if (bed.Root != null && GodotObject.IsInstanceValid(bed.Root) && bed.Root.IsInsideTree())
                return bed.Root.GetTree();
        }

        return null;
    }

    private sealed class Bed
    {
        internal MaggotBedEdge Edge { get; init; }

        internal float Height { get; set; }

        internal Control Root { get; init; } = null!;

        internal TextureRect[] Sprites { get; init; } = [];

        internal DanmakuGrazeTarget Graze { get; init; } = null!;

        internal bool IsValid =>
            Root != null && GodotObject.IsInstanceValid(Root);

        internal Rect2 GetHitbox() =>
            HitboxFor(Edge, Height);
    }
}
