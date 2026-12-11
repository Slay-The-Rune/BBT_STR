using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

internal sealed class DanmakuTunnelerVisuals : IDisposable
{
    internal enum Presentation { Free, Grounded, Leap }

    private const string AtlasPath = "res://animations/monsters/tunneler/tunneler.png";

    private static Texture2D? _atlas;
    private static Texture2D? _medium;
    private static Texture2D? _large;
    private static AtlasTexture? _dirtBack;
    private static AtlasTexture? _dirtTop;
    private static AtlasTexture? _eyes;

    private readonly Node2D _original;
    private readonly Node2D _actor;
    private readonly Node2D? _targetBone;
    private readonly MegaSprite _spine;
    private readonly Vector2 _normalScale;
    private readonly bool? _originalVisibility;
    private readonly Control? _groundClip;

    internal Vector2 HomePosition { get; }

    internal static Texture2D DirtBack => _dirtBack ??= Region(new Rect2(2, 5, 204, 35));
    internal static Texture2D DirtTop => _dirtTop ??= Region(new Rect2(2, 42, 250, 57));
    internal static Texture2D Eyes => _eyes ??= Region(new Rect2(459, 17, 43, 21));

    internal static Texture2D Chunk(bool large) => large
        ? _large ??= UprightChunk(new Rect2I(683, 2, 46, 50))
        : _medium ??= UprightChunk(new Rect2I(912, 13, 21, 25));

    private static AtlasTexture Region(Rect2 rect) => new()
    {
        Atlas = _atlas ??= GD.Load<Texture2D>(AtlasPath),
        Region = rect,
        FilterClip = true,
    };

    private static Texture2D UprightChunk(Rect2I rect)
    {
        var region = Region(new Rect2(rect.Position, rect.Size));
        using var atlas = region.Atlas?.GetImage();
        if (atlas == null || atlas.IsEmpty())
            return region;

        // Spine packs these two entries rotated 90 degrees, with swapped packed dimensions.
        using var chunk = atlas.GetRegion(rect);
        chunk.Rotate90(ClockDirection.Clockwise);
        return ImageTexture.CreateFromImage(chunk);
    }

    internal static DanmakuTunnelerVisuals? Create(DanmakuArena arena, MonsterModel enemy,
        Presentation presentation = Presentation.Free)
    {
        if (enemy is not Tunneler
            || NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals.GetCurrentBody() is not { } body
            || !body.IsClass(MegaSprite.spineClassName)
            || body.Duplicate((int)Node.DuplicateFlags.UseInstantiation) is not Node2D actor)
            return null;

        actor.Name = presentation switch
        {
            Presentation.Grounded => "TunnelerBiteVisuals",
            Presentation.Leap => "TunnelerLeapVisuals",
            _ => "TunnelerDanmakuVisuals",
        };
        actor.Hide();
        Control? clip = null;
        if (presentation != Presentation.Free)
        {
            clip = new Control
            {
                Name = presentation == Presentation.Leap ? "TunnelerLeapClip" : "TunnelerBiteClip",
                Size = new Vector2(1400f, 900f),
                ClipContents = true,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            arena.Interior.AddChild(clip);
        }

        (clip ?? arena.Interior).AddChild(actor);
        try
        {
            using var resource = body.Call("get_skeleton_data_res");
            actor.Call("set_skeleton_data_res", resource).Dispose();
            return new DanmakuTunnelerVisuals(arena, body, actor, clip, presentation != Presentation.Leap);
        }
        catch
        {
            if (clip != null)
                clip.QueueFree();
            else
                actor.QueueFree();
            throw;
        }
    }

    private DanmakuTunnelerVisuals(DanmakuArena arena, Node2D original, Node2D actor, Control? groundClip, bool hideOriginal)
    {
        _original = original;
        _actor = actor;
        _groundClip = groundClip;
        _targetBone = actor.GetNodeOrNull<Node2D>("SpineBoneNode");
        _spine = new MegaSprite(actor);
        var actorTransform = arena.Interior.GetGlobalTransformWithCanvas().AffineInverse()
            * original.GetGlobalTransformWithCanvas();
        _normalScale = actorTransform.Scale.Abs();
        HomePosition = actorTransform.Origin;
        _actor.ZAsRelative = false;
        if (hideOriginal)
        {
            _originalVisibility = original.Visible;
            _original.Hide();
        }
    }

    internal void Place(Vector2 ground, float size, bool faceRight, int depth)
    {
        _actor.Position = ground;
        _actor.Scale = _normalScale * size * new Vector2(faceRight ? -1f : 1f, 1f);
        _actor.ZIndex = depth;
    }

    internal void SetVisible(bool visible) => _actor.Visible = visible;

    internal void PlaceLeap(Vector2 ground, float depthScale, float belowGround, int depth)
        => PlaceAtGround(ground, Vector2.Down * (belowGround * depthScale), depthScale, faceRight: false, depth);

    internal void PlaceAtGround(Vector2 ground, Vector2 offset, float size, bool faceRight, int depth, float pitch = 0f)
    {
        if (_groundClip is not { } clip)
            return;

        // Clip the emerging body at the mound's ground line while leaving it free to rise above the arena.
        var line = new Vector2(clip.Size.X * 0.5f, clip.Size.Y - 8f);
        clip.Position = ground - line;
        Place(line + offset, size, faceRight, depth);
        _actor.Rotation = pitch;
    }

    internal void Play(string animation, float seconds = 0f, float mixSeconds = 0f)
    {
        using var state = _spine.GetAnimationState();
        state?.SetAnimation(animation, loop: seconds <= 0f);
        if (seconds <= 0f)
            return;

        using var entry = state?.GetCurrent(0);
        if (entry != null)
        {
            entry.SetMixDuration(mixSeconds);
            entry.SetTimeScale(entry.GetAnimationDuration() / seconds);
        }
    }

    internal void AnchorBurrowAttack()
    {
        if (_targetBone != null)
            _targetBone.Position = new Vector2(0f, _targetBone.Position.Y);
    }

    public void Dispose()
    {
        // MegaSprite borrows this node's Godot wrapper. The scene tree owns its lifetime.
        if (GodotObject.IsInstanceValid(_groundClip))
        {
            _groundClip!.Hide();
            _groundClip.QueueFree();
        }
        else if (GodotObject.IsInstanceValid(_actor))
        {
            _actor.Hide();
            _actor.QueueFree();
        }
        if (_originalVisibility is { } visible && GodotObject.IsInstanceValid(_original))
            _original.Visible = visible;
    }
}
