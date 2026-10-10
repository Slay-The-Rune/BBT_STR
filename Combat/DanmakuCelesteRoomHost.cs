using BBT_STR.Combat.Celeste;
using BBT_STR.Combat.Patterns;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 把一张蔚蓝房间铺进战斗框：DR 战斗框式绿边深绿实心，收集品跟随灵魂。
/// </summary>
internal sealed class DanmakuCelesteRoomHost
{
    private const float ExitSlopPx = 8f;

    private const float VoidSlopPx = 48f;

    private const float SpawnMarginCeleste = 14f;

    private float _enterGrace = 0.5f;

    private bool _cameraHasTarget;

    private bool _cameraDrivenBySoul;

    /// <summary>未取整的摄像机，单位是房间像素。取整只用于显示，避免把蔚蓝的缓跟量化成一格一跳。</summary>
    private Vector2 _camera;

    private const float HazardGrazePoints = 2f;

    /// <summary>静止圆刺、尖刺。移动圆刺仍用 <see cref="HazardGrazePoints"/>。</summary>
    private const float StaticHazardGrazePoints = 0.2f;

    private const float IrisTightRadius = 40f;

    private const float IrisEdge = 8f;

    private const string IrisShaderCode = """
        shader_type canvas_item;
        uniform vec2 hole_px;
        uniform vec2 rect_size;
        uniform float radius;
        uniform float edge;
        void fragment() {
            float d = distance(UV * rect_size, hole_px);
            float a = smoothstep(radius, radius + edge, d);
            COLOR = vec4(0.0, 0.0, 0.0, a);
        }
        """;

    /// <summary>圆刺在背景之上、图格之下。负 Z 会画到战斗框底色后面，整颗都会消失。</summary>
    private const int SpinnerZ = 1;

    private const int TerrainZ = 2;

    /// <summary>DR 战斗框内底：略偏绿，和纯黑虚空分开。</summary>
    private static readonly Color TerrainFill = new("001c08");

    private static readonly Color TerrainSeam = new("003b14");

    private static readonly Color TerrainEdge = DanmakuArena.FrameGreen;

    private readonly Control _root;

    private readonly CelesteRoom _room;

    private readonly float _scale;

    private readonly float _tile;

    private readonly float _roomW;

    private readonly float _roomH;

    private readonly List<Rect2> _spikeHits = [];

    private readonly List<Rect2> _ledgeSpikes = [];

    private readonly List<DanmakuGrazeTarget> _graze = [];

    private readonly List<Hazard> _spinners = [];

    private readonly List<Crumble> _crumbles = [];

    private readonly List<FakeWall> _fakeWalls = [];

    private readonly List<Falling> _falling = [];

    private readonly List<LockDoor> _locks = [];

    private readonly List<Pickup> _eggs = [];

    private readonly List<Pickup> _keys = [];

    private readonly List<Pickup> _followers = [];

    private readonly List<Vector2> _followTrail = [];

    private readonly List<SpringPad> _springs = [];

    private readonly List<SpringPad> _wallSprings = [];

    private readonly List<Breakable> _breakables = [];

    private readonly List<ExitGate> _exitGates = [];

    private readonly List<TrackSpinner> _tracks = [];

    private readonly List<BoosterBubble> _boosters = [];

    private readonly List<Rect2> _seekerBarriers = [];

    private readonly List<SeekerBarrierView> _barrierViews = [];

    private float _barrierTime;

    private readonly HashSet<ulong> _exited = [];

    private readonly HashSet<(int X, int Y)> _fakeTiles = [];

    private readonly HashSet<(int X, int Y)> _exitTiles = [];

    private readonly List<Vector2> _edgeRun = [];

    private readonly List<bool> _edgeCovered = [];

    private float _eggBankTimer;

    private float _followTime;

    private float _springLock;

    private float _boosterLock;

    private readonly List<DanmakuCelesteSeeker> _seekers = [];

    private readonly List<Rect2> _completeAreas = [];

    private FinalePhase _finale;

    private float _finaleTime;

    private bool _finaleWalkReady;

    private ColorRect? _iris;

    private ShaderMaterial? _irisMaterial;

    private Vector2 _irisHole;

    private Vector2 _walkStartGlobal;

    private float _walkEndGlobalX;

    private NCreature? _fleeingBird;

    private Vector2 _birdStart;

    internal bool VictoryPending { get; private set; }

    private DanmakuArena? _arena;

    private bool _soulsInWorld;

    private float EdgePx => Mathf.Max(3f, Mathf.Round(_tile * 0.18f));

    private float Unit => _scale / DanmakuBlueSoulGameplay.FeelScale;

    private DanmakuCelesteRoomHost(Control root, CelesteRoom room, float scale)
    {
        _root = root;
        _room = room;
        _scale = scale;
        _tile = 8f * scale;
        _roomW = room.Width * scale;
        _roomH = room.Height * scale;
    }

    internal static DanmakuCelesteRoomHost? Active { get; private set; }

    internal static DanmakuCelesteRoomHost? TryCreate(DanmakuArena arena)
    {
        if (Active != null
            && GodotObject.IsInstanceValid(Active._root)
            && Active._root.GetParent() == arena.Interior)
            return Active;

        var sessionRoom = DanmakuCelesteSession.CurrentRoom;
        if (sessionRoom == null || !GodotObject.IsInstanceValid(arena.Interior))
            return null;

        var scale = DanmakuBlueSoulGameplay.WorldScale;
        var root = new Control
        {
            Name = "CelesteRoom",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 0,
        };
        arena.Interior.AddChildSafely(root);

        var host = new DanmakuCelesteRoomHost(root, sessionRoom, scale);
        host._arena = arena;
        arena.SetInteriorFill(DanmakuArena.FrameInteriorFill);
        arena.SetInteriorClip(true);
        DanmakuBlueSoulGameplay.IgnoreArenaBounds = true;
        host.Build();
        host.PlaceSouls(arena);
        host.AwakeExitGates(arena);
        host.AttachSouls(arena);
        host.TickCamera(arena, 0f);
        Active = host;
        return host;
    }

    internal void RegisterGraze(DanmakuBulletField field)
    {
        foreach (var target in _graze)
            field.RegisterGrazeTarget(target);
    }

    internal void UnregisterGraze(DanmakuBulletField field)
    {
        foreach (var target in _graze)
            field.UnregisterGrazeTarget(target);
    }

    internal bool AllLivingExited(DanmakuArena arena)
    {
        var state = CombatManager.Instance?.DebugOnlyGetState();
        if (state == null)
            return false;

        var any = false;
        foreach (var player in state.Players)
        {
            if (player.Creature is not { IsDead: false })
                continue;

            any = true;
            if (!_exited.Contains(player.NetId))
                return false;
        }

        return any;
    }

    internal Task TickAsync(DanmakuArena arena, MonsterModel enemy, int damagePerBullet, float dt)
    {
        if (_finale != FinalePhase.None)
        {
            TickFinale(arena, enemy, dt);
            return Task.CompletedTask;
        }

        if (TryBeginFinale(arena))
        {
            TickFinale(arena, enemy, dt);
            return Task.CompletedTask;
        }

        TickCrumble(dt);
        TickFalling(dt);
        TickLocks(dt);
        TickSeekers(arena, dt);
        TickPickups(arena, dt);
        TickSprings(arena, dt);
        TickWallSprings(arena, dt);
        TickBreakables(arena, dt);
        TickExitGates(arena, dt);
        TickSeekerBarriers(dt);
        TickTracks(dt);
        TickBoosters(arena, dt);
        TickFakeWalls(arena, dt);
        RecordExits(arena, enemy, damagePerBullet, dt);
        TickHits(arena, enemy, damagePerBullet);
        if (!_cameraDrivenBySoul)
            TickCamera(arena, dt);

        _cameraDrivenBySoul = false;
        return Task.CompletedTask;
    }

    /// <summary>
    /// 伤害结算末尾会等待约 0.1 秒。不能挡住房间更新，否则受伤时框里的一切都会顿住。
    /// </summary>
    private static void ApplyHazardHit(Creature creature, MonsterModel enemy, int damage) =>
        TaskHelper.RunSafely(DanmakuBulletHit.TryApplyHitAsync(creature, enemy, damage));

    internal void Dispose()
    {
        if (Active == this)
            Active = null;

        DanmakuParkourSolids.Clear();
        DanmakuBlueSoulGameplay.IgnoreArenaBounds = false;
        if (_arena != null && GodotObject.IsInstanceValid(_arena.Node))
        {
            DetachSouls();
            _arena.SetInteriorClip(false);
            _arena.SetInteriorFill(DanmakuArena.FrameInteriorFill);
        }

        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
    }

    private void Build()
    {
        DanmakuParkourSolids.Clear();
        _root.AddChildSafely(new ColorRect
        {
            Name = "RoomVoid",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = Vector2.Zero,
            Size = new Vector2(_roomW, _roomH),
            Color = Colors.Black,
            ZIndex = -2,
        });
        foreach (var rect in CelesteMap.MeshSolids(_room.Solids, _tile))
        {
            DanmakuParkourSolids.Add(rect);
            AddFill(rect, TerrainFill, "SolidFill");
        }

        IndexExitTiles();
        AddSolidSilhouette(_room.Solids);
        IndexFakeTiles();

        foreach (var entity in _room.Entities)
            BuildEntity(entity);

        CollectCompleteAreas();
    }

    private void BuildEntity(CelesteEntity entity)
    {
        switch (entity.Name)
        {
            case "jumpThru":
                var jt = EntityRect(entity, fallbackH: 8f);
                DanmakuParkourSolids.AddJumpThru(jt);
                AddJumpThruVisual(jt);
                break;
            case "spikesUp":
                PlaceSpikeRow(DanmakuCelesteSpikeDir.Up, entity);
                break;
            case "spikesDown":
                PlaceSpikeRow(DanmakuCelesteSpikeDir.Down, entity);
                break;
            case "spikesLeft":
                PlaceSpikeColumn(DanmakuCelesteSpikeDir.Left, entity);
                break;
            case "spikesRight":
                PlaceSpikeColumn(DanmakuCelesteSpikeDir.Right, entity);
                break;
            case "spinner":
                AddSpinner(entity);
                break;
            case "strawberry":
                if (!DanmakuCelesteSession.IsCollected(entity.Id))
                    _eggs.Add(AddEgg(entity));
                break;
            case "key":
                if (!DanmakuCelesteSession.IsCollected(entity.Id))
                    _keys.Add(AddPickup(entity, DanmakuCelesteAssets.Key, 14f, 13f, isEgg: false));
                break;
            case "lockBlock":
                if (!DanmakuCelesteSession.IsLockOpen(entity.Id))
                    AddLock(entity);
                break;
            case "crumbleBlock":
                AddCrumble(entity);
                break;
            case "fakeWall":
                AddFakeWall(entity);
                break;
            case "fallingBlock":
                AddFalling(entity);
                break;
            case "spring":
                AddFloorSpring(entity);
                break;
            case "wallSpringLeft":
                AddWallSpring(entity, 1);
                break;
            case "wallSpringRight":
                AddWallSpring(entity, -1);
                break;
            case "dashBlock":
                AddBreakable(entity, entity.Raw.AttrBool("canDash"), entity.Raw.AttrBool("permanent"));
                break;
            case "templeCrackedBlock":
                AddBreakable(entity, rebound: false, permanent: true);
                break;
            case "exitBlock":
                AddExitGate(entity);
                break;
            case "trackSpinner":
                AddTrackSpinner(entity);
                break;
            case "booster":
                AddBooster(entity);
                break;
            case "seekerBarrier":
                var barrier = EntityRect(entity, 8f, 8f);
                _seekerBarriers.Add(barrier);
                _barrierViews.Add(CreateSeekerBarrier(barrier));
                break;
            case "seeker":
                _seekers.Add(DanmakuCelesteSeeker.Create(entity, _scale, _room.Width, _room.Height, _root, _seekerBarriers));
                break;
        }
    }

    private void CollectCompleteAreas()
    {
        foreach (var trigger in _room.Triggers)
        {
            if (!trigger.Name.Contains("completeArea", StringComparison.OrdinalIgnoreCase))
                continue;

            _completeAreas.Add(EntityRect(trigger, 8f, 8f));
        }
    }

    private void PlaceSouls(DanmakuArena arena)
    {
        var player = _room.FirstPlayer();
        foreach (var soul in arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node) || soul.BoundPlayerNetId is not ulong netId)
                continue;

            if (DanmakuCelesteSession.TryGetSpawnLocal(netId, out var local))
                soul.SetMovementCenter(local * _scale);
            else if (player != null)
                soul.SetMovementFeet(new Vector2(player.X, player.Y) * _scale);
            else
                soul.SetMovementCenter(new Vector2(_roomW * 0.5f, _roomH * 0.5f));

