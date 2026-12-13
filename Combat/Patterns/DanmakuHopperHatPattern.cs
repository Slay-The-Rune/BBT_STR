using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuHopperHatPattern
{
    internal const int PatternId = 108;
    private const float SpinSeconds = 6f;
    private const float ChoiceSeconds = 3f;
    private static readonly Vector2 HatHitbox = new(70f, 64f);
    private static readonly Color Selected = new("ffdf91");
    private static readonly Color Success = new("b6f588");
    private static readonly Color Wrong = new("ff9d93");

    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena || enemy.CombatState is not { } combat)
            return;

        using var stage = new DanmakuHopperStage(arena, enemy);
        var bounds = arena.BulletCoordinateBounds;
        var random = DanmakuPatternRandom.Create("hopper.hats");
        var winningHat = random.Next(3);
        var orbit = random.Next(2) == 0;
        var direction = random.Next(2) == 0 ? -1 : 1;
        var shift = random.Next(1, 3);
        var portal = new Control
        {
            Name = "HopperHatPortal",
            Size = bounds.Size,
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        stage.Layer.AddChild(portal);
        var hats = Enumerable.Range(0, 3).Select(i => new DanmakuHopperHat(portal, Landing(bounds, i))).ToArray();

        var marker = stage.CardMarker;
        var localId = arena.LocalSoul?.BoundPlayerNetId;
        // Choice IDs are part of the combat checksum. Reserve before the first contact,
        // never on a local animation boundary while the other peer is still taking hits.
        var sync = DanmakuBulletResolveAction.UsesActionQueue ? RunManager.Instance.PlayerChoiceSynchronizer : null;
        var players = combat.PlayerCreatures.Select(creature => creature.Player).OfType<Player>()
            .Select(player => (Player: player, Id: sync?.ReserveChoiceId(player) ?? 0u)).ToArray();
        var card = DanmakuHopperStage.MakeCard(portal, DanmakuHopperStage.DisplayedCard(enemy, localId), 0.19f);
        if (card != null)
        {
            portal.MoveChild(card, 0);
            card.Position = hats[winningHat].Position + Vector2.Up * 2f;
        }

        var contacts = new List<DanmakuBullet>(3);
        try
        {
            await DanmakuHopperStage.AnimateAsync(enemy, 1.1f, t =>
            {
                var lift = Mathf.Clamp(Mathf.Min(t, 1f - t) * 6f, 0f, 1f) * 84f;
                foreach (var hat in hats)
                    hat.SetPose(lift);
                if (card != null)
                    card.Visible = lift > 35f;
            });
            await DanmakuHopperStage.AnimateAsync(enemy, 0.25f, _ => { });

            for (var i = 0; i < hats.Length; i++)
                contacts.Add(stage.Contact(enemy, "hopper.hats", (uint)i, hats[i].Position, HatHitbox, damage, 2f));

            var kicks = KickAsync(stage, arena, enemy, bounds, damage, random);
            var spin = DanmakuHopperStage.AnimateAsync(enemy, SpinSeconds, t =>
            {
                var phase = t < 0.5f
                    ? Mathf.Lerp(0f, 2.12f, DanmakuHopperStage.Smooth(t * 2f))
                    : Mathf.Lerp(2.12f, shift / 3f, DanmakuHopperStage.Smooth((t - 0.5f) * 2f));
                var approach = DanmakuHopperStage.Smooth(Mathf.Clamp(Mathf.Min(t, 1f - t) / 0.14f, 0f, 1f));
                var soulX = DanmakuHopperStage.SoulCenter(arena, localId, bounds).X;
                for (var i = 0; i < hats.Length; i++)
                {
                    var end = Landing(bounds, (i + direction * shift + 3) % 3);
                    var landing = t < 0.5f ? Landing(bounds, i) : end;
                    var fraction = i / 3f + direction * phase;
                    var travel = orbit
                        ? bounds.GetCenter() + Vector2.FromAngle(fraction * Mathf.Tau) * bounds.Size * new Vector2(0.37f, 0.26f)
                        : bounds.Position + bounds.Size * new Vector2(Mathf.PosMod(fraction + 1f / 6f, 1f), 0.55f);
                    // A horizontal path lands exactly on the slots after the modulo.
                    // Interpolating across that seam would pull a hat through the arena.
                    var position = orbit ? landing.Lerp(travel, approach) : travel;
                    hats[i].Position = position;
                    // One contact identity per hat. The field tests only this client's
                    // soul, so use its nearest periodic image for both graze and hit.
                    if (!orbit)
                        position.X += bounds.Size.X * Mathf.Round((soulX - position.X) / bounds.Size.X);
                    contacts[i].Position = position - HatHitbox * 0.5f;
                }
            });
            async Task RemoveHatsWhenStoppedAsync()
            {
                await spin;
                foreach (var contact in contacts)
                    stage.RemoveContact(contact);
                contacts.Clear();
            }
            await Task.WhenAll(kicks, RemoveHatsWhenStoppedAsync());

            await DanmakuHopperStage.AnimateAsync(enemy, 0.25f, _ => { });
            var choices = await SelectHatsAsync(stage.Layer, arena, enemy, bounds, players, hats);
            if (card != null)
            {
                card.Position = hats[winningHat].Position + Vector2.Up * 2f;
                card.Show();
            }

            var localChoice = choices.FirstOrDefault(choice => choice.Player.NetId == localId).Hat;
            for (var i = 0; i < hats.Length; i++)
                hats[i].SetPose(84f, i == winningHat ? Success : i == localChoice ? Wrong : null);

            foreach (var (player, hat) in choices)
            {
                if (hat != winningHat && enemy.Creature.IsAlive && player.Creature.IsAlive)
                    await DanmakuBulletResolveAction.ResolveContactAsync(player.Creature, enemy, damage,
                        "hopper.wrong-hat", 0, ignoreInvulnerability: true);
            }

            if (choices.Any(choice => choice.Hat == winningHat) && enemy.Creature.IsAlive)
            {
                if (localChoice == winningHat)
                {
                    card?.Hide();
                    await PlayRickrollAsync(stage, enemy, hats[winningHat].Position);
                }
                else
                {
                    await DanmakuHopperStage.AnimateAsync(enemy, 1.8f, _ => { });
                }
                if (GodotObject.IsInstanceValid(marker) && marker!.Visible)
                {
                    DanmakuTutorialSounds.PlayBell();
                    var color = marker.Modulate;
                    try
                    {
                        await DanmakuHopperStage.AnimateAsync(enemy, 0.20f, t =>
                            marker.Modulate = new Color(color.R + (1f - t), color.G + (1f - t), color.B + (1f - t), color.A));
                    }
                    finally
                    {
                        if (GodotObject.IsInstanceValid(marker))
                            marker.Modulate = color;
                    }
                }
            }
            else if (enemy.Creature.IsAlive)
            {
                await DanmakuHopperStage.AnimateAsync(enemy, 0.40f, _ => { });
            }
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
        {
            // The attacking creature can die to a reaction in any of the contact phases.
        }
        finally
        {
            foreach (var contact in contacts)
                stage.RemoveContact(contact);
        }
    }

    private static Vector2 Landing(Rect2 bounds, int index) => bounds.Position
        + bounds.Size * new Vector2((index + 0.5f) / 3f, 0.55f);

    private static async Task<(Player Player, int? Hat)[]> SelectHatsAsync(Node2D layer, DanmakuArena arena,
        MonsterModel enemy, Rect2 bounds, (Player Player, uint Id)[] players, DanmakuHopperHat[] hats)
    {
        var countdown = new Label
        {
            Position = new Vector2(bounds.GetCenter().X - 36f, 13f),
            Size = new Vector2(72f, 32f),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        countdown.AddThemeFontSizeOverride("font_size", 28);
        countdown.AddThemeColorOverride("font_color", Selected);
        countdown.AddThemeConstantOverride("outline_size", 5);
        layer.AddChild(countdown);

        async Task<int?> SelectLocalAsync(Player player)
        {
            var elapsed = 0f;
            while (elapsed < ChoiceSeconds && player.Creature.IsAlive && enemy.Creature.IsAlive)
            {
                countdown.Text = Mathf.CeilToInt(ChoiceSeconds - elapsed).ToString();
                if (arena.LocalSoul is { ParticipatesInDanmaku: true } soul && GodotObject.IsInstanceValid(soul.Node))
                {
                    for (var i = 0; i < hats.Length; i++)
                    {
                        var area = new Rect2(hats[i].Position - HatHitbox * 0.5f, HatHitbox);
                        if (!area.Intersects(soul.GetHitbox(), includeBorders: true))
                            continue;

                        hats[i].SetPose(0f, Selected);
                        return i;
                    }
                }

                elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
            }

            return null;
        }

        try
        {
            if (!DanmakuBulletResolveAction.UsesActionQueue)
            {
                var local = players.FirstOrDefault(p => LocalContext.IsMe(p.Player)).Player ?? players.FirstOrDefault().Player;
                return local == null ? [] : [(local, await SelectLocalAsync(local))];
            }

            var sync = RunManager.Instance.PlayerChoiceSynchronizer;
            return await Task.WhenAll(players.Select(async entry =>
            {
                if (LocalContext.IsMe(entry.Player))
                {
                    var hat = await SelectLocalAsync(entry.Player);
                    sync.SyncLocalChoice(entry.Player, entry.Id, PlayerChoiceResult.FromIndex(hat));
                    countdown.Hide();
                    return (entry.Player, hat);
                }

                var result = await sync.WaitForRemoteChoice(entry.Player, entry.Id)
                    .WaitAsync(DanmakuPhase.WorkCancellation);
                return (entry.Player, result.AsIndexOrNull());
            }));
        }
        finally
        {
            if (GodotObject.IsInstanceValid(countdown))
                countdown.QueueFree();
        }
    }

    private static async Task KickAsync(DanmakuHopperStage stage, DanmakuArena arena, MonsterModel enemy,
        Rect2 bounds, int damage, Random random)
    {
        using var actor = DanmakuHopperKickActor.Create(stage);
        var right = bounds.End.X + 185f;
        var footStart = bounds.End.X + 54f;
        var screenLeft = stage.FromCanvas(Vector2.Zero).X - 290f;
        var screenRight = stage.FromCanvas(new Vector2(arena.Node.GetViewportRect().End.X, 0f)).X + 140f;
        var point = new Vector2(right, bounds.GetCenter().Y);

        void Place(Vector2 where, float flash = 0f)
        {
            point = where;
            actor?.Place(where, flash);
        }

        var home = actor?.Home ?? point;
        var first = point;
        actor?.Place(home, 0f);
        actor?.Play("hover_loop", loop: true);
        await DanmakuHopperStage.AnimateAsync(enemy, 0.22f, t => Place(home.Lerp(first, t)));
        for (var kick = 0; kick < 3; kick++)
        {
            var alive = enemy.CombatState?.PlayerCreatures.Where(creature => creature.IsAlive && creature.Player != null).ToArray() ?? [];
            var target = alive.Length == 0 ? null : alive[random.Next(alive.Length)].Player?.NetId;
            var startY = point.Y;
            await DanmakuHopperStage.AnimateAsync(enemy, 0.40f, t =>
                Place(new Vector2(right, Mathf.Lerp(startY, DanmakuHopperStage.SoulCenter(arena, target, bounds).Y, t))));

            var locked = await DanmakuTunnelerAimSync.LockAsync(enemy, bounds,
                new Vector2(bounds.GetCenter().X, point.Y), PatternId, kick);
            var warning = new Line2D
            {
                Points = [new Vector2(bounds.Position.X, locked.Y), new Vector2(bounds.End.X, locked.Y)],
                DefaultColor = new Color("f5d8ab"), Width = 2f,
            };
            var guide = new Node2D { Position = new Vector2(bounds.Position.X, locked.Y) };
            var pulse = 0f;
            guide.Draw += () =>
            {
                guide.DrawRect(new Rect2(0, -10, bounds.Size.X, 20), new Color(1, 0.40f, 0.17f, 0.13f));
                for (var x = bounds.Size.X - 22 * pulse; x > 10; x -= 47)
                    guide.DrawPolyline([new(x,-7),new(x-8,0),new(x,7)], new Color("ffca73"), 2.5f, true);
            };
            stage.Layer.AddChild(guide);
            stage.Layer.AddChild(warning);
            DanmakuTutorialSounds.PlayBell();
            await DanmakuHopperStage.AnimateAsync(enemy, 0.55f, t =>
            {
                var flash = MathF.Pow(Mathf.Max(0f, Mathf.Sin(t * Mathf.Tau * 2f)), 4f);
                Place(new Vector2(right, locked.Y), flash);
                warning.Modulate = new Color(1f, 1f, 1f, 0.42f + flash * 0.48f);
                pulse = t;
                guide.QueueRedraw();
            });
            warning.QueueFree();
            guide.QueueFree();

            SfxCmd.Play(DanmakuHopperStage.KickSfx);
            actor?.Play("attack_hover", loop: false);
            Place(new Vector2(footStart, locked.Y));
            var kickSize = new Vector2(80f, 20f);
            var streak = new Node2D { ZIndex = 1 };
            streak.Draw += () =>
            {
                streak.DrawColoredPolygon([new(-43,0),new(-28,-10),new(103,0),new(-28,10)],
                    new Color(1,0.66f,0.22f,0.47f));
                streak.DrawPolyline([new(46,-9),new(-29,-9),new(-43,0),new(-29,9),new(46,9)],
                    new Color("fff4a3"),2,true);
            };
            stage.Layer.AddChild(streak);
            var contact = stage.Contact(enemy, "hopper.kick", (uint)kick, point, kickSize, damage, 3f);
            try
            {
                await DanmakuHopperStage.AnimateAsync(enemy, 0.43f, t =>
                {
                    var position = new Vector2(Mathf.Lerp(footStart, screenLeft, t), locked.Y);
                    var last = point;
                    Place(position);
                    streak.Position = position;
                    contact.Position = new Vector2(Mathf.Min(position.X, last.X), position.Y) - kickSize * 0.5f;
                    contact.HitboxSize = kickSize + Vector2.Right * Mathf.Abs(position.X - last.X);
                    contact.VisualSize = contact.HitboxSize;
                });
            }
            finally
            {
                stage.RemoveContact(contact);
                streak.QueueFree();
            }

            actor?.Play("hover_loop", loop: true);
            await DanmakuHopperStage.AnimateAsync(enemy, 0.39f, t =>
                Place(new Vector2(Mathf.Lerp(screenRight, right, DanmakuHopperStage.Smooth(t)), locked.Y)));
        }

        var from = point;
        await DanmakuHopperStage.AnimateAsync(enemy, 0.30f, t => Place(from.Lerp(home, DanmakuHopperStage.Smooth(t))));
    }

    private static async Task PlayRickrollAsync(DanmakuHopperStage stage, MonsterModel enemy, Vector2 from)
    {
        const string sheetPath = "res://BBT_STR/images/danmaku/vfx/hopper/rickroll.png";
        if (!ResourceLoader.Exists(sheetPath) || GD.Load<Texture2D>(sheetPath) is not { } sheet)
        {
            await DanmakuHopperStage.AnimateAsync(enemy, 1.8f, _ => { });
            return;
        }

        var face = new Sprite2D { Texture = sheet, Hframes = 4, Vframes = 2, ZIndex = 4 };
        var backing = new Panel { Position = new Vector2(-138f, -121f), Size = new Vector2(276f, 242f), MouseFilter = Control.MouseFilterEnum.Ignore };
        backing.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("201922"), BorderColor = Selected,
            BorderWidthTop = 4, BorderWidthBottom = 4, BorderWidthLeft = 4, BorderWidthRight = 4,
            CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomLeft = 12, CornerRadiusBottomRight = 12,
        });
        var card = new Node2D { ZIndex = DanmakuSoul.WorldVfxOverlayZIndex + 1, ZAsRelative = false };
        stage.Layer.AddChild(card);
        card.AddChild(backing);
        card.AddChild(face);
        var viewport = stage.Layer.GetViewportRect();
        var center = stage.FromCanvas(viewport.GetCenter());
        var screen = (stage.FromCanvas(viewport.End) - stage.FromCanvas(viewport.Position)).Abs();
        var scale = Mathf.Min(screen.X / backing.Size.X, screen.Y / backing.Size.Y) * 0.97f;
        float[] frameEnds = [0.06f, 0.45f, 0.63f, 0.69f, 0.92f, 0.97f, 1.09f];
        await DanmakuHopperStage.AnimateAsync(enemy, 1.8f, t =>
        {
            var seconds = t * 1.8f;
            var flyIn = DanmakuHopperStage.Smooth(Mathf.Min(1f, seconds / 0.16f));
            var impact = Mathf.Clamp((seconds - 0.16f) / 0.23f, 0f, 1f);
            var overshoot = 1f + 0.12f * (1f - DanmakuHopperStage.Smooth(impact));
            var exit = Mathf.Clamp((seconds - 1.61f) / 0.19f, 0f, 1f);
            card.Position = from.Lerp(center, flyIn) + Vector2.Down * (screen.Y * 0.34f * exit * exit);
            card.Scale = Vector2.One * Mathf.Lerp(0.22f, scale * overshoot, flyIn);
            card.Rotation = (1f - flyIn) * -0.19f + exit * 0.13f;
            card.Modulate = new Color(1f, 1f, 1f, 1f - exit);
            face.Frame = frameEnds.Count(end => seconds >= end);
        });
        card.QueueFree();
    }
}
