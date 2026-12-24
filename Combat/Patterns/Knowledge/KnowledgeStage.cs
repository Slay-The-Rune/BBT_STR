using Godot;
using BBT_STR.Patches;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

/// <summary>One opening owns all its drawing and input state. None of the
/// particles, text, ghost deaths or camera motion consume the run's RNG.</summary>
internal sealed partial class KnowledgeStage : IDisposable
{
    internal const int GiftId = 154, WhipId = 155, OverloadId = 156, PonderId = 157;
    private static readonly string Sounds = Path.Combine(
        Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");
    internal static void Register()
    {
        DanmakuPatternRegistry.Register(GiftId, 0, (m, d) => Play(m, GiftId, d));
        DanmakuPatternRegistry.Register(WhipId, 0, (m, d) => Play(m, WhipId, d));
        DanmakuPatternRegistry.Register(OverloadId, 0, (m, d) => Play(m, OverloadId, d));
        DanmakuPatternRegistry.Register(PonderId, 0, (m, d) => Play(m, PonderId, d));
    }

    private static async Task Play(MonsterModel enemy, int id, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena || enemy.CombatState == null) return;
        using var stage = new KnowledgeStage(arena, enemy, id, damage);
        stage.Open();
        switch (id)
        {
            case GiftId: await stage.Gift(); break;
            case WhipId: await stage.Whip(); break;
            case OverloadId: await stage.Overload(); break;
            case PonderId: await stage.Ponder(); break;
        }
    }

    private readonly DanmakuArena _arena;
    private readonly MonsterModel _enemy;
    private readonly KnowledgeMemory _memory;
    private readonly Player? _me;
    private readonly int _move, _damage, _generation, _oldZ;
    private readonly Vector2 _home;
    private readonly Node2D _sky = new() { Name = "CodexSky", ZAsRelative = false, ZIndex = 26 };
    private readonly Node2D _ink = new() { Name = "CodexInk" };
    private readonly Node2D _rim = new() { Name = "CodexEdge", ZAsRelative = false, ZIndex = 71 };
    private readonly Node2D _type = new() { Name = "CodexType", ZAsRelative = false, ZIndex = 92 };
    private readonly SceneTree _tree;
    private KnowledgeRig? _rig;
    private Action? _draw;
    private float _clock, _t, _elapsed, _dt, _alpha;
    private string? _hint;
    private bool _spent, _disposed;
    private DanmakuBulletField Field => _arena.BulletField;
    private Vector2 Size => Field.PlayableBounds.Size;
    private Vector2 Mid => Size / 2;
    private DanmakuSoul? Soul => _arena.LocalSoul is { ParticipatesInDanmaku: true } s &&
        GodotObject.IsInstanceValid(s.Node) ? s : null;
    private Rect2 Box => Soul is { } s ? Field.SoulRectInField(s) : new Rect2(Mid - Vector2.One * 8, Vector2.One * 16);
    private Vector2 P => Box.GetCenter();
    private bool Live => !_disposed && Field.IsSimulationLive(_generation) && _enemy.Creature.IsAlive &&
        DanmakuPhase.IsCurrentCombat(_enemy.CombatState) && DanmakuArenaHost.Arena == _arena;
    private static bool Paused => DanmakuArenaHost.IsOverlayBlocking() || RunManager.Instance?.IsPaused == true ||
        StrControlsPanel.IsOpen || DanmakuDeathPresentationGate.IsBlocking;

    private KnowledgeStage(DanmakuArena arena, MonsterModel enemy, int move, int damage)
    {
        _arena = arena;
        _enemy = enemy;
        _memory = KnowledgeOpening.For(enemy)?.Memory ?? new KnowledgeMemory();
        _move = move;
        _damage = damage;
        _me = LocalContext.GetMe(enemy.CombatState!);
        _home = arena.LayoutOffset;
        _oldZ = arena.Node.ZIndex;
        _tree = arena.Node.GetTree();
        Field.BeginSimulation(enemy, arena.LocalSoul);
        _generation = Field.SimulationGeneration;
    }

