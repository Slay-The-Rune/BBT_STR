using Godot;
using MegaCrit.Sts2.Core.Audio;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Vfx.Cards;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private Vector2 _paper;
    private float _dust;
    private int _choice = -1;
    private sealed class Leaf
    {
        // Exactly the model, presentation mode and scale of the game's
        // choose-a-card screen. No rewritten label, caption or selection ring.
        internal readonly Control Clip;
        internal readonly NCard Card;
        internal readonly Rect2 Bounds;
        internal readonly Vector2 Anchor;
        private readonly Vector2 _top;
        private readonly Vector2 _extent;
        private static readonly StringName[] StitchNames = ["e0", "e1", "e2", "e3", "e4", "e5"];
        private const float Margin = 16;
        private readonly Vector2 _pageSize;
        private ShaderMaterial? _paper;

        internal Leaf(Node parent, CardModel model, Vector2 center)
        {
            Anchor = center;
            var scale = NCardHolder.smallScale;
            _pageSize = NCard.defaultSize * scale;
            _extent = (_pageSize + Vector2.One * (2 * Margin)).Ceil();
            _top = center - _extent / 2;
            Bounds = new Rect2(center - _pageSize / 2 + new Vector2(8, 9), _pageSize - new Vector2(16, 18));
            Clip = new Control
            {
                Name = "KnowledgeCard",
                Position = _top,
                ClipContents = true,
                Size = new Vector2(_extent.X, 0),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            parent.AddChild(Clip);
            Card = NCard.Create(model)!;
            Clip.AddChild(Card);
            Card.UpdateVisuals(PileType.None, CardPreviewMode.Normal);
            Card.Position = _extent / 2;
            Card.Scale = scale;
        }

        internal void Rise(float handY)
        {
            Clip.Size = new Vector2(_extent.X, Mathf.Clamp(handY - _top.Y, 0, _extent.Y));
            if (handY >= Anchor.Y + _pageSize.Y / 2) Clip.ClipContents = false;
        }

        internal void Unbind(bool selected)
        {
            Clip.ClipContents = false;
            if (DisplayServer.GetName() == "headless") return;
            var fabric = new SubViewport
            {
                Name = "CardSurface",
                Size = (Vector2I)_extent,
                TransparentBg = true,
                Disable3D = true,
                GuiDisableInput = true,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Once
            };
            Clip.AddChild(fabric);
            Card.Reparent(fabric, false);
            Card.Position = _extent / 2;
            _paper = new ShaderMaterial { Shader = selected ? FallShader.Value : KnitShader.Value };
            var sheet = new MeshInstance2D
            {
                Name = "LoosePaper",
                Mesh = Sheet(_extent),
                Material = _paper,
                Texture = fabric.GetTexture(),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear
            };
            Clip.AddChild(sheet);
            if (!selected) _paper.SetShaderParameter("paper", _pageSize);
        }

        internal void Collapse(float t, Vector2 dest)
        {
            if (t >= 1) { Clip.Hide(); return; }
            if (_paper == null) return;
            var target = dest - _top;
            var corner = _extent * .5f + (target - _extent * .5f).Abs();
            _paper.SetShaderParameter("sink", target);
            _paper.SetShaderParameter("farthest", corner.Length());
            _paper.SetShaderParameter("fall", t);
            _paper.SetShaderParameter("flip", target.X > _extent.X / 2 ? 1f : -1f);
        }

        internal void Unspool(float phase, float[] front)
        {
            if (phase >= 1) { Clip.Hide(); return; }
            if (_paper == null) return;
            _paper.SetShaderParameter("phase", phase);
            for (int i = 0, j = 0; i < StitchNames.Length; i++, j += 3)
                _paper.SetShaderParameter(StitchNames[i], new Vector3(front[j], front[j + 1], front[j + 2]));
        }

        internal Vector2 PaperSize => _pageSize;
    }

    private async Task Gift()
    {
        if (_cycle.Pages.Count == 0) return;
        var exchange = new KnowledgeExchange(_enemy);
        var page = _cycle.Pages.FirstOrDefault(a => LocalContext.IsMe(a.Owner)) ?? _cycle.Pages[0];
        var left = new Leaf(_ink, page.Left, Mid - Right * KnowledgeRules.PageOffset - Down * 18);
        var right = new Leaf(_ink, page.Right, Mid + Right * KnowledgeRules.PageOffset - Down * 18);
        foreach (var soul in _arena.Souls) soul.SetDrawAboveWorldVfx(true);
        Fx("paper_rise", .49f, .94f);
        await Act(1.05f, () =>
        {
            var u = Ease(_t);
            _rig?.Cradle(Center, 1, 1, u);
            var handY = Mid.Y + KnowledgeRules.RevealLine(u);
            left.Rise(handY);
            right.Rise(handY);
        });
        Waiting = true;
        Vector2? aim = null;
        float directedAt = -1;
        void Approach(Vector2 anchor)
        {
            aim = anchor;
            directedAt = _clock;
        }
        using (var leftArea = new KnowledgePress(_front, left.Bounds, () => Approach(left.Anchor)))
        using (var rightArea = new KnowledgePress(_front, right.Bounds, () => Approach(right.Anchor)))
            while (Live)
            {
                if (!exchange.LocalDone && Soul is { } actor)
                {
                    // Directing the heart by touching a page still requires
                    // contact. An empty stick or missing binding cannot strand it.
                    var settings = DanmakuInput.GetSettings();
                    if (settings.MoveLeft.Count == 0 && Input.IsKeyPressed(Key.Left)) aim = left.Anchor;
                    if (settings.MoveRight.Count == 0 && Input.IsKeyPressed(Key.Right)) aim = right.Anchor;
                    // An input release and a page tap can arrive on the same
                    // frame. Do not lose the tap to the prior direction poll.
                    if (_clock - directedAt > .075f && DanmakuInput.ReadMoveDirection() != Vector2.Zero) aim = null;
                    if (aim is Vector2 destination)
                    {
                        var p = P;
                        actor.Node.Position += p.MoveToward(destination, DanmakuSoul.MoveSpeedPxPerSec * _dt) - p;
                        actor.ClampIntoPlayable();
                    }
                }
                if (!exchange.LocalDone && Soul != null && KnowledgeRules.Touch(Box, left.Bounds, right.Bounds) is int vote)
                {
                    exchange.Submit(vote);
                    _choice = vote;
                    SfxCmd.Play(FmodSfx.uiHover);
                }
                if (exchange.Complete()) break;
                await Step();
            }
        Waiting = false;
        if (!Live) return;
        foreach (var reader in _cycle.Pages)
            if (exchange.Results.TryGetValue(reader.Owner.NetId, out var pick))
            {
                reader.Index = pick;
                if (pick == 1) DanmakuTensionPoints.ApplyMindRot(reader.Owner.NetId);
            }
        if (_choice < 0) _choice = exchange.Results.Values.FirstOrDefault();
        var take = _choice == 0 ? left : right;
        var leave = _choice == 0 ? right : left;
        _paper = leave.Anchor;
        take.Unbind(true);
        KnowledgeThreads? yarn = null;
        Task? disintegrate = null;
        if (_choice == 0)
        {
            right.Unbind(false);
            yarn = KnowledgeThreads.Release(_room, Corner + right.Anchor, right.PaperSize);
        }
        else if (NCardExhaustVfx.Create(left.Card) is { } exhaust)
        {
            _ink.AddChild(exhaust);
            disintegrate = exhaust.PlayAnimation();
        }
        else left.Unbind(false);
        var scattered = false;
        var silk = 0;
        var fallback = new float[KnowledgeThreads.Columns];
        await Act(1.38f, () =>
        {
            if (!scattered && _elapsed >= .08f)
            {
                if (_choice == 1) Fx("platform_disintegrate", .32f, .86f);
                else Fx("paper_rise", .31f, 1.26f);
                scattered = true;
            }
            _dust = Sat(_elapsed / 1.04f);
            _fall = Sat(_elapsed / .71f);
            take.Collapse(_fall, P);
            if (yarn != null)
            {
                var t = Sat(_elapsed / 1.03f);
                right.Unspool(t, yarn.Advance(t));
                if (silk < 3 && _elapsed > .14f + silk * .24f)
                {
                    Fx("scratch", .146f, 1.38f + silk * .19f);
                    silk++;
                }
            }
            else if (disintegrate == null)
            {
                Array.Fill(fallback, _dust * 435 - 22);
                left.Unspool(_dust, fallback);
            }
            _rig?.Cradle(Center, 1, 1, 1);
        });
        if (disintegrate != null && Live) await disintegrate.WaitAsync(DanmakuPhase.WorkCancellation);
    }

    private void Scatter()
    {
        if (_dust <= 0 || _choice != 1) return;
        for (int i = 0; i < 650; i++)
        {
            float dx = Hash(i, 1), dy = Hash(i, 2);
            var p = _paper + new Vector2((dx - .5f) * 228, (dy - .5f) * 324);
            var u = Sat((_dust - (1 - dy) * .33f - Hash(i, 3) * .09f) * 1.72f);
            if (u <= 0 || u >= 1) continue;
            var gust = new Vector2(-180 - 460 * Hash(i, 4), -80 - 235 * Hash(i, 5));
            var drift = Dir(i * 1.72f + 5 * u) * u * (42 + Hash(i, 6) * 69);
            var at = p + gust * u * u + drift;
            float s = (1 - u) * (1 + 5 * Hash(i, 7));
            var c = i % 12 == 0 ? Gold : new Color(.79f, .77f, .74f);
            _front.DrawRect(new Rect2(at, Vector2.One * s), A(c, (1 - u) * .82f));
        }
    }

    internal static float Hash(int i, int seed)
    {
        uint v = unchecked((uint)(i * 73856093 + seed * 19349663));
        v ^= v >> 16; v *= 0x7feb352d; v ^= v >> 15; v *= 0x846ca68b; v ^= v >> 16;
        return (v & 0xffffff) / 16777216f;
    }
}
