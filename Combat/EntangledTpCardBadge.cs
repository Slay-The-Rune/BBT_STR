using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 手牌上的缠身 TP 费用。用 TP 条同一套像素数字，付得起是金色，不够变红。
/// 数字和百分号把黑边烤进贴图，和 tplogo 一样：染色只乘颜色，黑边保持黑色。
/// </summary>
internal static class EntangledTpCardBadge
{
    private const string NodeName = "EntangledTpCostBadge";

    private const string HoverMeta = "bbt_str_entangle_hover";

    private static readonly Color AffordableColor = new("ffe38a");

    private static readonly Color UnaffordableColor = new("ff5a4a");

    private static readonly Color ZeroColor = new("c8c0b0");

    /// <summary>数字和百分号按 <see cref="TpOutlinedGlyph.Scale"/> 倍整数缩放。Logo 原图像素较高，保持 1 倍。</summary>
    private const int GlyphScale = TpOutlinedGlyph.Scale;

    /// <summary>放大之后的贴图上，黑边厚度。和 <see cref="TpOutlinedGlyph.OutlinePx"/> 是同一个数。</summary>
    private const int DisplayOutlinePx = TpOutlinedGlyph.OutlinePx;

    private static readonly Vector2 LogoSize = new(22f, 44f);

    private static readonly Vector2 DigitSize = new(12f, 18f);

    private static readonly Vector2 PercentSize = new(14f, 18f);

    private static readonly List<Badge> Live = [];

    private static Control? _hoverOwner;

    private static CardModel? _hoveredCard;

    private static int _visualDepth;

    internal static void OnCardVisualsUpdated(NCard card, PileType pileType)
    {
        if (!GodotObject.IsInstanceValid(card))
            return;

        EnsureHoverHook(card);
        var badge = Find(card);
        var model = card.Model;
        if (model == null
            || !ShowsOnPile(pileType)
            || !EntangledTpCost.TryGetSpendPercent(model, out var percent, out var affordable))
        {
            if (badge != null)
                badge.Root.Visible = false;

            return;
        }

        badge ??= Create(card);
        badge.Model = model;
        badge.Pile = pileType;
        badge.Root.Visible = true;
        Apply(badge, percent, affordable);
        Place(card, badge.Root);
        card.MoveChildSafely(badge.Root, card.GetChildCount() - 1);
    }

    /// <summary>缠结刚挂上或拿掉时，把手上已经画出来的牌再刷一遍。</summary>
    internal static void Refresh(Player? player)
    {
        var cards = player?.PlayerCombatState?.AllCards;
        if (cards == null)
            return;

        foreach (var card in cards)
        {
            if (card.Pile == null)
                continue;

            NCard.FindOnTable(card)?.UpdateVisuals(card.Pile.Type, CardPreviewMode.Normal);
        }
    }

    internal static void OnCardFreed(NCard card)
    {
        var badge = Find(card);
        if (badge != null)
            badge.Root.Visible = false;

        if (_hoveredCard != null && card.Model == _hoveredCard)
        {
            _hoveredCard = null;
            _hoverOwner = null;
        }

        PushHoverPreview();
    }

    internal static void NotifyHover(Control owner, CardModel? card)
    {
        if (card == null)
            return;

        _hoverOwner = owner;
        _hoveredCard = card;
        PushHoverPreview();
    }

    internal static void NotifyUnhover(Control owner)
    {
        if (_hoverOwner != owner)
            return;

        if (PointerStillOver(owner))
            return;

        _hoverOwner = null;
        _hoveredCard = null;
        // 拖出瞄准箭头时悬停提示会被摘掉。正在打出的牌还在，预览不能跟着悬停一起消失。
        PushHoverPreview();
    }

