using BBT_STR.Achievements;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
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
    private const float CardPullSeconds = 0.30f;
    private sealed record CardPull(NCard Card, Vector2 Start, float Started);

    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena || enemy.CombatState is not { } combat)
            return;

        var hopper = enemy as ThievingHopper;
        var targets = combat.PlayerCreatures.Where(creature => creature.IsAlive && creature.Player != null).ToArray();
        var cards = hopper == null ? new CardModel?[targets.Length] : targets.Select(target => SelectCard(hopper, target.Player!)).ToArray();
        using var stage = new DanmakuHopperStage(arena, enemy);
        using var antenna = new DanmakuHopperAntenna(stage.Layer);
        var bounds = arena.BulletCoordinateBounds;
        var root = stage.AntennaRoot(bounds);
        var topRight = bounds.Position + bounds.Size * new Vector2(0.81f, 0.15f);
        var topLeft = bounds.Position + bounds.Size * new Vector2(0.17f, 0.22f);
        var pulls = new List<CardPull>();
        var tip = root;
        var time = 0f;
        var stoleAny = false;

        void Pose(Vector2 point, bool grabbing = false)
        {
            tip = point;
            antenna.SetPose(stage.AntennaRoot(bounds), tip, time, grabbing);
            foreach (var pull in pulls)
            {
                var progress = Mathf.Clamp((time - pull.Started) / CardPullSeconds, 0f, 1f);
                var destination = GodotObject.IsInstanceValid(stage.CardMarker)
                    ? stage.FromCanvas(stage.CardMarker!.GetGlobalTransformWithCanvas().Origin)
                    : root;
                var center = antenna.Trace(destination, pull.Start, time, 1f - DanmakuHopperStage.Smooth(progress));
                pull.Card.Position = center - pull.Card.GetCurrentSize() * 0.5f;
                pull.Card.Visible = progress < 1f;
            }
        }

        try
        {
            SfxCmd.Play(DanmakuHopperStage.StealSfx);
            await DanmakuHopperStage.AnimateAsync(enemy, 0.55f, t =>
            {
                time = t * 0.55f;
                Pose(t < 0.48f
                    ? root.Lerp(topRight, DanmakuHopperStage.Smooth(Mathf.Min(1f, t / 0.37f)))
                    : topRight.Lerp(topLeft, DanmakuHopperStage.Smooth((t - 0.48f) / 0.52f)));
            });
            await DanmakuHopperStage.AnimateAsync(enemy, 0.80f, t =>
            {
                time = 0.55f + t * 0.80f;
                var scribble = bounds.GetCenter() + bounds.Size * new Vector2(
                    Mathf.Sin(t * Mathf.Tau * 2.4f) * 0.43f, Mathf.Sin(t * Mathf.Tau * 3.1f) * 0.39f);
                Pose(topLeft.Lerp(scribble, Mathf.Min(1f, t * 7f)));
            });

            var timePerTarget = 0.85f / Math.Max(1, targets.Length);
            for (var i = 0; i < targets.Length; i++)
            {
                var target = targets[i];
                var netId = target.Player!.NetId;
                var from = tip;
                var start = time;
                await DanmakuHopperStage.AnimateAsync(enemy, timePerTarget, t =>
                {
                    time = start + t * timePerTarget;
                    var center = DanmakuHopperStage.SoulCenter(arena, netId, bounds);
                    Pose(from.Lerp(center, DanmakuHopperStage.Smooth(t)), grabbing: t > 0.88f);
                });
                if (target.IsDead)
                    continue;

                if (cards[i] is { } card && card.DeckVersion?.Pile?.Type == PileType.Deck
                    && card.Pile?.Type is PileType.Draw or PileType.Discard)
                {
                    // Commit the card before damage can trigger a counterattack and Swipe's return-on-death hook.
                    await CardPileCmd.RemoveFromCombat(card);
                    var swipe = (SwipePower)ModelDb.Power<SwipePower>().ToMutable();
                    await swipe.Steal(card);
                    await PowerCmd.Apply(new ThrowingPlayerChoiceContext(), swipe, enemy.Creature, 1m, enemy.Creature, null);
                    stoleAny = true;
                    if (DanmakuHopperStage.MakeCard(stage.Layer, card, 0.20f) is { } preview)
                        pulls.Add(new CardPull(preview, tip, time));
                    Pose(tip, grabbing: true);
                }

                StrAchievementTracker.NotifyBulletCollision(netId);
                await DanmakuBulletHit.TryApplyHitAsync(target, enemy, damage, ignoreInvulnerability: true);
            }

            var retractFrom = tip;
            var retractStart = time;
            await DanmakuHopperStage.AnimateAsync(enemy, CardPullSeconds, t =>
            {
                time = retractStart + t * CardPullSeconds;
                Pose(retractFrom.Lerp(root, DanmakuHopperStage.Smooth(t)), grabbing: true);
            });
            if (stoleAny && stage.CardMarker is { } marker && GodotObject.IsInstanceValid(marker)
                && DanmakuHopperStage.MakeCard(marker, DanmakuHopperStage.DisplayedCard(enemy, arena.LocalSoul?.BoundPlayerNetId), 1f) is { } held)
                held.Position += held.Size * 0.5f;

            if (!stoleAny && hopper?.NextMove is { Id: "THIEVERY_MOVE" } theft
                && hopper.MoveStateMachine?.States.GetValueOrDefault("ESCAPE_MOVE") is MoveState escape)
            {
                // The native roll reads this edge after the in-progress move finishes.
                theft.FollowUpState = escape;
            }
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
        {
            // A counterattack can kill the Hopper during the theft.
        }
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
