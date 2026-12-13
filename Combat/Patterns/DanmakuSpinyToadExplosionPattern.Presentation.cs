using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

internal static partial class DanmakuSpinyToadExplosionPattern
{
    private sealed class ToadVisual : IDisposable
    {
        // The vanilla "explode" event sits at frame 22 of the 30 fps Spine animation.
        private const float BurstFrame = 22f / 30f;

        private readonly NCreature _actor;
        private readonly CreatureVisualSnapshot _home;
        private readonly Node2D _body;
        private readonly GpuParticles2D? _particles;
        private readonly bool _particlesVisible;
        private readonly bool _particlesEmitting;
        private readonly Vector2 _feetInBody;
        private readonly float _arenaScale;
        private readonly List<MegaSlot> _shed = [];
        private Callable _hideShed;
        private MegaSprite? _spine;

        private ToadVisual(NCreature actor, Node2D body)
        {
            _actor = actor;
            _body = body;
            _home = new CreatureVisualSnapshot(body.Transform, body.Scale, body.Visible, body.ZIndex, body.ZAsRelative);
            var bounds = actor.Visuals.Bounds;
            HomeFeet = bounds.GetGlobalTransform() * new Vector2(bounds.Size.X * 0.5f, bounds.Size.Y);
            _feetInBody = body.ToLocal(HomeFeet);
            var width = bounds.Size.X * bounds.GetGlobalTransform().X.Length();
            _arenaScale = Mathf.Min(1f, 250f / Mathf.Max(1f, width));

            HalfHeight = bounds.Size.Y * bounds.GetGlobalTransform().Y.Length() * _arenaScale * 0.45f;
            SuppressedBodies.Add(body);
            _particles = body.GetNodeOrNull<GpuParticles2D>("BurstParticles");
            if (_particles != null)
            {
                _particlesVisible = _particles.Visible;
                _particlesEmitting = _particles.Emitting;
                _particles.Emitting = false;
                _particles.Hide();
            }

            body.ZAsRelative = false;
            body.ZIndex = 1;
        }

        internal Vector2 HomeFeet { get; }
        internal float HalfHeight { get; }

        internal static ToadVisual? TryCapture(MonsterModel model)
        {
            if (model is not SpinyToad || NCombatRoom.Instance?.GetCreatureNode(model.Creature) is not { } actor
                || actor.Visuals.SpineBody?.IsAnimationStateReady() != true)
                return null;

            return new ToadVisual(actor, actor.Visuals.Body);
        }

        internal void PlaySpikedIdle()
        {
            if (GodotObject.IsInstanceValid(_body) && _actor.Entity.Monster is SpinyToad { IsSpiny: true })
                _actor.SpineAnimation.SetAnimation("idle_loop");
        }

        internal void Hide()
        {
            if (GodotObject.IsInstanceValid(_body))
                _body.Hide();
        }

        internal void Pose(Vector2 feet, Vector2 stretch, float inArena = 0f)
        {
            if (!GodotObject.IsInstanceValid(_body))
                return;

            _body.Scale = _home.Scale * stretch * Mathf.Lerp(1f, _arenaScale, inArena);
            _body.GlobalPosition += feet - _body.ToGlobal(_feetInBody);
            _body.Visible = _home.Visible;
        }

        internal void BeginExplosion()
        {
            if (!GodotObject.IsInstanceValid(_body))
                return;

            _actor.SetAnimationTrigger("Unspiked");
            if (_actor.SpineAnimation.GetCurrentAnimationName() != "explode")
                _actor.SpineAnimation.SetAnimation("explode", loop: false);
            using var track = _actor.SpineAnimation.GetCurrentTrack();
            track?.SetTimeScale(0f);
        }

