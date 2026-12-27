using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuHopperStage : IDisposable
{
    internal const string StealSfx = "event:/sfx/enemy/enemy_attacks/thieving_hopper/thieving_hopper_steal";
    internal const string KickSfx = "event:/sfx/enemy/enemy_attacks/thieving_hopper/thieving_hopper_attack_hover";

    private readonly DanmakuArena _arena;
    private readonly int _generation;
    internal Node2D Layer { get; } = new() { Name = "HopperDanmaku", ZIndex = 3 };
    internal NCreature? Actor { get; }
    internal Marker2D? CardMarker { get; }
    internal DanmakuBulletField Field => _arena.BulletField;

    internal DanmakuHopperStage(DanmakuArena arena, MonsterModel enemy)
    {
        _arena = arena;
        Actor = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature);
        CardMarker = Actor?.GetSpecialNode<Marker2D>("%StolenCardPos");
        arena.Node.AddChild(Layer);
        UpdateLayerTransform();
        foreach (var soul in arena.Souls)
            soul.SetDrawAboveWorldVfx(true);
        Field.BeginSimulation(enemy, arena.LocalSoul);
        _generation = Field.SimulationGeneration;
    }

    internal void UpdateLayerTransform() => Layer.Transform = _arena.Node.GetGlobalTransformWithCanvas().AffineInverse()
        * _arena.Interior.GetGlobalTransformWithCanvas();

    internal Vector2 FromCanvas(Vector2 point) => Layer.GetGlobalTransformWithCanvas().AffineInverse() * point;

    internal Vector2 AntennaRoot(Rect2 bounds, string bone = "antenna_l")
    {
        if (Actor?.Visuals.GetCurrentBody() is { } body && GodotObject.IsInstanceValid(body))
        {
            // The hovering rig moves the head independently from the body.
            if (Actor.Visuals.SpineBody?.GetGlobalBoneTransform(bone) is { } socket)
                return FromCanvas(body.GetCanvasTransform() * socket.Origin);
            return FromCanvas(body.GetGlobalTransformWithCanvas() * new Vector2(-220f, -812f));
        }

        return new Vector2(bounds.End.X + 100f, bounds.Position.Y - 70f);
    }

    internal static Vector2 SoulCenter(DanmakuArena arena, ulong? netId, Rect2 bounds)
    {
        var soul = netId is ulong id ? arena.TryGetSoulForNetId(id) : arena.LocalSoul;
        if (soul is not { ParticipatesInDanmaku: true } || !GodotObject.IsInstanceValid(soul.Node))
            return bounds.GetCenter();

        return DanmakuSlimeAim.ClampInside(bounds, soul.GetTrailSampleCenter(), 8f);
    }

    internal static float Smooth(float t) => t * t * (3f - 2f * t);

    internal static async Task AnimateAsync(MonsterModel enemy, float duration, Action<float> update)
    {
        DanmakuPhase.ThrowIfWorkCancelled();
        var elapsed = 0f;
        while (enemy.Creature.IsAlive)
        {
            update(elapsed / duration);
            if (elapsed >= duration)
                return;

            elapsed = Mathf.Min(duration, elapsed + await DanmakuFrameWait.NextClampedDeltaAsync());
        }

        throw new OperationCanceledException();
    }

    internal static NCard? MakeCard(Node parent, CardModel? model, float scale)
    {
        if (model == null || NCard.Create(model) is not { } card)
            return null;

        parent.AddChild(card);
        card.UpdateVisuals(PileType.Deck, CardPreviewMode.Normal);
        card.Scale = Vector2.One * scale;
        card.MouseFilter = Control.MouseFilterEnum.Ignore;
        return card;
    }

    internal static CardModel? DisplayedCard(MonsterModel enemy, ulong? localId)
    {
        var cards = enemy.Creature.Powers.OfType<SwipePower>().Select(power => power.StolenCard)
            .OfType<CardModel>().ToArray();
        return cards.FirstOrDefault(card => card.Owner.NetId == localId) ?? cards.FirstOrDefault();
    }

    internal DanmakuBullet Contact(MonsterModel enemy, string site, uint index, Vector2 center, Vector2 size,
        int damage, float graze)
    {
        var bullet = new DanmakuBullet
        {
            TypeId = "hopper_contact",
            TexturePath = string.Empty,
            Velocity = Vector2.Zero,
            Position = center - size * 0.5f,
            VisualSize = size,
            HitboxSize = size,
            Indestructible = true,
            Damage = damage,
            GrazePoints = graze,
            CullMargin = 400f,
        };
        Field.SpawnAt(bullet, enemy, site, index);
        return bullet;
    }

    internal void RemoveContact(DanmakuBullet bullet) => Field.RemoveBulletsWhere(candidate => ReferenceEquals(candidate, bullet));

    public void Dispose()
    {
        foreach (var soul in _arena.Souls)
            soul.SetDrawAboveWorldVfx(false);
        if (Field.SimulationGeneration == _generation)
            Field.EndSimulation();
        if (GodotObject.IsInstanceValid(Layer))
        {
            Layer.Hide();
            Layer.QueueFree();
        }
    }
}
