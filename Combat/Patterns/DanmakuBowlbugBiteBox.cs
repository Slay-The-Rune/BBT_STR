using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 盛碗虫（卵／丝）跨回合持久残缺战斗框：按 <see cref="ICombatState"/> 缓存被啃后的多边形，
/// 协调同回合多只盛碗虫的串行裁框与分边，并在同场后续回合开框时自动延续残缺形态。
/// </summary>
internal static class DanmakuBowlbugBiteBox
{
    private static readonly ConditionalWeakTable<ICombatState, Session> Sessions = new();

    private static Session? _activeSession;

    internal static void Register()
    {
        var manager = CombatManager.Instance!;
        manager.CombatSetUp += OnCombatSetUp;
        manager.CombatEnded += OnCombatEnded;
    }

    internal static Session AcquireForBite(ICombatState combat, DanmakuArena arena)
    {
        if (!Sessions.TryGetValue(combat, out var session))
        {
            session = new Session(combat, arena.Interior.Size);
            Sessions.Add(combat, session);
        }

        _activeSession = session;
        session.AttachVisuals(arena);
        session.ApplyGameplay(arena);
        return session;
    }

    internal static Vector2[]? TryGetActivePolygon(ICombatState? combat) =>
        combat != null && Sessions.TryGetValue(combat, out var session) && session.HasChewed
            ? session.Polygon
            : null;

    internal static void OnArenaShowing(DanmakuArena arena)
    {
        var combat = CombatManager.Instance?.DebugOnlyGetState();
        if (combat == null || !Sessions.TryGetValue(combat, out var session) || !session.HasChewed)
            return;

        _activeSession = session;
        session.AttachVisuals(arena);
        session.SettleColors();
    }

    internal static void ApplyGameplayToArena(DanmakuArena arena)
    {
        var combat = CombatManager.Instance?.DebugOnlyGetState();
        if (combat == null || !Sessions.TryGetValue(combat, out var session) || !session.HasChewed)
            return;

        session.ApplyGameplay(arena);
    }

    internal static void OnArenaDetached(DanmakuArena arena)
    {
        if (_activeSession != null && ReferenceEquals(_activeSession.Arena, arena))
            _activeSession.DetachVisuals(restoreChrome: false);
    }

    internal static void ClearCombat(ICombatState? combat)
    {
        if (combat == null)
            return;

        if (Sessions.TryGetValue(combat, out var session))
        {
            Sessions.Remove(combat);
            session.Dispose();
            if (ReferenceEquals(_activeSession, session))
                _activeSession = null;
        }
    }

    private static void OnCombatSetUp(ICombatState combat)
    {
        if (_activeSession != null && !ReferenceEquals(_activeSession.Combat, combat))
            ClearCombat(_activeSession.Combat);
    }

    private static void OnCombatEnded(CombatRoom room)
    {
        ClearCombat(room.CombatState);
        if (_activeSession != null)
            ClearCombat(_activeSession.Combat);
    }

    internal sealed class Session : IDisposable
    {
        private readonly SemaphoreSlim _biteLock = new(1, 1);
        private readonly HashSet<int> _busySides = [];

        private Polygon2D? _fill;
        private Line2D? _border;
        private Polygon2D? _chunkFill;
        private Line2D? _chunkEdge;
        private float _borderFlash;
        private int _activeRunners;
        private bool _disposed;

        internal ICombatState Combat { get; }

        internal DanmakuArena? Arena { get; private set; }

        internal Vector2[] Polygon { get; private set; }

        internal float InitialArea { get; }

        internal bool HasChewed { get; private set; }

        internal Vector2 Core => Arena != null && GodotObject.IsInstanceValid(Arena.Interior)
            ? Arena.Interior.Size * 0.5f
            : new Vector2(168f, 168f);

        internal Session(ICombatState combat, Vector2 interiorSize)
        {
            Combat = combat;
            var size = interiorSize.X > 1f && interiorSize.Y > 1f ? interiorSize : new Vector2(336f, 336f);
            Polygon =
            [
                Vector2.Zero,
                new Vector2(size.X, 0f),
                size,
                new Vector2(0f, size.Y),
            ];
            InitialArea = DanmakuBowlbugBiteGeometry.PolygonArea(Polygon);
        }

        internal void EnterRunner() => _activeRunners++;