        internal void ShedFirstSpikes()
        {
            if (!GodotObject.IsInstanceValid(_body) || _actor.Visuals.SpineBody is not { } spine)
                return;

            // 第一次只卸下四肢与颚刺。原版动画在第二次爆破时卸掉剩下的背刺。
            using var skeleton = spine.GetSkeleton();
            foreach (var name in new[] { "arm_front_lower_spikes", "arm_front_upper_spikes",
                         "arm_back_lower_spikes", "arm_back_upper_spikes", "jaw_horns" })
                if (skeleton?.FindSlot(name) is { } slot)
                    _shed.Add(slot);

            _spine = spine;
            _hideShed = Callable.From<GodotObject>(_ =>
            {
                foreach (var slot in _shed)
                    if (GodotObject.IsInstanceValid(slot.BoundObject))
                        slot.BoundObject.Call("set_color", Colors.Transparent).Dispose();
            });
            spine.ConnectBeforeWorldTransformsChange(_hideShed);
        }

        internal void PoseExplosion(float progress, bool afterBurst)
        {
            if (!GodotObject.IsInstanceValid(_body))
                return;

            using var track = _actor.SpineAnimation.GetCurrentTrack();
            if (track?.GetAnimationName() != "explode")
                return;

            var end = track.GetAnimationEnd();
            var burst = Mathf.Min(BurstFrame, end);
            track.SetTrackTime(afterBurst ? Mathf.Lerp(burst, end, progress) : burst * progress);
        }

        internal void PlayNakedIdle()
        {
            if (GodotObject.IsInstanceValid(_body) && _actor.Entity.IsAlive)
                _actor.SetAnimationTrigger(NakedIdleTrigger);
        }

        public void Dispose()
        {
            if (GodotObject.IsInstanceValid(_body))
            {
                if (_spine != null)
                {
                    _spine.DisconnectBeforeWorldTransformsChange(_hideShed);
                    foreach (var slot in _shed)
                        if (GodotObject.IsInstanceValid(slot.BoundObject))
                            slot.BoundObject.Call("set_color", Colors.White).Dispose();
                }
                if (_actor.Entity.IsAlive && _actor.SpineAnimation.GetCurrentAnimationName() == "explode")
                    PlayNakedIdle();

                _body.Transform = _home.Transform;
                _body.Visible = _home.Visible;
                _body.ZIndex = _home.ZIndex;
                _body.ZAsRelative = _home.ZAsRelative;
            }

            if (GodotObject.IsInstanceValid(_particles))
            {
                _particles!.Visible = _particlesVisible;
                _particles.Emitting = _particlesEmitting;
            }

            foreach (var slot in _shed)
                slot.Dispose();
            _shed.Clear();
            SuppressedBodies.Remove(_body);
        }

        private readonly record struct CreatureVisualSnapshot(
            Transform2D Transform, Vector2 Scale, bool Visible, int ZIndex, bool ZAsRelative);
    }

    private sealed class Presentation
    {
        private const string AtlasPath = "res://animations/monsters/spiny_toad/spinytoad.png";
        private const float PuffDuration = 0.34f;

        private static Texture2D? _shadow;
        private static Texture2D?[]? _puffs;
        private static Texture2D?[]? _spikes;
        private static Texture2D? _fallbackSpike;

        private readonly Node2D _node = new() { Name = "SpinyExplosionFX", ZIndex = 1 };
        private (Vector2 From, Vector2 To)[] _rays = [];
        private bool _wallRays;
        private bool _secondWave;
        private float _rayProgress;
        private float _shadowProgress = -1f;
        private float _impactProgress = 1f;
        private float _puffElapsed = PuffDuration;
        private Vector2 _center;

        internal Presentation(Control parent)
        {
            LoadTextures();
            _node.Draw += Draw;
            parent.AddChild(_node);
        }

        internal void ShowShadow(Vector2 center, float progress)
        {
            _center = center;
            _shadowProgress = progress;
            _node.QueueRedraw();
        }

        internal void Impact(Vector2 center, float progress)
        {
            _center = center;
            _shadowProgress = -1f;
            _impactProgress = progress;
            _node.QueueRedraw();
        }

        internal void SetRays(IEnumerable<(Vector2 From, Vector2 To)> rays, bool second, bool wall = false)
        {
            _rays = rays.ToArray();
            _wallRays = wall;
            _secondWave = second;
            PulseRays(0f);
        }

