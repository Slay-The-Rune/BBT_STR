using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private const int BaseSegments = 22, TurnSegments = 36;
    private readonly Vector2[][] _coil = [new Vector2[BaseSegments + 3 * TurnSegments], new Vector2[BaseSegments + 3 * TurnSegments]];
    private readonly int[] _coils = [0, 0];

    // Intersect a chord with the actual square, then wind from one end to the
    // other. The second coil enters from the opposite shoulder at exactly +42°.
    private Vector2 Winding(int arm, float u)
    {
        var axis = Dir(_firstAngle + arm * KnowledgeRules.WrapAngle) * (arm == 0 ? 1 : -1);
        var normal = axis.Rotated(Mathf.Pi * .5f);
        var angle = u * 3 * Mathf.Pi;
        var x = Mathf.Cos(angle);
        var wriggle = 14 * Mathf.Sin(_clock * 6.8f - u * 17 + 2.7f * arm) + 6 * Mathf.Sin(_clock * 5 + u * 24);
        var distance = (.5f - u) * 248 - 13 * Mathf.Sin(2 * angle) + wriggle * (1 - .66f * x * x);
        var offset = normal * distance;
        var span = Mid + Vector2.One * (37 - _squeeze * 14 + Mathf.Sin(_clock * 4 + u * 13) * 4);
        float End(Vector2 v)
        {
            var limitX = Math.Abs(v.X) < .001f ? float.PositiveInfinity : (span.X - Mathf.Sign(v.X) * offset.X) / Math.Abs(v.X);
            var limitY = Math.Abs(v.Y) < .001f ? float.PositiveInfinity : (span.Y - Mathf.Sign(v.Y) * offset.Y) / Math.Abs(v.Y);
            return Math.Min(limitX, limitY);
        }
        var along = Mathf.Lerp(-End(-axis), End(axis), x * .5f + .5f);
        return Mid + axis * along + offset;
    }

    private void Tie()
    {
        var reach = Ease(_tight * 4.4f);
        for (int arm = 0; arm < 2; arm++)
        {
            var points = _coil[arm];
            var side = arm == 0 ? 1 : -1;
            var from = (_rig?.Shoulder(arm) ?? Center + new Vector2(side * 96, -160)) - Corner;
            var wrist = (Mid + new Vector2(side * 236, 108)).Lerp(Winding(arm, 0), reach);
            var outside = (wrist - Mid).Normalized();
            var curveA = from + new Vector2(side * 283, -116);
            var curveB = wrist + outside * 158;
            for (int i = 0; i < BaseSegments; i++)
                points[i] = from.BezierInterpolate(curveA, curveB, wrist, i / (BaseSegments - 1f));
            var length = 3 * TurnSegments;
            var take = Sat((_tight - .2f) * 1.25f) * length;
            var count = BaseSegments;
            for (int i = 1; i <= Mathf.CeilToInt(take) && i <= length; i++) points[count++] = Winding(arm, Math.Min(take, i) / length);
            _coils[arm] = count;
            var tip = points[count - 1];
            var tangent = (tip - points[count - 5]).Normalized();
            bool inFront = take > 0 && (take <= TurnSegments || take > 2 * TurnSegments);
            _rig?.Wrap(arm, Corner + tip, tangent, reach, inFront);
        }
        _rig?.Cradle(Center, 1, 1, 0);
    }

    private void Coil(Node2D art, bool front)
    {
        var distance = 50f;
        var heart = P;
        for (int i = 0; i < 2; i++)
        {
            var points = _coil[i];
            var length = _coils[i];
            for (int s = front ? 0 : -1; s < 3; s += 2)
            {
                var start = s < 0 ? 0 : BaseSegments - 1 + s * TurnSegments;
                var stop = Math.Min(s < 0 ? BaseSegments - 1 : start + TurnSegments, length - 1);
                if (start >= stop) break;
                for (int pass = 0; pass < 4; pass++)
                {
                    Color tone = pass switch
                    {
                        0 => new("302b31"),
                        1 => front ? new(i == 0 ? "6b676b" : "7b7676") : new("4e4b50"),
                        2 => front ? new("514b52") : new("3a363c"),
                        _ => front ? new("a49f9a") : new("6c696b")
                    };
                    var prev = points[start];
                    for (int j = start; j <= stop; j++)
                    {
                        var dir = (points[Math.Min(j + 1, length - 1)] - points[Math.Max(j - 1, 0)]).Normalized();
                        var ripple = Mathf.Sin(j * .29f - _clock * 6.3f + i);
                        var width = (front ? 17 : 15) + ripple * 2.7f + _squeeze * 3.5f;
                        var stroke = pass switch { 0 => width + 3, 1 => width, 2 => width * .24f, _ => width * .14f };
                        var ridge = pass < 2 ? 0 : (pass == 2 ? -.31f : .22f) + .036f * Mathf.Sin(j * .36f + _clock * 7);
                        var pt = points[j] + dir.Orthogonal() * (ridge * width);
                        if (j > start && pt.DistanceSquaredTo(prev) > .001f)
                            art.DrawLine(prev, pt, tone, stroke, true);
                        art.DrawCircle(pt, stroke * .5f, tone);
                        prev = pt;
                        if (front && pass == 0) distance = Math.Min(distance, pt.DistanceTo(heart));
                    }
                }
            }
        }
        if (!front) return;
        Discharge();
        if (distance < 37 && Soul is { } soul && _outline != null)
        {
            var size = soul.WholeSpriteTexture?.GetSize() ?? Vector2.One * 32;
            art.DrawTextureRect(_outline, new Rect2(heart - size / 2, size), false,
                new Color(1, .32f, .27f, .95f * (1 - Ease((distance - 14) / 23))));
        }
    }
}
