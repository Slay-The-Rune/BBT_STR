using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>The kick skims the outside of the glass. Sampling the leading foot
/// is purely visual. No projectile identity, collision or timing depends on Spine.</summary>
internal sealed class SeapunkWake(bool spin)
{
    private readonly record struct Crest(float At, Vector2 Toe, Vector2 Glass, float Bend);
    private readonly List<Crest> _crests = [];
    private int _launched;
    private static readonly Color Deep = new("056e9f"), Curl = new("5de4ea"), Foam = new("d6ffff");

    internal void Follow(MonsterModel monster, DanmakuBulletField field, float frame)
    {
        if (_launched >= (spin ? 4 : 1) || frame < 6 + _launched * 6) return;
        var n = _launched++;
        var actor = NCombatRoom.Instance?.GetCreatureNode(monster.Creature);
        var visuals = actor?.Visuals;
        if (visuals?.SpineBody is not { } spine) return;
        var body = visuals.GetCurrentBody();
        var local = field.Node.GetGlobalTransformWithCanvas().AffineInverse() * body.GetGlobalTransformWithCanvas();
        Vector2? Foot(string name) => spine.GetGlobalBoneTransform(name) is { } bone
            ? local * body.ToLocal(bone.Origin) : null;
        var foot = Foot("toe_l_1a");
        if (Foot("toe_r_1a") is { } other && (!foot.HasValue || other.X < foot.Value.X)) foot = other;
        if (foot is not { } toe || !toe.IsFinite() || toe.X < field.PlayableBounds.End.X + 30) return;
        var height = spin ? n switch { 0 => 0.70f, 1 => 0.43f, 2 => 0.23f, _ => 0.52f } : 0.46f;
        var end = new Vector2(field.PlayableBounds.End.X + 6, field.PlayableBounds.Size.Y * height);
        _crests.Add(new(frame, toe, end, !spin ? 58 : n % 2 == 0 ? 39 : -25));
    }

    internal void Draw(Node2D art, float frame)
    {
        foreach (var c in _crests)
        {
            var t = (frame - c.At) / 7;
            if (t is <= 0 or > 3) continue;
            var head = Mathf.Min(t, 1);
            var tail = Mathf.Max(0, t - 0.88f);
            var axis = (c.Glass - c.Toe).Normalized();
            var normal = new Vector2(-axis.Y, axis.X);
            Vector2 Along(float u) => c.Toe.Lerp(c.Glass,u) + normal * (4 * c.Bend * u * (1-u));
            if (head - tail > 0.02f)
            {
                var fade = Mathf.Clamp(1.75f - t, 0, 1);
                var left = Along(tail);
                var length = (spin ? 9 : 14) * fade;
                for (var j = 1; j <= 20; j++)
                {
                    var part = j / 20f;
                    var u = Mathf.Lerp(tail,head,part);
                    var right = Along(u);
                    var width = length * (0.10f + Mathf.Sqrt(part) * Mathf.Sin(part * 2.9f));
                    art.DrawLine(left, right, new Color(Deep, fade * 0.64f), 2.1f * width, true);
                    art.DrawLine(left, right, new Color(Curl, fade * 0.92f), width, true);
                    var offset = normal * (width * 0.42f);
                    art.DrawLine(left + offset, right + offset, new Color(Foam, fade), width * 0.24f, true);
                    left = right;
                }
                for (var i = 0; i < 13; i++)
                {
                    var u = Mathf.Lerp(tail,head,i / 13f);
                    var side = i % 2 == 0 ? 1 : -1;
                    var offset = side * (10 + i * 11 % 19) * Mathf.Sin(u * Mathf.Pi);
                    var p = Along(u) + normal * offset;
                    art.DrawLine(p, p + axis * (2 + i % 7), new Color(Foam, fade * 0.85f), 1 + i % 3, true);
                }
            }
            if (t <= 1) continue;
            var age = (t - 1) / 2;
            var alpha = (1 - age) * (1 - age);
            var spread = 1 - alpha;
            var impact = c.Glass;
            art.DrawArc(impact, 5 + 56 * spread, -1.54f, 1.54f, 32,
                new Color(Curl, alpha), 1 + 4 * alpha, true);
            for (var i = 0; i < 15; i++)
            {
                var v = Vector2.FromAngle((i - 7) * 0.20f);
                var p = impact + v * (spread * (28 + i * 51 % 87)) + Vector2.Down * 80 * age * age;
                art.DrawLine(p, p + v * (1 + alpha * (5 + i % 6)), new Color(Foam, alpha), 1 + i % 3, true);
            }
            for (var i = -1; i <= 1; i += 2)
            {
                var end = impact + Vector2.Down * Mathf.Clamp(i * spread * 165, -impact.Y, 336 - impact.Y);
                art.DrawLine(impact, end, new Color(Foam, alpha), 7, true);
            }
        }
    }
}