        internal void PulseRays(float progress)
        {
            _rayProgress = progress;
            _node.QueueRedraw();
        }

        internal void ClearRays()
        {
            _rays = [];
            _node.QueueRedraw();
        }

        internal void Puff(Vector2 center, float recoveryProgress, bool second)
        {
            _center = center;
            _secondWave = second;
            _puffElapsed = recoveryProgress * BurstRecoverySeconds;
            _node.QueueRedraw();
        }

        internal void ClearPuff()
        {
            _puffElapsed = PuffDuration;
            _node.QueueRedraw();
        }

        private void Draw()
        {
            if (_shadowProgress >= 0f)
            {
                var t = Smooth(_shadowProgress);
                var size = SlamSize * Mathf.Lerp(0.24f, 1f, t);
                Ellipse(size * 1.04f, new Color(0.76f, 0.46f, 0.25f, 0.09f + 0.24f * t), outline: false);
                if (_shadow != null)
                    _node.DrawTextureRect(_shadow, new Rect2(_center - size * 0.5f, size), false,
                        new Color(0.74f, 0.49f, 0.42f, 0.48f + 0.48f * t));
                Ellipse(size, new Color(1f, 0.49f, 0.25f, 0.13f + 0.34f * t), outline: true);
            }

            if (_impactProgress < 1f)
            {
                var fade = 1f - _impactProgress;
                Ellipse(SlamSize * (1f + 0.8f * _impactProgress), new Color(1f, 0.63f, 0.28f, 0.8f * fade), outline: true);
                Ellipse(SlamSize, new Color(1f, 0.36f, 0.1f, 0.24f * fade), outline: false);
                for (var i = 0; i < 14; i++)
                {
                    var axis = Vector2.FromAngle(i * Mathf.Tau / 14f) * new Vector2(1f, 0.54f);
                    var distance = 62f + (52f + 18f * (i % 3)) * _impactProgress;
                    var p = _center + axis * distance;
                    _node.DrawLine(p, p + axis * (24f * fade), new Color(1f, 0.81f, 0.52f, fade), 3f * fade, true);
                }
            }

            var pulse = Mathf.Pow(Mathf.Sin(_rayProgress * Mathf.Pi * 2f), 2f);
            var color = _secondWave ? new Color("86f9e0") : new Color("ffb45c");
            var line = new Color(color, 0.6f + pulse * 0.32f);
            foreach (var (from, to) in _rays)
            {
                var axis = (to - from).Normalized();
                var side = axis.Orthogonal();
                _node.DrawLine(from, to, new Color(color, 0.13f + 0.10f * pulse), 7f, true);
                _node.DrawLine(from, to, line, 1.9f, true);
                // 箭头沿整条警示线滑动，用两组颜色分别标明先后。
                for (var i = 0; i < 2; i++)
                {
                    var tip = from.Lerp(to, Mathf.Lerp(0.38f, 0.96f, _rayProgress)) - axis * (i * 12f);
                    var tail = tip - axis * 7f;
                    _node.DrawLine(tip, tail + side * 4f, line, 2.4f, true);
                    _node.DrawLine(tip, tail - side * 4f, line, 2.4f, true);
                }

                if (!_wallRays)
                {
                    var p = to - axis * 6f;
                    _node.DrawCircle(p, 5.5f, line, antialiased: true);
                    _node.DrawCircle(p, 2.5f, Colors.White, antialiased: true);
                }
            }

            if (_puffElapsed < PuffDuration)
            {
                var t = _puffElapsed / PuffDuration;
                var frame = Mathf.Min(3, (int)(t * 4f));
                var size = Vector2.One * Mathf.Lerp(142f, 244f, t);
                if (_puffs?[frame] is { } texture)
                    _node.DrawTextureRect(texture, new Rect2(_center - size * 0.5f, size), false,
                        new Color(1f, 0.86f, 0.66f, 1f - t));
                Ellipse(new Vector2(size.X, size.Y * 0.75f), new Color(color, 0.64f * (1f - t)), outline: true);
            }
        }