    internal static void Tick()
    {
        if (_visualDepth > 0)
        {
            PushHoverPreview();
            return;
        }

        for (var i = Live.Count - 1; i >= 0; i--)
        {
            var badge = Live[i];
            if (!GodotObject.IsInstanceValid(badge.Root) || !GodotObject.IsInstanceValid(badge.Card))
            {
                Live.RemoveAt(i);
                continue;
            }

            var model = badge.Card.Model ?? badge.Model;
            if (model == null
                || !badge.Root.Visible
                || !EntangledTpCost.TryGetSpendPercent(model, out var percent, out var affordable))
                continue;

            var shown = Mathf.RoundToInt(percent);
            if (badge.SyncedPercent == shown && badge.SyncedAffordable == affordable)
            {
                Apply(badge, percent, affordable);
                continue;
            }

            badge.SyncedPercent = shown;
            badge.SyncedAffordable = affordable;
            if (!badge.Card.IsInsideTree())
            {
                Apply(badge, percent, affordable);
                continue;
            }

            _visualDepth++;
            try
            {
                badge.Card.UpdateVisuals(badge.Pile, CardPreviewMode.Normal);
            }
            finally
            {
                _visualDepth--;
            }
        }

        PushHoverPreview();
    }

    private static void PushHoverPreview()
    {
        var card = DraggingCard() ?? _hoveredCard;
        if (card?.Owner?.PlayerCombatState == null
            || !EntangledTpCost.TryGetSpendPercent(card, out var percent, out var affordable)
            || percent <= 0.001f)
        {
            DanmakuTpBarHost.ClearEntanglePreview();
            return;
        }

        DanmakuTpBarHost.SetEntanglePreview(percent, affordable);
    }

    /// <summary>
    /// 拖牌和瞄准箭头期间，牌不在悬停里。手牌把 <see cref="NCardPlay"/> 挂成子节点，
    /// <see cref="NPlayerHand.InCardPlay"/> 在打出、取消或回到手牌（节点被释放）后变为 false。
    /// </summary>
    private static CardModel? DraggingCard()
    {
        var hand = NCombatRoom.Instance?.Ui?.Hand;
        if (hand == null || !GodotObject.IsInstanceValid(hand) || !hand.InCardPlay)
            return null;

        var count = hand.GetChildCount();
        for (var i = 0; i < count; i++)
        {
            if (hand.GetChild(i) is not NCardPlay play || !GodotObject.IsInstanceValid(play))
                continue;

            var card = play.Holder?.CardModel;
            if (card != null)
                return card;
        }

        return null;
    }

    /// <summary>
    /// Godot 4.5 的 Control 没有 IsHovered。焦点还在，或鼠标仍落在控件上时，不要清掉预览。
    /// </summary>
    private static bool PointerStillOver(Control owner)
    {
        if (!GodotObject.IsInstanceValid(owner))
            return false;

        if (owner.HasFocus())
            return true;

        return owner.IsInsideTree()
            && owner.GetGlobalRect().HasPoint(owner.GetGlobalMousePosition());
    }

    private static bool ShowsOnPile(PileType pile) =>
        pile is PileType.Hand or PileType.Play or PileType.None;

    private static void EnsureHoverHook(NCard card)
    {
        var target = FindHolder(card) ?? (Control)card;
        if (!GodotObject.IsInstanceValid(target) || target.HasMeta(HoverMeta))
            return;

        target.SetMeta(HoverMeta, true);
        var owner = target;
        owner.Connect(Control.SignalName.MouseEntered, Callable.From(() => NotifyHover(owner, ResolveCard(owner))));
        owner.Connect(Control.SignalName.MouseExited, Callable.From(() => NotifyUnhover(owner)));
        owner.Connect(Control.SignalName.FocusEntered, Callable.From(() => NotifyHover(owner, ResolveCard(owner))));
        owner.Connect(Control.SignalName.FocusExited, Callable.From(() => NotifyUnhover(owner)));
    }

    private static NCardHolder? FindHolder(Node node)
    {
        for (var current = node; current != null; current = current.GetParent())
        {
            if (current is NCardHolder holder)
                return holder;
        }

        return null;
    }