        internal void LeaveRunner()
        {
            _activeRunners = Math.Max(0, _activeRunners - 1);
            if (_activeRunners > 0)
                return;
            if (_disposed)
            {
                _biteLock.Dispose();
                return;
            }

            HideChunk();
            SettleColors();
            if (!HasChewed)
            {
                ClearSoulPolygons();
                DetachVisuals(restoreChrome: true);
            }
        }

        /// <summary>计算同回合卵＋丝共啃时的槽位顺序，错开起手半拍。</summary>
        internal int ResolveStaggerSlot(MonsterModel caster)
        {
            var slot = 0;
            var myId = caster.Creature.CombatId ?? uint.MaxValue;
            foreach (var creature in Combat.Enemies)
            {
                if (!creature.IsAlive || ReferenceEquals(creature.Monster, caster))
                    continue;
                if (!IsBiteCasterThisTurn(creature.Monster))
                    continue;
                if ((creature.CombatId ?? uint.MaxValue) < myId)
                    slot++;
            }

            return slot;
        }

        internal async Task<bool> AcquireBiteLockAsync(CancellationToken token)
        {
            if (_disposed)
                return false;

            await _biteLock.WaitAsync(token);
            if (_disposed)
            {
                _biteLock.Release();
                return false;
            }

            return true;
        }

        internal void ReleaseBiteLock()
        {
            if (_biteLock.CurrentCount == 0)
                _biteLock.Release();
        }

        internal IReadOnlySet<int> BusySides => _busySides;

        internal void MarkSideBusy(int side) => _busySides.Add(side);

        internal void ReleaseSide(int side) => _busySides.Remove(side);

        internal void AttachVisuals(DanmakuArena arena)
        {
            if (_disposed || !GodotObject.IsInstanceValid(arena.Interior))
                return;

            var sameArena = ReferenceEquals(Arena, arena)
                && _fill != null && GodotObject.IsInstanceValid(_fill)
                && _border != null && GodotObject.IsInstanceValid(_border)
                && _fill.GetParent() == arena.Interior;

            if (!sameArena)
            {
                DetachVisuals(restoreChrome: false);
                Arena = arena;
                var interior = arena.Interior;
                // 节点沿用 ChompFill / ChompBorder，使开框与关框残影自动保留牙印形状。
                _fill = new Polygon2D
                {
                    Name = "ChompFill",
                    Color = DanmakuArena.FrameInteriorFill,
                    Antialiased = false,
                    ZIndex = -1,
                };
                _border = new Line2D
                {
                    Name = "ChompBorder",
                    Width = DanmakuArena.FrameBorderWidth,
                    DefaultColor = DanmakuArena.FrameGreen,
                    Closed = true,
                    JointMode = Line2D.LineJointMode.Round,
                    BeginCapMode = Line2D.LineCapMode.Round,
                    EndCapMode = Line2D.LineCapMode.Round,
                    Antialiased = false,
                    ZIndex = 5,
                };
                _chunkFill = new Polygon2D
                {
                    Name = "BowlbugChunk",
                    Color = new Color(1f, 0.24f, 0.08f, 0.55f),
                    Antialiased = false,
                    ZIndex = 1,
                    Visible = false,
                };
                _chunkEdge = new Line2D
                {
                    Name = "BowlbugChunkEdge",
                    Width = 3f,
                    DefaultColor = new Color(1f, 0.86f, 0.42f, 0.95f),
                    Closed = true,
                    JointMode = Line2D.LineJointMode.Round,
                    BeginCapMode = Line2D.LineCapMode.Round,
                    EndCapMode = Line2D.LineCapMode.Round,
                    Antialiased = false,
                    ZIndex = 4,
                    Visible = false,
                };
                interior.AddChildSafely(_fill);
                interior.AddChildSafely(_chunkFill);
                interior.AddChildSafely(_chunkEdge);
                interior.AddChildSafely(_border);
            }

            arena.SetDefaultChromeVisible(false);
            SyncShape(Polygon, chunk: null);
        }

        internal void ShowChunk(Vector2[] chunk) => SyncShape(Polygon, chunk);

        internal void HideChunk() => SyncShape(Polygon, chunk: null);

        internal void PulseChunk(float elapsed)
        {
            if (_chunkFill == null || !GodotObject.IsInstanceValid(_chunkFill))
                return;

            var alpha = 0.40f + 0.30f * (0.5f + 0.5f * Mathf.Sin(elapsed * 11f));
            _chunkFill.Color = new Color(1f, 0.22f, 0.07f, alpha);
        }

