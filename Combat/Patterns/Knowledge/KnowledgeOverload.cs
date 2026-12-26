using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private enum Vision { Entry, Pull, Cloud, Void, Seal, Stop, Ash, Exit }
    private Vision _vision;
    private Node2D? _sky, _strikes;
    private ColorRect? _lens;
    private KnowledgeIaido? _lesson;
    private float _night, _ash, _world;
    private const float Inhale = 1.62f, CloudSeconds = 2.69f, SealAt = KnowledgeVespers.End;
    private float _formation;
    private Vector2 _grip, _memoryHeart;
    private readonly Vector2[] _wrists = new Vector2[6];
    private readonly Vector2[] _palms = new Vector2[6];
    private readonly float[] _angles = new float[6], _scales = new float[6], _fades = new float[6];

    private async Task EnterBrain()
    {
        Words();
        LoadEchoes();
        LoadMandala();
        PrepareWords();
        _ = DanmakuCyanSoulAssets.HeartForCharges(1);
        DanmakuTimeStopFx.Prepare();
        _brain = _rig?.Brain ?? Screen * new Vector2(.75f, .64f);
        _memoryHeart = Mid;
        _vision = Vision.Entry;
        _sky = new Node2D { Name = "Afterimages", ZAsRelative = false, ZIndex = 1, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        _room.AddChild(_sky);
        _shadowHand = _rig?.EchoHand(_sky, 3);
        _pinch = _rig?.EchoHand(_sky, 6);
        _sky.Draw += Dream;
        _arena.Node.ZIndex = 5;
        _ink.ZIndex = 47;
        SetCenter(Screen / 2);
        // Only unfold here. Every transformation of the world runs with live controls.
        await Act(.36f, () =>
        {
            var u = Ease(_t);
            _arena.Node.Scale = Vector2.One * Mathf.Max(.001f, u);
            _arena.Node.Modulate = A(Colors.White, Sat(u * 3));
        });
        if (Live) _arena.ResetFrameVisualState();
    }

    private async Task Overload()
    {
        // Reserve in combat order while both peers still agree on the roster,
        // before any squeezes can change a player's life state.
        var readers = new KnowledgeExchange(_enemy);
        var pull = new ShaderMaterial { Shader = new Shader { Code = KnowledgeFire.Pull } };
        pull.SetShaderParameter("eye", _brain / Screen);
        pull.SetShaderParameter("ratio", Screen.X / Screen.Y);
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
        _sky!.ZIndex = 26;
        _arena.Node.ZIndex = 48;
        _vision = Vision.Pull;
        Fx("arise", .49f, .57f);
        Fx("rumble", .22f, .82f);
        StartPrelude();
        bool folding = false;
        try
        {
            // One clock: never throw away the fraction of a frame that crossed
            // the old background cuts. The beams remember a position on this clock.
            await Act(SealAt, () =>
            {
                _world = Mathf.Min(_elapsed, SealAt);
                _memoryHeart = P;
                if (_world < Inhale)
                {
                    float t = _world / Inhale;
                    _rig?.Still(1 - Ease((t - .68f) / .32f));
                    pull.SetShaderParameter("time", t);
                }
                else if (_vision == Vision.Pull)
                {
                    _rig?.RestoreMotion();
                    _lens.Hide();
                    _vision = Vision.Cloud;
                    Fx("paper_rise", .255f, 1.08f);
                }
                if (!folding && _world >= 3.26f)
                {
                    folding = true;
                    Fx("snd_smallswing", .24f, .58f);
                }
                _night = Mathf.Max(0, _world - Inhale - CloudSeconds);
                if (_night > 0) _vision = Vision.Void;
                _formation = Ease((_world - 6.46f) / 1.28f);
                if (_formation > 0) PoseHands(-2);
                SoundEchoes();
                Prelude();
            });
        }
        finally { EndPrelude(); }
        if (!Live) return;
        await Presses();
        if (!Live) return;
        _vision = Vision.Stop;
        _lesson = new KnowledgeIaido(readers, _arena, P);
        Waiting = true;
        try
        {
            var settled = await SettlePressure(_lesson);
            if (!settled || !Live || !DanmakuTimeStopController.BeginLesson(_arena, _lesson)) return;
            while (Live && DanmakuTimeStopController.IsActive) await Step();
        }
        finally { Waiting = false; }
        if (!Live || !_lesson.Completed) return;
        await Burn();
    }

    private static readonly int[] DeathOrder = [0, 4, 1, 5, 2, 3];
    private int _shattered;
    private bool _cinched;
    private void SoundEchoes()
    {
        if (!_cinched && _world >= Deaths[2] - .20f)
        {
            Fx("scratch", .135f, .80f);
            _cinched = true;
        }
        var sequence = DeathOrder;
        while (_shattered < sequence.Length && _world >= Deaths[sequence[_shattered]])
        {
            float level = _shattered == 0 ? .31f : .22f + _shattered * .033f;
            Fx(sequence[_shattered] == 3 ? "soulapart" : "soulbreak", level, 1.29f - _shattered * .096f);
            _shattered++;
        }
    }

    private async Task Burn()
    {
        _vision = Vision.Ash;
        _palmCopy?.Hide();
        var cinders = new ShaderMaterial { Shader = new Shader { Code = KnowledgeFire.Burn } };
        cinders.SetShaderParameter("center", _grip / Screen);
        cinders.SetShaderParameter("size", Screen);
        _lens!.Material = cinders;
        _lens.ZIndex = 66;
        _lens.Show();
        _strikes = new Node2D { Name = "Cinders", ZAsRelative = false, ZIndex = 74 };
        _arena.Interior.AddChild(_strikes);
        _strikes.Draw += Cinders;
        SfxCmd.Play("event:/sfx/enemy/enemy_attacks/knowledge_demon/knowledge_demon_flame", .43f);
        if (NFireBurningVfx.Create(_grip - Corner + Down * 107, .95f, true) is { } fire)
            _strikes.AddChild(fire);
        await Act(1.45f, () =>
        {
            _ash = _t;
            _lesson!.Tail(_dt);
            cinders.SetShaderParameter("burn", Ease(_t * 1.38f));
            _fades[0] = 1 - Ease((_t - .55f) * 7);
            _rig?.Hands(_wrists, _angles, _scales, _fades, 1, _curl);
            _strikes.QueueRedraw();
        });
        if (!Live) return;
        _lens.Hide();
        _vision = Vision.Exit;
        _rig?.Dispose();
        _rig = null;
        _enemy.IsBurnt = true;
        _room.GetCreatureNode(_enemy.Creature)?.SpineAnimation.GetAnimationState()?.SetAnimation("burnt_loop", loop: true);
        await Act(.63f, () =>
        {
            _lesson!.Tail(_dt);
            _sky!.Modulate = A(Colors.White, 1 - Ease(_t));
            _strikes.Modulate = _sky.Modulate;
        });
    }

    private void Cinders()
    {
        var canvas = _strikes!;
        var at = _grip - Corner;
        var ignition = 1 - Ease((_ash - .09f) / .28f);
        Light(canvas, at + Down * 82, 149, A(new Color("ff6723"), ignition * .65f));
        Light(canvas, at + Down * 92, 96, A(Gold, ignition * .85f));
        for (int i = 0; i < 320; i++)
        {
            var h = Hash(i, 36);
            var u = Sat((_ash - .10f - .34f * h - .08f * Hash(i, 8)) * 2.20f);
            if (u <= 0 || u >= 1) continue;
            var v = Hash(i, 16);
            var start = at + new Vector2((v - .5f) * 247, 126 - 315 * h);
            var dir = new Vector2((v - .5f) * 475, -140 - 242 * Hash(i, 53));
            var p = start + dir * (u * u) + Dir(4 * u + i) * u * 53;
            var r = (1 - u) * (.9f + 3 * Hash(i, 64));
            var tint = Ivory.Lerp(Gold, Sat(u * 6)).Lerp(new Color("ff481a"), Sat(u * 3))
                .Lerp(new Color("766363"), Sat(2 * u - .43f));
            Line(canvas, p, p + dir.Normalized() * r * 1.9f, A(tint, 1 - u * u), r);
            if (i % 11 == 0) Light(canvas, p, 8 * r, A(tint, 1 - u));
        }
    }
}