    private void Open()
    {
        _arena.Node.ZIndex = 50;
        _arena.SetDefaultChromeVisible(false);
        foreach (var soul in _arena.Souls) soul.SetDrawAboveWorldVfx(true);
        foreach (var node in new[] { _sky, _ink, _rim, _type }) _arena.Interior.AddChild(node);
        _arena.Interior.MoveChild(_ink, 0);
        _ink.Draw += Render;
        _sky.Draw += Background;
        _rim.Draw += Edge;
        _type.Draw += Captions;
        _rig = KnowledgeRig.Bind(NCombatRoom.Instance?.GetCreatureNode(_enemy.Creature)?.Visuals.GetCurrentBody(),
            _arena.Interior);
        _tree.ProcessFrame += DuringStop;
    }

    private async Task Step()
    {
        do
        {
            _dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            if (!Live) return;
        } while (Paused);
        _clock += _dt;
        _elapsed += _dt;
    }

    private void Paint()
    {
        if (!Live) return;
        _sky.QueueRedraw();
        _ink.QueueRedraw();
        _rim.QueueRedraw();
        _type.QueueRedraw();
    }

    private async Task Act(float duration, Action? draw, Action? update = null)
    {
        if (!Live) return;
        _draw = draw;
        _elapsed = 0;
        _dt = 0;
        while (Live)
        {
            _t = Mathf.Clamp(_elapsed / duration, 0, 1);
            update?.Invoke();
            Paint();
            if (_t >= 1) return;
            await Step();
        }
    }

    private void SetCenter(Vector2 canvasCenter)
    {
        var offset = DanmakuArena.ComputeLayoutOffsetForCenter(_arena.Node.GetViewportRect().Size, _arena.OuterSize, canvasCenter);
        _arena.ApplyLayoutOffset(offset);
    }

    private Vector2 CenterOnScreen => _arena.Interior.GetGlobalTransformWithCanvas() * Mid;
    private Vector2 Screen => _arena.Node.GetViewportRect().Size;
    private Vector2 Sight => _arena.Interior.GetGlobalTransformWithCanvas().AffineInverse() * (Screen / 2);

    private bool Vulnerable => Soul != null && _me != null && _me.Creature.IsAlive &&
        !DanmakuInvulnerability.IsInvulnerable(_me.Creature);

    private async Task Resolve(string site)
    {
        if (_spent || !Live || _me is not { Creature.IsAlive: true } player || Soul == null || _damage <= 0) return;
        _spent = true;
        await DanmakuBulletResolveAction.ResolveContactAsync(player.Creature, _enemy, _damage, site, 0);
    }

    private static void Fx(string name, float level = .65f, float pitch = 1) =>
        DanmakuCombatSounds.PlaySound(Path.Combine(Sounds, name + ".wav"), pitch, level);

    private static string T(string key) => StrLocalization.Ui("UI.knowledge." + key, key);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (GodotObject.IsInstanceValid(_tree)) _tree.ProcessFrame -= DuringStop;
        _rig?.Dispose();
        if (Field.SimulationGeneration == _generation && GodotObject.IsInstanceValid(_arena.Node))
        {
            if (_move == OverloadId && Field.Reading)
            {
                if (DanmakuTimeStopController.IsActive) DanmakuTimeStopController.ForceEnd();
                ReturnToRed();
                Field.PracticeTargets = null;
            }
            _arena.ApplyLayoutOffset(_home);
            _arena.Node.ZIndex = _oldZ;
            _arena.SetDefaultChromeVisible(true);
            foreach (var soul in _arena.Souls) soul.SetDrawAboveWorldVfx(false);
            Field.EndSimulation();
        }
        foreach (var node in new[] { _sky, _ink, _rim, _type })
        {
            if (!GodotObject.IsInstanceValid(node)) continue;
            node.Hide();
            node.QueueFree();
        }
    }
}
