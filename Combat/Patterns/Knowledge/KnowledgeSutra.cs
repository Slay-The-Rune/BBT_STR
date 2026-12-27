using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>One local page per reader. Positions are relative to the centre of
/// the playable square. A letter keeps its ring slot as its network identity.</summary>
internal sealed class KnowledgeSutra
{
    internal const int Seats = 55, Rounds = 6, BurstCount = 16, TickHz = 120;
    internal const float Inhale = 1.62f, First = 2.70f, Lag = .52f, Strike = .50f;
    internal const float Hold = 15.40f, Burst = 16.10f, Clear = 18.20f, End = 19.02f;
    private const int FirstTick = (int)(First * TickHz + .5f), HoldTick = (int)(Hold * TickHz + .5f);
    internal static float StartOf(int wave) => First + 2 * wave;
    internal const float Radius = 273, InkReach = 23, SafeDistance = 44;
    private const float Step = 1f / TickHz;
    private static readonly int[] Sectors = [4, 5, 0, 3, 1, 2];
    private static readonly int[] Script = [1,3,6,0,5,2,4,7,9,8,1,5,3,2,6,8,9,0,4];
    internal static readonly Vector2[] Windows = [
        new(-348,-161), new(-354,0), new(-348,161), new(348,-161), new(354,0), new(348,161)
    ];

    internal sealed class Letter(int round, int index, int id)
    {
        internal readonly int Round = round, Index = index, Id = id;
        internal readonly bool Nib = round < Rounds && index == 4;
        internal readonly bool Splinter = round == Rounds;
        internal readonly int Hue = round < Rounds ? round : index % Rounds;
        internal readonly int Symbol = round < Rounds && index == 4 ? 0 : Script[id % Script.Length];
        internal readonly float Start = round == Rounds ? Burst : StartOf(round);
        internal readonly float Born = round == Rounds ? Burst : StartOf(round) + .044f * Math.Abs(index - 4);
        internal readonly float Launch = round == Rounds ? Burst + .62f + .038f * (index % 4)
            : StartOf(round) + (index == 4 ? Lag : 1.28f + .085f * ((index < 4 ? index : index - 1) % 4));
        internal readonly float Last = round == Rounds ? Clear - .12f
            : round == Rounds - 1 ? (index == 4 ? Hold : Hold - .28f)
            : StartOf(round) + (index == 4 ? 2 + Lag : 3.19f + .085f * ((index < 4 ? index : index - 1) % 4));
        internal float Impact => Splinter ? Burst : Start + Strike;
        internal Vector2 Position, Home, Origin;
        internal bool Active, Spent, Pulled, Ignited;
        internal float Erased = -1, Arming = -1;
        internal float Angle, Length, Curl;
    }

    private readonly Vector2[] _history = new Vector2[(int)(End * TickHz) + 2];
    private readonly Vector2[] _spots = new Vector2[Rounds + 1];
    private int _sample = -1;
    private float _renderTime;
    private Vector2 _last;
    internal readonly Letter[] Letters = new Letter[Seats + BurstCount];
    internal readonly Letter[] Pens = new Letter[Rounds];
    internal ulong Released { get; private set; }
    internal int Drawn { get; private set; }
    internal int Erased { get; private set; }
    internal int ResolvedCount { get; private set; }
    internal int ContactKey { get; private set; } = -1;
    internal float Time { get; private set; }
    internal Vector2 Spot(int round) => _spots[round];
    internal Vector2 BurstPoint => _spots[Rounds];
    internal int Fragments { get; private set; }

    internal KnowledgeSutra()
    {
        for (int round = 0; round < Rounds; round++)
        for (int j = 0; j < (round == Rounds - 1 ? 10 : 9); j++)
        {
            int id = j == 9 ? 0 : 1 + Sectors[round] * 9 + j;
            var mark = new Letter(round, j, id);
            mark.Home = Seat(id, mark.Born);
            Letters[id] = mark;
            if (mark.Nib) Pens[round] = mark;
        }
        // The extra letters have independent network identities, never recycled sockets.
        for (int j = 0; j < BurstCount; j++) Letters[Seats + j] = new Letter(Rounds, j, Seats + j);
    }

