using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

namespace BBT_STR.Events;

/// <summary>
/// 蛋树晃动 + 落叶，复刻 Deltarune <c>obj_blocktree_bg</c>（spec = 0）。
/// 使用内置 Godot 节点 + Timer，避免 mod 内自定义 partial Node 未注册导致 _Process 失效。
/// </summary>
internal static class MossEggTreeVfx
{
    private const string CanopyAPath = "res://BBT_STR/images/events/eggtree_canopy_a.png";
    private const string CanopyBPath = "res://BBT_STR/images/events/eggtree_canopy_b.png";
    private const string CanopyCPath = "res://BBT_STR/images/events/eggtree_canopy_c.png";
    private const string LeafPath = "res://BBT_STR/images/events/eggtree_leaf.png";

    // default_event_layout.tscn Portrait 控件尺寸；树干贴图为 3440×1616。
    private const float PortraitWidth = 2560f;
    private const float PortraitHeight = 1200f;
    private const float TextureWidth = 3440f;
    private const float TextureHeight = 1616f;
    private static readonly Vector2 VfxRootOffset = new(268f, 49f);

    private static readonly Vector2 CanopyAPosition = TextureToVfxLocal(new(680f, 360f));
    private static readonly Vector2 CanopyBPosition = TextureToVfxLocal(new(696f, 448f));
    private static readonly Vector2 CanopyCPosition = TextureToVfxLocal(new(680f, 360f));
    private static readonly Rect2 LeafSpawnRegion = new(
        CanopyAPosition,
        new Vector2(630f, 407f) * PortraitScale);

    private static Vector2 PortraitScale => new(PortraitWidth / TextureWidth, PortraitHeight / TextureHeight);

    private static Vector2 TextureToVfxLocal(Vector2 texturePosition) =>
        texturePosition * PortraitScale - VfxRootOffset;

    private static bool ShouldBlockAnimation()
    {
        if (NCapstoneContainer.Instance?.InUse == true)
            return true;

        return NMapScreen.Instance?.Visible == true;
    }

    internal static Node2D Create()
    {
        var root = new Node2D { Name = "MossEggTreeVfx" };

        var canopyA = CreateSprite(CanopyAPath, CanopyAPosition);
        var canopyB = CreateSprite(CanopyBPath, CanopyBPosition);
        var canopyC = CreateSprite(CanopyCPath, CanopyCPosition);
        var leafTexture = LoadTexture(LeafPath);

        root.AddChild(canopyB);
        root.AddChild(canopyA);
        root.AddChild(canopyC);

        var timer = new Godot.Timer
        {
            WaitTime = 1.0 / 60.0,
            Autostart = true,
            ProcessCallback = Godot.Timer.TimerProcessCallback.Idle,
        };
        root.AddChild(timer);

        var state = new AnimState(root, canopyA, canopyB, canopyC, leafTexture);
        timer.Timeout += state.OnTick;
        root.TreeExiting += () =>
        {
            timer.Stop();
            timer.Timeout -= state.OnTick;
            state.ClearLeaves();
        };

        return root;
    }

    private static Sprite2D CreateSprite(string path, Vector2 position)
    {
        var texture = LoadTexture(path);
        return new Sprite2D
        {
            Texture = texture,
            Position = position,
            Centered = false,
            Visible = texture is not null,
            Scale = PortraitScale,
        };
    }

    private static Texture2D? LoadTexture(string path) =>
        ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;

    private sealed class AnimState
    {
        private readonly Node2D _root;
        private readonly Sprite2D _canopyA;
        private readonly Sprite2D _canopyB;
        private readonly Sprite2D _canopyC;
        private readonly Texture2D? _leafTexture;
        private readonly RandomNumberGenerator _rng = new();
        private readonly List<LeafState> _leaves = [];

        private float _siner;
        private int _blockTimer;