            PlaceClearOfSolids(soul);
            soul.SetSoulVisible(true);
        }

        DanmakuCelesteSession.ClearSpawns();
        DanmakuCelesteMapPattern.InstantSpawn = false;
    }

    private void PlaceClearOfSolids(DanmakuSoul soul)
    {
        var bounds = soul.GetMovementBoundsInNode();
        if (IsSpawnFree(soul.Node.Position, bounds))
            return;

        var origin = soul.Node.Position;
        for (var ring = 1; ring <= 8; ring++)
        {
            for (var dy = -ring; dy <= ring; dy++)
            {
                for (var dx = -ring; dx <= ring; dx++)
                {
                    if (Math.Abs(dx) != ring && Math.Abs(dy) != ring)
                        continue;

                    var pos = origin + new Vector2(dx, dy) * (_tile * 0.5f);
                    if (!IsSpawnFree(pos, bounds))
                        continue;

                    soul.Node.Position = pos;
                    return;
                }
            }
        }
    }

    private bool IsSpawnFree(Vector2 nodePos, Rect2 bounds)
    {
        var world = new Rect2(nodePos + bounds.Position, bounds.Size);
        if (world.Position.X < 2f || world.End.X > _roomW - 2f || world.Position.Y < 2f || world.End.Y > _roomH - 2f)
            return false;

        return !DanmakuParkourSolids.IntersectsMovement(nodePos, bounds);
    }

    private void RespawnInRoom(DanmakuSoul soul)
    {
        var player = _room.FirstPlayer();
        if (player != null)
            soul.SetMovementFeet(new Vector2(player.X, player.Y) * _scale);
        else
            soul.SetMovementCenter(new Vector2(_roomW * 0.5f, _roomH * 0.5f));

        PlaceClearOfSolids(soul);
        DanmakuBlueSoulGameplay.PhysicsSpeed = Vector2.Zero;
    }

    private void AttachSouls(DanmakuArena arena)
    {
        foreach (var soul in arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node) || soul.Node.GetParent() == _root)
                continue;

            var pos = soul.Node.Position;
            soul.Node.GetParent()?.RemoveChild(soul.Node);
            _root.AddChildSafely(soul.Node);
            soul.Node.Position = pos;
            soul.Node.ZIndex = 10;
        }

        _soulsInWorld = true;
    }

    private void DetachSouls()
    {
        if (!_soulsInWorld || _arena == null || !GodotObject.IsInstanceValid(_arena.Interior))
            return;

        foreach (var soul in _arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node) || soul.Node.GetParent() != _root)
                continue;

            var global = soul.Node.GlobalPosition;
            _root.RemoveChild(soul.Node);
            _arena.Interior.AddChildSafely(soul.Node);
            soul.Node.GlobalPosition = global;
            soul.Node.ZIndex = 2;
        }

        _soulsInWorld = false;
    }

    internal bool OverlapsSpike(Rect2 world)
    {
        foreach (var spike in _spikeHits)
        {
            if (spike.Intersects(world))
                return true;
        }

        foreach (var spinner in _spinners)
        {
            if (!spinner.Dead && spinner.Hit.Intersects(world))
                return true;
        }

        foreach (var track in _tracks)
        {
            if (track.Hit.Intersects(world))
                return true;
        }

        return false;
    }

    /// <summary>朝上、朝左、朝右的尖刺，以及圆刺。朝下的刺在蔚蓝里没有 <c>LedgeBlocker</c>。</summary>
    internal bool OverlapsLedgeBlocker(Rect2 world)
    {
        foreach (var spike in _ledgeSpikes)
        {
            if (spike.Intersects(world))
                return true;
        }

        foreach (var spinner in _spinners)
        {
            if (!spinner.Dead && spinner.Hit.Intersects(world))
                return true;
        }

        foreach (var track in _tracks)
        {
            if (track.Hit.Intersects(world))
                return true;
        }

        return false;
    }

    internal void FollowAfterSoulMove(DanmakuSoul soul, float dt)
    {
        if (_arena == null || soul != _arena.LocalSoul || _finale != FinalePhase.None)
            return;

        _cameraDrivenBySoul = true;
        TickCamera(_arena, dt);
    }

    /// <summary>
    /// 蔚蓝 <c>Player.Update</c> 的摄像机：目标是角色减去半屏，再夹在房间里。
    /// 跟随是 <c>from + (target - from) * (1 - 0.01^dt)</c>，约每帧补上剩余距离的 7%。
    /// 普通移动不加速度前视。
    /// </summary>
    private void TickCamera(DanmakuArena arena, float dt)
    {
        var view = DanmakuCelesteSession.CameraViewSize(_scale);
        var focus = arena.LocalSoul is { } local && GodotObject.IsInstanceValid(local.Node)
            ? local.GetTrailSampleCenter()
            : new Vector2(_roomW * 0.5f, _roomH * 0.5f);
        var target = focus - view * 0.5f;
        if (_roomW <= view.X)
            target.X = (_roomW - view.X) * 0.5f;
        else
            target.X = Mathf.Clamp(target.X, 0f, _roomW - view.X);

        if (_roomH <= view.Y)
            target.Y = (_roomH - view.Y) * 0.5f;
        else
            target.Y = Mathf.Clamp(target.Y, 0f, _roomH - view.Y);

        if (!_cameraHasTarget || dt <= 0f)
        {
            _camera = target;
            _cameraHasTarget = true;
        }
        else
        {
            var blend = 1f - Mathf.Pow(0.01f, dt);
            _camera += (target - _camera) * blend;
        }

        var shown = new Vector2(
            Mathf.Round(_camera.X / _scale) * _scale,
            Mathf.Round(_camera.Y / _scale) * _scale);
        _root.Position = -shown;
    }

    private void RecordExits(DanmakuArena arena, MonsterModel enemy, int damage, float dt)
    {
        _enterGrace = Mathf.Max(0f, _enterGrace - dt);
        foreach (var soul in arena.Souls)
        {
            if (!soul.ParticipatesInDanmaku || soul.BoundPlayerNetId is not ulong netId)
                continue;

            if (_exited.Contains(netId) || !GodotObject.IsInstanceValid(soul.Node))
                continue;

            var center = soul.GetTrailSampleCenter();
            var local = center / _scale;
            var world = _room.Origin + local;
            var outside = center.X < -ExitSlopPx
                          || center.Y < -ExitSlopPx
                          || center.X > _roomW + ExitSlopPx
                          || center.Y > _roomH + ExitSlopPx;
            if (!outside || _enterGrace > 0f)
                continue;

            var map = DanmakuCelesteSession.Map;
            if (map != null && map.TryFindNeighbor(_room, world, 8f, out var next)
                && next.Name != DanmakuCelesteSession.PreviousRoom)
            {
                var nextLocal = world - next.Origin;
                nextLocal.X = Mathf.Clamp(nextLocal.X, SpawnMarginCeleste, next.Width - SpawnMarginCeleste);
                nextLocal.Y = Mathf.Clamp(nextLocal.Y, SpawnMarginCeleste, next.Height - SpawnMarginCeleste);
                DanmakuCelesteSession.RememberExit(netId, next.Name, nextLocal);
                _exited.Add(netId);
                continue;
            }

            var far = center.X < -VoidSlopPx
                      || center.Y < -VoidSlopPx
                      || center.X > _roomW + VoidSlopPx
                      || center.Y > _roomH + VoidSlopPx;
            if (!far)
                continue;

            ReleaseCarriedEggs();
            var creature = TryGetCreature(netId);
            if (creature is { IsDead: false })
                ApplyHazardHit(creature, enemy, damage);

            if (GodotObject.IsInstanceValid(soul.Node))
                RespawnInRoom(soul);
        }
    }

    private void TickHits(DanmakuArena arena, MonsterModel enemy, int damage)
    {
        var soul = arena.LocalSoul;
        if (soul == null || !soul.ParticipatesInDanmaku || soul.BoundPlayerNetId is not ulong netId)
            return;

        var creature = TryGetCreature(netId);
        if (creature == null || creature.IsDead)
            return;

        var hitbox = soul.GetHitbox();
        foreach (var spike in _spikeHits)
        {
            if (!DanmakuBulletCollision.Intersects(hitbox, spike))
                continue;

            ApplyHazardHit(creature, enemy, damage);
            return;
        }

        foreach (var spinner in _spinners)
        {
            if (spinner.Dead || !SpinnerHits(spinner.Hit.GetCenter(), hitbox))
                continue;

            ApplyHazardHit(creature, enemy, damage);
            return;
        }

        foreach (var track in _tracks)
        {
            if (!SpinnerHits(track.Hit.GetCenter(), hitbox))
                continue;

            ApplyHazardHit(creature, enemy, damage);
            return;
        }

        foreach (var seeker in _seekers)
        {
            if (!seeker.WantsKill)
                continue;

            ApplyHazardHit(creature, enemy, damage);
            return;
        }
    }

    private void TickPickups(DanmakuArena arena, float dt)
    {
        _followTime += dt;
        var soul = arena.LocalSoul;
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return;

        var hit = soul.GetHitbox();
        foreach (var key in _keys)
        {
            if (key.Consumed || key.Following || !DanmakuBulletCollision.Intersects(hit, key.Hit))
                continue;

            DanmakuCelesteSession.Keys++;
            DanmakuCelesteSession.MarkCollected(key.Id);
            AttachFollower(key);
        }

        foreach (var egg in _eggs)
        {
            if (egg.Consumed || egg.Following || egg.Returning)
                continue;

            if (DanmakuParkourSolids.Covers(egg.Hit))
                continue;

            if (egg.Winged)
            {
                TickWingedEgg(egg, soul, hit, dt);
                continue;
            }

            if (!DanmakuBulletCollision.Intersects(hit, egg.Hit))
                continue;

            AttachFollower(egg);
        }

        TickEggReturns(dt);
        TickIdleBob();
        TickFollowers(soul, dt);
        TickKeyInsert(dt);

        var carryingEgg = false;
        foreach (var egg in _eggs)
        {
            if (egg.Following && !egg.Consumed)
                carryingEgg = true;
        }

        if (!carryingEgg)
        {
            _eggBankTimer = 0f;
            return;
        }

        var grounded = DanmakuParkourSolids.IsSolidBelow(soul.Node.Position, soul.GetMovementBoundsInNode(), 2f);
        if (grounded && !DanmakuParkourSolids.TryGetDynamicBelow(soul.GetMovementWorldRect(), 2f, out _))
            _eggBankTimer += dt;
        else
            _eggBankTimer = 0f;

        if (_eggBankTimer < 0.18f)
            return;

        _eggBankTimer = 0f;
        var creature = TryGetCreature(soul.BoundPlayerNetId ?? 0);
        var bankedEgg = false;
        foreach (var egg in _eggs)
        {
            if (!egg.Following || egg.Consumed)
                continue;

            ConsumePickup(egg);
            DanmakuCelesteSession.MarkCollected(egg.Id);
            bankedEgg = true;
            if (creature != null)
                TaskHelper.RunSafely(CreatureCmd.GainMaxHp(creature, DanmakuCelesteSession.EggMaxHpBonus));
        }

        if (bankedEgg)
            DanmakuBlueSoulSounds.PlayEggGet();
    }

    private void TickIdleBob()
    {
        foreach (var pickup in EnumerateWorldPickups())
        {
            if (pickup.Following || pickup.Consumed || pickup.Returning || pickup.Winged || !GodotObject.IsInstanceValid(pickup.Node))
                continue;

            var bob = Mathf.Sin(_followTime * 2.5f + pickup.BobPhase) * 3.2f * Unit;
            pickup.Node.Position = pickup.Home + new Vector2(0f, bob);
            pickup.Hit = new Rect2(pickup.Node.Position, pickup.Size);
        }
    }

    private void TickFollowers(DanmakuSoul soul, float dt)
    {
        var leader = soul.GetTrailSampleCenter();
        if (_followTrail.Count == 0 || _followTrail[0].DistanceSquaredTo(leader) > 0.25f)
            _followTrail.Insert(0, leader);

        while (_followTrail.Count > 96)
            _followTrail.RemoveAt(_followTrail.Count - 1);

        var facing = DanmakuBlueSoulGameplay.Facing;
        if (facing == 0)
            facing = 1;

        var blend = 1f - Mathf.Exp(-11f * dt);
        for (var i = 0; i < _followers.Count; i++)
        {
            var pickup = _followers[i];
            if (pickup.Consumed || pickup.Inserting || !GodotObject.IsInstanceValid(pickup.Node))
                continue;

            var delay = Math.Min(_followTrail.Count - 1, (i + 1) * 7);
            var delayed = _followTrail[delay];
            var slot = leader + new Vector2(-facing * (14f + i * 11f), -8f - i * 2f) * Unit;
            var target = delayed.DistanceTo(leader) < 20f * Unit ? slot : delayed + new Vector2(-facing * 6f, -5f) * Unit;
            var bob = Mathf.Sin(_followTime * 5.4f + i * 1.15f) * 2.4f * Unit;
            var dest = target - pickup.Size * 0.5f + new Vector2(0f, bob);
            pickup.Node.Position = pickup.Node.Position.Lerp(dest, blend);
            pickup.Hit = new Rect2(pickup.Node.Position, pickup.Size);
        }
    }

    private void ReleaseCarriedEggs()
    {
        foreach (var egg in _eggs)
        {
            if (!egg.IsEgg || !egg.Following || egg.Consumed || !GodotObject.IsInstanceValid(egg.Node))
                continue;

            egg.Following = false;
            egg.Returning = true;
            egg.ReturnFrom = egg.Node.Position;
            egg.ReturnTime = 0f;
            _followers.Remove(egg);
        }
    }

    private void TickEggReturns(float dt)
    {
        const float duration = 0.26f;
        foreach (var egg in _eggs)
        {
            if (!egg.Returning || egg.Consumed || !GodotObject.IsInstanceValid(egg.Node))
                continue;

            egg.ReturnTime += dt;
            var t = Mathf.Clamp(egg.ReturnTime / duration, 0f, 1f);
            var ease = 1f - (1f - t) * (1f - t);
            var pos = egg.ReturnFrom.Lerp(egg.Home, ease);
            pos.Y -= Mathf.Sin(t * Mathf.Pi) * 22f * Unit;
            egg.Node.Position = pos;
            egg.Hit = new Rect2(pos, egg.Size);
            if (t < 1f)
                continue;

            egg.Returning = false;
            egg.Node.Position = egg.Home;
            egg.Hit = new Rect2(egg.Home, egg.Size);
        }
    }

    private bool TryBeginFinale(DanmakuArena arena)
    {
        if (_completeAreas.Count == 0 || VictoryPending)
            return false;

        var soul = arena.LocalSoul;
        if (soul == null || !soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node))
            return false;

        var body = soul.GetMovementWorldRect();
        var inside = false;
        foreach (var area in _completeAreas)
        {
            if (!body.Intersects(area))
                continue;

            inside = true;
            break;
        }

        if (!inside)
            return false;

        _finale = FinalePhase.Iris;
        _finaleTime = 0f;
        DanmakuBlueSoulGameplay.PhysicsSpeed = Vector2.Zero;
        soul.SetPhysicsDucking(false);
        soul.SetInputEnabled(false);
        foreach (var pickup in _followers)
        {
            if (GodotObject.IsInstanceValid(pickup.Node))
                pickup.Node.Visible = false;
        }

        return true;
    }

    private void TickFinale(DanmakuArena arena, MonsterModel enemy, float dt)
    {
        var soul = arena.LocalSoul;
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
        {
            VictoryPending = true;
            return;
        }

        EnsureIris(arena);
        _finaleTime += dt;
        switch (_finale)
        {
            case FinalePhase.Iris:
                PlaceIris(arena, soul, Mathf.Lerp(IrisOpenRadius(arena), IrisTightRadius, Smooth(_finaleTime / 0.62f)));
                if (_finaleTime >= 0.62f)
                    AdvanceFinale(FinalePhase.Hold);
                break;
            case FinalePhase.Hold:
                PlaceIris(arena, soul, IrisTightRadius);
                if (_finaleTime >= 0.28f)
                    AdvanceFinale(FinalePhase.Walk);
                break;
            case FinalePhase.Walk:
                TickFinaleWalk(arena, soul);
                PlaceIris(arena, soul, IrisTightRadius);
                if (_finaleTime >= 1.15f)
                {
                    soul.SetSoulVisible(false);
                    AdvanceFinale(FinalePhase.Flee);
                }

                break;
            case FinalePhase.Flee:
                PlaceIris(arena, soul, Mathf.Lerp(IrisTightRadius, 0f, Smooth(Mathf.Min(_finaleTime / 0.22f, 1f))));
                TickBirdFlee(enemy);
                if (_finaleTime >= 0.7f)
                {
                    _finale = FinalePhase.Done;
                    VictoryPending = true;
                }

                break;
        }
    }

    private void AdvanceFinale(FinalePhase phase)
    {
        _finale = phase;
        _finaleTime = 0f;
    }

    private void TickFinaleWalk(DanmakuArena arena, DanmakuSoul soul)
    {
        arena.SetInteriorClip(true);
        if (!soul.Node.Visible)
            return;

        if (!_finaleWalkReady)
        {
            _finaleWalkReady = true;
            _walkStartGlobal = soul.GetGlobalHitboxCenter();
            _walkEndGlobalX = arena.Interior.GetGlobalRect().End.X;
        }

        var t = Mathf.Clamp(_finaleTime / 1.15f, 0f, 1f);
        var pos = new Vector2(
            Mathf.Lerp(_walkStartGlobal.X, _walkEndGlobalX, t),
            _walkStartGlobal.Y + Mathf.Sin(t * Mathf.Pi * 7f) * 6f);
        if (pos.X >= _walkEndGlobalX - 2f)
        {
            soul.SetSoulVisible(false);
            return;
        }

        soul.SetGlobalHitboxCenter(pos);
    }

    private void EnsureIris(DanmakuArena arena)
    {
        if (_iris != null && GodotObject.IsInstanceValid(_iris))
            return;

        var shader = new Shader { Code = IrisShaderCode };
        _irisMaterial = new ShaderMaterial { Shader = shader };
        var cover = arena.Interior.Size;
        _iris = new ColorRect
        {
            Name = "FinaleIris",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = Vector2.Zero,
            Size = cover,
            ZIndex = 30,
            Material = _irisMaterial,
        };
        arena.Interior.AddChildSafely(_iris);
        _irisMaterial.SetShaderParameter("rect_size", cover);
        _irisMaterial.SetShaderParameter("edge", IrisEdge);
        _irisMaterial.SetShaderParameter("radius", IrisOpenRadius(arena));
    }

    private void PlaceIris(DanmakuArena arena, DanmakuSoul soul, float radius)
    {
        if (_iris == null || _irisMaterial == null || !GodotObject.IsInstanceValid(_iris))
            return;

        if (soul.Node.Visible)
        {
            var global = soul.GetGlobalHitboxCenter();
            _irisHole = _iris.GetGlobalTransform().AffineInverse() * global;
        }

        _irisMaterial.SetShaderParameter("hole_px", _irisHole);
        _irisMaterial.SetShaderParameter("radius", Mathf.Max(0f, radius));
        _irisMaterial.SetShaderParameter("rect_size", _iris.Size);
    }

    private static float IrisOpenRadius(DanmakuArena arena) => arena.Interior.Size.Length() * 0.55f;

    private void TickBirdFlee(MonsterModel enemy)
    {
        if (_fleeingBird == null)
        {
            _fleeingBird = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature);
            if (_fleeingBird != null)
            {
                _birdStart = _fleeingBird.GlobalPosition;
                SfxCmd.Play("event:/sfx/enemy/enemy_attacks/byrdonis/byrdonis_attack");
            }
        }

        if (_fleeingBird == null || !GodotObject.IsInstanceValid(_fleeingBird))
            return;

        var t = Smooth(Mathf.Clamp(_finaleTime / 0.7f, 0f, 1f));
        _fleeingBird.GlobalPosition = _birdStart + new Vector2(1200f * t, -280f * t * t);
    }

    private static float Smooth(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>
    /// 蔚蓝 <c>flap</c> 的 <c>frames="0-8,0-8,0-7,9"</c>。
    /// 文件名是按翅膀从高到低排的，对应蔚蓝帧 3,2,1,0,8,7,6,4，文件 8 是闪白的第 9 帧。
    /// 翅膀垂到最低的第 5 帧这套图里没有，用第 6 帧补上。
    /// </summary>
    private static readonly int[] WingedFlapFrames =
    [
        3, 2, 1, 0, 7, 6, 6, 5, 4,
        3, 2, 1, 0, 7, 6, 6, 5, 4,
        3, 2, 1, 0, 7, 6, 6, 5,
        8,
    ];

    /// <summary>每张图里蛋身中心的像素 Y。画的时候蛋在画布上上下滑动，播放时要拉回同一点。</summary>
    private static readonly float[] WingedBodyY = [9f, 11f, 12f, 15f, 14f, 16f, 16f, 19f, 19f];

    private Pickup AddEgg(CelesteEntity entity)
    {
        var winged = entity.Raw.AttrBool("winged");
        var path = winged ? DanmakuCelesteAssets.WingedEgg(WingedFlapFrames[0]) : DanmakuCelesteAssets.Egg;
        var tex = DanmakuCelesteAssets.Load(path);
        var native = tex != null ? tex.GetSize() : winged ? new Vector2(34f, 29f) : new Vector2(10f, 13f);
        var egg = AddPickup(entity, path, native.X, native.Y, isEgg: true);
        egg.Winged = winged;
        if (!winged)
            return egg;

        egg.FlapShift = WingedFrameShift(0);
        egg.Node.Position = egg.Home + new Vector2(0f, egg.FlapShift);
        PlaceWingedHit(egg, egg.Home.Y);
        return egg;
    }

    /// <summary>
    /// 蔚蓝带翅膀草莓：平时扇翅并在原位上下 5 像素里漂。
    /// 房间里任意冲刺都会让它向上飞走；碰到就拿到，飞出房间上沿就消失。
    /// </summary>
    private void TickWingedEgg(Pickup egg, DanmakuSoul soul, Rect2 hit, float dt)
    {
        if (!GodotObject.IsInstanceValid(egg.Node))
            return;

        if (DanmakuBulletCollision.Intersects(hit, egg.Hit))
        {
            var plainSize = new Vector2(10f, 13f) * _scale;
            var caughtCenter = egg.Hit.GetCenter();
            egg.Size = plainSize;
            egg.Node.Size = plainSize;
            egg.Node.Position = caughtCenter - plainSize * 0.5f;
            egg.Hit = new Rect2(egg.Node.Position, plainSize);
            if (egg.Node is TextureRect caught)
            {
                var plain = DanmakuCelesteAssets.Load(DanmakuCelesteAssets.Egg);
                if (plain != null)
                    caught.Texture = plain;
            }

            egg.Winged = false;
            egg.Flying = false;
            AttachFollower(egg);
            return;
        }

        AdvanceWingedFlap(egg, dt);
        if (!egg.Flying && DanmakuBlueSoulGameplay.IsDashAttacking)
            BeginWingedFlight(egg);

        if (egg.Flying)
            AdvanceWingedFlight(egg, dt);
        else
            egg.FlapSpeed = Mathf.MoveToward(egg.FlapSpeed, 20f, 170f * dt);

        var logicalY = egg.Node.Position.Y - egg.FlapShift;
        var nextY = logicalY + egg.FlapSpeed * _scale * dt;
        if (!egg.Flying)
            nextY = Mathf.Clamp(nextY, egg.Home.Y - 5f * _scale, egg.Home.Y + 5f * _scale);

        egg.FlapShift = WingedFrameShift(egg.FlapIndex);
        egg.Node.Position = new Vector2(egg.Home.X, nextY + egg.FlapShift);
        PlaceWingedHit(egg, nextY);
        if (egg.Flying && nextY + WingedBodyY[0] * _scale < -16f * _scale)
        {
            egg.Consumed = true;
            egg.Node.Visible = false;
        }
    }

    private float WingedFrameShift(int sequenceIndex)
    {
        var file = WingedFlapFrames[sequenceIndex];
        return (WingedBodyY[0] - WingedBodyY[file]) * _scale;
    }

    /// <summary>碰撞用蛋身，不用翅膀外缘。14×14 对齐蔚蓝草莓。</summary>
    private void PlaceWingedHit(Pickup egg, float logicalY)
    {
        var body = new Vector2(egg.Home.X + 17f * _scale, logicalY + WingedBodyY[0] * _scale);
        var size = new Vector2(14f, 14f) * _scale;
        egg.Hit = new Rect2(body - size * 0.5f, size);
    }

    private void AdvanceWingedFlap(Pickup egg, float dt)
    {
        egg.FlapTime += dt;
        if (egg.FlapTime < 0.08f)
            return;

        egg.FlapTime -= 0.08f;
        egg.FlapIndex = (egg.FlapIndex + 1) % WingedFlapFrames.Length;
        if (!egg.Flying && egg.FlapIndex % 9 == 4)
        {
            egg.FlapSpeed = -50f;
            DanmakuBlueSoulSounds.PlayEggWingflap();
        }

        if (egg.Node is not TextureRect sprite)
            return;

        var tex = DanmakuCelesteAssets.Load(DanmakuCelesteAssets.WingedEgg(WingedFlapFrames[egg.FlapIndex]));
        if (tex != null)
            sprite.Texture = tex;
    }

    private static void BeginWingedFlight(Pickup egg)
    {
        egg.Flying = true;
        egg.FlyPhase = 1;
        egg.FlyTime = 0f;
        egg.FlyCueTime = 0f;
        egg.LaughPlayed = false;
        egg.FlyawayPlayed = false;
        egg.FlapSpeed = -200f;
    }

    private static void AdvanceWingedFlight(Pickup egg, float dt)
    {
        egg.FlyCueTime += dt;
        if (!egg.LaughPlayed && egg.FlyCueTime >= 0.1f)
        {
            egg.LaughPlayed = true;
            DanmakuBlueSoulSounds.PlayEggLaugh();
        }

        if (!egg.FlyawayPlayed && egg.FlyCueTime >= 0.3f)
        {
            egg.FlyawayPlayed = true;
            DanmakuBlueSoulSounds.PlayEggFlyaway();
        }

        egg.FlyTime += dt;
        switch (egg.FlyPhase)
        {
            case 1:
                var burst = Mathf.Clamp(egg.FlyTime / 0.25f, 0f, 1f);
                var eased = 1f - Mathf.Pow(1f - burst, 3f);
                egg.FlapSpeed = Mathf.Lerp(-200f, 0f, eased);
                if (egg.FlyTime < 0.25f)
                    return;
                egg.FlyPhase = 2;
                egg.FlyTime = 0f;
                break;
            case 2:
                if (egg.FlyTime < 0.1f)
                    return;
                egg.FlyPhase = 3;
                egg.FlyTime = 0f;
                break;
            case 3:
                if (egg.FlyTime < 0.2f)
                    return;
                egg.FlyPhase = 4;
                egg.FlyTime = 0f;
                break;
            case 4:
                var accel = Mathf.Clamp(egg.FlyTime / 0.5f, 0f, 1f);
                egg.FlapSpeed = Mathf.Lerp(0f, -200f, accel);
                if (egg.FlyTime < 0.5f)
                    return;
                egg.FlyPhase = 5;
                egg.FlapSpeed = -200f;
                break;
            default:
                egg.FlapSpeed = -200f;
                break;
        }
    }

    private void AttachFollower(Pickup pickup)
    {
        if (pickup.Following || pickup.Consumed)
            return;

        if (pickup.IsEgg)
            DanmakuBlueSoulSounds.PlayEggTouch();

        pickup.Following = true;
        pickup.Node.ZIndex = 9;
        _followers.Add(pickup);
    }

    private void ConsumePickup(Pickup pickup)
    {
        pickup.Consumed = true;
        pickup.Following = false;
        _followers.Remove(pickup);
        if (GodotObject.IsInstanceValid(pickup.Node))
            pickup.Node.Visible = false;
    }

    private IEnumerable<Pickup> EnumerateWorldPickups()
    {
        foreach (var key in _keys)
            yield return key;
        foreach (var egg in _eggs)
            yield return egg;
    }

    private void AddFloorSpring(CelesteEntity entity)
    {
        var anchor = new Vector2(entity.X, entity.Y) * _scale;
        var sprite = CreateSpringSprite(anchor, 0f, $"Spring_{entity.Id}");
        var hit = new Rect2(anchor + new Vector2(-8f, -6f) * _scale, new Vector2(16f, 6f) * _scale);
        _springs.Add(new SpringPad(hit, 0, sprite, entity.Raw.AttrBool("playerCanUse", true)));
    }

    private void AddWallSpring(CelesteEntity entity, int dir)
    {
        var anchor = new Vector2(entity.X, entity.Y) * _scale;
        var rotation = dir > 0 ? Mathf.Pi * 0.5f : -Mathf.Pi * 0.5f;
        var sprite = CreateSpringSprite(anchor, rotation, $"WallSpring_{entity.Id}");
        var size = new Vector2(6f, 16f) * _scale;
        var pos = dir > 0
            ? new Vector2(anchor.X, anchor.Y - size.Y * 0.5f)
            : new Vector2(anchor.X - size.X, anchor.Y - size.Y * 0.5f);
        _wallSprings.Add(new SpringPad(new Rect2(pos, size), dir, sprite, entity.Raw.AttrBool("playerCanUse", true)));
    }

    private TextureRect? CreateSpringSprite(Vector2 anchor, float rotation, string name)
    {
        var tex = DanmakuCelesteAssets.Load(DanmakuCelesteAssets.Spring(0));
        var native = tex != null ? tex.GetSize() : new Vector2(12f, 11f);
        var size = native * _scale;
        var node = MakeSprite(DanmakuCelesteAssets.Spring(0), anchor - new Vector2(size.X * 0.5f, size.Y), size, name);
        if (node is not TextureRect sprite)
            return null;

        sprite.PivotOffset = new Vector2(size.X * 0.5f, size.Y);
        sprite.Rotation = rotation;
        sprite.ZIndex = 4;
        return sprite;
    }

    /// <summary>
    /// 对齐 <c>Spring</c> 的 bounce：0.07 秒一帧，<c>0,1,2×9,3,4,5</c>。
    /// 现有图 0 收起、1 半伸、3 伸满、2 回落、4 再收起。
    /// </summary>
    private static readonly int[] SpringBounceFrames = [0, 1, 3, 3, 3, 3, 3, 3, 3, 3, 3, 2, 4, 0];

    private const float SpringFrameSeconds = 0.07f;

    private static void TickSpringSprite(SpringPad spring, float dt)
    {
        if (spring.Sprite == null || !GodotObject.IsInstanceValid(spring.Sprite))
            return;

        var frame = 0;
        if (spring.BounceIndex >= 0)
        {
            spring.BounceTime += dt;
            var index = Mathf.FloorToInt(spring.BounceTime / SpringFrameSeconds);
            if (index >= SpringBounceFrames.Length)
                spring.BounceIndex = -1;
            else
                frame = SpringBounceFrames[index];
        }

        if (spring.Wiggle > 0f)
        {
            spring.Wiggle = Mathf.Max(0f, spring.Wiggle - dt);
            var t = 1f - spring.Wiggle;
            var wave = Mathf.Sin(t * Mathf.Tau * 4f) * spring.Wiggle * 0.2f;
            spring.Sprite.Scale = new Vector2(1f, 1f + wave);
        }
        else if (!Mathf.IsEqualApprox(spring.Sprite.Scale.Y, 1f))
        {
            spring.Sprite.Scale = Vector2.One;
        }

        if (frame == spring.Frame)
            return;

        spring.Frame = frame;
        var tex = DanmakuCelesteAssets.Load(DanmakuCelesteAssets.Spring(frame));
        if (tex != null)
            spring.Sprite.Texture = tex;
    }

    private static void StartSpringBounce(SpringPad spring)
    {
        spring.BounceIndex = 0;
        spring.BounceTime = 0f;
        spring.Wiggle = 1f;
        spring.Frame = -1;
        DanmakuBlueSoulSounds.PlaySpring();
    }

    private void TickWallSprings(DanmakuArena arena, float dt)
    {
        var soul = arena.LocalSoul;
        var hit = soul != null && GodotObject.IsInstanceValid(soul.Node)
            ? soul.GetMovementWorldRect()
            : default;
        foreach (var spring in _wallSprings)
        {
            TickSpringSprite(spring, dt);
            if (soul == null || _springLock > 0f || !spring.CanUse || !DanmakuBulletCollision.Intersects(hit, spring.Hit))
                continue;

            if (!DanmakuBlueSoulGameplay.SideBounce(spring.Dir))
                continue;

            SnapToWallSpring(soul, spring);
            StartSpringBounce(spring);
            _springLock = 0.12f;
            return;
        }
    }

    private static void SnapFeetTo(DanmakuSoul soul, float feetY)
    {
        var bounds = soul.GetMovementBoundsInNode();
        var feet = soul.Node.Position.Y + bounds.End.Y;
        soul.Node.Position += new Vector2(0f, feetY - feet);
    }

    private static void SnapToWallSpring(DanmakuSoul soul, SpringPad spring)
    {
        var bounds = soul.GetMovementBoundsInNode();
        var world = new Rect2(soul.Node.Position + bounds.Position, bounds.Size);
        var dx = spring.Dir > 0
            ? spring.Hit.End.X - world.Position.X
            : spring.Hit.Position.X - world.End.X;
        var slop = 4f * DanmakuBlueSoulGameplay.WorldScale;
        var dy = Mathf.Clamp(spring.Hit.GetCenter().Y - world.End.Y, -slop, slop);
        soul.Node.Position += new Vector2(dx, dy);
    }

    private void AddBreakable(CelesteEntity entity, bool rebound, bool permanent)
    {
        var rect = EntityRect(entity, 8f, 8f);
        var node = AddGrowtangle(rect, $"Break_{entity.Id}");
        DanmakuParkourSolids.SetDynamic(entity.Id, rect);
        _breakables.Add(new Breakable(entity.Id, node, rect, rebound, permanent));
    }

    private void TickBreakables(DanmakuArena arena, float dt)
    {
        var soul = arena.LocalSoul;
        var body = soul != null && GodotObject.IsInstanceValid(soul.Node)
            ? soul.GetMovementWorldRect()
            : default;
        var dashing = DanmakuBlueSoulGameplay.IsDashing;
        foreach (var block in _breakables)
        {
            if (block.Gone)
            {
                if (block.Permanent)
                    continue;

                block.Respawn += dt;
                if (block.Respawn < 0.8f || body.Intersects(block.Rect))
                    continue;

                block.Gone = false;
                block.Respawn = 0f;
                block.Node.Visible = true;
                DanmakuParkourSolids.SetDynamic(block.Id, block.Rect);
                continue;
            }

            if (!dashing || !body.Intersects(block.Rect))
                continue;

            block.Gone = true;
            block.Respawn = 0f;
            block.Node.Visible = false;
            DanmakuParkourSolids.RemoveDynamic(block.Id);
            if (!block.Rebound)
                continue;

            var away = body.GetCenter().X < block.Rect.GetCenter().X ? -1 : 1;
            DanmakuBlueSoulGameplay.Rebound(away);
        }
    }

    private void AddExitGate(CelesteEntity entity)
    {
        var rect = EntityRect(entity, 8f, 8f);
        var node = new Control
        {
            Name = $"Exit_{entity.Id}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            ZIndex = TerrainZ,
        };
        _root.AddChildSafely(node);
        node.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = rect.Size,
            Color = TerrainFill,
        });

        var tileX = Mathf.RoundToInt(entity.X / 8f);
        var tileY = Mathf.RoundToInt(entity.Y / 8f);
        var tilesW = Mathf.Max(1, Mathf.RoundToInt(rect.Size.X / _tile));
        var tilesH = Mathf.Max(1, Mathf.RoundToInt(rect.Size.Y / _tile));
        var gate = new ExitGate(entity.Id, node, rect);
        AddExitEdges(node, tileX, tileY, tilesW, tilesH);
        AddExitLips(gate, tileX, tileY, tilesW, tilesH);
        DanmakuParkourSolids.SetDynamic(entity.Id, rect);
        _exitGates.Add(gate);
    }

    /// <summary>
    /// 朝空气的一侧保留绿边。贴着地形或另一块 Exit 的一侧只留 1 像素接缝，和实心图格内部一样。
    /// 竖缝画在左块的右边，横缝画在上块的下边。
    /// </summary>
    private void AddExitEdges(Control node, int tileX, int tileY, int tilesW, int tilesH)
    {
        var t = _tile;
        var b = EdgePx;
        for (var x = 0; x < tilesW; x++)
        {
            if (!FilledTile(tileX + x, tileY - 1))
                AddStrip(node, x * t, 0f, t, b);

            if (!FilledTile(tileX + x, tileY + tilesH))
                AddStrip(node, x * t, tilesH * t - b, t, b);
            else
                AddSeam(node, x * t, tilesH * t - 1f, t, 1f);
        }

        for (var y = 0; y < tilesH; y++)
        {
            if (!FilledTile(tileX - 1, tileY + y))
                AddStrip(node, 0f, y * t, b, t);

            if (!FilledTile(tileX + tilesW, tileY + y))
                AddStrip(node, tilesW * t - b, y * t, b, t);
            else
                AddSeam(node, tilesW * t - 1f, y * t, 1f, t);
        }
    }

    /// <summary>Exit 透明时，旁边的实心块补回自己的绿边；Exit 显示后这条边淡出。</summary>
    private void AddExitLips(ExitGate gate, int tileX, int tileY, int tilesW, int tilesH)
    {
        var t = _tile;
        var b = EdgePx;
        var origin = gate.Rect.Position;
        for (var x = 0; x < tilesW; x++)
        {
            if (SolidTile(tileX + x, tileY - 1))
                gate.Lips.Add(AddLip(new Rect2(origin.X + x * t, origin.Y - b, t, b)));

            if (SolidTile(tileX + x, tileY + tilesH))
                gate.Lips.Add(AddLip(new Rect2(origin.X + x * t, origin.Y + tilesH * t, t, b)));
        }

        for (var y = 0; y < tilesH; y++)
        {
            if (SolidTile(tileX - 1, tileY + y))
                gate.Lips.Add(AddLip(new Rect2(origin.X - b, origin.Y + y * t, b, t)));

            if (SolidTile(tileX + tilesW, tileY + y))
                gate.Lips.Add(AddLip(new Rect2(origin.X + tilesW * t, origin.Y + y * t, b, t)));
        }
    }

    private ColorRect AddLip(Rect2 rect)
    {
        var lip = new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            Color = TerrainEdge,
            Modulate = new Color(1f, 1f, 1f, 0f),
            ZIndex = TerrainZ,
        };
        _root.AddChildSafely(lip);
        return lip;
    }

    private bool SolidTile(int x, int y) => SolidAt(_room.Solids, x, y);

    private bool FilledTile(int x, int y) => SolidTile(x, y) || _exitTiles.Contains((x, y));

    private void IndexExitTiles()
    {
        foreach (var entity in _room.Entities)
        {
            if (entity.Name != "exitBlock")
                continue;

            var tileX = Mathf.RoundToInt(entity.X / 8f);
            var tileY = Mathf.RoundToInt(entity.Y / 8f);
            var tilesW = Mathf.Max(1, Mathf.RoundToInt((entity.Width > 0f ? entity.Width : 8f) / 8f));
            var tilesH = Mathf.Max(1, Mathf.RoundToInt((entity.Height > 0f ? entity.Height : 8f) / 8f));
            for (var y = 0; y < tilesH; y++)
            {
                for (var x = 0; x < tilesW; x++)
                    _exitTiles.Add((tileX + x, tileY + y));
            }
        }
    }

    private void AwakeExitGates(DanmakuArena arena)
    {
        var soul = arena.LocalSoul;
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return;

        var body = soul.GetMovementWorldRect();
        foreach (var gate in _exitGates)
        {
            if (!body.Intersects(gate.Rect))
                continue;

            gate.Solid = false;
            gate.Alpha = 0f;
            DanmakuParkourSolids.RemoveDynamic(gate.Id);
            ApplyExitVisual(gate);
        }
    }

    private void TickExitGates(DanmakuArena arena, float dt)
    {
        var soul = arena.LocalSoul;
        var body = soul != null && GodotObject.IsInstanceValid(soul.Node)
            ? soul.GetMovementWorldRect()
            : default;
        foreach (var gate in _exitGates)
        {
            if (!gate.Solid && (soul == null || !body.Intersects(gate.Rect)))
            {
                gate.Solid = true;
                DanmakuParkourSolids.SetDynamic(gate.Id, gate.Rect);
            }

            if (!gate.Solid)
            {
                ApplyExitVisual(gate);
                continue;
            }

            gate.Alpha = Mathf.MoveToward(gate.Alpha, 1f, dt);
            ApplyExitVisual(gate);
        }
    }

    private static void ApplyExitVisual(ExitGate gate)
    {
        var alpha = gate.Solid ? gate.Alpha : 0f;
        gate.Node.Modulate = new Color(1f, 1f, 1f, alpha);
        var lip = new Color(1f, 1f, 1f, 1f - alpha);
        foreach (var edge in gate.Lips)
            edge.Modulate = lip;
    }

    private static void AddSeam(Control parent, float x, float y, float w, float h)
    {
        parent.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(x, y),
            Size = new Vector2(Mathf.Max(1f, w), Mathf.Max(1f, h)),
            Color = TerrainSeam,
        });
    }

    private void AddTrackSpinner(CelesteEntity entity)
    {
        if (entity.Nodes.Count == 0)
        {
            AddSpinner(entity);
            return;
        }

        var start = new Vector2(entity.X, entity.Y) * _scale;
        var end = entity.Nodes[0] * _scale;
        var speed = entity.Raw.AttrString("speed", "Normal");
        var (move, pause) = speed switch
        {
            "Slow" => (0.9f, 0.3f),
            "Fast" => (0.3f, 0.6f),
            _ => (0.4f, 0.2f),
        };
        var tex = DanmakuCelesteAssets.Load(DanmakuCelesteAssets.Spinner);
        var native = tex != null ? tex.GetSize() : new Vector2(19f, 19f);
        var size = native * _scale;
        var trackBar = new Rect2(
            new Vector2(Mathf.Min(start.X, end.X), Mathf.Min(start.Y, end.Y)),
            new Vector2(Mathf.Max(_tile * 0.15f, Mathf.Abs(end.X - start.X)), Mathf.Max(_tile * 0.15f, Mathf.Abs(end.Y - start.Y))));
        AddBar(trackBar, new Color(1f, 1f, 1f, 0.18f));
        var node = MakeSprite(DanmakuCelesteAssets.Spinner, start - size * 0.5f, size, $"Track_{entity.Id}");
        node.ZIndex = 6;
        var track = new TrackSpinner(node, start, end, size, 6f * _scale, move, pause);
        _tracks.Add(track);
        _graze.Add(new DanmakuGrazeTarget
        {
            GetHitbox = () => track.Hit.Grow(_tile * 0.2f),
            GrazePoints = HazardGrazePoints,
        });
    }

    private void TickTracks(float dt)
    {
        foreach (var track in _tracks)
            track.Tick(dt);
    }

    private void TickSprings(DanmakuArena arena, float dt)
    {
        _springLock = Mathf.Max(0f, _springLock - dt);
        var soul = arena.LocalSoul;
        var hit = soul != null && GodotObject.IsInstanceValid(soul.Node)
            ? soul.GetMovementWorldRect()
            : default;
        foreach (var spring in _springs)
        {
            TickSpringSprite(spring, dt);
            if (soul == null || _springLock > 0f || !spring.CanUse || DanmakuBlueSoulGameplay.PhysicsSpeed.Y < 0f)
                continue;

            if (!DanmakuBulletCollision.Intersects(hit, spring.Hit))
                continue;

            SnapFeetTo(soul, spring.Hit.Position.Y);
            DanmakuBlueSoulGameplay.SuperBounce();
            StartSpringBounce(spring);
            _springLock = 0.12f;
            return;
        }
    }

    private void TickBoosters(DanmakuArena arena, float dt)
    {
        foreach (var booster in _boosters)
            TickBoosterSprite(booster, dt);

        _boosterLock = Mathf.Max(0f, _boosterLock - dt);
        var soul = arena.LocalSoul;
        if (soul == null || _boosterLock > 0f)
            return;

        var hit = soul.GetHitbox();
        foreach (var booster in _boosters)
        {
            if (!DanmakuBulletCollision.Intersects(hit, booster.Hit))
                continue;

            var aim = DanmakuBlueSoulGameplay.LastAim;
            if (aim == Vector2.Zero)
                aim = Vector2.Right;
            DanmakuBlueSoulGameplay.Launch(aim.Normalized() * 240f);
            booster.Pop = 0.22f;
            _boosterLock = 0.35f;
            return;
        }
    }

    private void AddBooster(CelesteEntity entity)
    {
        var red = entity.Raw.AttrBool("red");
        var hit = Centered(entity.X, entity.Y, 14f, 14f);
        TextureRect? sprite = null;
        if (red)
        {
            var tex = DanmakuCelesteAssets.Load(DanmakuCelesteAssets.RedBubble(0));
            var native = tex != null ? tex.GetSize() : new Vector2(18f, 18f);
            var size = native * _scale;
            var pos = new Vector2(entity.X, entity.Y) * _scale - size * 0.5f;
            var node = MakeSprite(DanmakuCelesteAssets.RedBubble(0), pos, size, $"Booster_{entity.Id}");
            sprite = node as TextureRect;
            node.ZIndex = 5;
        }
        else
        {
            AddBar(hit, new Color(0.2f, 0.9f, 1f, 0.9f));
        }

        _boosters.Add(new BoosterBubble(hit, sprite));
    }

    private void TickBoosterSprite(BoosterBubble booster, float dt)
    {
        if (booster.Sprite == null || !GodotObject.IsInstanceValid(booster.Sprite))
            return;

        int frame;
        if (booster.Pop > 0f)
        {
            booster.Pop = Mathf.Max(0f, booster.Pop - dt);
            frame = booster.Pop > 0.1f ? 4 : 5;
        }
        else
        {
            booster.Anim += dt;
            frame = Mathf.PosMod(Mathf.FloorToInt(booster.Anim / 0.08f), 4);
        }

        if (frame == booster.Frame)
            return;

        booster.Frame = frame;
        var tex = DanmakuCelesteAssets.Load(DanmakuCelesteAssets.RedBubble(frame));
        if (tex != null)
            booster.Sprite.Texture = tex;
    }

    private void TickFakeWalls(DanmakuArena arena, float dt)
    {
        var soul = arena.LocalSoul;
        var hit = soul != null && GodotObject.IsInstanceValid(soul.Node)
            ? soul.GetMovementWorldRect()
            : default;
        foreach (var wall in _fakeWalls)
        {
            if (wall.Broken)
                continue;

            if (!wall.Fading)
            {
                if (soul == null || !DanmakuBulletCollision.Intersects(hit, wall.Rect.Grow(6f)))
                    continue;

                wall.Fading = true;
                DanmakuParkourSolids.RemoveDynamic(wall.Id);
                DanmakuParkourSolids.Unseal(wall.Id);
                DanmakuBlueSoulSounds.PlaySecret();
                SpawnSecretMotes(wall.Rect);
            }

            wall.Fade = Mathf.Min(1f, wall.Fade + dt / 0.5f);
            wall.Node.Modulate = new Color(1f, 1f, 1f, 1f - wall.Fade);
            if (wall.Fade < 1f)
                continue;

            wall.Broken = true;
            wall.Node.Visible = false;
        }
    }

    private void SpawnSecretMotes(Rect2 rect)
    {
        var rng = new RandomNumberGenerator();
        rng.Randomize();
        var count = Mathf.Clamp(Mathf.RoundToInt(rect.Size.X * rect.Size.Y / (_tile * _tile * 4f)), 6, 18);
        for (var i = 0; i < count; i++)
        {
            var size = rng.RandfRange(2f, 4f);
            var mote = new ColorRect
            {
                Name = "SecretMote",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = new Color(0.75f, 1f, 0.85f, rng.RandfRange(0.45f, 0.9f)),
                Position = rect.Position + new Vector2(rng.RandfRange(0f, rect.Size.X), rng.RandfRange(0f, rect.Size.Y)),
                Size = new Vector2(size, size),
                ZIndex = 8,
            };
            _root.AddChildSafely(mote);
            var vel = new Vector2(rng.RandfRange(-18f, 18f), rng.RandfRange(-36f, -8f)) * Unit;
            _ = FadeMote(mote, vel);
        }
    }

    private async Task FadeMote(ColorRect mote, Vector2 velocity)
    {
        var life = 0.45f;
        var elapsed = 0f;
        var start = mote.Color.A;
        while (elapsed < life && GodotObject.IsInstanceValid(mote))
        {
            var dt = await DanmakuFrameWait.NextDeltaAsync();
            elapsed += dt;
            mote.Position += velocity * dt;
            velocity.Y += 40f * Unit * dt;
            var t = Mathf.Clamp(elapsed / life, 0f, 1f);
            mote.Color = mote.Color with { A = (1f - t) * start };
        }

        if (GodotObject.IsInstanceValid(mote))
            mote.QueueFree();
    }

    private void TickCrumble(float dt)
    {
        var soul = _arena?.LocalSoul;
        var standingId = 0;
        var climbingId = 0;
        var body = default(Rect2);
        if (soul != null && GodotObject.IsInstanceValid(soul.Node))
        {
            body = soul.GetMovementWorldRect();
            DanmakuParkourSolids.TryGetDynamicBelow(body, 2f, out standingId);
            if (DanmakuBlueSoulGameplay.IsClimbing)
                DanmakuParkourSolids.TryGetDynamicBeside(body, DanmakuBlueSoulGameplay.Facing, 3f, out climbingId);
        }

        foreach (var crumble in _crumbles)
        {
            switch (crumble.Phase)
            {
                case CrumblePhase.Idle:
                    if (standingId != crumble.Id && climbingId != crumble.Id)
                        break;

                    crumble.Phase = CrumblePhase.Shake;
                    crumble.Time = 0f;
                    DanmakuBlueSoulSounds.PlayCrumble();
                    break;

                case CrumblePhase.Shake:
                    crumble.Time += dt;
                    var amp = Mathf.Max(1f, _tile * 0.08f);
                    crumble.Node.Position = crumble.Rect.Position + new Vector2(
                        Mathf.Sin(crumble.Time * 78f) * amp,
                        Mathf.Cos(crumble.Time * 63f) * amp * 0.65f);
                    if (crumble.Time < 0.4f)
                        break;

                    crumble.Phase = CrumblePhase.Fall;
                    crumble.Time = 0f;
                    crumble.Node.Position = crumble.Rect.Position;
                    DanmakuParkourSolids.RemoveDynamic(crumble.Id);
                    break;

                case CrumblePhase.Fall:
                    crumble.Time += dt;
                    FadeCrumbleOutline(crumble, dt);
                    if (!AdvanceCrumbleFall(crumble))
                        break;

                    crumble.Phase = CrumblePhase.Gone;
                    crumble.Time = 0f;
                    foreach (var child in crumble.Node.GetChildren())
                    {
                        if (child != crumble.Outline && child is CanvasItem tile)
                            tile.Visible = false;
                    }

                    if (crumble.Outline != null)
                        crumble.Outline.Visible = true;
                    break;

                case CrumblePhase.Gone:
                    crumble.Time += dt;
                    FadeCrumbleOutline(crumble, dt);
                    if (crumble.Time < 1.2f || CrumbleOccupied(crumble.Rect, body))
                        break;

                    RestoreCrumble(crumble);
                    break;
            }
        }
    }

    private bool AdvanceCrumbleFall(Crumble crumble)
    {
        var index = 0;
        var done = true;
        foreach (var child in crumble.Node.GetChildren())
        {
            if (child is not CanvasItem tile || child.Name == "Outline")
                continue;

            var start = index * 0.06f;
            var u = Mathf.Clamp((crumble.Time - start) / 0.42f, 0f, 1f);
            if (u < 1f)
                done = false;

            var drop = u * u * _tile * 2.4f;
            if (tile is Control control)
                control.Position = new Vector2(index * _tile, drop);

            tile.Modulate = new Color(1f, 1f, 1f, 1f - u);
            if (tile is TextureRect rect)
            {
                var frame = Mathf.Clamp(Mathf.FloorToInt(u * 4f), 0, 3);
                var tex = DanmakuCelesteAssets.Load(DanmakuCelesteAssets.Crumble(frame));
                if (tex != null)
                    rect.Texture = tex;
            }

            index++;
        }

        return done || crumble.Time >= 1.4f;
    }

    private void RestoreCrumble(Crumble crumble)
    {
        crumble.Phase = CrumblePhase.Idle;
        crumble.Time = 0f;
        crumble.Node.Visible = true;
        crumble.Node.Position = crumble.Rect.Position;
        var index = 0;
        var idle = DanmakuCelesteAssets.Load(DanmakuCelesteAssets.Crumble(0));
        foreach (var child in crumble.Node.GetChildren())
        {
            if (child is not CanvasItem tile || child.Name == "Outline")
                continue;

            tile.Visible = true;
            tile.Modulate = Colors.White;
            if (tile is Control control)
                control.Position = new Vector2(index * _tile, 0f);
            if (tile is TextureRect rect && idle != null)
                rect.Texture = idle;

            index++;
        }

        DanmakuParkourSolids.SetDynamic(crumble.Id, crumble.Rect);
        crumble.OutlineAlpha = 0f;
        if (crumble.Outline != null)
        {
            crumble.Outline.Visible = false;
            crumble.Outline.Modulate = new Color(1f, 1f, 1f, 0f);
        }
    }

    private bool CrumbleOccupied(Rect2 rect, Rect2 player)
    {
        if (player.Size.X > 0f && player.Intersects(rect))
            return true;

        foreach (var seeker in _seekers)
        {
            if (seeker.PhysicsWorld.Intersects(rect))
                return true;
        }

        return false;
    }

    private void FadeCrumbleOutline(Crumble crumble, float dt)
    {
        if (crumble.Outline == null)
            return;

        crumble.OutlineAlpha = Mathf.MoveToward(crumble.OutlineAlpha, 1f, dt * 2f);
        crumble.Outline.Visible = true;
        crumble.Outline.Modulate = new Color(1f, 1f, 1f, crumble.OutlineAlpha);
    }

    /// <summary>
    /// 蔚蓝 <c>objects/crumbleBlock/outline</c> 的 32×8 图：左、中、右、单格。
    /// 每格 8×8，虚线在上 6 行。
    /// </summary>
    private static readonly string[] CrumbleOutlineRows =
    [
        "W.WW..WW..WW..WW..WW..WWWW....WW",
        "W......................WW......W",
        "................................",
        "................................",
        "W......................WW......W",
        "WW..WW..WW..WW..WW..WW.WWW....WW",
    ];

    private static Texture2D? _crumbleOutline;

    private static Texture2D CrumbleOutlineTexture()
    {
        if (_crumbleOutline != null && GodotObject.IsInstanceValid(_crumbleOutline))
            return _crumbleOutline;

        var image = Image.CreateEmpty(32, 8, false, Image.Format.Rgba8);
        for (var y = 0; y < CrumbleOutlineRows.Length; y++)
        {
            var row = CrumbleOutlineRows[y];
            for (var x = 0; x < row.Length; x++)
            {
                if (row[x] == 'W')
                    image.SetPixel(x, y, Colors.White);
            }
        }

        _crumbleOutline = ImageTexture.CreateFromImage(image);
        return _crumbleOutline;
    }

    private Control CreateCrumbleOutline(int tiles)
    {
        var outline = new Control
        {
            Name = "Outline",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
            Modulate = new Color(1f, 1f, 1f, 0f),
            ZIndex = 1,
        };
        var sheet = CrumbleOutlineTexture();
        var single = tiles <= 1;
        for (var i = 0; i < tiles; i++)
        {
            var column = single ? 3 : i == 0 ? 0 : i == tiles - 1 ? 2 : 1;
            var region = new Rect2(column * 8, 0, 8, 8);
            var atlas = new AtlasTexture
            {
                Atlas = sheet,
                Region = region,
                FilterClip = true,
            };
            outline.AddChildSafely(new TextureRect
            {
                Name = $"o{i}",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = atlas,
                Position = new Vector2(i * _tile, 0f),
                Size = new Vector2(_tile, _tile),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            });
        }

        return outline;
    }

    private void TickFalling(float dt)
    {
        var soul = _arena?.LocalSoul;
        var standingId = 0;
        if (soul != null)
            DanmakuParkourSolids.TryGetDynamicBelow(soul.GetMovementWorldRect(), 2f, out standingId);

        foreach (var block in _falling)
        {
            if (block.Dead)
                continue;

            if (!block.IsFalling)
            {
                if (standingId == block.Id)
                    block.Delay += dt;
                if (block.Delay < 0.2f)
                    continue;

                block.IsFalling = true;
            }

            block.Speed += 900f * _scale / 2.5f * dt;
            block.Rect = new Rect2(block.Rect.Position + new Vector2(0f, block.Speed * dt), block.Rect.Size);
            block.Node.Position = block.Rect.Position;
            DanmakuParkourSolids.SetDynamic(block.Id, block.Rect);
            if (block.Rect.Position.Y < _roomH + _tile * 4f)
                continue;

            block.Dead = true;
            DanmakuParkourSolids.RemoveDynamic(block.Id);
            block.Node.Visible = false;
        }
    }

    private void TickLocks(float dt)
    {
        var soul = _arena?.LocalSoul;
        if (soul == null)
            return;

        var hit = soul.GetHitbox();
        foreach (var door in _locks)
        {
            if (door.Opening)
            {
                DanmakuParkourSolids.RemoveDynamic(door.Id);
                door.Frame += dt * 18f;
                var index = Mathf.Clamp(Mathf.FloorToInt(door.Frame), 0, 13);
                ApplyLockFrame(door, index);
                if (index < 13)
                    continue;

                door.Opening = false;
                door.Open = true;
                door.Node.Visible = false;
                continue;
            }

            if (door.Open || door.AwaitingKey || DanmakuCelesteSession.Keys <= 0)
                continue;

            var near = door.Rect.Grow(Mathf.Max(14f, _tile * 0.9f));
            var body = soul.GetMovementWorldRect();
            if (!DanmakuBulletCollision.Intersects(body, near) && !DanmakuBulletCollision.Intersects(hit, near))
                continue;

            var key = TakeFollowingKey();
            if (key == null)
                continue;

            DanmakuCelesteSession.Keys--;
            DanmakuCelesteSession.MarkLockOpen(door.Id);
            door.AwaitingKey = true;
            BeginKeyInsert(key, door);
        }
    }

    private Pickup? TakeFollowingKey()
    {
        for (var i = 0; i < _followers.Count; i++)
        {
            var pickup = _followers[i];
            if (pickup.IsEgg || pickup.Consumed || pickup.Inserting)
                continue;

            _followers.RemoveAt(i);
            return pickup;
        }

        return null;
    }

    private void BeginKeyInsert(Pickup key, LockDoor door)
    {
        key.Inserting = true;
        key.InsertTime = 0f;
        key.InsertFrom = key.Node.Position + key.Size * 0.5f;
        key.InsertTo = door.Rect.GetCenter();
        key.InsertDoor = door;
        key.Node.ZIndex = 20;
        key.Node.PivotOffset = key.Size * 0.5f;
    }

    private void TickKeyInsert(float dt)
    {
        foreach (var key in _keys)
        {
            if (!key.Inserting || key.Consumed || !GodotObject.IsInstanceValid(key.Node))
                continue;

            key.InsertTime += dt;
            var t = Mathf.Clamp(key.InsertTime / 0.42f, 0f, 1f);
            var ease = t * t * t;
            var center = key.InsertFrom.Lerp(key.InsertTo, ease);
            center.Y -= Mathf.Sin(t * Mathf.Pi) * 12f * Unit;
            var size = key.Size * Mathf.Lerp(1f, 0.22f, t * t);
            key.Node.PivotOffset = size * 0.5f;
            key.Node.Size = size;
            key.Node.Position = center - size * 0.5f;
            key.Node.Rotation = t * Mathf.Tau * 2.25f;
            if (t < 1f)
                continue;

            var door = key.InsertDoor;
            ConsumePickup(key);
            if (door == null)
                continue;

            door.AwaitingKey = false;
            door.Opening = true;
            door.Frame = 0f;
            SpawnSecretMotes(new Rect2(door.Rect.GetCenter() - Vector2.One * _tile * 0.4f, Vector2.One * _tile * 0.8f));
        }
    }

    private void TickSeekers(DanmakuArena arena, float dt)
    {
        if (_seekers.Count == 0)
            return;

        var view = DanmakuCelesteSession.CameraViewSize(_scale);
        var camera = new Rect2(-_root.Position / _scale, view / _scale);
        foreach (var seeker in _seekers)
        {
            seeker.Tick(dt, arena, camera);
            var body = seeker.BodyWorld;
            foreach (var block in _breakables)
            {
                if (!block.Permanent || block.Gone || !body.Intersects(block.Rect))
                    continue;

                block.Gone = true;
                block.Node.Visible = false;
                DanmakuParkourSolids.RemoveDynamic(block.Id);
            }
        }
    }

    private Rect2 EntityRect(CelesteEntity entity, float fallbackW = 8f, float fallbackH = 8f)
    {
        var w = entity.Width > 0f ? entity.Width : fallbackW;
        var h = entity.Height > 0f ? entity.Height : fallbackH;
        return new Rect2(entity.X * _scale, entity.Y * _scale, w * _scale, h * _scale);
    }

    private Rect2 Centered(float x, float y, float w, float h)
    {
        var size = new Vector2(w, h) * _scale;
        return new Rect2(new Vector2(x, y) * _scale - size * 0.5f, size);
    }

    private Pickup AddPickup(CelesteEntity entity, string path, float nativeW, float nativeH, bool isEgg)
    {
        var size = new Vector2(nativeW, nativeH) * _scale;
        var pos = new Vector2(entity.X, entity.Y) * _scale - size * 0.5f;
        var node = MakeSprite(path, pos, size, $"Pickup_{entity.Id}");
        node.ZIndex = 6;
        return new Pickup(entity.Id, node, new Rect2(pos, size), size, pos, entity.Id * 0.73f, isEgg);
    }

    private void AddSpinner(CelesteEntity entity)
    {
        var tex = DanmakuCelesteAssets.Load(DanmakuCelesteAssets.Spinner);
        var native = tex != null ? tex.GetSize() : new Vector2(19f, 19f);
        var size = native * _scale;
        var pos = new Vector2(entity.X, entity.Y) * _scale - size * 0.5f;
        var sprite = MakeSprite(DanmakuCelesteAssets.Spinner, pos, size, $"Spinner_{entity.Id}");
        sprite.ZIndex = SpinnerZ;
        var hit = SpinnerHit(new Vector2(entity.X, entity.Y) * _scale);
        _spinners.Add(new Hazard(hit, false));
        AddGraze(hit.Grow(_tile * 0.2f), StaticHazardGrazePoints);
    }

    private void AddCrumble(CelesteEntity entity)
    {
        var rect = EntityRect(entity, fallbackH: 8f);
        var node = new Control
        {
            Name = $"Crumble_{entity.Id}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            ZIndex = TerrainZ,
        };
        _root.AddChildSafely(node);
        var tiles = Mathf.Max(1, Mathf.RoundToInt(entity.Width / 8f));
        for (var i = 0; i < tiles; i++)
        {
            var sprite = MakeSprite(
                DanmakuCelesteAssets.Crumble(0),
                new Vector2(i * _tile, 0f),
                new Vector2(_tile, _tile),
                $"t{i}",
                node);
        }

        var outline = CreateCrumbleOutline(tiles);
        node.AddChildSafely(outline);
        DanmakuParkourSolids.SetDynamic(entity.Id, rect);
        _crumbles.Add(new Crumble(entity.Id, node, rect, outline));
    }

    private void AddFakeWall(CelesteEntity entity)
    {
        var rect = EntityRect(entity, 8f, 8f);
        var node = new Control
        {
            Name = $"Fake_{entity.Id}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            ZIndex = 20,
        };
        _root.AddChildSafely(node);
        node.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = rect.Size,
            Color = TerrainFill,
        });
        var tileX = Mathf.RoundToInt(entity.X / 8f);
        var tileY = Mathf.RoundToInt(entity.Y / 8f);
        var tilesW = Mathf.Max(1, Mathf.RoundToInt(rect.Size.X / _tile));
        var tilesH = Mathf.Max(1, Mathf.RoundToInt(rect.Size.Y / _tile));
        AddMaskedEdges(node, tileX, tileY, tilesW, tilesH);
        DanmakuParkourSolids.SetDynamic(entity.Id, rect);
        DanmakuParkourSolids.Seal(entity.Id, rect);
        _fakeWalls.Add(new FakeWall(entity.Id, node, rect));
    }

    private void IndexFakeTiles()
    {
        foreach (var entity in _room.Entities)
        {
            if (entity.Name != "fakeWall")
                continue;

            var tileX = Mathf.RoundToInt(entity.X / 8f);
            var tileY = Mathf.RoundToInt(entity.Y / 8f);
            var tilesW = Mathf.Max(1, Mathf.RoundToInt((entity.Width > 0f ? entity.Width : 8f) / 8f));
            var tilesH = Mathf.Max(1, Mathf.RoundToInt((entity.Height > 0f ? entity.Height : 8f) / 8f));
            for (var y = 0; y < tilesH; y++)
            {
                for (var x = 0; x < tilesW; x++)
                    _fakeTiles.Add((tileX + x, tileY + y));
            }
        }
    }

    private bool BlocksEdge(int x, int y) =>
        SolidAt(_room.Solids, x, y) || _fakeTiles.Contains((x, y));

    private void AddMaskedEdges(Control parent, int tileX, int tileY, int tilesW, int tilesH)
    {
        var t = _tile;
        var b = EdgePx;
        for (var x = 0; x < tilesW; x++)
        {
            if (!BlocksEdge(tileX + x, tileY - 1))
                AddLocalFill(parent, new Rect2(x * t, 0f, t, b), TerrainEdge);
            else
                AddLocalFill(parent, new Rect2(x * t, 0f, t, 1f), TerrainSeam);

            if (!BlocksEdge(tileX + x, tileY + tilesH))
                AddLocalFill(parent, new Rect2(x * t, tilesH * t - b, t, b), TerrainEdge);
            else
                AddLocalFill(parent, new Rect2(x * t, tilesH * t - 1f, t, 1f), TerrainSeam);
        }

        for (var y = 0; y < tilesH; y++)
        {
            if (!BlocksEdge(tileX - 1, tileY + y))
                AddLocalFill(parent, new Rect2(0f, y * t, b, t), TerrainEdge);
            else
                AddLocalFill(parent, new Rect2(0f, y * t, 1f, t), TerrainSeam);

            if (!BlocksEdge(tileX + tilesW, tileY + y))
                AddLocalFill(parent, new Rect2(tilesW * t - b, y * t, b, t), TerrainEdge);
            else
                AddLocalFill(parent, new Rect2(tilesW * t - 1f, y * t, 1f, t), TerrainSeam);
        }
    }

    private static void AddLocalFill(Control parent, Rect2 rect, Color color)
    {
        parent.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            Color = color,
        });
    }

    private void AddFalling(CelesteEntity entity)
    {
        var rect = EntityRect(entity, 8f, 8f);
        var node = AddGrowtangle(rect, $"Fall_{entity.Id}");
        DanmakuParkourSolids.SetDynamic(entity.Id, rect);
        _falling.Add(new Falling(entity.Id, node, rect));
    }

    private void AddLock(CelesteEntity entity)
    {
        var rect = new Rect2(entity.X * _scale, entity.Y * _scale, 32f * _scale, 32f * _scale);
        var node = MakeSprite(DanmakuCelesteAssets.KeyDoor(0), rect.Position, rect.Size, $"Lock_{entity.Id}");
        DanmakuParkourSolids.SetDynamic(entity.Id, rect);
        _locks.Add(new LockDoor(entity.Id, node, rect));
    }

    private void PlaceSpikeRow(DanmakuCelesteSpikeDir dir, CelesteEntity entity)
    {
        var width = entity.Width > 0f ? entity.Width : 8f;
        var count = Mathf.Max(1, Mathf.RoundToInt(width / 8f));
        for (var i = 0; i < count; i++)
            AddSpike(dir, entity.X + i * 8f, entity.Y);
    }

    private void PlaceSpikeColumn(DanmakuCelesteSpikeDir dir, CelesteEntity entity)
    {
        var height = entity.Height > 0f ? entity.Height : 8f;
        var count = Mathf.Max(1, Mathf.RoundToInt(height / 8f));
        for (var i = 0; i < count; i++)
            AddSpike(dir, entity.X, entity.Y + i * 8f);
    }

    private void AddSpike(DanmakuCelesteSpikeDir dir, float x, float y)
    {
        var native = dir is DanmakuCelesteSpikeDir.Left or DanmakuCelesteSpikeDir.Right
            ? new Vector2(7f, 9f)
            : new Vector2(9f, 7f);
        var visual = native * _scale;
        var pos = new Vector2(x, y) * _scale;
        if (dir == DanmakuCelesteSpikeDir.Left)
            pos.X -= visual.X;
        if (dir == DanmakuCelesteSpikeDir.Up)
            pos.Y -= visual.Y;

        MakeSprite(DanmakuCelesteAssets.Spike(dir), pos, visual, $"Spike_{dir}");
        var hit = SpikeHit(dir, x, y);
        _spikeHits.Add(hit);
        if (dir != DanmakuCelesteSpikeDir.Down)
            _ledgeSpikes.Add(hit);
        AddGraze(hit.Grow(_tile * 0.12f), StaticHazardGrazePoints);
    }

    /// <summary>蔚蓝尖刺杀人区只有贴着墙的 3 像素，尖端那一截不伤人。</summary>
    private Rect2 SpikeHit(DanmakuCelesteSpikeDir dir, float x, float y)
    {
        const float depth = 3f;
        return dir switch
        {
            DanmakuCelesteSpikeDir.Up => new Rect2(x * _scale, (y - depth) * _scale, 8f * _scale, depth * _scale),
            DanmakuCelesteSpikeDir.Down => new Rect2(x * _scale, y * _scale, 8f * _scale, depth * _scale),
            DanmakuCelesteSpikeDir.Left => new Rect2((x - depth) * _scale, y * _scale, depth * _scale, 8f * _scale),
            _ => new Rect2(x * _scale, y * _scale, depth * _scale, 8f * _scale),
        };
    }

    /// <summary>
    /// 圆的外接框。原版是 <c>ColliderList(Circle(6), Hitbox(16, 4, -8, -3))</c>。
    /// </summary>
    private Rect2 SpinnerHit(Vector2 center)
    {
        var radius = 6f * _scale;
        return new Rect2(center - new Vector2(radius, radius), new Vector2(radius * 2f, radius * 2f));
    }

    private Rect2 SpinnerBar(Vector2 center) =>
        new(center.X - 8f * _scale, center.Y - 3f * _scale, 16f * _scale, 4f * _scale);

    private bool SpinnerHits(Vector2 center, Rect2 rect)
    {
        var radius = 6f * _scale;
        var closest = new Vector2(
            Mathf.Clamp(center.X, rect.Position.X, rect.End.X),
            Mathf.Clamp(center.Y, rect.Position.Y, rect.End.Y));
        if (center.DistanceSquaredTo(closest) <= radius * radius)
            return true;

        return SpinnerBar(center).Intersects(rect);
    }

    internal void CollectDebugHitboxes(
        Action<Rect2, CanvasItem, Color> addRect,
        Action<Vector2, float, CanvasItem, Color> addCircle)
    {
        var hazard = new Color(1f, 0.28f, 0.22f);
        var attack = new Color(1f, 0.55f, 0.15f);
        foreach (var spike in _spikeHits)
            addRect(spike, _root, hazard);

        foreach (var spinner in _spinners)
        {
            if (spinner.Dead)
                continue;

            var center = spinner.Hit.GetCenter();
            addCircle(center, 6f * _scale, _root, hazard);
            addRect(SpinnerBar(center), _root, hazard);
        }

        foreach (var track in _tracks)
        {
            var center = track.Hit.GetCenter();
            addCircle(center, track.Radius, _root, hazard);
            addRect(new Rect2(center.X - 8f * _scale, center.Y - 3f * _scale, 16f * _scale, 4f * _scale), _root, hazard);
        }

        foreach (var seeker in _seekers)
        {
            addRect(seeker.PhysicsWorld, _root, Colors.White);
            addRect(seeker.AttackWorld, _root, attack);
            addRect(seeker.BounceWorld, _root, new Color(0.45f, 1f, 0.35f));
        }

        var spring = new Color(0.35f, 0.85f, 1f);
        foreach (var pad in _springs)
            addRect(pad.Hit, _root, spring);
        foreach (var pad in _wallSprings)
            addRect(pad.Hit, _root, spring);
    }

    private Control AddFill(Rect2 rect, Color color, string name)
    {
        var node = new ColorRect
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            Color = color,
            ZIndex = TerrainZ,
        };
        _root.AddChildSafely(node);
        return node;
    }

    private void AddJumpThruVisual(Rect2 rect)
    {
        var lip = Mathf.Max(3f, _tile * 0.2f);
        var bodyH = Mathf.Max(lip * 2.2f, _tile * 0.42f);
        var body = new Rect2(rect.Position, new Vector2(rect.Size.X, bodyH));
        AddFill(body, TerrainFill, "JumpThru");
        AddFill(new Rect2(rect.Position, new Vector2(rect.Size.X, lip)), TerrainEdge, "JumpThruLip");
    }

    private Control AddGrowtangle(Rect2 rect, string name)
    {
        var holder = new Control
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            ZIndex = TerrainZ,
        };
        _root.AddChildSafely(holder);
        var b = EdgePx;
        holder.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = rect.Size,
            Color = TerrainFill,
        });
        AddStrip(holder, 0f, 0f, rect.Size.X, b);
        AddStrip(holder, 0f, rect.Size.Y - b, rect.Size.X, b);
        AddStrip(holder, 0f, 0f, b, rect.Size.Y);
        AddStrip(holder, rect.Size.X - b, 0f, b, rect.Size.Y);
        return holder;
    }

    private static void AddStrip(Control parent, float x, float y, float w, float h)
    {
        parent.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(x, y),
            Size = new Vector2(Mathf.Max(1f, w), Mathf.Max(1f, h)),
            Color = TerrainEdge,
        });
    }

    private void AddSolidSilhouette(bool[,] solids)
    {
        var cols = solids.GetLength(0);
        var rows = solids.GetLength(1);
        var t = _tile;
        var b = EdgePx;

        for (var y = 0; y < rows; y++)
        {
            var x = 0;
            while (x < cols)
            {
                if (!solids[x, y] || FilledAt(solids, x, y - 1))
                {
                    x++;
                    continue;
                }

                var start = x;
                while (x < cols && solids[x, y] && !FilledAt(solids, x, y - 1))
                    x++;
                AddFill(new Rect2(start * t, y * t, (x - start) * t, b), TerrainEdge, "EdgeU");
            }

            x = 0;
            while (x < cols)
            {
                if (!solids[x, y] || FilledAt(solids, x, y + 1))
                {
                    x++;
                    continue;
                }

                var start = x;
                while (x < cols && solids[x, y] && !FilledAt(solids, x, y + 1))
                    x++;
                AddFill(new Rect2(start * t, (y + 1) * t - b, (x - start) * t, b), TerrainEdge, "EdgeD");
            }

            x = 0;
            while (x < cols)
            {
                if (!solids[x, y] || !FilledAt(solids, x, y + 1))
                {
                    x++;
                    continue;
                }

                var start = x;
                while (x < cols && solids[x, y] && FilledAt(solids, x, y + 1))
                    x++;
                AddFill(new Rect2(start * t, (y + 1) * t - 1f, (x - start) * t, 1f), TerrainSeam, "SeamH");
            }
        }

        for (var x = 0; x < cols; x++)
        {
            var y = 0;
            while (y < rows)
            {
                if (!solids[x, y] || FilledAt(solids, x - 1, y))
                {
                    y++;
                    continue;
                }

                var start = y;
                while (y < rows && solids[x, y] && !FilledAt(solids, x - 1, y))
                    y++;
                AddFill(new Rect2(x * t, start * t, b, (y - start) * t), TerrainEdge, "EdgeL");
            }

            y = 0;
            while (y < rows)
            {
                if (!solids[x, y] || FilledAt(solids, x + 1, y))
                {
                    y++;
                    continue;
                }

                var start = y;
                while (y < rows && solids[x, y] && !FilledAt(solids, x + 1, y))
                    y++;
                AddFill(new Rect2((x + 1) * t - b, start * t, b, (y - start) * t), TerrainEdge, "EdgeR");
            }

            y = 0;
            while (y < rows)
            {
                if (!solids[x, y] || !FilledAt(solids, x + 1, y))
                {
                    y++;
                    continue;
                }

                var start = y;
                while (y < rows && solids[x, y] && FilledAt(solids, x + 1, y))
                    y++;
                AddFill(new Rect2((x + 1) * t - 1f, start * t, 1f, (y - start) * t), TerrainSeam, "SeamV");
            }
        }
    }

    private static bool SolidAt(bool[,] solids, int x, int y)
    {
        if (x < 0 || y < 0 || x >= solids.GetLength(0) || y >= solids.GetLength(1))
            return false;

        return solids[x, y];
    }

    /// <summary>实心图格，或 Exit block 占住的格子。贴在一起时按同一块地形收边。</summary>
    private bool FilledAt(bool[,] solids, int x, int y) =>
        SolidAt(solids, x, y) || _exitTiles.Contains((x, y));

    private void AddBar(Rect2 rect, Color color)
    {
        _root.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            Color = color,
        });
    }

    private Control MakeSprite(string path, Vector2 pos, Vector2 size, string name, Control? parent = null)
    {
        var target = parent ?? _root;
        var tex = DanmakuCelesteAssets.Load(path);
        if (tex == null)
        {
            var fallback = new ColorRect
            {
                Name = name,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Position = pos,
                Size = size,
                Color = Colors.White,
            };
            target.AddChildSafely(fallback);
            return fallback;
        }

        var sprite = new TextureRect
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = pos,
            Size = size,
            Texture = tex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        target.AddChildSafely(sprite);
        return sprite;
    }

    private void AddGraze(Rect2 hitbox, float points)
    {
        _graze.Add(new DanmakuGrazeTarget
        {
            GetHitbox = () => hitbox,
            GrazePoints = points,
        });
    }

    private static void ApplyLockFrame(LockDoor door, int frame)
    {
        if (door.Node is not TextureRect rect)
            return;

        var tex = DanmakuCelesteAssets.Load(DanmakuCelesteAssets.KeyDoor(frame));
        if (tex != null)
            rect.Texture = tex;
    }

    private static Creature? TryGetCreature(ulong playerNetId)
    {
        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        return combatState?.Players.FirstOrDefault(p => p.NetId == playerNetId)?.Creature;
    }

    private sealed class BoosterBubble
    {
        internal BoosterBubble(Rect2 hit, TextureRect? sprite)
        {
            Hit = hit;
            Sprite = sprite;
        }

        internal Rect2 Hit { get; }

        internal TextureRect? Sprite { get; }

        internal float Anim;

        internal float Pop;

        internal int Frame = -1;
    }

    private readonly record struct Hazard(Rect2 Hit, bool Dead);

    private sealed class SpringPad
    {
        internal SpringPad(Rect2 hit, int dir, TextureRect? sprite, bool canUse)
        {
            Hit = hit;
            Dir = dir;
            Sprite = sprite;
            CanUse = canUse;
        }

        internal Rect2 Hit { get; }

        internal int Dir { get; }

        internal TextureRect? Sprite { get; }

        internal bool CanUse { get; }

        internal int BounceIndex = -1;

        internal float BounceTime;

        internal float Wiggle;

        internal int Frame = -1;
    }

    private sealed class Breakable
    {
        internal Breakable(int id, Control node, Rect2 rect, bool rebound, bool permanent)
        {
            Id = id;
            Node = node;
            Rect = rect;
            Rebound = rebound;
            Permanent = permanent;
        }

        internal int Id { get; }

        internal Control Node { get; }

        internal Rect2 Rect { get; }

        internal bool Rebound { get; }

        internal bool Permanent { get; }

        internal bool Gone;

        internal float Respawn;
    }

    private sealed class ExitGate
    {
        internal ExitGate(int id, Control node, Rect2 rect)
        {
            Id = id;
            Node = node;
            Rect = rect;
        }

        internal int Id { get; }

        internal Control Node { get; }

        internal Rect2 Rect { get; }

        internal bool Solid = true;

        internal float Alpha = 1f;

        internal List<ColorRect> Lips { get; } = [];
    }

    private SeekerBarrierView CreateSeekerBarrier(Rect2 rect)
    {
        var fill = new ColorRect
        {
            Name = "SeekerBarrier",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            Color = new Color(0.62f, 0.48f, 0.95f, 0.16f),
            ZIndex = 3,
        };
        _root.AddChildSafely(fill);

        var celesteW = rect.Size.X / _scale;
        var celesteH = rect.Size.Y / _scale;
        var count = Mathf.Max(1, Mathf.RoundToInt(celesteW * celesteH / 16f));
        var view = new SeekerBarrierView(rect, fill);
        var rng = new RandomNumberGenerator();
        rng.Randomize();
        for (var i = 0; i < count; i++)
        {
            view.Particles.Add(new Vector2(
                rng.RandfRange(0f, Mathf.Max(1f, celesteW - 1f)),
                rng.RandfRange(0f, Mathf.Max(1f, celesteH - 1f))));
            view.Speeds.Add(i % 3 == 0 ? 12f : i % 3 == 1 ? 20f : 40f);
            var mote = new ColorRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = new Color(1f, 1f, 1f, 0.55f),
                Size = new Vector2(Mathf.Max(1f, _scale * 0.6f), Mathf.Max(1f, _scale * 0.6f)),
                ZIndex = 4,
            };
            _root.AddChildSafely(mote);
            view.Motes.Add(mote);
        }

        for (var i = 0; i < 4; i++)
        {
            var line = new Line2D
            {
                Width = Mathf.Max(1.25f, _scale * 0.45f),
                DefaultColor = new Color(0.9f, 0.82f, 1f, 0.55f),
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                ZIndex = 4,
            };
            _root.AddChildSafely(line);
            view.Edges.Add(line);
        }

        return view;
    }

    private void TickSeekerBarriers(float dt)
    {
        if (_barrierViews.Count == 0)
            return;

        _barrierTime += dt * 3f;
        foreach (var view in _barrierViews)
        {
            var height = Mathf.Max(1f, view.Rect.Size.Y / _scale - 1f);
            for (var i = 0; i < view.Particles.Count; i++)
            {
                var particle = view.Particles[i];
                particle.Y = (particle.Y + view.Speeds[i] * dt) % height;
                view.Particles[i] = particle;
                var mote = view.Motes[i];
                if (!GodotObject.IsInstanceValid(mote))
                    continue;

                mote.Position = view.Rect.Position + particle * _scale;
            }

            view.EdgeCursor = 0;
            DrawBarrierEdge(view, new Vector2(0f, 0f), new Vector2(view.Rect.Size.X, 0f), new Vector2(0f, -1f));
            DrawBarrierEdge(view, new Vector2(0f, view.Rect.Size.Y), new Vector2(view.Rect.Size.X, view.Rect.Size.Y), new Vector2(0f, 1f));
            DrawBarrierEdge(view, new Vector2(0f, 0f), new Vector2(0f, view.Rect.Size.Y), new Vector2(-1f, 0f));
            DrawBarrierEdge(view, new Vector2(view.Rect.Size.X, 0f), new Vector2(view.Rect.Size.X, view.Rect.Size.Y), new Vector2(1f, 0f));
            for (var i = view.EdgeCursor; i < view.Edges.Count; i++)
                view.Edges[i].Visible = false;
        }
    }

    /// <summary>只跳过和另一块屏障贴在一起的那一段，其余边照常画。</summary>
    private void DrawBarrierEdge(SeekerBarrierView view, Vector2 from, Vector2 to, Vector2 outward)
    {
        var length = from.DistanceTo(to);
        if (length < 1f)
            return;

        var steps = Mathf.Max(1, Mathf.CeilToInt(length / _scale));
        var origin = view.Rect.Position;
        var span = length / _scale;
        _edgeCovered.Clear();
        for (var i = 0; i < steps; i++)
            _edgeCovered.Add(SegmentCovered(view.Rect, from, to, origin, i, steps, outward));

        _edgeRun.Clear();
        for (var i = 0; i <= steps; i++)
        {
            var openLeft = i > 0 && !_edgeCovered[i - 1];
            var openRight = i < steps && !_edgeCovered[i];
            if (!openLeft && !openRight)
            {
                if (_edgeRun.Count >= 2)
                    FlushBarrierRun(view);
                else
                    _edgeRun.Clear();
                continue;
            }

            var along = i / (float)steps * span;
            var pinned = !openLeft || !openRight;
            var wave = pinned ? 0f : BarrierWave(_barrierTime, along, span) * _scale;
            _edgeRun.Add(origin + from.Lerp(to, i / (float)steps) + outward * wave);
            if (!openRight && _edgeRun.Count >= 2)
                FlushBarrierRun(view);
        }

        if (_edgeRun.Count >= 2)
            FlushBarrierRun(view);
        else
            _edgeRun.Clear();
    }

    private void FlushBarrierRun(SeekerBarrierView view)
    {
        var line = RentBarrierLine(view);
        foreach (var point in _edgeRun)
            line.AddPoint(point);

        _edgeRun.Clear();
    }

    private Line2D RentBarrierLine(SeekerBarrierView view)
    {
        Line2D line;
        if (view.EdgeCursor < view.Edges.Count)
        {
            line = view.Edges[view.EdgeCursor];
        }
        else
        {
            line = new Line2D
            {
                Width = Mathf.Max(1.25f, _scale * 0.45f),
                DefaultColor = new Color(0.9f, 0.82f, 1f, 0.55f),
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                ZIndex = 4,
            };
            _root.AddChildSafely(line);
            view.Edges.Add(line);
        }

        view.EdgeCursor++;
        line.Visible = true;
        line.ClearPoints();
        return line;
    }

    private bool SegmentCovered(Rect2 self, Vector2 from, Vector2 to, Vector2 origin, int index, int steps, Vector2 outward)
    {
        var mid = origin + from.Lerp(to, (index + 0.5f) / steps);
        var probe = mid + outward * Mathf.Max(1f, _scale * 0.45f);
        foreach (var other in _seekerBarriers)
        {
            if (other == self)
                continue;

            if (other.HasPoint(probe))
                return true;
        }

        return false;
    }

    private static float BarrierWave(float time, float along, float length)
    {
        if (along <= 1f || along >= length - 1f || length <= 2f)
            return 0f;

        var phase = time + along * 0.25f;
        var wobble = Mathf.Sin(phase) * 2f + Mathf.Sin(phase * 0.25f);
        var yoyo = 1f - Mathf.Abs(along / length * 2f - 1f);
        var shaped = yoyo * yoyo * (3f - 2f * yoyo);
        return 1f + wobble * shaped;
    }

    private sealed class SeekerBarrierView
    {
        internal SeekerBarrierView(Rect2 rect, ColorRect fill)
        {
            Rect = rect;
            Fill = fill;
        }

        internal Rect2 Rect { get; }

        internal ColorRect Fill { get; }

        internal List<Vector2> Particles { get; } = [];

        internal List<float> Speeds { get; } = [];

        internal List<ColorRect> Motes { get; } = [];

        internal List<Line2D> Edges { get; } = [];

        internal int EdgeCursor;
    }

    private sealed class TrackSpinner
    {
        internal TrackSpinner(Control node, Vector2 start, Vector2 end, Vector2 size, float radius, float moveTime, float pauseTime)
        {
            Node = node;
            Start = start;
            End = end;
            Size = size;
            Radius = radius;
            MoveTime = Mathf.Max(0.05f, moveTime);
            PauseTime = pauseTime;
            Up = true;
            Hit = new Rect2(start - new Vector2(radius, radius), new Vector2(radius * 2f, radius * 2f));
        }

        internal Control Node { get; }

        internal Vector2 Start { get; }

        internal Vector2 End { get; }

        internal Vector2 Size { get; }

        internal float Radius { get; }

        internal float MoveTime { get; }

        internal float PauseTime { get; }

        internal bool Up;

        internal float Percent;

        internal float Pause;

        internal Rect2 Hit;

        internal void Tick(float dt)
        {
            if (Pause > 0f)
            {
                Pause = Mathf.Max(0f, Pause - dt);
            }
            else
            {
                var target = Up ? 1f : 0f;
                Percent = Mathf.MoveToward(Percent, target, dt / MoveTime);
                if (Mathf.IsEqualApprox(Percent, target))
                {
                    Up = !Up;
                    Pause = PauseTime;
                }
            }

            var eased = -(Mathf.Cos(Mathf.Pi * Percent) - 1f) * 0.5f;
            var center = Start.Lerp(End, eased);
            Hit = new Rect2(center - new Vector2(Radius, Radius), new Vector2(Radius * 2f, Radius * 2f));
            if (GodotObject.IsInstanceValid(Node))
                Node.Position = center - Size * 0.5f;
        }
    }

    private sealed class Pickup
    {
        internal Pickup(int id, Control node, Rect2 hit, Vector2 size, Vector2 home, float bobPhase, bool isEgg)
        {
            Id = id;
            Node = node;
            Hit = hit;
            Size = size;
            Home = home;
            BobPhase = bobPhase;
            IsEgg = isEgg;
        }

        internal int Id { get; }

        internal Control Node { get; }

        internal Rect2 Hit { get; set; }

        internal Vector2 Size { get; set; }

        internal Vector2 Home { get; }

        internal float BobPhase { get; }

        internal bool IsEgg { get; }

        internal bool Winged { get; set; }

        internal bool Flying { get; set; }

        internal int FlapIndex { get; set; }

        internal float FlapTime { get; set; }

        internal float FlapSpeed { get; set; }

        internal float FlapShift { get; set; }

        internal int FlyPhase { get; set; }

        internal float FlyTime { get; set; }

        internal float FlyCueTime { get; set; }

        internal bool LaughPlayed { get; set; }

        internal bool FlyawayPlayed { get; set; }

        internal bool Following { get; set; }

        internal bool Returning { get; set; }

        internal Vector2 ReturnFrom { get; set; }

        internal float ReturnTime { get; set; }

        internal bool Consumed { get; set; }

        internal bool Inserting { get; set; }

        internal float InsertTime { get; set; }

        internal Vector2 InsertFrom { get; set; }

        internal Vector2 InsertTo { get; set; }

        internal LockDoor? InsertDoor { get; set; }
    }

    private enum FinalePhase
    {
        None,
        Iris,
        Hold,
        Walk,
        Flee,
        Done,
    }

    private enum CrumblePhase
    {
        Idle,
        Shake,
        Fall,
        Gone,
    }

    private sealed class Crumble
    {
        internal Crumble(int id, Control node, Rect2 rect, Control outline)
        {
            Id = id;
            Node = node;
            Rect = rect;
            Outline = outline;
        }

        internal int Id { get; }

        internal Control Node { get; }

        internal Rect2 Rect { get; }

        internal Control Outline { get; }

        internal CrumblePhase Phase;

        internal float Time;

        internal float OutlineAlpha;
    }

    private sealed class FakeWall
    {
        internal FakeWall(int id, Control node, Rect2 rect)
        {
            Id = id;
            Node = node;
            Rect = rect;
        }

        internal int Id { get; }

        internal Control Node { get; }

        internal Rect2 Rect { get; }

        internal bool Broken;

        internal bool Fading;

        internal float Fade;
    }

    private sealed class Falling
    {
        internal Falling(int id, Control node, Rect2 rect)
        {
            Id = id;
            Node = node;
            Rect = rect;
        }

        internal int Id { get; }

        internal Control Node { get; }

        internal Rect2 Rect { get; set; }

        internal float Delay;

        internal float Speed;

        internal bool IsFalling;

        internal bool Dead;
    }

    private sealed class LockDoor
    {
        internal LockDoor(int id, Control node, Rect2 rect)
        {
            Id = id;
            Node = node;
            Rect = rect;
        }

        internal int Id { get; }

        internal Control Node { get; }

        internal Rect2 Rect { get; }

        internal bool Opening;

        internal bool Open;

        internal bool AwaitingKey;

        internal float Frame;
    }

}