    internal static float SeatAngle(int id, float t) =>
        -Mathf.Pi / 2 + Mathf.Tau * id / Seats + .09f * MathF.Sin(t * .66f);

    internal static Vector2 Seat(int id, float t) => Vector2.FromAngle(SeatAngle(id, t)) * Radius;

    internal Vector2 Trace(float time)
    {
        if (_sample <= 0) return _history[0];
        float f = Math.Clamp(time * TickHz, 0, _sample);
        int i = (int)f;
        return _history[i].Lerp(_history[Math.Min(i + 1, _sample)], f - i);
    }

    private static Vector2 Quad(Vector2 a, Vector2 b, Vector2 c, float t) =>
        a.Lerp(b, t).Lerp(b.Lerp(c, t), t);

    private static float Ease(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    // The ink is fixed when the first point leaves its socket. Subsequent
    // input affects the nib, never the trajectories of the eight satellites.
    private void Pull(Letter mark)
    {
        mark.Pulled = true;
        mark.Origin = _spots[mark.Round];
        if (mark.Splinter)
        {
            Fragments++;
            mark.Home = mark.Origin;
            int k = mark.Index;
            mark.Angle = (BurstPoint - Pens[^1].Home).Angle() + Mathf.Tau * k / BurstCount + .065f * MathF.Sin(k * 9.2f);
            mark.Length = 64 + 14 * MathF.Sin(k * 1.91f) + 9 * (k % 3);
            mark.Curl = ((k & 1) == 0 ? 1 : -1) * (.27f + .09f * MathF.Cos(k * .77f));
            return;
        }
        Drawn++;
        Released |= 1UL << mark.Id;
        if (mark.Nib) return;
        int j = mark.Index < 4 ? mark.Index : mark.Index - 1;
        int seed = mark.Id * 43 + 17;
        mark.Angle = (mark.Origin - Pens[mark.Round].Home).Angle() + j * Mathf.Tau / (mark.Round == Rounds - 1 ? 9 : 8)
                     + .21f * MathF.Sin(seed * .52f);
        mark.Length = 71 + 22 * MathF.Sin(seed * 1.37f) + 10 * MathF.Cos(seed * .24f);
        mark.Curl = ((j & 1) == 0 ? 1 : -1) * (.44f + .19f * MathF.Cos(seed * 1.79f));
    }

    internal Vector2 Pen(Letter mark, float now)
    {
        float age = now - mark.Start;
        if (age < Strike)
        {
            var mid = mark.Home.Lerp(mark.Origin, .5f) + (mark.Origin - mark.Home).Normalized().Orthogonal() * 28;
            float f = Math.Clamp(age / Strike, 0, 1);
            return Quad(mark.Home, mid, mark.Origin, f * f);
        }
        if (age < Lag) return mark.Origin;
        if (now <= mark.Last || mark.Round == Rounds - 1) return Trace(Math.Min(now, mark.Last) - Lag);
        return Trace(mark.Last - Lag).Lerp(Windows[mark.Round], Ease((now - mark.Last) / .33f));
    }

    // One radial splash for every colour. The drawing code also samples this
    // exact curve for the expanding wake and for the next visible brush stroke.
    internal static Vector2 Ripple(Letter mark, float now)
    {
        float elapsed = Math.Max(0, now - mark.Impact);
        float jet = 1 - MathF.Pow(1 - Math.Clamp(elapsed / .56f, 0, 1), 3);
        float age = Math.Max(0, now - mark.Launch);
        float reach = mark.Length * jet + 128 * age + 29 * age * age;
        float angle = mark.Angle + mark.Curl * (.43f * jet + .91f * MathF.Sin(age * 2.45f))
                      + .096f * MathF.Sin(elapsed * 7) * jet;
        return mark.Origin + Vector2.FromAngle(angle) * reach;
    }

    internal Vector2 Point(Letter mark, float now)
    {
        if (mark.Nib) return Pen(mark, now);
        if (now < mark.Impact)
        {
            float u = Math.Clamp((now - mark.Born) / (mark.Start + Strike - mark.Born), 0, 1);
            var mid = mark.Home.Lerp(mark.Origin, .44f) + (mark.Origin - mark.Home).Normalized().Orthogonal()
                * ((mark.Index & 1) == 0 ? 58 : -58);
            return Quad(mark.Home, mid, mark.Origin, u * u);
        }
        return Ripple(mark, Math.Min(now, mark.Last));
    }

    internal static bool Touches(Vector2 offset, Vector2 halfSize, float radius)
    {
        var rest = (offset.Abs() - halfSize).Max(Vector2.Zero);
        return rest.LengthSquared() <= radius * radius;
    }

    private UInt128 Sample(int sample, Vector2 heart, Vector2 half)
    {
        _sample = sample;
        _history[sample] = heart;
        Time = sample * Step;
        int elapsed = sample - FirstTick;
        if (elapsed < 0) return 0;
        if (elapsed % (2 * TickHz) == 0 && elapsed / (2 * TickHz) < Rounds)
            _spots[elapsed / (2 * TickHz)] = heart;
        if (sample == HoldTick) _spots[Rounds] = Trace(Hold - Lag);
        UInt128 contacts = 0;
        foreach (var pen in Pens)
        {
            if (Time < pen.Start || Time > pen.Last + .33f) continue;
            if (!pen.Pulled) Pull(pen);
            pen.Position = Pen(pen, Time);
            pen.Active = !pen.Spent && Time >= pen.Launch && Time < pen.Last;
            if (pen.Active && Touches(pen.Position - heart, half, 9))
            {
                contacts |= UInt128.One << pen.Id;
                if (ContactKey < 0) ContactKey = pen.Id;
            }
        }
        foreach (var mark in Letters)
        {
            if (mark.Nib || Time < mark.Born || mark.Erased >= 0 || mark.Spent) continue;
            if (Time >= mark.Last) { mark.Active = false; continue; }
            if (!mark.Pulled) Pull(mark);
            mark.Position = Point(mark, Time);
            if (!mark.Splinter && Time >= mark.Start + .81f)
            {
                foreach (var pen in Pens)
                {
                    if (!pen.Pulled || pen.Spent || Time < pen.Start + Strike || Time >= pen.Last ||
                        pen.Position.DistanceSquaredTo(mark.Position) >= InkReach * InkReach) continue;
                    mark.Erased = Time;
                    mark.Active = false;
                    Erased++;
                    break;
                }
            }
            if (mark.Erased >= 0) continue;
            // Do not ignite a glyph underneath a player. Once it separates,
            // give it the same readable wind-up as any other letter.
            if (mark.Arming < 0 && Time >= mark.Launch - .22f &&
                mark.Position.DistanceSquaredTo(heart) > SafeDistance * SafeDistance) mark.Arming = Time;
            if (!mark.Ignited && mark.Arming >= 0 && Time >= Math.Max(mark.Launch, mark.Arming + .20f))
            {
                if (Touches(mark.Position - heart, half, 8.5f + 16)) mark.Arming = -1;
                else mark.Ignited = true;
            }
            mark.Active = mark.Ignited && Math.Max(Math.Abs(mark.Position.X), Math.Abs(mark.Position.Y)) <= 175;
            if (mark.Active && Touches(mark.Position - heart, half, 8.5f))
            {
                contacts |= UInt128.One << mark.Id;
                if (ContactKey < 0) ContactKey = mark.Id;
            }
        }
        return contacts;
    }

    internal UInt128 Advance(float now, Vector2 point, Vector2 half)
    {
        ContactKey = -1;
        if (now < _renderTime) return 0;
        int last = Math.Min((int)(now * TickHz + .0001f), _history.Length - 1);
        UInt128 hits = 0;
        if (_sample < 0)
        {
            _last = point;
            hits |= Sample(0, point, half);
        }
        float delta = now - _renderTime;
        while (_sample < last)
        {
            float t = (_sample + 1) * Step;
            float f = delta > 0 ? Math.Clamp((t - _renderTime) / delta, 0, 1) : 1;
            hits |= Sample(_sample + 1, _last.Lerp(point, f), half);
        }
        _renderTime = now;
        _last = point;
        return hits;
    }

    internal bool ClaimContact()
    {
        if (ContactKey < 0) return false;
        var mark = Letters[ContactKey];
        if (mark.Spent) return false;
        mark.Spent = true;
        mark.Active = false;
        ResolvedCount++;
        return true;
    }
}