        internal void CommitBite(DanmakuBowlbugBiteGeometry.BitePlan plan)
        {
            if (!plan.FullCover && plan.Kept.Length >= 3)
            {
                Polygon = plan.Kept;
                HasChewed = true;
            }

            _borderFlash = 1f;
            SyncShape(Polygon, chunk: null);
            if (Arena != null)
                ApplyGameplay(Arena);
            Tick(0f);
        }

        internal void FlashBorder()
        {
            if (_disposed)
                return;

            _borderFlash = 1f;
            Tick(0f);
        }

        internal void Tick(float delta)
        {
            if (_border == null || !GodotObject.IsInstanceValid(_border) || _borderFlash <= 0f)
                return;

            _borderFlash = Mathf.Max(0f, _borderFlash - delta * 9f);
            _border.DefaultColor = DanmakuArena.FrameGreen.Lerp(Colors.White, _borderFlash);
        }

        internal void SettleColors()
        {
            _borderFlash = 0f;
            if (_border != null && GodotObject.IsInstanceValid(_border))
                _border.DefaultColor = DanmakuArena.FrameGreen;
            if (_fill != null && GodotObject.IsInstanceValid(_fill))
                _fill.Color = DanmakuArena.FrameInteriorFill;
        }

        internal void ApplyGameplay(DanmakuArena arena)
        {
            if (_disposed || Polygon.Length < 3 || !GodotObject.IsInstanceValid(arena.Node))
                return;

            var probe = DanmakuVineShamblerChompGeometry.SafeInteriorPoint(Polygon, Core);
            var gameplay = DanmakuVineShamblerChompGeometry.GameplayInset(
                Polygon,
                DanmakuVineShamblerChompConstants.GameplayInsetPx,
                probe);
            foreach (var soul in arena.Souls)
            {
                if (!GodotObject.IsInstanceValid(soul.Node) || !soul.ParticipatesInDanmaku)
                    continue;

                soul.SetPolygonPlayable(gameplay);
            }
        }

        internal void DetachVisuals(bool restoreChrome)
        {
            if (restoreChrome && Arena != null && GodotObject.IsInstanceValid(Arena.Node))
                Arena.SetDefaultChromeVisible(true);

            Free(_fill);
            Free(_border);
            Free(_chunkFill);
            Free(_chunkEdge);
            _fill = null;
            _border = null;
            _chunkFill = null;
            _chunkEdge = null;
            Arena = null;
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            ClearSoulPolygons();
            DetachVisuals(restoreChrome: true);
            _busySides.Clear();
            // A second attacker may still be awaiting the current bite's finally block.
            if (_activeRunners == 0)
                _biteLock.Dispose();
        }

        private void ClearSoulPolygons()
        {
            if (Arena == null || !GodotObject.IsInstanceValid(Arena.Node))
                return;

            var bounds = new Rect2(Vector2.Zero, Arena.Interior.Size);
            foreach (var soul in Arena.Souls)
            {
                if (!GodotObject.IsInstanceValid(soul.Node))
                    continue;

                soul.ClearPolygonPlayable();
                soul.ConfigurePlayableBounds(bounds);
                if (!soul.ScriptedMotion)
                    soul.ClampIntoPlayable();
            }
        }

        private void SyncShape(Vector2[] polygon, Vector2[]? chunk)
        {
            if (_fill != null && GodotObject.IsInstanceValid(_fill))
                _fill.Polygon = polygon;
            if (_border != null && GodotObject.IsInstanceValid(_border))
                _border.Points = polygon;

            var showChunk = chunk is { Length: >= 3 };
            if (_chunkFill != null && GodotObject.IsInstanceValid(_chunkFill))
            {
                _chunkFill.Visible = showChunk;
                if (showChunk)
                    _chunkFill.Polygon = chunk;
            }

            if (_chunkEdge != null && GodotObject.IsInstanceValid(_chunkEdge))
            {
                _chunkEdge.Visible = showChunk;
                if (showChunk)
                    _chunkEdge.Points = chunk;
            }
        }

        private static bool IsBiteCasterThisTurn(MonsterModel? monster) =>
            monster switch
            {
                BowlbugSilk { SpawnedThisTurn: false, NextMove.Id: "THRASH_MOVE" } => true,
                BowlbugEgg { SpawnedThisTurn: false, NextMove.Id: "BITE_MOVE" } => true,
                _ => false,
            };

        private static void Free(Node? node)
        {
            if (node != null && GodotObject.IsInstanceValid(node))
                node.QueueFree();
        }
    }
}