    private static CardModel? ResolveCard(Control owner)
    {
        if (owner is NCard direct)
            return direct.Model;

        if (owner is NCardHolder holder)
        {
            if (holder.CardModel != null)
                return holder.CardModel;

            foreach (var child in holder.GetChildren())
            {
                if (child is NCard card)
                    return card.Model;
            }
        }

        for (var current = owner.GetParent(); current != null; current = current.GetParent())
        {
            if (current is NCard card)
                return card.Model;

            if (current is NCardHolder parentHolder)
                return parentHolder.CardModel;
        }

        return null;
    }

    private static Badge? Find(NCard card)
    {
        foreach (var badge in Live)
        {
            if (badge.Card == card && GodotObject.IsInstanceValid(badge.Root))
                return badge;
        }

        return null;
    }

    private static Badge Create(NCard card)
    {
        var root = new Control
        {
            Name = NodeName,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            // 相对 Z 加到牌上会盖过暂停菜单和顶栏。留在 0，靠放在牌的最后面压过牌面。
            ZAsRelative = true,
            ZIndex = 0,
        };
        var glyphs = new Control
        {
            Name = "Glyphs",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ClipContents = false,
        };
        root.ClipContents = false;
        root.AddChildSafely(glyphs);
        card.AddChildSafely(root);

        var badge = new Badge(card, root, glyphs);
        Live.Add(badge);
        return badge;
    }

    private static void Apply(Badge badge, float percent, bool affordable)
    {
        var shown = Mathf.Max(0, Mathf.RoundToInt(percent));
        if (badge.SyncedPercent != shown)
            RebuildGlyphs(badge, shown);

        // 整行一起乘色。贴图里的黑边是 (0,0,0)，乘金/灰/红之后仍是黑；白字变成对应颜色。
        // 不要把数字贴图的不透明像素改成纯色，否则黑边会被染掉。
        badge.Glyphs.Modulate = !affordable ? UnaffordableColor : shown <= 0 ? ZeroColor : AffordableColor;
        badge.SyncedPercent = shown;
        badge.SyncedAffordable = affordable;
    }

    private static void RebuildGlyphs(Badge badge, int percent)
    {
        var glyphs = badge.Glyphs;
        foreach (var child in glyphs.GetChildren())
        {
            glyphs.RemoveChild(child);
            child.QueueFree();
        }

        var digitContent = DigitSize * GlyphScale;
        var percentContent = PercentSize * GlyphScale;
        var pad = (float)DisplayOutlinePx;
        var rowHeight = Mathf.Max(LogoSize.Y, digitContent.Y);
        var contentY = Mathf.Round((rowHeight - digitContent.Y) * 0.5f);
        var shift = Mathf.Max(0f, pad - contentY);
        contentY += shift;
        var logoY = Mathf.Round((rowHeight - LogoSize.Y) * 0.5f) + shift;
        glyphs.AddChildSafely(MakeSprite(DanmakuTpBarAssets.TpLogo, new Vector2(0f, logoY), LogoSize));

        var contentX = LogoSize.X + GlyphScale;
        foreach (var ch in percent.ToString())
        {
            if (ch is < '0' or > '9')
                continue;

            AddOutlinedGlyph(glyphs, DanmakuTpBarAssets.DigitPath(ch - '0'), contentX, contentY, digitContent);
            contentX += digitContent.X + pad;
        }

        if (contentX > LogoSize.X + GlyphScale)
            contentX -= pad;

        contentX += GlyphScale;
        AddOutlinedGlyph(glyphs, DanmakuTpBarAssets.PercentSign, contentX, contentY, percentContent);
        contentX += percentContent.X + pad;

        var height = Mathf.Max(rowHeight + shift, contentY + digitContent.Y + pad);
        var size = new Vector2(contentX, height);
        glyphs.Size = size;
        glyphs.CustomMinimumSize = size;
        badge.Root.Size = size;
        badge.Root.CustomMinimumSize = size;
    }

