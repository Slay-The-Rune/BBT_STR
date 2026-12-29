using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 绿魂联机独战：按战斗座位（<see cref="ICombatState.Players"/> 从左到右）冻结成环，
/// 每次绿魂阶段取下一名存活玩家上场。构装体的同一敌方回合共用一个座位。
/// </summary>
internal static class DanmakuGreenSoulTurn
{
    private const string BannerFontPath = "res://BBT_STR/fonts/VonwaonBitmap-16px/VonwaonBitmap-16px.ttf";

    private static readonly Color FillGreen = Color.FromHtml("00A200");

    private static readonly List<ulong> Roster = [];

    private static int _cursor;

    private static ulong? _soloNetId;
    private static int _boxingRound = -1;
    private static ulong? _boxer;
    internal static bool Boxing { get; private set; }

    private static Control? _bannerRoot;

    private static Label? _bannerLabel;

    private static TextureRect? _bannerIcon;

    internal static ulong? SoloNetId => _soloNetId;

    internal static bool IsSoloPhase =>
        (Boxing || DanmakuGreenSoulGameplay.IsActive) && _soloNetId != null && CountAliveOnRoster() > 1;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    internal static void OnDanmakuPhaseEntering()
    {
        EnsureRoster();

        Boxing = DanmakuPhase.WorkOpenConfig?.Boxing == true;
        if (!Boxing && !DanmakuGreenSoulGameplay.IsActive)
        {
            _soloNetId = null;
            ApplyParticipation();
            ClearBanner();
            return;
        }

        // The two constructs in Punch Off take separate moves in the same round.
        int round = CombatManager.Instance?.DebugOnlyGetState()?.RoundNumber ?? -1;
        if (Boxing && round == _boxingRound && _boxer is ulong previous && IsAlive(previous) && BoxingSync.Connected(previous))
            _soloNetId = previous;
        else
            PickNextSolo();
        if (Boxing) (_boxingRound, _boxer) = (round, _soloNetId);
        ApplyParticipation();
    }

    internal static void OnArenaSoulsReady()
    {
        ApplyParticipation();
        RefreshBanner();
    }

    internal static void OnPhaseExited()
    {
        Boxing = false;
        _soloNetId = null;
        ClearBanner();
    }

    internal static bool ShouldAppear(DanmakuSoul soul)
    {
        if (!IsSoloPhase)
            return true;

        return soul.BoundPlayerNetId is ulong netId && netId == _soloNetId;
    }

    internal static DanmakuSoul? FindActiveSoul()
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return null;

        if (_soloNetId is ulong solo)
        {
            var named = arena.TryGetSoulForNetId(solo);
            if (named != null && GodotObject.IsInstanceValid(named.Node))
                return named;
        }

        foreach (var soul in arena.Souls)
        {
            if (soul.ParticipatesInDanmaku && GodotObject.IsInstanceValid(soul.Node))
                return soul;
        }

