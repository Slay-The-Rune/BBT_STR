using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.Fonts;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using STS2RitsuLib.Audio;

namespace BBT_STR.Act4;

internal sealed class VisionStage
{
    private ColorRect? _curtain;

    internal void Enter(Creature architect, Creature phantom, int index)
    {
        if (NCombatRoom.Instance is not { } room || architect.GetCreatureNode() is not { } boss
            || phantom.GetCreatureNode() is not { } echo)
            return;

        echo.GlobalPosition = boss.GlobalPosition;
        var vision = VisionSequence.All[index];
        boss.SetIsInteractable(false, true);
        boss.Hide();
        room.Background.Hide();
        _curtain = new ColorRect
        {
            Name = "TwistedPlague", Color = new Color("100e1a"),
            Position = new Vector2(-1600, -900), Size = new Vector2(3200, 1800),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        room.GetNode<Control>("%BgContainer").AddChild(_curtain);
        _curtain.AddChild(new TextureRect
        {
            Texture = GD.Load<Texture2D>($"res://BBT_STR/images/monsters/{vision.Key}_bg.png"),
            SelfModulate = new Color(1f, 1f, 1f, 0.34f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Size = new Vector2(2400, 1160), Position = new Vector2(400, 320),
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
        AddChapter(phantom.Name, index);
        GameFmod.Studio.StopMusic();
        TalkCmd.Play(MonsterModel.L10NMonsterLookup(phantom.Monster!.Id.Entry + "." + vision.Key + ".talk"),
            phantom, VfxColor.Purple, VfxDuration.VeryLong);
    }

    private void AddChapter(string name, int index)
    {
        var title = new Label
        {
            Text = name, HorizontalAlignment = HorizontalAlignment.Center,
            Position = new Vector2(1177, 498), Size = new Vector2(800, 64),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        if (FontManager.GetSubstituteFont(LocManager.Instance.Language, FontType.Bold) is { } font)
            title.AddThemeFontOverride("font", font);
        title.AddThemeFontSizeOverride("font_size", 33);
        title.AddThemeColorOverride("font_color", new Color("f4e2c9"));
        title.AddThemeColorOverride("font_outline_color", new Color("180f21"));
        title.AddThemeConstantOverride("outline_size", 6);
        _curtain!.AddChild(title);
        for (int i = 0; i < VisionSequence.All.Length; i++)
        {
            var x = 1577 + (i - (VisionSequence.All.Length - 1) / 2f) * 33;
            float radius = i == index ? 8 : 5;
            _curtain.AddChild(new Polygon2D
            {
                Position = new Vector2(x, 566),
                Polygon = [new(0, -radius), new(radius, 0), new(0, radius), new(-radius, 0)],
                Color = new Color(i == index ? "ffc763" : i < index ? "69445c" : "eee2d7")
            });
        }
    }

    internal void Exit(Creature architect)
    {
        if (_curtain == null || !GodotObject.IsInstanceValid(_curtain))
            return;
        _curtain.QueueFree();
        _curtain = null;
        if (NCombatRoom.Instance is not { } room || room.GetCreatureNode(architect) is not { } boss)
            return;
        room.Background.Show();
        boss.Show();
        boss.SetIsInteractable(true, true);
        NRunMusicController.Instance?.StopCustomMusic();
        NRunMusicController.Instance?.UpdateTrack();
    }
}
