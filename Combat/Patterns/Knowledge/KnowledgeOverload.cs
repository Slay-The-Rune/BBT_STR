using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private enum Vision { Pull, Cloud, Void, Seal, Stop, Ash }

    private Vision _vision;
    private Node2D? _sky, _strikes;
    private ColorRect? _lens;
    private KnowledgeIaido? _lesson;
    private float _galaxy, _night, _ash;
    private const float PalmDistance = 244;

    private async Task EnterBrain()
    {
        Words();
        LoadEchoes();
        _vision = Vision.Pull;
        _brain = _rig?.Brain ?? Screen * new Vector2(.75f, .64f);
        var pull = new ShaderMaterial { Shader = new Shader { Code = KnowledgeFire.Pull } };
        _lens = new ColorRect
        {
            Name = "Convergence",
            Size = Screen,
            Material = pull,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZAsRelative = false,
            ZIndex = 20
        };
        _room.AddChild(_lens);
        _sky = new Node2D { Name = "InteriorSky", ZAsRelative = false, ZIndex = 21, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        _room.AddChild(_sky);
        _sky.Draw += Dream;
        Fx("arise", .49f, .57f);
        Fx("rumble", .22f, .82f);
        await Act(1.66f, () =>
        {
            _brain = _rig?.Brain ?? _brain;
            pull.SetShaderParameter("eye", _brain / Screen);
            pull.SetShaderParameter("ratio", Screen.X / Screen.Y);
            pull.SetShaderParameter("time", _t);
        });
        if (!Live) return;
        _lens.Hide();
        _vision = Vision.Cloud;
        Fx("paper_rise", .42f, .62f);
        var collapse = false;
        await Act(2.63f, () =>
        {
            _galaxy = Ease((_t - .23f) / .42f);
            if (!collapse && _t > .68f)
            {
                collapse = true;
                Fx("snd_smallswing", .24f, .58f);
            }
        });
        if (!Live) return;
        _vision = Vision.Void;
        _sky.ZIndex = 1;
        _arena.Node.ZIndex = 5;
        SetCenter(Screen / 2);
        await Act(.68f, () =>
        {
            var u = Ease((_t - .38f) / .62f);
            _arena.Node.Scale = Vector2.One * Mathf.Max(.001f, u);
            _arena.Node.Modulate = new Color(1, 1, 1, Sat(u * 3));
        });
        if (Live) _arena.ResetFrameVisualState();
    }

    private async Task Overload()
    {
        var broken = 0;
        await Act(4.28f, () =>
        {
            _night = _elapsed;
            if (broken < 3 && _elapsed >= 1.04f + broken * 1.23f)
            {
                Fx(broken == 2 ? "soulapart" : "soulbreak", .30f + broken * .09f, 1.2f - broken * .18f);
                broken++;
            }
        });
        if (!Live) return;
        _vision = Vision.Seal;
        Fx("snd_heavyswing", .48f, .6f);
        await Act(1.13f, () =>
        {
            _night = 4.28f + _elapsed;
            var distance = Mathf.Lerp(Screen.X * .49f, PalmDistance, Ease(_t * .975f + .025f));
            _rig?.Enclose(Center, distance, Ease(_t * 4));
        });
        if (!Live) return;
        _vision = Vision.Stop;
        _lesson = new KnowledgeIaido(_enemy, _arena, P, Mid - Right * PalmDistance, Mid + Right * PalmDistance);
        Waiting = true;
        try
        {
            if (!DanmakuTimeStopController.BeginLesson(_arena, _lesson)) return;
            while (Live && DanmakuTimeStopController.IsActive) await Step();
        }
        finally { Waiting = false; }
        if (!Live || !_lesson.Completed) return;

        _vision = Vision.Ash;
        var cinders = new ShaderMaterial { Shader = new Shader { Code = KnowledgeFire.Burn } };
        cinders.SetShaderParameter("center", Center / Screen);
        cinders.SetShaderParameter("size", Screen);
        _lens!.Material = cinders;
        _lens.ZIndex = 66;
        _lens.Show();
        _strikes = new Node2D { Name = "Cinders", ZAsRelative = false, ZIndex = 74 };
        _arena.Interior.AddChild(_strikes);
        _strikes.Draw += Cinders;
        SfxCmd.Play("event:/sfx/enemy/enemy_attacks/knowledge_demon/knowledge_demon_flame");
        Fx("cyan_thaw", .51f, .93f);
        foreach (var side in new[] { -1, 1 })
        {
            var seat = Mid + new Vector2(side * PalmDistance, 166);
            if (NFireBurningVfx.Create(seat, .76f, side > 0) is { } fire)
                _strikes.AddChild(fire);
        }
        await Act(1.49f, () =>
        {
            _ash = _t;
            // As the lower flames consume the wrists, expose the original
            // rim ahead of the eroding silhouette. Never paint a fake border.
            if (_ash >= .20f) _arena.Node.ZIndex = 67;
            _night = 5.41f + _elapsed;
            var w = Ease(_t * 1.43f);
            cinders.SetShaderParameter("burn", w);
            _rig?.Enclose(Center, PalmDistance, 1 - Ease((_t - .58f) * 8));
            _strikes.QueueRedraw();
        });
        if (!Live) return;
        _lens.Hide();
        _arena.Node.ZIndex = 5;
        _rig?.Dispose();
        _rig = null;
        _enemy.IsBurnt = true;
        NRunMusicController.Instance?.UpdateMusicParameter("knowledge_demon_progress", 1f);
        _room.GetCreatureNode(_enemy.Creature)?.SpineAnimation.GetAnimationState()?.SetAnimation("burnt_loop", loop: true);
        await Act(.58f, () =>
        {
            _sky!.Modulate = new Color(1, 1, 1, 1 - Ease(_t));
            _strikes.Modulate = _sky.Modulate;
        });
    }

    private void Cinders()
    {
        var canvas = _strikes!;
        var ignition = 1 - Ease((_ash - .09f) / .28f);
        foreach (var side in new[] { -1, 1 })
        {
            var at = Mid + new Vector2(side * PalmDistance, 142);
            Light(canvas, at, 151, A(new Color("ff6723"), ignition * .65f));
            Light(canvas, at, 85, A(Gold, ignition * .85f));
        }
        for (int i = 0; i < 490; i++)
        {
            var side = i % 2 == 0 ? 1 : -1;
            var h = Hash(i, 36);
            var u = Sat((_ash - .12f - .37f * h - .075f * Hash(i, 8)) * 2.20f);
            if (u <= 0 || u >= 1) continue;
            var v = Hash(i, 16);
            var start = Mid + new Vector2(side * (PalmDistance + (v - .5f) * 132), 138 - 276 * h);
            var dir = new Vector2(side * (95 + 181 * v), -100 - 234 * Hash(i, 53));
            var p = start + dir * (u * u) + Dir(4 * u + i) * u * 53;
            var radius = (1 - u) * (.9f + 3 * Hash(i, 64));
            var tint = Ivory.Lerp(Gold, Sat(u * 6)).Lerp(new Color("ff481a"), Sat(u * 3))
                .Lerp(new Color("766363"), Sat(2 * u - .43f));
            Line(canvas, p, p + dir.Normalized() * radius * 1.9f, A(tint, 1 - u * u), radius);
            if (i % 11 == 0) Light(canvas, p, 8 * radius, A(tint, 1 - u));
        }
    }
}