        internal AnimState(
            Node2D root,
            Sprite2D canopyA,
            Sprite2D canopyB,
            Sprite2D canopyC,
            Texture2D? leafTexture)
        {
            _root = root;
            _canopyA = canopyA;
            _canopyB = canopyB;
            _canopyC = canopyC;
            _leafTexture = leafTexture;
            _siner = _rng.RandiRange(0, 599);
            _rng.Randomize();
        }

        internal void ClearLeaves()
        {
            foreach (var leaf in _leaves)
                leaf.Sprite.QueueFree();

            _leaves.Clear();
        }

        private void SetLeavesVisible(bool visible)
        {
            foreach (var leaf in _leaves)
                leaf.Sprite.Visible = visible;
        }

        internal void OnTick()
        {
            if (ShouldBlockAnimation())
            {
                SetLeavesVisible(false);
                return;
            }

            SetLeavesVisible(true);
            _siner += 1f;

            _canopyA.Position = CanopyAPosition + new Vector2(
                Mathf.Sin(_siner / 12f) * 1.5f,
                Mathf.Cos(_siner / 20f) * 1.5f);

            _canopyB.Position = CanopyBPosition + new Vector2(
                Mathf.Sin(_siner / 14f) * 0.75f,
                Mathf.Cos(_siner / 24f) * 0.75f);

            _canopyC.Position = CanopyCPosition + new Vector2(
                Mathf.Sin(_siner / 14f) * 0.75f,
                Mathf.Cos(_siner / 24f) * 0.75f);

            TickLeaves();
            TickLeafSprites();
        }

        private void TickLeaves()
        {
            if (_leafTexture is null)
                return;

            _blockTimer++;

            if (_blockTimer == 20)
            {
                var spawn = new Vector2(
                    LeafSpawnRegion.Position.X + LeafSpawnRegion.Size.X * 0.25f + _rng.RandfRange(0f, LeafSpawnRegion.Size.X * 0.5f),
                    LeafSpawnRegion.Position.Y + LeafSpawnRegion.Size.Y * 0.25f + _rng.RandfRange(0f, LeafSpawnRegion.Size.Y * 0.25f));

                var sprite = new Sprite2D
                {
                    Texture = _leafTexture,
                    Position = spawn,
                    Centered = false,
                    Scale = PortraitScale,
                    Modulate = new Color(1f, 1f, 1f, 0f),
                    ZIndex = 0,
                    ZAsRelative = true,
                };
                _root.AddChild(sprite);
                _leaves.Add(new LeafState(sprite)
                {
                    Velocity = new Vector2(
                        0.4f + _rng.RandfRange(0f, 1f),
                        0.7f + _rng.RandfRange(0f, 1.5f)),
                });
            }

            if (_blockTimer >= 48)
                _blockTimer = 0;
        }

        private void TickLeafSprites()
        {
            for (var i = _leaves.Count - 1; i >= 0; i--)
            {
                var leaf = _leaves[i];
                leaf.Age++;

                leaf.Sprite.Position += leaf.Velocity * PortraitScale;
                leaf.Velocity = new Vector2(
                    leaf.Velocity.X - (-0.1f),
                    leaf.Velocity.Y + 0.1f);

                if (leaf.Age <= 10)
                {
                    var alpha = leaf.Sprite.Modulate.A + 0.2f;
                    leaf.Sprite.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(alpha, 0f, 1f));
                }
                else if (leaf.Age >= 18)
                {
                    var alpha = leaf.Sprite.Modulate.A - 0.1f;
                    leaf.Sprite.Modulate = new Color(1f, 1f, 1f, Mathf.Max(alpha, 0f));
                }

                if (leaf.Age < 28)
                    continue;

                leaf.Sprite.QueueFree();
                _leaves.RemoveAt(i);
            }
        }

        private sealed class LeafState(Sprite2D sprite)
        {
            internal Sprite2D Sprite { get; } = sprite;

            internal Vector2 Velocity;

            internal int Age;
        }
    }
}
