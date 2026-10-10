using Godot;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Equipments;

/// <summary>把已收集的六魂装备挂到顶部信息栏（地图按钮左侧）。</summary>
internal static class SoulEquipmentTopBarHost
{
    private const string BarName = "SoulEquipmentTopBar";

    private const float IconSize = 52f;

    private static Player? _player;

    private static HBoxContainer? _bar;

    internal static void Attach(NTopBar topBar, IRunState runState)
    {
        Detach();

        var right = topBar.GetNodeOrNull<HBoxContainer>("RightAlignedStuff");
        if (right == null || topBar.Map == null)
            return;

        _player = LocalContext.GetMe(runState);

        _bar = new HBoxContainer
        {
            Name = BarName,
            Alignment = BoxContainer.AlignmentMode.Center,
            CustomMinimumSize = new Vector2(0f, 80f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _bar.AddThemeConstantOverride("separation", 8);

        right.AddChildSafely(_bar);
        right.MoveChildSafely(_bar, topBar.Map.GetIndex());

        if (_player != null)
        {
            _player.RelicObtained += OnRelicsChanged;
            _player.RelicRemoved += OnRelicsChanged;
        }

        topBar.Connect(Node.SignalName.TreeExiting, Callable.From(Detach), (uint)GodotObject.ConnectFlags.OneShot);
        Refresh();
    }

    internal static void Refresh()
    {
        if (_bar == null || !GodotObject.IsInstanceValid(_bar))
            return;

        foreach (var child in _bar.GetChildren())
            child.QueueFreeSafely();

        if (!SoulEquipmentDebug.IsEnabled || _player == null)
        {
            _bar.Visible = false;
            return;
        }

        var collected = _player.Relics.OfType<SoulEquipmentRelic>().ToList();
        _bar.Visible = collected.Count > 0;
        foreach (var relic in collected)
            _bar.AddChildSafely(CreateIcon(relic));
    }

    private static void Detach()
    {
        if (_player != null)
        {
            _player.RelicObtained -= OnRelicsChanged;
            _player.RelicRemoved -= OnRelicsChanged;
            _player = null;
        }

        if (_bar != null && GodotObject.IsInstanceValid(_bar))
            _bar.QueueFreeSafely();

        _bar = null;
    }

    private static void OnRelicsChanged(RelicModel _) => Refresh();

    private static Control CreateIcon(SoulEquipmentRelic relic)
    {
        var holder = new Control
        {
            Name = $"SoulEquipmentIcon-{relic.Kind}",
            CustomMinimumSize = new Vector2(IconSize, 80f),
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.Help,
        };

        var icon = new TextureRect
        {
            Name = "Icon",
            Position = new Vector2(0f, (80f - IconSize) / 2f),
            Size = new Vector2(IconSize, IconSize),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            PivotOffset = new Vector2(IconSize / 2f, IconSize / 2f),
            Texture = relic.Icon,
        };
        icon.Material = (ShaderMaterial)PreloadManager.Cache
            .GetMaterial("res://materials/ui/relic_mat.tres")
            .Duplicate(deep: true);
        relic.UpdateTexture(icon);

        holder.AddChild(icon);

        Tween? hoverTween = null;
        holder.Connect(Control.SignalName.MouseEntered, Callable.From(() =>
        {
            hoverTween?.Kill();
            hoverTween = holder.CreateTween();
            hoverTween.TweenProperty(icon, "scale", Vector2.One * 1.25f, 0.05);
            var tips = new List<IHoverTip> { relic.HoverTip };
            tips.AddRange(relic.HoverTipsExcludingRelic);
            NHoverTipSet.CreateAndShow(holder, tips)
                ?.SetGlobalPosition(holder.GlobalPosition + new Vector2(0f, holder.Size.Y + 20f));
        }));
        holder.Connect(Control.SignalName.MouseExited, Callable.From(() =>
        {
            hoverTween?.Kill();
            hoverTween = holder.CreateTween();
            hoverTween.TweenProperty(icon, "scale", Vector2.One, 0.2)
                .SetEase(Tween.EaseType.Out)
                .SetTrans(Tween.TransitionType.Expo);
            NHoverTipSet.Remove(holder);
        }));
        holder.Connect(Control.SignalName.GuiInput, Callable.From<InputEvent>(input =>
        {
            if (input is not InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left })
                return;

            holder.AcceptEvent();
            OpenInspect(relic);
        }));
        holder.Connect(Node.SignalName.TreeExiting, Callable.From(() => NHoverTipSet.Remove(holder)));

        return holder;
    }

    private static void OpenInspect(SoulEquipmentRelic relic)
    {
        if (_player == null)
            return;

        var collected = _player.Relics.OfType<SoulEquipmentRelic>().Cast<RelicModel>().ToList();
        if (collected.Count == 0)
            return;

        NGame.Instance?.GetInspectRelicScreen().Open(collected, relic);
    }
}
