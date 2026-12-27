using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>Interior coordinates. The front strand sweeps first, then the wall yields behind it.</summary>
internal sealed class HopperCoils
{
    internal const int Count = 12;
    internal const float Turn = 18f / 30f;
    internal const float Duration = (Count + .60f) * Turn;
    internal const float Radius = 2.5f;
    internal const int Segments = 20;
    private const float Pocket = 60f;
    private readonly TurnPlan[] _plan = new TurnPlan[Count];
    private readonly Vector2 _size;

    internal readonly record struct TurnPlan(bool Left, float Start, float End, float FreeLeft, float FreeRight);
    internal readonly record struct Strand(float X, float Reach, float Return, float Tension);
    internal readonly record struct Walls(float Top, float Bottom);
    internal TurnPlan this[int i] => _plan[i];

    internal HopperCoils(Vector2 size, Random random)
    {
        _size = size;
        // Keep both sides in play and leave the last pocket off centre.
        var leftCount = random.Next(4, 6);
        if (random.Next(2) == 0) leftCount = Count - leftCount;
        var step = (size.X - Pocket) / Count;
        float left = 0, right = size.X;
        for (var i = 0; i < Count; ++i)
        {
            var fromLeft = random.Next(Count - i) < leftCount;
            var start = fromLeft ? left : right;
            if (fromLeft) { left += step; --leftCount; }
            else right -= step;
            _plan[i] = new(fromLeft, start, fromLeft ? left : right, left, right);
        }
    }

    internal static float Ease(float t)
    {
        t = Mathf.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal readonly record struct Pose(HopperCoils Coils, float Time, float Pressure = 0, float Release = 0)
    {
        internal int Index => Math.Clamp((int)(Time / Turn), 0, Count - 1);
        private int PullIndex => Math.Clamp((int)(Time / Turn - .66f), 0, Count - 1);
        internal float Fraction => Time / Turn - Index;
        internal TurnPlan Current => Coils[Index];
        internal Vector2 GapCenter => new((Current.FreeLeft + Current.FreeRight) * .5f,
            Coils._size.Y * .5f + 32f);

        internal Strand At(int i)
        {
            var plan = Coils[i];
            var t = Time / Turn - i;
            return new(Mathf.Lerp(plan.Start, plan.End, Ease((t - .20f) / .46f)),
                Mathf.Clamp((t - .13f) / .54f, 0, 1), Ease((t - .67f) / .33f), Ease((t - .66f) / .94f));
        }

        // Each closed turn pulls on the remaining span. The near shoulder folds sharply,
        // the longer, unsupported portion bows down and loses height more gradually.
        private Walls Profile(int i, float x)
        {
            var size = Coils._size;
            if (i < 0) return new(0, size.Y);
            var plan = Coils[i];
            var d = Mathf.Min(plan.FreeLeft > 0 ? x - plan.FreeLeft : size.X,
                plan.FreeRight < size.X ? plan.FreeRight - x : size.X);
            var span = plan.FreeRight - plan.FreeLeft;
            var shoulder = Ease(d / 7f);
            var bothSides = plan.FreeLeft > 0 && plan.FreeRight < size.X;
            var arch = Ease(d / (span * (bothSides ? .5f : .85f)));
            var load = (i + 1f) / Count;
            var slack = (1 - load) * (size.Y - 44f) * arch;
            var height = 5 + shoulder * (39 + slack - 35 * Pressure);
            var mid = size.Y * .5f + 32 * (1 - (1 - load) * arch);
            return new(mid - height * .5f, mid + height * .5f);
        }

        internal Walls Section(float x)
        {
            var i = PullIndex;
            var a = Profile(i - 1, x);
            var b = Profile(i, x);
            var pull = At(i).Tension;
            var rebound = Ease((Release - .37f) / .63f);
            return new(Mathf.Lerp(Mathf.Lerp(a.Top, b.Top, pull), 0, rebound),
                Mathf.Lerp(Mathf.Lerp(a.Bottom, b.Bottom, pull), Coils._size.Y, rebound));
        }

        // A slanted half-turn. The tip rolls over both lips with a horizontal tangent.
        // Render and collision sample the same moving centreline.
        internal readonly record struct Arc(float X, float Y, float Height, float Pitch, float Reach)
        {
            internal Vector2 Point(float t)
            {
                var u = t * Reach;
                return new(X + (u - .5f) * Pitch, Y + (.5f - .5f * Mathf.Cos(u * Mathf.Pi)) * Height);
            }
        }

        internal Arc Front(int i)
        {
            var s = At(i);
            var plan = Coils[i];
            // Feed from the lip under the moving hook, not the next landing. The two
            // heights can differ sharply while the preceding turn is still tightening.
            var pitch = plan.Left ? 8 : -8;
            var top = Section(Mathf.Clamp(s.X - pitch * .5f, 0, Coils._size.X)).Top;
            var bottom = Section(plan.End).Bottom;
            return new(s.X, top - 16, bottom - top + 32, pitch, s.Reach);
        }

        internal bool Touches(Rect2 hitbox) => Overlaps(Front(Index), hitbox.Grow(Radius))
            || Index > 0 && Overlaps(Front(Index - 1), hitbox.Grow(Radius));

        private static bool Overlaps(Arc arc, Rect2 box)
        {
            if (arc.Reach == 0 || arc.X + 4 < box.Position.X || arc.X - 4 > box.End.X)
                return false;
            var a = arc.Point(0);
            for (var j = 1; j <= Segments; ++j)
            {
                var b = arc.Point(j / (float)Segments);
                if (b.Y >= box.Position.Y && a.Y <= box.End.Y)
                {
                    var dy = Mathf.Max(.0001f, b.Y - a.Y);
                    var x1 = Mathf.Lerp(a.X, b.X, Mathf.Clamp((box.Position.Y - a.Y) / dy, 0, 1));
                    var x2 = Mathf.Lerp(a.X, b.X, Mathf.Clamp((box.End.Y - a.Y) / dy, 0, 1));
                    if (Mathf.Max(x1, x2) >= box.Position.X && Mathf.Min(x1, x2) <= box.End.X)
                        return true;
                }
                a = b;
            }
            return false;
        }

        internal Vector2 Constrain(Vector2 center, Vector2 half)
        {
            var size = Coils._size;
            var i = PullIndex;
            var prior = i > 0 ? Coils[i - 1] : new TurnPlan(false, 0, 0, 0, size.X);
            var pull = At(i).Tension;
            static float Margin(float edge) => edge > 0 ? edge + 7 : 0;
            var l = Mathf.Lerp(Margin(prior.FreeLeft), Margin(Coils[i].FreeLeft), pull);
            var r = Mathf.Lerp(Margin(size.X - prior.FreeRight), Margin(size.X - Coils[i].FreeRight), pull);
            var x = Mathf.Clamp(center.X, l + half.X, size.X - r - half.X);
            var a = Section(x - half.X);
            var b = Section(x + half.X);
            var top = Mathf.Max(a.Top, b.Top) + half.Y;
            var bottom = Mathf.Min(a.Bottom, b.Bottom) - half.Y;
            return new(x, top < bottom ? Mathf.Clamp(center.Y, top, bottom) : (top + bottom) * .5f);
        }
    }
}
