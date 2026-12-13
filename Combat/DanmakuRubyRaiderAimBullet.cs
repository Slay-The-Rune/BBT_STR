using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Combat;

/// <summary>
/// 追踪手的准星，照 Seth <c>obj_purple_aim_attack</c>（<c>dc.type = 313</c>）。
/// 出现在框右缘外 75 像素、垂直正中。灵魂每逻辑帧记一个「当前位置 + 15 帧位移」的点，只留最近 5 个。
/// 漂 30 帧，5 帧缓出到这 5 点的平均，再蓄力 28 帧后爆炸。碰到灵魂准星不消失、不扣血。
/// d=0 给 3 层虚弱，d≥1 给 4 层脆弱。准星用 <c>spr_seth_aim</c> 四帧，冲击波用 <c>spr_explosive_shockwave</c>。
/// </summary>
internal static class DanmakuRubyRaiderAimBullet
{
    internal const string TypeId = "ruby_raider_aim";

    private const float LogicFps = 30f;

    private const float SpriteScale = 2f;

    /// <summary><c>spr_seth_aim</c> 45×45，原点 22。圆环画在离原点约 20 像素处。</summary>
    private const float RingRadiusSource = 20f;

    private const float SpawnPastRightDr = 75f;

    private const float SampleMarginDr = 10f;

    private const int SampleLeadFrames = 15;

    private const int SampleCount = 5;

    private const int DriftFrames = 30;

    private const int MoveFrames = 5;

    private const int ChargeFrames = 28;

    private const int RecoverFrames = 25;

    private const float IdleAlpha = 0.75f;

    private const string SpriteFolder = "images/danmaku/bullet/ruby-raider/seth";

    private static readonly Texture2D?[] AimFrames = new Texture2D?[4];

    private static readonly Texture2D?[] ShockFrames = new Texture2D?[6];

    internal static DanmakuBullet Create(Rect2 box, float pixelScale, int stacks, bool weak, float centerYOffset = 0f)
    {
        var scale = Mathf.Max(0.01f, pixelScale);
        var radius = RingRadiusSource * SpriteScale * scale;
        var size = new Vector2(radius * 2f, radius * 2f);
        var center = new Vector2(box.End.X + SpawnPastRightDr * scale, box.GetCenter().Y + centerYOffset);
        var bullet = new DanmakuBullet
        {
            TypeId = TypeId,
            Position = center - size * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = size,
            HitboxSize = size,
            TexturePath = "",
            GrazePoints = 1f,
            Indestructible = true,
            Damage = 0,
            AimRuntime = new DanmakuRubyRaiderAimRuntime
            {
                Box = box,
                PixelScale = scale,
                Radius = radius,
                Center = center,
                Stacks = Math.Max(1, stacks),
                Weak = weak,
                Phase = AimPhase.Drift,
                // 警报响的那一步已经开始移动，所以多留 1，前面正好漂满 30 步。
                Alarm = DriftFrames + 1,
                Time = (int)(Time.GetTicksMsec() / (1000f / LogicFps)),
            },
        };
        return bullet;
    }

