using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 把异螨脊柱复制进战斗框。原槽位的血条、意图和受击盒留在原地。
/// </summary>
internal sealed class DanmakuMyteActor : IDisposable
{
    // 原版躯干约 700 个 Spine 单位。飞扑时缩到约 78px，与碰撞主干同宽。
    private const float BattleScale = 0.11f;
    private readonly Node2D? _original;
    private readonly Node2D _root = new() { Name = "MyteDanmakuVisuals", ZIndex = 1 };
    private readonly Node2D? _copy;
    private readonly MegaSprite? _spine;
    private readonly Vector2 _normalScale;
    private readonly bool _wasVisible;
    private readonly Callable _worldChanged;
    private bool _hooked;
    private bool _ready;
    private (string Animation, float Start, float Speed)? _pending;

    internal Vector2 Home { get; }
    internal Vector2 Position => _root.Position;

    internal DanmakuMyteActor(DanmakuArena arena, MonsterModel enemy)
    {
        var visuals = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals;
        var body = visuals?.GetCurrentBody();
        Home = DanmakuMyteProjectiles.BodyPoint(arena, enemy, arena.BulletCoordinateBounds);
        _normalScale = Vector2.One * BattleScale;
        arena.Interior.AddChild(_root);
        if (enemy is Myte && body != null && body.IsClass(MegaSprite.spineClassName)
            && ClassDB.Instantiate(MegaSprite.spineClassName).AsGodotObject() is Node2D copy)
        {
            try
            {
                // 只复制骨架资源。Duplicate 会一并带走 Spine 内部网格和原版施法脚本。
                _original = body;
                _wasVisible = body.Visible;
                _copy = copy;
                copy.Hide();
                _root.AddChild(copy);
                using var resource = body.Call("get_skeleton_data_res");
                copy.Call("set_skeleton_data_res", resource).Dispose();
                _spine = new MegaSprite(copy);
                var xf = arena.Interior.GetGlobalTransformWithCanvas().AffineInverse() * body.GetGlobalTransformWithCanvas();
                _normalScale = xf.Scale.Abs();
                var cog = visuals?.SpineBody?.GetGlobalBoneTransform("cog");
                Home = xf * (cog.HasValue ? body.ToLocal(cog.Value.Origin) : new Vector2(40f, -400f));
                copy.Scale = Vector2.One;
                copy.Position = new Vector2(-40f, 400f);
                copy.ZIndex = 0;
                copy.ZAsRelative = true;
                _worldChanged = Callable.From<GodotObject>(_ => CenterOnBody());
                _hooked = _spine.ConnectWorldTransformsChanged(_worldChanged) == Error.Ok;
                Play("idle_loop");
            }
            catch (Exception error)
            {
                if (_original != null)
                    _original.Visible = _wasVisible;
                copy.QueueFree();
                _spine = null;
                _copy = null;
                MainFile.Logger.Warn($"异螨演出复制失败：{error.Message}");
            }
        }

        if (_spine == null)
        {
            // 调试指令可由别的怪触发。这里也保留图集虫体与双颚，不拿矩形充当攻击。
            _root.AddChild(new Sprite2D { Texture = DanmakuMyteSprites.Body, Scale = Vector2.One * 3f });
            for (var i = -1; i <= 1; i += 2)
                _root.AddChild(new Sprite2D
                {
                    Texture = DanmakuMyteSprites.Pincer, Position = new Vector2(-275f, i * 85f),
                    Scale = new Vector2(2.1f, i * 2.1f), Rotation = i * 0.72f,
                });
        }
        Place(Home, DanmakuMyteSide.Right, blend: 0f);
    }

    private void CenterOnBody()
    {
        // attack 自带约 500 单位根位移。每次 Spine 刷新完姿势后都把 cog 锚回判定中心。
        if (_ready && _copy != null && _spine?.GetGlobalBoneTransform("cog") is { } cog)
            _copy.Position = -_copy.ToLocal(cog.Origin);
    }

    internal void Place(Vector2 position, DanmakuMyteSide face, float blend = 1f, float stretch = 1f, float glow = 0f)
    {
        if (!GodotObject.IsInstanceValid(_root))
            return;
        ApplyPending();
        _root.Position = position;
        var scale = _normalScale.Lerp(Vector2.One * BattleScale, blend);
        _root.Scale = new Vector2((face == DanmakuMyteSide.Left ? -1f : 1f) * scale.X * stretch, scale.Y / stretch);
        _root.Rotation = face switch
        {
            DanmakuMyteSide.Top => -Mathf.Pi * 0.5f * blend,
            DanmakuMyteSide.Bottom => Mathf.Pi * 0.5f * blend,
            _ => 0f,
        };
        _root.Modulate = new Color(1f + glow, 1f + glow * 0.45f, 1f + glow * 0.25f);
        if (!_hooked)
            CenterOnBody();
    }

    internal void Play(string animation, float start = 0f, float speed = 1f)
    {
        _pending = (animation, start, speed);
        ApplyPending();
    }

    private void ApplyPending()
    {
        if (_spine == null || _pending is not { } pending || !GodotObject.IsInstanceValid(_copy))
            return;
        using var state = _spine.TryGetAnimationState();
        if (state == null)
            return;

        if (!_ready)
        {
            using var skeleton = _spine.GetSkeleton();
            using var shadow = skeleton?.FindSlot("shadow");
            shadow?.BoundObject.Call("set_color", Colors.Transparent).Dispose();
            _original!.Hide();
            _copy!.Show();
            _ready = true;
        }
        _pending = null;
        state.SetAnimation(pending.Animation, pending.Animation == "idle_loop");
        using var entry = state.GetCurrent(0);
        entry?.SetMixDuration(0.045f);
        entry?.SetTrackTime(pending.Start);
        entry?.SetTimeScale(pending.Speed);
    }

    public void Dispose()
    {
        _ready = false;
        if (_hooked && GodotObject.IsInstanceValid(_copy))
            _spine?.DisconnectWorldTransformsChanged(_worldChanged);
        if (GodotObject.IsInstanceValid(_root))
        {
            _root.Hide();
            _root.QueueFree();
        }
        if (_original != null && GodotObject.IsInstanceValid(_original))
            _original.Visible = _wasVisible;
    }
}

internal sealed class DanmakuMyteFx : IDisposable
{
    private readonly List<Node> _nodes = [];

    internal T Add<T>(Node parent, T node) where T : Node
    {
        parent.AddChild(node);
        _nodes.Add(node);
        return node;
    }

    public void Dispose()
    {
        foreach (var node in _nodes)
        {
            if (GodotObject.IsInstanceValid(node))
                node.QueueFree();
        }

        _nodes.Clear();
    }
}