    /// <summary>
    /// 数字和百分号走这里。黑边已经在贴图里，控件本身不再叠一层会被染色盖住的副本。
    /// </summary>
    private static void AddOutlinedGlyph(Control parent, string path, float contentX, float contentY, Vector2 contentSize)
    {
        var pad = DisplayOutlinePx;
        var texture = OutlinedTexture(path);
        var position = new Vector2(contentX - pad, contentY - pad);
        var size = contentSize + new Vector2(pad * 2f, pad * 2f);
        parent.AddChildSafely(texture != null
            ? MakeSprite(texture, position, size)
            : MakeSprite(path, new Vector2(contentX, contentY), contentSize));
    }

    private static Texture2D? OutlinedTexture(string path) => TpOutlinedGlyph.FromPath(path);

    private static TextureRect MakeSprite(string path, Vector2 position, Vector2 size) =>
        MakeSprite(ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null, position, size);

    private static TextureRect MakeSprite(Texture2D? texture, Vector2 position, Vector2 size) =>
        new()
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = position,
            Size = size,
            CustomMinimumSize = size,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };

    private static void Place(NCard card, Control badge)
    {
        var anchor = FindCostAnchor(card);
        if (anchor == null)
        {
            badge.Position = new Vector2(16f, 92f);
            return;
        }

        var cardTransform = card.GetGlobalTransform();
        var anchorTransform = anchor.GetGlobalTransform();
        var localOrigin = cardTransform.AffineInverse() * anchorTransform.Origin;
        var relativeScale = anchorTransform.Scale / cardTransform.Scale;
        var anchorSize = anchor.Size * relativeScale;
        if (anchorSize.X < 4f || anchorSize.Y < 4f)
        {
            badge.Position = new Vector2(16f, 92f);
            return;
        }

        var below = localOrigin + new Vector2(0f, anchorSize.Y + 2f);
        var beside = localOrigin + new Vector2(anchorSize.X + 4f, 0f);
        badge.Position = OverlapsStar(card, below, badge.Size) ? beside : below;
    }

    private static bool OverlapsStar(NCard card, Vector2 position, Vector2 size)
    {
        var badgeRect = new Rect2(position, size);
        foreach (var node in Enumerate(card))
        {
            if (node is not Control control || control.Name.ToString().Contains("Star", StringComparison.OrdinalIgnoreCase) == false)
                continue;

            var origin = card.GetGlobalTransform().AffineInverse() * control.GetGlobalTransform().Origin;
            var starRect = new Rect2(origin, control.Size);
            if (badgeRect.Intersects(starRect))
                return true;
        }

        return false;
    }

    private static Control? FindCostAnchor(NCard card)
    {
        Control? best = null;
        var bestArea = float.MaxValue;
        foreach (var node in Enumerate(card))
        {
            if (node is not Control control || control == card)
                continue;

            var name = control.Name.ToString();
            if (!name.Contains("Energy", StringComparison.OrdinalIgnoreCase)
                && !name.Contains("Cost", StringComparison.OrdinalIgnoreCase))
                continue;

            if (name.Contains("EntangledTp", StringComparison.Ordinal))
                continue;

            var area = control.Size.X * control.Size.Y;
            if (area < 64f || area > 18000f || area >= bestArea)
                continue;

            best = control;
            bestArea = area;
        }

        return best;
    }

    private static IEnumerable<Node> Enumerate(Node root)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            yield return node;
            foreach (var child in node.GetChildren())
                stack.Push(child);
        }
    }

    private sealed class Badge(NCard card, Control root, Control glyphs)
    {
        internal NCard Card { get; } = card;

        internal Control Root { get; } = root;

        internal Control Glyphs { get; } = glyphs;

        internal CardModel? Model { get; set; }

        internal PileType Pile { get; set; } = PileType.Hand;

        internal int SyncedPercent { get; set; } = int.MinValue;

        internal bool SyncedAffordable { get; set; } = true;
    }
}
