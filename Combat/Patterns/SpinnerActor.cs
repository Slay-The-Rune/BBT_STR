using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

// Use the running game's skeleton. Vanilla's full-screen attack translates
// "cog" several thousand units, so pin that bone, not the sprite origin.
internal sealed class SpinnerActor : IDisposable
{
    private const string Skeleton = "res://animations/monsters/sludge_spinner/sludge_spinner_skel_data.tres";
    private readonly Control _inside;
    private readonly Node2D? _original;
    private readonly bool _visible;
    private readonly Node2D _body;
    private readonly MegaSprite _sprite;
    private readonly MegaAnimationState _state;
    private readonly MegaBone _cog, _port;
    private readonly MegaSlot? _shadow;
    private readonly Callable _strip;
    private readonly Vector2 _homeScale;
    private readonly MegaBone? _homeCog, _cheek;
    private MegaTrackEntry? _track;
    private string? _clip;

    internal Vector2 Center { get; private set; }
    internal Vector2 Mouth { get; private set; }
    internal Vector2 Cheek => _cheek == null ? Mouth : _body.Transform * Read(_cheek);
    internal bool Spraying { get; private set; }
    internal float Angle { get; private set; }
    internal Vector2 Home => _original != null && GodotObject.IsInstanceValid(_original)
        ? _inside.GetGlobalTransformWithCanvas().AffineInverse() * _original.GetGlobalTransformWithCanvas()
          * (_homeCog != null ? Read(_homeCog) : new Vector2(0, -650))
        : new(_inside.Size.X + 230, _inside.Size.Y / 2);

    internal SpinnerActor(Control inside, MonsterModel enemy)
    {
        _inside = inside;
        var source = enemy is SludgeSpinner ? NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals : null;
        _original = source?.GetCurrentBody();
        _visible = _original?.Visible == true;
        _homeScale = _original == null ? Vector2.One * .25f :
            (inside.GetGlobalTransformWithCanvas().AffineInverse() * _original.GetGlobalTransformWithCanvas()).Scale;
        using var originalSkeleton = source?.SpineBody?.GetSkeleton();
        _homeCog = originalSkeleton?.FindBone("cog");

        _body = (Node2D)ClassDB.Instantiate(MegaSprite.spineClassName).AsGodotObject();
        _body.Name = "SpinnerShell";
        _body.ZIndex = 1;
        inside.AddChild(_body);
        try
        {
            if (_original?.HasMethod("get_skeleton_data_res") == true)
            {
                using var data = _original.Call("get_skeleton_data_res");
                _body.Call("set_skeleton_data_res", data).Dispose();
            }
            else _body.Call("set_skeleton_data_res", GD.Load<Resource>(Skeleton)).Dispose();
            _body.Call("set_update_mode", 2).Dispose();
            _sprite = new MegaSprite(_body);
            _state = _sprite.GetAnimationState();
            using var skeleton = _sprite.GetSkeleton()!;
            _cog = skeleton.FindBone("cog")!;
            _port = skeleton.FindBone("oil_barf_bone")!;
            _cheek = skeleton.FindBone("cheek_leak_bone");
            _shadow = skeleton.FindSlot("shadow");
            _strip = Callable.From<GodotObject>(_ => _shadow?.BoundObject.Call("set_attachment", default(Variant)).Dispose());
            _sprite.ConnectBeforeWorldTransformsChange(_strip);
            if (_original != null) _original.Hide();
        }
        catch
        {
            _body.QueueFree();
            throw;
        }
    }

    private static Vector2 Read(MegaBone bone) =>
        new(bone.BoundObject.Call("get_world_x").AsSingle(), bone.BoundObject.Call("get_world_y").AsSingle());

    internal void Pose(string clip, float frame, float dt, Vector2 center, float angle = 0,
        float weight = 1, float flash = 0, float squash = 0)
    {
        if (_clip != clip)
        {
            _track?.Dispose();
            _state.SetAnimation(clip, clip == "idle_loop");
            _track = _state.GetCurrent(0)!;
            _track.SetMixDuration(_clip == null ? 0 : .085f);
            _track.SetTimeScale(0);
            _clip = clip;
        }
        _track!.SetTrackTime(frame / 30);
        _body.Call("update_skeleton", dt).Dispose();
        var scale = _homeScale.Lerp(new Vector2(1 - squash, 1 + squash * .64f) * .158f, weight);
        Center = center;
        Angle = angle;
        _body.Transform = new Transform2D(angle, scale, 0, center - (Read(_cog) * scale).Rotated(angle));
        _body.Modulate = new Color(1 + flash * 5, 1 + flash * 4, 1 + flash * 3);
        Mouth = _body.Transform * Read(_port);
        Spraying = clip == "spray" && frame is >= 3 and < 23;
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_original)) _original!.Visible = _visible;
        if (GodotObject.IsInstanceValid(_body))
        {
            _sprite.DisconnectBeforeWorldTransformsChange(_strip);
            _body.Hide();
            _body.QueueFree();
        }
        _track?.Dispose();
        _shadow?.Dispose();
        _homeCog?.Dispose();
        _cheek?.Dispose();
        _cog.Dispose();
        _port.Dispose();
        _state.Dispose();
        _sprite.Dispose();
    }
}