    internal static void Tick(DanmakuBullet bullet, float delta, DanmakuSoul? soul)
    {
        var runtime = bullet.AimRuntime;
        if (runtime == null)
            return;

        runtime.Accum += Math.Max(0f, delta);
        var step = 1f / LogicFps;
        var guard = 0;
        while (runtime.Accum >= step && guard++ < 4)
        {
            runtime.Accum -= step;
            Step(bullet, runtime, soul);
        }

        Place(bullet, runtime);
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var size = data.VisualSize;
        var root = new Control
        {
            Name = "RubyAim",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = size,
            PivotOffset = size * 0.5f,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        var art = new Node2D
        {
            Name = "Art",
            Position = size * 0.5f,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        root.AddChild(art);
        art.AddChild(MakeSprite("Idle", AimFrame(0), IdleAlpha));
        art.AddChild(MakeSprite("ChargeA", AimFrame(1), IdleAlpha));
        art.AddChild(MakeSprite("ChargeB", AimFrame(1), IdleAlpha));
        for (var i = 1; i <= 9; i++)
        {
            var tick = MakeSprite($"Tick{i}", AimFrame(3), 1f);
            tick.Visible = false;
            art.AddChild(tick);
        }

        return root;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        var runtime = data.AimRuntime;
        if (runtime == null)
            return;

        node.Position = data.Position;
        node.Size = data.VisualSize;
        node.Modulate = Colors.White;
        if (node.GetNodeOrNull<Node2D>("Art") is not { } art)
            return;

        var charging = runtime.Phase == AimPhase.Charge;
        var px = runtime.PixelScale;
        // global.time * 0.5 对 2 取余再加 1，取整后两帧纯红、两帧红加黄。
        var chargeFrame = (runtime.Time / 2) % 2 == 0 ? 1 : 2;
        if (art.GetNodeOrNull<Sprite2D>("Idle") is { } idle)
        {
            idle.Visible = !charging;
            idle.Scale = Vector2.One * (SpriteScale * px);
        }

        if (art.GetNodeOrNull<Sprite2D>("ChargeA") is { } chargeA)
        {
            chargeA.Visible = charging;
            chargeA.Texture = AimFrame(chargeFrame);
            chargeA.Scale = Vector2.One * (runtime.ScaleA * px);
        }

        if (art.GetNodeOrNull<Sprite2D>("ChargeB") is { } chargeB)
        {
            chargeB.Visible = charging;
            chargeB.Texture = AimFrame(chargeFrame);
            chargeB.Scale = Vector2.One * (runtime.ScaleB * px);
        }

        var tickCount = Mathf.FloorToInt(runtime.Countdown * 0.33f);
        var tickScale = Vector2.One * (SpriteScale * px);
        for (var i = 1; i <= 9; i++)
        {
            if (art.GetNodeOrNull<Sprite2D>($"Tick{i}") is not { } tick)
                continue;

            tick.Visible = charging && i <= tickCount;
            tick.Scale = tickScale;
            tick.Rotation = Mathf.DegToRad(-i * 45f);
        }

        SyncShockwave(node, data, runtime);
    }

    /// <summary>爆炸那一帧叠上的白圈，停在炸点，6 个逻辑帧后删掉。准星自己继续漂。</summary>
    private static void SyncShockwave(Control node, DanmakuBullet data, DanmakuRubyRaiderAimRuntime runtime)
    {
        var shock = node.GetNodeOrNull<Sprite2D>("Shock");
        var live = runtime.ShockFrame is >= 0 and <= 5;
        if (!live)
        {
            if (shock != null)
                shock.Visible = false;
            return;
        }

        var tex = ShockFrameTex(runtime.ShockFrame) ?? DanmakuOrangeSoulAssets.ExplosiveShockwave(runtime.ShockFrame);
        if (tex == null)
            return;

        shock ??= new Sprite2D
        {
            Name = "Shock",
            Centered = true,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        if (shock.GetParent() == null)
            node.AddChild(shock);

        shock.Visible = true;
        shock.Texture = tex;
        shock.Position = runtime.ShockCenter - data.Position;
        shock.Scale = Vector2.One * (runtime.PixelScale * SpriteScale);
        shock.Modulate = Colors.White;
    }

    private static void Step(DanmakuBullet bullet, DanmakuRubyRaiderAimRuntime runtime, DanmakuSoul? soul)
    {
        if (runtime.ShockFrame >= 0)
        {
            runtime.ShockFrame++;
            if (runtime.ShockFrame > 5)
                runtime.ShockFrame = -1;
        }

        if (runtime.Alarm > 0)
        {
            runtime.Alarm--;
            if (runtime.Alarm == 0)
                FireAlarm(runtime);
        }

        runtime.Time++;
        Remember(runtime, soul);
        if (runtime.Phase == AimPhase.Charge)
        {
            runtime.Countdown++;
            runtime.ScaleA = Mathf.Lerp(1.8f, SpriteScale, runtime.Countdown / (float)ChargeFrames);
            runtime.ScaleB = Mathf.Lerp(2.2f, SpriteScale, runtime.Countdown / (float)ChargeFrames);
            if (runtime.Time == runtime.BeepAt3)
                PlayFall();
            if (runtime.Time == runtime.BeepAt6)
                PlayFall();
            if (runtime.Countdown == ChargeFrames)
                Explode(bullet, runtime, soul);
        }

        if (runtime.Phase is not (AimPhase.Charge or AimPhase.Move))
        {
            runtime.Center += new Vector2(
                Mathf.Sin(runtime.Time * 0.2f),
                Mathf.Cos(runtime.Time * 0.15f)) * runtime.PixelScale;
            return;
        }

        if (runtime.Phase != AimPhase.Move)
            return;

        runtime.MoveFrame++;
        var u = Mathf.Clamp(runtime.MoveFrame / (float)MoveFrames, 0f, 1f);
        var eased = 1f - (1f - u) * (1f - u);
        runtime.Center = runtime.MoveFrom.Lerp(runtime.MoveTo, eased);
    }

    private static void FireAlarm(DanmakuRubyRaiderAimRuntime runtime)
    {
        if (runtime.Phase == AimPhase.Drift)
        {
            runtime.Phase = AimPhase.Move;
            runtime.MoveFrom = runtime.Center;
            runtime.MoveTo = Mean(runtime);
            runtime.MoveFrame = 0;
            runtime.Alarm = MoveFrames;
            return;
        }

        runtime.Phase = AimPhase.Charge;
        runtime.Countdown = 0;
        runtime.ScaleA = 1.8f;
        runtime.ScaleB = 2.2f;
        // 下面才给 Time +1。+4 / +7 让后两声落在进入蓄力之后的第 3、第 6 步。
        runtime.BeepAt3 = runtime.Time + 4;
        runtime.BeepAt6 = runtime.Time + 7;
        PlayFall();
    }

    private static void Explode(DanmakuBullet bullet, DanmakuRubyRaiderAimRuntime runtime, DanmakuSoul? soul)
    {
        runtime.Countdown = 0;
        runtime.Phase = AimPhase.Drift;
        runtime.Alarm = RecoverFrames;
        DanmakuOrangeSoulSounds.PlayCue("snd_bomb", 1f, 1f);
        runtime.ShockFrame = 0;
        runtime.ShockCenter = runtime.Center;
        if (soul != null && CircleHits(runtime.Center, runtime.Radius, soul.GetHitbox()))
            ApplyDebuff(bullet, runtime, soul);
    }

    private static void ApplyDebuff(DanmakuBullet bullet, DanmakuRubyRaiderAimRuntime runtime, DanmakuSoul soul)
    {
        if (soul.BoundPlayerNetId is not ulong netId)
            return;

        var combat = MegaCrit.Sts2.Core.Combat.CombatManager.Instance?.DebugOnlyGetState();
        var creature = combat?.Players.FirstOrDefault(player => player.NetId == netId)?.Creature;
        if (creature == null || creature.IsDead || DanmakuInvulnerability.IsInvulnerable(creature))
            return;

        var source = bullet.DamageSource?.Creature;
        if (source == null)
            return;

        var amount = (decimal)runtime.Stacks;
        TaskHelper.RunSafely(runtime.Weak
            ? PowerCmd.Apply<WeakPower>(new ThrowingPlayerChoiceContext(), creature, amount, source, null)
            : PowerCmd.Apply<FrailPower>(new ThrowingPlayerChoiceContext(), creature, amount, source, null));
    }

    private static void Remember(DanmakuRubyRaiderAimRuntime runtime, DanmakuSoul? soul)
    {
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return;

        var center = soul.GetHitbox().GetCenter();
        var step = runtime.HasSample ? center - runtime.LastSoul : Vector2.Zero;
        runtime.LastSoul = center;
        runtime.HasSample = true;
        var margin = SampleMarginDr * runtime.PixelScale;
        var box = runtime.Box;
        var predicted = new Vector2(
            Mathf.Clamp(center.X + step.X * SampleLeadFrames, box.Position.X + margin, box.End.X - margin),
            Mathf.Clamp(center.Y + step.Y * SampleLeadFrames, box.Position.Y + margin, box.End.Y - margin));
        runtime.Samples.Add(predicted);
        while (runtime.Samples.Count > SampleCount)
            runtime.Samples.RemoveAt(0);
    }

    private static Vector2 Mean(DanmakuRubyRaiderAimRuntime runtime)
    {
        if (runtime.Samples.Count == 0)
            return runtime.Center;

        var sum = Vector2.Zero;
        for (var i = 0; i < runtime.Samples.Count; i++)
            sum += runtime.Samples[i];

        return sum / runtime.Samples.Count;
    }

    private static void Place(DanmakuBullet bullet, DanmakuRubyRaiderAimRuntime runtime)
    {
        var size = new Vector2(runtime.Radius * 2f, runtime.Radius * 2f);
        bullet.VisualSize = size;
        bullet.HitboxSize = size;
        bullet.Position = runtime.Center - size * 0.5f;
    }

    private static void PlayFall() => DanmakuOrangeSoulSounds.PlayCue("snd_bomb", 0.45f, 1.45f);

    private static bool CircleHits(Vector2 center, float radius, Rect2 rect)
    {
        var closest = new Vector2(
            Mathf.Clamp(center.X, rect.Position.X, rect.End.X),
            Mathf.Clamp(center.Y, rect.Position.Y, rect.End.Y));
        return center.DistanceSquaredTo(closest) <= radius * radius;
    }

    private static Sprite2D MakeSprite(string name, Texture2D? texture, float alpha) =>
        new()
        {
            Name = name,
            Centered = true,
            Texture = texture,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Modulate = Colors.White with { A = alpha },
        };

    internal static Texture2D? AimFrame(int frame) => Frame(AimFrames, "spr_seth_aim", frame);

    private static Texture2D? ShockFrameTex(int frame) => Frame(ShockFrames, "spr_explosive_shockwave", frame);

    /// <summary>只读 pck 里的 <c>res://BBT_STR/images/danmaku/bullet/ruby-raider/seth/</c>。</summary>
    private static Texture2D? Frame(Texture2D?[] cache, string name, int frame)
    {
        if (frame < 0 || frame >= cache.Length)
            return null;

        if (cache[frame] != null && GodotObject.IsInstanceValid(cache[frame]))
            return cache[frame];

        var res = $"res://BBT_STR/{SpriteFolder}/{name}_{frame}.png";
        if (!ResourceLoader.Exists(res))
            return null;

        cache[frame] = GD.Load<Texture2D>(res);
        return cache[frame];
    }
}

internal enum AimPhase
{
    Drift,
    Move,
    Charge,
}

internal sealed class DanmakuRubyRaiderAimRuntime
{
    internal Rect2 Box;

    internal float PixelScale;

    internal float Radius;

    internal Vector2 Center;

    internal int Stacks;

    /// <summary>真是虚弱，假是脆弱。</summary>
    internal bool Weak;

    internal AimPhase Phase;

    internal int Alarm;

    internal int Time;

    internal int Countdown;

    internal float ScaleA = 2f;

    internal float ScaleB = 2f;

    internal int MoveFrame;

    internal Vector2 MoveFrom;

    internal Vector2 MoveTo;

    internal int BeepAt3 = -1;

    internal int BeepAt6 = -1;

    internal float Accum;

    internal bool HasSample;

    internal Vector2 LastSoul;

    internal int ShockFrame = -1;

    internal Vector2 ShockCenter;

    internal List<Vector2> Samples { get; } = [];
}
