using BBT_STR.Achievements;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Cards;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuHopperTheftPattern
{
    internal const int PatternId = 107;
    internal const string Site = "hopper.coil";
    private const float Struggle = .86f;
    private const float EjectAt = HopperCoils.Duration + Struggle;

    private sealed class Target(Player owner, DanmakuSoul? soul)
    {
        internal readonly Player Owner = owner;
        internal DanmakuSoul? Soul => Owner.Creature.IsAlive && soul != null && GodotObject.IsInstanceValid(soul.Node)
            ? soul : null;
        internal bool? Caught;
        internal bool Fling;
        internal float Started;
        internal Vector2 Point;
        internal NCard? Card;
        internal float CardStart;
        internal HopperCardFlight Flight;
    }

    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena || enemy.CombatState is not { } combat)
            return;

        var targets = combat.PlayerCreatures.Where(c => c.IsAlive && c.Player != null)
            .Select(c => new Target(c.Player!, arena.TryGetSoulForNetId(c.Player!.NetId))).ToArray();
        if (targets.Length == 0) return;
        var local = targets.FirstOrDefault(t => LocalContext.IsMe(t.Owner));
        var bounds = arena.BulletCoordinateBounds;
        var coils = new HopperCoils(bounds.Size, DanmakuPatternRandom.Create("hopper.wrap.order"));
        var network = DanmakuBulletResolveAction.UsesActionQueue ? DanmakuBulletNetworkState.For(combat) : null;
        var key = DanmakuBulletNetworkState.PatternEmission?.Contact(Site, 0) ?? default;
        var round = combat.RoundNumber;
        var localAction = Task.CompletedTask;
        using var stage = new DanmakuHopperStage(arena, enemy);
        using var view = new HopperCoilView(stage, arena);
        float time = 0, releaseAt = float.PositiveInfinity;
        var lastTurn = -1;
        var showingCard = false;

        void Catch(Target target)
        {
            target.Caught = true;
            target.Fling = targets.Any(t => t.Caught != true && t.Owner.Creature.IsAlive);
            target.Started = time;
            target.Point = target.Soul?.GetHitbox().GetCenter() ?? bounds.GetCenter();
            StopMovement(target);
            if (target.Fling) target.Soul?.SetDanmakuParticipation(false);
            SfxCmd.Play(DanmakuHopperStage.StealSfx);
        }

        void ClearPoses()
        {
            arena.FrameHidden -= ClearPoses;
            foreach (var t in targets)
            {
                t.Soul?.ClearScriptedStretch();
                t.Soul?.SetScriptHidden(false);
            }
        }
        arena.FrameHidden += ClearPoses;

        void ShowStolenCard(CardModel card)
        {
            if (showingCard || stage.CardMarker is not { } marker || !GodotObject.IsInstanceValid(marker)
                || DanmakuHopperStage.MakeCard(marker, card, 1f) is not { } held)
                return;
            held.Position += held.Size * .5f;
            showingCard = true;
        }
        try
        {
            while (enemy.Creature.IsAlive)
            {
                DanmakuPhase.ThrowIfWorkCancelled();
                var turnTime = Mathf.Min(Mathf.Min(time, releaseAt), HopperCoils.Duration);
                var strain = Mathf.Max(0, time - HopperCoils.Duration);
                var pressure = HopperCoils.Ease(strain / Struggle) * (.93f + .07f * Mathf.Sin(strain * 92));
                var release = HopperCoils.Ease((time - releaseAt) / .23f);
                var pose = new HopperCoils.Pose(coils, turnTime, pressure, release);
                if (pose.Index != lastTurn)
                {
                    lastTurn = pose.Index;
                    if (lastTurn == 0) SfxCmd.Play(DanmakuHopperStage.StealSfx);
                    else SfxCmd.Play("event:/sfx/ui/clicks/ui_hover");
                }

                // Remote positions only drive the picture. The owner submits one decision,
                // and all peers wait for the corresponding ordered Swipe/damage action.
                if (local is { Caught: null, Owner.Creature.IsAlive: true })
                {
                    var hit = time < HopperCoils.Duration && local.Soul is { ParticipatesInDanmaku: true } soul
                        && pose.Touches(soul.GetHitbox());
                    if (hit || time >= EjectAt)
                    {
                        if (hit)
                        {
                            Catch(local);
                            StrAchievementTracker.NotifyBulletCollision(local.Owner.NetId);
                        }
                        else local.Caught = false;
                        localAction = DanmakuBulletResolveAction.ResolveHopperAsync(local.Owner, enemy, damage, hit);
                    }
                }

                var settled = localAction.IsCompleted;
                if (settled) await localAction;
                var allCaught = true;
                foreach (var t in targets)
                {
                    if (network != null && t.Owner.Creature.IsAlive)
                    {
                        if (t.Caught == null && network.TryGetTheft(key, t.Owner.NetId, out var caught))
                        {
                            if (caught) Catch(t);
                            else t.Caught = false;
                        }
                        settled &= network.HasSettled(key, round, t.Owner.NetId);
                    }

                    if (t.Caught == true)
                    {
                        if (t.Fling) Fling(t, stage, time);
                        else if (t.Soul is { } held) held.PlacePlayableClampCenter(t.Point);
                    }
                    else if (t.Owner.Creature.IsAlive)
                    {
                        allCaught = false;
                        if (t.Soul is not { } free) continue;
                        if (time < HopperCoils.Duration)
                        {
                            var heart = free.GetPlayableClampWorldRect();
                            free.PlacePlayableClampCenter(pose.Constrain(heart.GetCenter(), heart.Size * .5f));
                        }
                        else
                        {
                            StopMovement(t);
                            Squeeze(free, pose.GapCenter, strain, pressure, release);
                            if (time <= releaseAt) t.Point = free.GetHitbox().GetCenter();
                        }
                    }
                }

                if (float.IsPositiveInfinity(releaseAt) && (allCaught || time >= EjectAt && settled))
                {
                    releaseAt = time;
                    // Nearly simultaneous catches collapse into a single retraction.
                    if (allCaught)
                    {
                        foreach (var t in targets.Where(t => t.Fling && time - t.Started < HopperCoilView.WaveSeconds))
                        {
                            t.Fling = false;
                            t.Soul?.SetDanmakuParticipation(true);
                        }
                    }
                    if (!allCaught)
                    {
                        SfxCmd.Play(DanmakuHopperStage.StealSfx);
                        foreach (var t in targets.Where(t => t.Caught == false))
                            t.Started = time;
                    }
                }

                var ready = time >= releaseAt + .26f && settled;
                HopperCoilView.Tug? tug = null;
                HopperCardFlight.Pose? catcher = null;
                foreach (var t in targets)
                {
                    if (t.Caught == true || t.Caught == false && time >= releaseAt)
                    {
                        if (t.Fling && time < t.Started + .51f) ready = false;
                        if (t.Caught == true && time - t.Started < .22f + (t.Fling ? HopperCoilView.WaveSeconds : 0))
                            tug ??= new(t.Point, time - t.Started, t.Fling);
                        if (!MoveCard(t, stage, enemy, bounds, time, ref catcher)) ready = false;
                        else if (t == local && t.Card?.Model is { } model) ShowStolenCard(model);
                    }
                }

                view.Update(pose, tug, catcher);
                if (catcher.HasValue && time - releaseAt < HopperCardFlight.End) ready = false;
                if (ready) break;
                if (time > EjectAt + 10)
                    throw new TimeoutException("Timed out settling the Hopper's theft.");
                time += await DanmakuFrameWait.NextClampedDeltaAsync();
            }

            await localAction;
            DanmakuPhase.ThrowIfWorkCancelled();
            if (!enemy.Creature.IsAlive) return;
            if (DanmakuHopperStage.DisplayedCard(enemy, arena.LocalSoul?.BoundPlayerNetId) is { } card)
                ShowStolenCard(card);
            else if (enemy is ThievingHopper { NextMove: { Id: "THIEVERY_MOVE" } theft } hopper
                && hopper.MoveStateMachine?.States.GetValueOrDefault("ESCAPE_MOVE") is MoveState escape)
                theft.FollowUpState = escape;
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
        {
            // A counterattack can kill the Hopper during the theft.
        }
        finally
        {
            if (DanmakuPhase.CanAccessArena)
            {
                ClearPoses();
                foreach (var t in targets)
                {
                    if (t.Soul is not { } soul) continue;
                    if (t.Fling) soul.SetSoulVisible(false);
                    if (!DanmakuPhase.WillHideArenaAfterThisMove)
                    {
                        soul.SetDanmakuParticipation(true);
                        soul.ClampIntoPlayable();
                        soul.SetInputEnabled(soul.IsBoundToLocalPlayer());
                        soul.SetNetworkDisplayEnabled(!soul.IsBoundToLocalPlayer());
                    }
                }
            }
        }
    }

    private static void StopMovement(Target t)
    {
        if (t.Soul is not { } soul) return;
        soul.SetInputEnabled(false);
        soul.SetNetworkDisplayEnabled(false);
    }

    private static void Fling(Target t, DanmakuHopperStage stage, float time)
    {
        if (t.Soul is not { } soul) return;
        var age = time - t.Started;
        var p = Mathf.Clamp((age - HopperCoilView.WaveSeconds) / .30f, 0, 1);
        var body = DanmakuPlayerAnchor.TryGetCenterGlobalForNetId(t.Owner.NetId);
        var end = body.HasValue ? stage.FromCanvas(body.Value) : t.Point + new Vector2(-450, 60);
        var bend = 4 * p * (1 - p);
        soul.SetScriptedStretch(new(1 + .26f * bend, 1 - .34f * bend));
        soul.PlacePlayableClampCenter(t.Point.Lerp(end, p) + Vector2.Up * (145 * bend));
        if (p >= 1) soul.SetScriptHidden(true);
    }

    private static void Squeeze(DanmakuSoul soul, Vector2 center, float time, float pressure, float release)
    {
        var force = pressure * (1 - HopperCoils.Ease((release - .37f) / .63f));
        var shiver = Mathf.Sin(98 * time) * force;
        soul.SetScriptedStretch(new(1 + .29f * force + .03f * shiver, 1 - .8f * force));
        soul.PlacePlayableClampCenter(center + new Vector2(2.6f * shiver, Mathf.Cos(85 * time) * force));
    }

    private static bool MoveCard(Target t, DanmakuHopperStage stage, MonsterModel enemy, Rect2 bounds, float time,
        ref HopperCardFlight.Pose? catcher)
    {
        if (t.Card == null)
        {
            var model = enemy.Creature.Powers.OfType<SwipePower>().Select(p => p.StolenCard)
                .FirstOrDefault(c => c?.Owner == t.Owner);
            if (model == null || DanmakuHopperStage.MakeCard(stage.Layer, model, .2f) is not { } card)
                return true;
            t.Card = card;
            t.CardStart = Mathf.Max(time, t.Started + (t.Fling ? HopperCoilView.WaveSeconds : 0));
            if (t.Caught == false)
                t.Flight = new(t.Point, stage.AntennaRoot(bounds, "antenna_r") + new Vector2(138, -68));
        }

        var marker = GodotObject.IsInstanceValid(stage.CardMarker)
            ? stage.Layer.GetGlobalTransformWithCanvas().AffineInverse() * stage.CardMarker!.GetGlobalTransformWithCanvas()
            : new Transform2D(0, new Vector2(.2f, .2f), 0, stage.AntennaRoot(bounds));
        var age = time - t.CardStart;
        if (t.Caught == false)
        {
            var pose = t.Flight.Sample(age, marker.Origin, marker.Scale, marker.Rotation);
            catcher ??= pose;
            t.Card.Position = pose.Center;
            t.Card.Scale = pose.Scale;
            t.Card.Rotation = pose.Angle;
            t.Card.Visible = age < HopperCardFlight.HoldAt;
            return !t.Card.Visible;
        }

        var p = Mathf.Clamp(age / .22f, 0, 1);
        t.Card.Visible = time >= t.CardStart && p < 1;
        t.Card.Position = t.Point.Lerp(marker.Origin, p);
        t.Card.Rotation = -.35f * (1 - p);
        return p >= 1;
    }

    internal static async Task StealAsync(MonsterModel enemy, Player owner)
    {
        if (enemy is not ThievingHopper hopper || !enemy.Creature.IsAlive || owner.Creature.IsDead
            || SelectCard(hopper, owner) is not { } card || card.DeckVersion?.Pile?.Type != PileType.Deck
            || card.Pile?.Type is not (PileType.Draw or PileType.Discard))
            return;

        await CardPileCmd.RemoveFromCombat(card);
        var swipe = (SwipePower)ModelDb.Power<SwipePower>().ToMutable();
        await swipe.Steal(card);
        await PowerCmd.Apply(new ThrowingPlayerChoiceContext(), swipe, enemy.Creature, 1m, enemy.Creature, null);
    }

    private static CardModel? SelectCard(ThievingHopper hopper, Player player)
    {
        var eligible = CardPile.GetCards(player, PileType.Draw, PileType.Discard)
            .Where(card => card.DeckVersion != null && card.Rarity != CardRarity.Quest).ToArray();
        if (eligible.Length == 0)
            return null;

        var priorities = Traverse.Create<ThievingHopper>().Field<Func<CardModel, bool>[]>("_stealPriorities").Value;
        foreach (var priority in priorities)
        {
            var preferred = eligible.Where(priority).ToArray();
            if (preferred.Length > 0)
                return hopper.RunRng.CombatCardSelection.NextItem(preferred);
        }

        return hopper.RunRng.CombatCardSelection.NextItem(eligible);
    }
}
