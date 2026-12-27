using Godot;

namespace BBT_STR.Combat;

/// <summary>Target geometry for the Cyan SOUL trainer. No move, encounter or
/// pattern ID is registered by the trainer.</summary>
internal sealed class CyanTargets(Func<int, float, Vector2> position, Node2D? prompt)
{
    internal const string Pearl = "cyan_practice_pearl";
    internal bool Lesson => prompt != null;
    internal float Frame { get; private set; }
    internal Vector2 PositionAt(int index, float frame) => position(index, frame);

    internal void SetFrame(float frame, bool freeze)
    {
        if (freeze) prompt?.Hide();
        if (frame >= 0 && float.IsFinite(frame)) Frame = frame;
    }

    internal void Sample(DanmakuBullet shot)
    {
        if (shot.Consumed || shot.CyanReserved || shot.NetworkKey is not { } key) return;
        var index = (int)key.Ordinal;
        var center = PositionAt(index, Frame);
        shot.Position = center - shot.HitboxSize / 2;
        shot.Velocity = (PositionAt(index, Frame + 1) - center) * 30;
    }

    internal static DanmakuBullet CreatePearl(Vector2 center) => new()
    {
        TypeId = Pearl, Position = center - Vector2.One * 7, Velocity = Vector2.Zero,
        VisualSize = Vector2.One * 18, HitboxSize = Vector2.One * 14, EllipticalHitbox = true,
        TexturePath = "", GrazePoints = 2, Damage = 1,
    };

    internal static void Practice(DanmakuArena arena, DanmakuSoul soul)
    {
        var field = arena.BulletField;
        field.RemoveByTypeId(Pearl);
        field.PracticeTargets = new CyanTargets(CyanPracticeLayout.Position, null);
        soul.Node.Position += CyanPracticeLayout.Arrival - soul.GetHitbox().GetCenter();
        for (var i = 0; i < CyanPracticeLayout.Count; i++)
            field.AddPracticeTarget(CreatePearl(CyanPracticeLayout.Position(i, 0)), (uint)i);
    }

    internal static Control CreateVisual(DanmakuBullet shot)
    {
        var node = new Control
        {
            Name = "CyanPracticePearl", MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = shot.HitboxSize, Position = shot.Position,
        };
        node.Draw += () =>
        {
            var p = shot.HitboxSize / 2;
            var tail = -shot.Velocity.LimitLength(380) * 0.095f;
            if (tail.LengthSquared() > 2)
            {
                var n = tail.Normalized().Orthogonal() * 6;
                node.DrawColoredPolygon([p - n, p + n, p + tail], new Color("43b9d473"));
                node.DrawLine(p + n * 0.88f, p + tail, new Color("b3e5ff86"), 1.5f, true);
            }
            node.DrawCircle(p, 11, new Color("178cc143"));
            node.DrawCircle(p, 8.5f, new Color("e6faff"));
            node.DrawCircle(p, 6.6f, new Color("5ba3ce"));
            node.DrawCircle(p + new Vector2(-1, -1), 5.5f, new Color("c5f3ff"));
            node.DrawCircle(p - new Vector2(2.5f, 3), 3.2f, Colors.White);
            node.DrawArc(p, 6.6f, 0.35f, 1.6f, 8, new Color("e7ffff"), 1.6f, true);
        };
        return node;
    }
}
