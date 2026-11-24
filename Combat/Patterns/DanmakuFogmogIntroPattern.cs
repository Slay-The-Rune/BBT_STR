using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat.Patterns;

/// <summary>27,0：红魂自由移动，眼睛抽回它留下的轨迹，绷紧的绿线折成玩家的盾。</summary>
internal static class DanmakuFogmogIntroPattern
{
    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null) return;
        var participants = arena.Souls.Where(s => s.ParticipatesInDanmaku && GodotObject.IsInstanceValid(s.Node))
            .ToArray();
        if (participants.Length == 0) return;

        var bounds = arena.BulletCoordinateBounds;
        var eyeModel = enemy.CombatState.Enemies.FirstOrDefault(c => c.IsAlive && c.Monster is EyeWithTeeth)?.Monster;
        using var eye = eyeModel == null ? null : DanmakuFogmogActor.Capture(eyeModel);
        var traces = new List<Tether>();
        var watching = participants.FirstOrDefault(s => s.IsBoundToLocalPlayer()) ?? participants[0];
        bool Alive() => enemy.Creature.IsAlive && DanmakuArenaHost.Arena == arena
            && GodotObject.IsInstanceValid(arena.Node) && arena.Node.IsInsideTree()
            && participants.All(s => GodotObject.IsInstanceValid(s.Node));
        Vector2 Lookout(float recoil = 0f) => new(
            Mathf.Lerp(bounds.GetCenter().X, watching.GetHitbox().GetCenter().X, 0.35f), -52f - recoil);

        async Task<bool> Animate(float duration, Action<float> frame)
        {
            if (!Alive()) return false;
            frame(0f);
            var elapsed = 0f;
            while (elapsed < duration)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!Alive()) return false;
                frame(Mathf.Min(1f, elapsed / duration));
            }
            return true;
        }

        try
        {
            DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Red);
            foreach (var s in participants) s.StampActiveSoulColor();
            eye?.SetSize(112f, 1f);
            if (!await Animate(0.35f, t => eye?.Place(Lookout(8f * (1f - t))))) return;

            foreach (var s in participants)
                traces.Add(new Tether(s, arena.Interior));
            DanmakuCombatSounds.PlayFogmogHeartbeat();
            if (!await Animate(0.76f, t =>
            {
                eye?.Place(Lookout());
                eye?.Flash(Mathf.Max(0f, 1f - t * 3f), Colors.LimeGreen);
                foreach (var trace in traces) trace.RecordMotion(t);
            })) return;

            foreach (var trace in traces) trace.Seize(bounds);
            if (!await Animate(0.18f, t =>
            {
                foreach (var trace in traces) trace.Tighten(t);
                eye?.Place(Lookout(4f * t));
            })) return;

            DanmakuTutorialSounds.PlaySwing();
            if (!await Animate(0.28f, t =>
            {
                foreach (var trace in traces) trace.Rewind(t);
                eye?.Place(Lookout(4f + 12f * Mathf.Sin(Mathf.Pi * t)));
            })) return;

            DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Green);
            foreach (var s in participants) s.StampActiveSoulColor();
            DanmakuGreenSoulTurn.OnDanmakuPhaseEntering();
            DanmakuSoulVisibility.ApplyToArena(arena);
            DanmakuGreenSoulGameplay.OnPhaseEntered();
            var active = DanmakuGreenSoulTurn.FindActiveSoul();
            var tether = traces.FirstOrDefault(trace => trace.Soul == active);
            if (tether == null) return;
            foreach (var trace in traces) trace.Merged(trace == tether);
            if (!await Animate(0.26f, t =>
            {
                var opacity = tether.Fold(t);
                DanmakuGreenSoulGameplay.PresentIntroShield(tether.Soul, tether.FacingDegrees, opacity);
            })) return;

            DanmakuCombatSounds.PlayInkletCueHit();
            tether.Soul.AllowScriptedShieldInput = true;
            // 位置仍锁在自己的绿影上。正式绿魂的逐帧输入现在直接控制同一面盾。
            await Animate(1f, _ => { });
        }
        finally
        {
            foreach (var trace in traces) trace.Dispose();
        }
    }

    private sealed class Tether : IDisposable
    {
        internal DanmakuSoul Soul { get; }
        internal float FacingDegrees { get; private set; }
        private readonly Node2D _root = new() { Name = "FogmogTether" };
        private readonly Sprite2D _echo = new() { Texture = DanmakuGreenSoulAssets.Heart,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest, ZIndex = 1 };
        private readonly Line2D _line = new() { Width = 2f, DefaultColor = new Color("71eb83"),
            Antialiased = true, ZIndex = 3 };
        private readonly Curve2D _path = new() { BakeInterval = 1f };
        private readonly Vector2 _anchor;
        private readonly bool _scripted, _shieldInput, _remote;
        private Vector2 _furthest, _atSeizure, _nudge, _facing;
        private float _length;
        private bool _seized;

        internal Tether(DanmakuSoul soul, Control interior)
        {
            Soul = soul;
            _scripted = soul.ScriptedMotion;
            _shieldInput = soul.AllowScriptedShieldInput;
            _remote = soul.IsNetworkDisplayEnabled;
            _anchor = soul.GetHitbox().GetCenter();
            _atSeizure = _furthest = _anchor;
            _path.AddPoint(_anchor);
            interior.AddChild(_root);
            _root.AddChild(_line);
            _root.AddChild(_echo);
            _echo.Position = _anchor;
        }

        private Vector2 Center => Soul.GetHitbox().GetCenter();
        private void MoveTo(Vector2 point) => Soul.Node.Position += point - Center;

        private void Sample(Vector2 p)
        {
            if (p.DistanceSquaredTo(_path.GetPointPosition(_path.PointCount - 1)) > 0.01f)
                _path.AddPoint(p);
            if (p.DistanceSquaredTo(_anchor) > _furthest.DistanceSquaredTo(_anchor)) _furthest = p;
        }

        internal void RecordMotion(float t)
        {
            var p = Center;
            Sample(p);
            _root.Visible = Soul.Node.Visible;
            _echo.Modulate = Colors.White with { A = 0.65f * Mathf.Min(1f, t * 7f) };
            DrawTether(p, (1f - Mathf.Clamp(p.DistanceTo(_anchor) / 75f, 0, 1)) * 6f);
        }

        private void DrawTether(Vector2 end, float sag)
        {
            _line.Points = [_anchor, _anchor.Lerp(end, 0.5f) + Vector2.Down * sag, end];
        }

        internal void Seize(Rect2 bounds)
        {
            Soul.ScriptedMotion = true;
            Soul.AllowScriptedShieldInput = false;
            Soul.SetInputEnabled(false);
            Soul.SetNetworkDisplayEnabled(false);
            _seized = true;
            _atSeizure = Center;
            Sample(_atSeizure);
            if (_furthest.DistanceTo(_anchor) < 12f)
            {
                // 原地或被框沿卡住时，向有空间的一侧轻牵，不把心拉出框。
                var toward = bounds.GetCenter() - _atSeizure;
                if (toward.LengthSquared() < 1f) toward = new Vector2(0.65f, -1f);
                var safe = bounds.Grow(-Mathf.Max(Soul.GetPlayableClampBoundsInNode().Size.X,
                    Soul.GetPlayableClampBoundsInNode().Size.Y) * 0.5f);
                var target = (_atSeizure + toward.Normalized() * 32f).Clamp(safe.Position, safe.End);
                _nudge = target - _atSeizure;
            }
            // 盾朝有空间的一侧展开；初次读入方向键前保持这个朝向。
            var inward = bounds.GetCenter() - _anchor;
            var direction = inward.Length() > bounds.Size.Y * 0.28f ? inward : Vector2.Right;
            FacingDegrees = Mathf.PosMod(Mathf.Round(Mathf.RadToDeg(-direction.Angle()) / 45f) * 45f, 360f);
            _facing = Vector2.Right.Rotated(-Mathf.DegToRad(FacingDegrees));
        }

        internal void Tighten(float t)
        {
            var p = _atSeizure + _nudge * Mathf.SmoothStep(0f, 1f, t);
            MoveTo(p);
            Sample(p);
            DrawTether(p, 0f);
            _line.Width = 2f + t;
            if (t >= 1f) _length = _path.GetBakedLength();
        }

        internal void Rewind(float t)
        {
            var remaining = (1f - t) * (1f - t);
            var p = t >= 1f ? _anchor : _path.SampleBaked(_length * remaining);
            MoveTo(p);
            // 红魂回到原点时仍有一截线甩向外侧，随后直接折进盾沿。
            var lash = Mathf.Clamp((t - 0.46f) / 0.54f, 0f, 1f);
            _line.Points = [_anchor, _anchor.Lerp(p, 0.5f) + _facing * (24f * lash), p];
            _echo.Modulate = Colors.White with { A = Mathf.Lerp(0.65f, 1f, t) };
        }

        internal void Merged(bool active)
        {
            _echo.Visible = false;
            _root.Visible = active;
        }

        internal float Fold(float t)
        {
            var travel = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, t / 0.8f));
            var side = _facing.Orthogonal();
            var rim = _anchor + _facing * DanmakuGreenSoulGameplay.ShieldOuterRadius;
            var span = side * (31f * DanmakuGreenSoulGameplay.ShieldSpriteScale.Y);
            _line.Points = [_anchor.Lerp(rim - span, travel),
                (_anchor + _facing * 24f).Lerp(rim, travel), _anchor.Lerp(rim + span, travel)];
            var reveal = Mathf.Clamp((t - 0.55f) / 0.45f, 0f, 1f);
            _line.Modulate = Colors.White with { A = 1f - reveal };
            return reveal;
        }

        public void Dispose()
        {
            if (GodotObject.IsInstanceValid(_root)) _root.QueueFree();
            _path.Dispose();
            if (!_seized || !GodotObject.IsInstanceValid(Soul.Node)) return;
            Soul.ScriptedMotion = _scripted;
            Soul.AllowScriptedShieldInput = _shieldInput;
            Soul.SetInputEnabled(Soul.ParticipatesInDanmaku);
            Soul.SetNetworkDisplayEnabled(_remote && Soul.ParticipatesInDanmaku);
        }
    }
}