        private void Ellipse(Vector2 size, Color color, bool outline)
        {
            _node.DrawSetTransform(_center, 0f, new Vector2(1f, size.Y / size.X));
            if (outline)
                _node.DrawArc(Vector2.Zero, size.X * 0.5f, 0f, Mathf.Tau, 64, color, 2f, true);
            else
                _node.DrawCircle(Vector2.Zero, size.X * 0.5f, color, antialiased: true);
            _node.DrawSetTransform(Vector2.Zero);
        }

        internal void Remove()
        {
            if (GodotObject.IsInstanceValid(_node) && !_node.IsQueuedForDeletion())
            {
                _node.Hide();
                _node.QueueFree();
            }
        }

        internal static Texture2D SpikeTexture(int index) =>
            _spikes?[index] ?? (_fallbackSpike ??= MakeFallbackSpike());

        private static void LoadTextures()
        {
            if (_spikes != null)
                return;

            _spikes = new Texture2D?[SpikeCount];
            if (!ResourceLoader.Exists(AtlasPath))
                return;

            var atlas = GD.Load<Texture2D>(AtlasPath);
            using var image = atlas.GetImage();
            if (image == null || image.IsEmpty())
                return;

            if (image.IsCompressed() && image.Decompress() != Error.Ok)
                return;

            _shadow = new AtlasTexture { Atlas = atlas, Region = new Rect2(2, 468, 675, 87), FilterClip = true };
            Texture2D[] normals =
            [
                Cut(image, new Rect2I(1935, 223, 30, 80)),
                Cut(image, new Rect2I(1671, 4, 31, 61)),
                Cut(image, new Rect2I(1967, 223, 27, 49)),
                Cut(image, new Rect2I(1543, 171, 28, 38)),
            ];
            Texture2D[] horns =
            [
                Cut(image, new Rect2I(224, 5, 148, 66), rotated: true),
                Cut(image, new Rect2I(568, 2, 42, 78)),
                Cut(image, new Rect2I(523, 2, 43, 78)),
                Cut(image, new Rect2I(374, 10, 147, 70), rotated: true),
            ];
            for (var i = 0; i < SpikeCount; i++)
            {
                _spikes[i] = (i % 3) switch
                {
                    0 => horns[i / 3 % horns.Length],
                    1 => normals[i / 3 % normals.Length],
                    _ => normals[(i / 3 + 1) % normals.Length],
                };
            }

            _puffs =
            [
                Cut(image, new Rect2I(833, 5, 63, 151), rotated: true, offset: new Vector2I(15, 5)),
                Cut(image, new Rect2I(1525, 2, 55, 164), rotated: true, offset: new Vector2I(8, 4)),
                Cut(image, new Rect2I(1827, 4, 49, 166), rotated: true, offset: new Vector2I(6, 2)),
                Cut(image, new Rect2I(1725, 305, 170, 48), offset: new Vector2I(6, 2)),
            ];
        }

        private static Texture2D Cut(Image source, Rect2I rect, bool rotated = false, Vector2I? offset = null)
        {
            using var piece = source.GetRegion(rect);
            if (rotated)
                piece.Rotate90(ClockDirection.Clockwise);
            if (offset is not Vector2I canvasOffset)
                return ImageTexture.CreateFromImage(piece);

            using var canvas = Image.CreateEmpty(183, 183, false, piece.GetFormat());
            canvas.BlitRect(piece, new Rect2I(Vector2I.Zero, piece.GetSize()), canvasOffset);
            return ImageTexture.CreateFromImage(canvas);
        }

        private static Texture2D MakeFallbackSpike()
        {
            using var image = Image.CreateEmpty(17, 47, false, Image.Format.Rgba8);
            for (var y = 0; y < 47; y++)
            {
                var half = y * 8 / 46;
                image.FillRect(new Rect2I(8 - half, y, 2 * half + 1, 1), new Color(0.87f, 0.68f, 0.43f));
            }

            return ImageTexture.CreateFromImage(image);
        }
    }
}