        return arena.LocalSoul;
    }

    private static void EnsureRoster()
    {
        if (Roster.Count > 0)
            return;

        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        if (combatState == null)
            return;

        foreach (var player in combatState.Players)
            Roster.Add(player.NetId);
    }

    private static void PickNextSolo()
    {
        EnsureRoster();
        if (Roster.Count == 0)
        {
            _soloNetId = LocalContext.NetId;
            return;
        }

        for (var step = 0; step < Roster.Count; step++)
        {
            var index = (_cursor + step) % Roster.Count;
            var netId = Roster[index];
            if (!IsAlive(netId) || (Boxing && !BoxingSync.Connected(netId)))
                continue;

            _soloNetId = netId;
            _cursor = index + 1;
            return;
        }

        _soloNetId = LocalContext.NetId;
    }

    private static void ApplyParticipation()
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        foreach (var soul in arena.Souls)
            soul.SetDanmakuParticipation(ShouldAppear(soul));
    }

    private static void RefreshBanner()
    {
        ClearBanner();
        if (!IsSoloPhase)
            return;

        var arena = DanmakuArenaHost.Arena;
        if (arena == null || !GodotObject.IsInstanceValid(arena.Node))
            return;

        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        if (combatState == null)
            return;

        EnsureBanner(arena);
        if (_bannerLabel == null || _bannerRoot == null)
            return;

        _bannerLabel.Text = BuildBannerText(combatState);

        var solo = FindPlayer(_soloNetId);
        var icon = solo == null ? null : DanmakuDeathDecisionCharacterIcons.TryLoad(solo);
        if (_bannerIcon != null)
        {
            _bannerIcon.Texture = icon;
            _bannerIcon.Visible = icon != null;
        }

        _bannerRoot.Visible = true;
    }

    private static string BuildBannerText(ICombatState combatState)
    {
        var parts = new List<string>();
        var alive = new List<Player>();
        foreach (var netId in Roster)
        {
            var player = combatState.Players.FirstOrDefault(p => p.NetId == netId);
            if (player?.Creature is not { IsDead: false } || (Boxing && !BoxingSync.Connected(netId)))
                continue;

            alive.Add(player);
        }

        if (alive.Count == 0)
            return string.Empty;

        var currentIndex = alive.FindIndex(p => p.NetId == _soloNetId);
        if (currentIndex < 0)
            currentIndex = 0;

        for (var i = 0; i < alive.Count; i++)
        {
            var name = DisplayName(alive[i]);
            if (i == currentIndex)
                parts.Add($"【{name}】");
            else
                parts.Add(name);
        }

        var sequence = string.Join(" → ", parts);
        var title = _soloNetId == LocalContext.NetId
            ? StrLocalization.Ui("UI.solo.yourTurn", "Your turn")
            : StrLocalization.Ui("UI.solo.title", "Solo round");
        return $"{title} · {sequence}  {currentIndex + 1}/{alive.Count}";
    }

    private static string DisplayName(Player player)
    {
        try
        {
            var title = player.Character.Title.GetFormattedText();
            if (!string.IsNullOrWhiteSpace(title))
                return title;
        }
        catch
        {
            // fall through
        }

        return player.Character.Id.Entry;
    }

    private static void EnsureBanner(DanmakuArena arena)
    {
        if (_bannerRoot != null && GodotObject.IsInstanceValid(_bannerRoot))
            return;

        var font = ResourceLoader.Exists(BannerFontPath) ? GD.Load<Font>(BannerFontPath) : null;
        var root = new Control
        {
            Name = "GreenTurnBanner",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 30,
            Position = new Vector2(0f, -40f),
            Size = new Vector2(arena.OuterSize.X, 36f),
        };

        var icon = new TextureRect
        {
            Name = "Icon",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Position = new Vector2(8f, 4f),
            Size = new Vector2(28f, 28f),
            Visible = false,
        };

        var label = new Label
        {
            Name = "Text",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Position = new Vector2(0f, 0f),
            Size = new Vector2(arena.OuterSize.X, 36f),
            Text = string.Empty,
        };
        if (font != null)
            label.AddThemeFontOverride(ThemeConstants.Label.Font, font);

        label.AddThemeFontSizeOverride(ThemeConstants.Label.FontSize, 18);
        label.AddThemeColorOverride(ThemeConstants.Label.FontColor, FillGreen);
        label.AddThemeColorOverride(ThemeConstants.Label.FontOutlineColor, Colors.Black);
        label.AddThemeConstantOverride(ThemeConstants.Label.OutlineSize, 2);

        root.AddChildSafely(icon);
        root.AddChildSafely(label);
        arena.Node.AddChildSafely(root);
        _bannerRoot = root;
        _bannerLabel = label;
        _bannerIcon = icon;
    }

    private static void ClearBanner()
    {
        if (_bannerRoot != null && GodotObject.IsInstanceValid(_bannerRoot))
            _bannerRoot.QueueFree();

        _bannerRoot = null;
        _bannerLabel = null;
        _bannerIcon = null;
    }

    private static int CountAliveOnRoster()
    {
        var count = 0;
        foreach (var netId in Roster)
        {
            if (IsAlive(netId))
                count++;
        }

        return count;
    }

    private static bool IsAlive(ulong netId)
    {
        var player = FindPlayer(netId);
        return player?.Creature is { IsDead: false };
    }

    private static Player? FindPlayer(ulong? netId)
    {
        if (netId is not ulong id)
            return null;

        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        return combatState?.Players.FirstOrDefault(p => p.NetId == id);
    }

    private static void OnCombatEnded(CombatRoom room)
    {
        if (!DanmakuCombatGate.WasDanmakuCombat(room))
            return;

        Roster.Clear();
        _cursor = 0;
        Boxing = false;
        _boxingRound = -1;
        _boxer = null;
        _soloNetId = null;
        ClearBanner();
        DanmakuGreenSoulGameplay.Reset();
    }
}
