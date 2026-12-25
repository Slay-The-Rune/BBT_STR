using Godot;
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

        internal Leaf(Node parent, CardModel model, Vector2 center)
        {
            Anchor = center;
            var scale = NCardHolder.smallScale;
            _extent = NCard.defaultSize * scale;
            _top = center - _extent / 2;
            Bounds = new Rect2(_top + new Vector2(8, 9), _extent - new Vector2(16, 18));
            Clip = new Control { Name = "KnowledgeCard", Position = _top, Size = _extent, MouseFilter = Control.MouseFilterEnum.Ignore };
            parent.AddChild(Clip);
            Card = NCard.Create(model)!;
            Clip.AddChild(Card);
            Card.UpdateVisuals(PileType.None, CardPreviewMode.Normal);
            Card.Position = _extent / 2;
            Card.Scale = scale;
        }

        internal void Rise(float t)
        {
            Clip.Position = _top + Vector2.Down * 25 * (1 - t);
            Clip.Modulate = new Color(1, 1, 1, t);
        }
        internal void Take(float t, Vector2 dest)
        {
            Clip.Position = _top;
            Clip.PivotOffset = _extent / 2;
            Clip.Scale = Vector2.One * (1 - t * .87f);
            Clip.Position += (dest - Anchor) * t;
            Clip.Modulate = new Color(1, 1, 1, 1 - t * t);
        }

        internal void Unspool(float t)
        {
            var cut = Vector2.Down * _extent.Y * t;
            Clip.ClipContents = true;
            Clip.Position = _top + cut;
            Clip.Size = _extent - cut;
            Card.Position = _extent * .5f - cut;
            if (t >= 1) Clip.Hide();
        }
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
        await Act(.42f, () =>
        {
            var u = Ease(_t);
            _rig?.Cradle(Center, 1, 1, u);
            left.Rise(u);
            right.Rise(u);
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
                    Fx("cue_hit", .32f, 1.08f);
                }
                if (exchange.Complete()) break;
                await Step();
            }
        Waiting = false;
        if (!Live) return;
        foreach (var reader in _cycle.Pages)
            if (exchange.Results.TryGetValue(reader.Owner.NetId, out var pick)) reader.Index = pick;
        if (_choice < 0) _choice = exchange.Results.Values.FirstOrDefault();
        var take = _choice == 0 ? left : right;
        var leave = _choice == 0 ? right : left;
        _paper = leave.Anchor;
        Task? disintegrate = null;
        if (_choice == 0)
        {
            KnowledgeThreads.Release(_room, Corner + right.Anchor, right.Bounds.Size);
            Fx("paper_rise", .52f, 1.41f);
        }
        else
        {
            if (NCardExhaustVfx.Create(left.Card) is { } exhaust)
            {
                _ink.AddChild(exhaust);
                disintegrate = exhaust.PlayAnimation();
            }
        }
        var scattered = false;
        await Act(1.06f, () =>
        {
            if (_choice == 1 && !scattered && _elapsed >= .08f)
            {
                Fx("platform_disintegrate", .32f, .86f);
                scattered = true;
            }
            _dust = _t;
            take.Take(Ease(_t * 2.95f), P);
            if (_choice == 0) right.Unspool(Ease(_t * 1.76f));
            else if (disintegrate == null) left.Unspool(Ease(_t * 1.8f));
            _rig?.Cradle(Center, 1, 1, 1 - Ease((_t - .55f) / .45f));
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
