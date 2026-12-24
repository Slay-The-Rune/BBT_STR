using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>A harmless, explicit relay. The double gold ring belongs to just one
/// crystal. Its ordinal, not the order of the field's draw nodes, edits the gap.</summary>
internal static class KnowledgeSeal
{
    internal const string Kind = "knowledge_seal";
    internal const uint Knot = 1;
    internal static readonly Vector2[] Points =
    [
        new(0, -18), new(0, -87), new(-64, -110), new(64, -110), new(-117, -83),
        new(117, -83), new(72, -8), new(-72, -8), new(-94, 64), new(94, 64),
        new(0, 68), new(-45, 122), new(45, 122), new(-138, -7), new(138, -7),
        new(-22, -143), new(22, -143), new(-118, 119), new(118, 119), new(-145, 52),
        new(145, 52)
    ];

    internal static void Open(DanmakuArena arena, MegaCrit.Sts2.Core.Models.MonsterModel enemy)
    {
        var field = arena.BulletField;
        var origin = field.PlayableBounds.GetCenter();
        var scale = Mathf.Min(1, Mathf.Min(origin.X, origin.Y) / 168);
        Vector2 At(int index, float _) => origin + Points[index] * scale;
        field.PracticeTargets = new CyanTargets(At, null) { Knowledge = true };
        // The red opening has no emission in solo play. Bind an identity before
        // freezing so Pick, Reserve and the impact ledger see the same crystals.
        var emission = DanmakuBulletNetworkState.PatternEmission ??
            DanmakuBulletNetworkState.BeginEmission(enemy, KnowledgeStage.OverloadId, 0);
        for (var i = 0; i < Points.Length; i++)
        {
            var shot = new DanmakuBullet
            {
                TypeId = Kind,
                Position = At(i, 0) - Vector2.One * 8,
                Velocity = Vector2.Zero,
                VisualSize = Vector2.One * 16,
                HitboxSize = Vector2.One * 16,
                TexturePath = "",
                Damage = 0,
                GrazePoints = 0
            };
            shot.DamageSource = enemy;
            shot.NetworkKey = emission?.At(Kind, (uint)i, shot);
            field.SpawnAt(shot, enemy, Kind, (uint)i);
        }
        DanmakuTimeStopController.OnPracticeTargetsReady(arena);
    }

    internal static Control DrawCrystal(DanmakuBullet shot)
    {
        var node = new Control
        {
            Name = "KnowledgeCrystal",
            Position = shot.Position,
            Size = shot.HitboxSize,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var knot = shot.NetworkKey?.Ordinal == Knot;
        var jewel = knot ? new Color("ffcd53") : new Color("45f6f7");
        var edge = knot ? new Color("ffeeb0") : new Color("d7fffe");
        var night = new Color("03122c");
        Vector2[] cut = [new(8, -4), new(16, 8), new(8, 20), new(0, 8), new(8, -4)];
        node.Draw += () =>
        {
            var p = new Vector2(8, 8);
            node.DrawCircle(p, 16, new Color(jewel, .13f));
            node.DrawCircle(p, 11, night);
            if (knot)
            {
                node.DrawArc(p, 17, 0, Mathf.Tau, 24, edge, 2, true);
                node.DrawArc(p, 20, 0, Mathf.Tau, 24, jewel, 1, true);
                for (var i = 0; i < 4; i++)
                {
                    var r = Vector2.FromAngle(i * Mathf.Pi / 2);
                    node.DrawLine(p + r * 18, p + r * 25, edge, 2);
                }
            }
            node.DrawPolyline(cut, jewel, 2, true);
            node.DrawColoredPolygon([new(8, -1), new(14, 8), new(8, 16)], jewel);
            node.DrawColoredPolygon([new(8, -1), new(8, 10), new(3, 8)], edge);
        };
        return node;
    }
}
