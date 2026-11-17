using BBT_STR.Achievements;
using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

/// <summary>雾菇 id=28，d=0/1：共用乒乓回合，仅连挡提速与七连挡降速倍率不同。</summary>
internal static class DanmakuFogmogPongPattern
{
    private const int TotalBeats = 12;
    private const float PaddleRestX = 96f;
    private const float PaddleStroke = 38f;
    private const float PaddleHalfHeight = 64f;
    private const float CenterBand = 26f;
    private const float EdgeRise = 82f;
    private const float SteeringPerFlight = 228f;
    // 每个值是接球方在场地可用半高内的位置。发球算第一拍。
    private static readonly float[] Heights = [0f, 0f, -0.95f, 0.38f, 0.88f, -0.22f,
        -0.8f, 0.55f, -0.36f, 0.92f, 0.12f, -0.72f];
    private enum ReturnResult { Center, UpperEdge, LowerEdge, Hit, Invulnerable, FreeReturn }

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damage) =>
        RunAsync(enemy, damage, 1.15f, 0.7f);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damage) =>
        RunAsync(enemy, damage, 1.18f, 0.75f);

    private static async Task RunAsync(MonsterModel enemy, int damage, float speedUp, float slowDown)
    {
        var arena = DanmakuArenaHost.Arena;
        var soul = DanmakuGreenSoulTurn.FindActiveSoul();
        if (arena == null || soul?.BoundPlayerNetId is not ulong ownerId) return;
        var owner = enemy.CombatState.Players.Single(p => p.NetId == ownerId);
        using var real = DanmakuFogmogActor.Capture(enemy);
        if (real == null) return;
        var eyeModel = enemy.CombatState.Enemies.FirstOrDefault(c => c.IsAlive && c.Monster is EyeWithTeeth)?.Monster;
        using var eye = eyeModel == null ? null : DanmakuFogmogActor.Capture(eyeModel);
        DanmakuFogmogActor? copy = null;
        var originalSize = arena.OuterSize;
        var originalOffset = arena.LayoutOffset;
        var originalShape = DanmakuGreenSoulGameplay.GuideShape;
        var scripted = soul.ScriptedMotion;
        var shieldInput = soul.AllowScriptedShieldInput;
        var drivesBall = soul.IsBoundToLocalPlayer();
        var ballRestX = PaddleRestX + PaddleStroke + DanmakuGreenSoulGameplay.PongShieldReach + arena.CurrentFrameThickness * 0.5f;
        var choices = DanmakuBulletResolveAction.UsesActionQueue
            ? Enumerable.Range(0, TotalBeats).Select(_ => RunManager.Instance!.PlayerChoiceSynchronizer.ReserveChoiceId(owner)).ToArray()
            : null;
        var damageTasks = new List<Task>();
        var props = new Node2D { Name = "FogmogPong", ZIndex = 1 };
        arena.Interior.AddChild(props);
        bool Alive() => enemy.Creature.IsAlive && owner.Creature.IsAlive && DanmakuArenaHost.Arena == arena
            && GodotObject.IsInstanceValid(props) && props.IsInsideTree() && GodotObject.IsInstanceValid(soul.Node);
        void PlaceSoul(Vector2 p)
        {
            if (drivesBall)
                soul.SetGlobalHitboxCenter(arena.Interior.GetGlobalTransform() * p);
        }
        async Task Animate(float seconds, Action<float> draw)
        {
            if (!Alive()) return;
            draw(0f);
            var elapsed = 0f;
            while (elapsed < seconds && Alive())
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!Alive()) return;
                draw(Mathf.Min(1f, elapsed / seconds));
            }
        }
        Line2D Line(Vector2 a, Vector2 b, float width, Color color)
        {
            var line = new Line2D { Points = [a, b], Width = width, DefaultColor = color };
            props.AddChild(line);
            return line;
        }
        try
        {
            soul.ScriptedMotion = true;
            soul.AllowScriptedShieldInput = true;
            DanmakuGreenSoulGameplay.SetGuideShape(DanmakuGreenSoulGuideShape.Pong);
            var court = new Vector2(Mathf.Max(originalSize.X, 860f), Mathf.Max(originalSize.Y, 380f));
            await Animate(0.38f, t =>
            {
                var progress = Mathf.SmoothStep(0f, 1f, t);
                arena.SetOuterSize(originalSize.Lerp(court, progress));
                var mid = arena.BulletCoordinateBounds.GetCenter();
                PlaceSoul(mid.Lerp(new Vector2(ballRestX, mid.Y), progress));
            });
            if (!Alive()) return;
            var size = arena.BulletCoordinateBounds.Size;
            var middle = size * 0.5f;
            var width = arena.CurrentFrameThickness;
            var left = new Vector2(PaddleRestX, middle.Y);
            var right = new Vector2(size.X - PaddleRestX, middle.Y);
            real.SetSize(100f, 1f);
            real.Place(left - Vector2.Right * 56f);
            eye?.SetSize(84f, 1f);
            var dashes = new List<Line2D>();
            for (float y = 8f; y < size.Y; y += 32f)
            {
                var dash = Line(new(middle.X, y), new(middle.X, Mathf.Min(size.Y, y + 17f)), 4f, Colors.White);
                dash.Visible = false;
                dashes.Add(dash);
            }
            await Animate(0.65f, t =>
            {
                var y = size.Y * t;
                eye?.Place(new Vector2(middle.X, y));
                foreach (var dash in dashes) dash.Visible = dash.Points[0].Y <= y;
            });
            if (!Alive()) return;
            var rightBody = right + Vector2.Right * 56f;
            await Animate(0.28f, t => eye?.Place(new Vector2(middle.X, size.Y).Lerp(rightBody, t)));
            if (!Alive()) return;
            if (eyeModel?.Creature.IsAlive == true)
                copy = real.Clone() ?? throw new InvalidOperationException("无法复制雾菇击球假身。");
            copy?.Place(rightBody);
            await Animate(0.32f, t => copy?.SetSize(100f, 0.45f * t));
            eye?.Dispose();
            if (!Alive()) return;
            var leftPaddle = Line(new(0, -PaddleHalfHeight), new(0, PaddleHalfHeight), width, Colors.Lime);
            var rightPaddle = Line(new(0, -PaddleHalfHeight), new(0, PaddleHalfHeight), width, Colors.Lime);
            rightPaddle.Visible = copy != null;
            await Animate(0.42f, t =>
            {
                var drop = Vector2.Up * (middle.Y + 72f) * (1f - t * t);
                leftPaddle.Position = left + drop;
                rightPaddle.Position = right + drop;
            });

            void PlacePaddle(bool onLeft, float y, float stroke)
            {
                var paddle = onLeft ? leftPaddle : rightPaddle;
                var hitter = onLeft ? real : copy;
                var inward = onLeft ? Vector2.Right : Vector2.Left;
                var rest = onLeft ? left : right;
                paddle.Position = new Vector2(rest.X, y) + inward * stroke;
                hitter?.Place(paddle.Position - inward * 56f);
            }

            var rally = new Rally(speedUp, slowDown);
            var ballY = middle.Y;
            // 只有开球需要从静止挥拍。之后的挥拍都在来球的最后一段完成。
            await Animate(0.16f, t => PlacePaddle(true, middle.Y, PaddleStroke * t * t));
            for (var beat = 0; beat < TotalBeats && Alive(); beat++)
            {
                if (eyeModel?.Creature.IsAlive != true)
                {
                    copy?.Dispose();
                    copy = null;
                    rightPaddle.Visible = false;
                }
                var onLeft = beat % 2 == 0;
                var hitter = onLeft ? leftPaddle : rightPaddle;
                var receiver = onLeft ? rightPaddle : leftPaddle;
                var hitterY = hitter.Position.Y;
                var receiverStartY = receiver.Position.Y;
                var nextBeat = beat + 1;
                var receiverY = nextBeat < TotalBeats
                    ? middle.Y + Heights[nextBeat] * (middle.Y - PaddleHalfHeight - width / 2f)
                    : receiverStartY;
                var (result, perfect) = await ResolveReturnAsync(owner, onLeft, hitter.Visible, ballY - hitterY, choices?[beat]);
                var blocked = result is ReturnResult.Center or ReturnResult.UpperEdge or ReturnResult.LowerEdge;
                if (result != ReturnResult.FreeReturn)
                {
                    rally.Record(blocked);
                    if (blocked)
                        DanmakuGreenSoulGameplay.NotifyShieldBlock(0f, perfect);
                    else
                    {
                        StrAchievementTracker.NotifyBulletCollision(ownerId);
                        if (result == ReturnResult.Hit)
                            damageTasks.Add(DanmakuBulletHit.TryApplyHitAsync(owner.Creature, enemy, damage > 0 ? damage : 14,
                                trustNetworkApplyDamage: true));
                    }
                }

                var rise = result switch
                {
                    ReturnResult.UpperEdge => -EdgeRise,
                    ReturnResult.LowerEdge => EdgeRise,
                    _ => 0f,
                };
                var fromX = onLeft ? ballRestX : size.X - ballRestX;
                var toX = size.X - fromX;
                var previous = 0f;
                await Animate(0.8f / rally.Tempo, t =>
                {
                    PlacePaddle(onLeft, hitterY, PaddleStroke * Mathf.Max(0f, 1f - t * 4f));
                    var y = Mathf.Lerp(receiverStartY, receiverY, Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, t * 2f)));
                    var swing = nextBeat < TotalBeats ? Mathf.Clamp((t - 0.80f) / 0.20f, 0f, 1f) : 0f;
                    PlacePaddle(!onLeft, y, PaddleStroke * swing * swing);
                    if (drivesBall && nextBeat >= 2)
                    {
                        var steering = DanmakuInput.ReadMoveDirection().Y;
                        ballY = Mathf.Clamp(ballY + (rise + steering * SteeringPerFlight) * (t - previous),
                            32f, size.Y - 32f);
                    }
                    previous = t;
                    PlaceSoul(new Vector2(Mathf.Lerp(fromX, toX, t), ballY));
                });
            }
        }
        finally
        {
            copy?.Dispose();
            if (GodotObject.IsInstanceValid(props)) props.QueueFree();
            DanmakuGreenSoulGameplay.SetGuideShape(originalShape);
            soul.AllowScriptedShieldInput = shieldInput;
            soul.ScriptedMotion = scripted;
            if (GodotObject.IsInstanceValid(arena.Node))
            {
                arena.SetOuterSize(originalSize);
                arena.ApplyLayoutOffset(originalOffset);
                soul.SnapToPlayableCenter();
            }
            await Task.WhenAll(damageTasks);
        }
    }

    internal sealed class Rally(float speedUp, float slowDown)
    {
        internal float Tempo { get; private set; } = 1f;
        private int _streak;

        internal void Record(bool blocked)
        {
            if (!blocked)
            {
                Tempo = 1f;
                _streak = 0;
                return;
            }

            Tempo *= speedUp;
            if (++_streak == 7)
            {
                Tempo *= slowDown;
                _streak = 0;
            }
        }
    }

    private static ReturnResult? BlockAtHeight(float offset)
    {
        if (Mathf.Abs(offset) > PaddleHalfHeight + DanmakuGreenSoulGameplay.PongShieldHalfHeight)
            return null;
        if (Mathf.Abs(offset) <= CenterBand) return ReturnResult.Center;
        return offset < 0f ? ReturnResult.UpperEdge : ReturnResult.LowerEdge;
    }

    // 所有端用独战玩家在击球瞬间的判定推进节奏和伤害。
    private static async Task<(ReturnResult Result, bool Perfect)> ResolveReturnAsync(Player owner, bool onLeft, bool paddleVisible,
        float offset, uint? choiceId)
    {
        ReturnResult Sample()
        {
            if (!paddleVisible) return ReturnResult.FreeReturn;
            if (DanmakuGreenSoulGameplay.PongShieldFaces(onLeft) && BlockAtHeight(offset) is { } block)
                return block;
            return DanmakuInvulnerability.IsInvulnerable(owner.Creature) ? ReturnResult.Invulnerable : ReturnResult.Hit;
        }
        (ReturnResult Result, bool Perfect) SampleContact()
        {
            var result = Sample();
            var blocked = result is ReturnResult.Center or ReturnResult.UpperEdge or ReturnResult.LowerEdge;
            return (result, blocked && DanmakuGreenSoulGameplay.PerfectWindowOpen);
        }
        if (choiceId is not uint id) return SampleContact();
        var sync = RunManager.Instance!.PlayerChoiceSynchronizer;
        if (LocalContext.IsMe(owner))
        {
            var contact = SampleContact();
            sync.SyncLocalChoice(owner, id, PlayerChoiceResult.FromIndex((int)contact.Result + (contact.Perfect ? 8 : 0)));
            return contact;
        }
        var choice = await sync.WaitForRemoteChoice(owner, id).WaitAsync(TimeSpan.FromSeconds(30));
        int value = choice.AsIndex();
        var received = (ReturnResult)(value & 7);
        var perfect = (value & 8) != 0;
        if (value is < 0 or > 15 || !Enum.IsDefined(received)
            || (perfect && received is not (ReturnResult.Center or ReturnResult.UpperEdge or ReturnResult.LowerEdge)))
            throw new InvalidOperationException("雾菇击球判定无效。");
        return (received, perfect);
    }
}
