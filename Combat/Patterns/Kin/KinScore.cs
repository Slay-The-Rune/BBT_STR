namespace BBT_STR.Combat.Patterns;

// Values for single attacks double as their console ids. The group id is selected from
// the moves actually rolled, not from RoundNumber (stun, direct calls, missing slots).
internal enum KinRole { A, B, Priest, C }
internal enum KinMove { None, Dance, Ritual, Slash = 65, Throw, Frail, Weak, Beam }
internal enum KinPart { Slash, Out, Back, Frail, Weak, Light1, Light2, Light3 }
internal enum KinSide { Right, Down, Left, Up }
internal enum KinDefense : byte { Miss, Block, Perfect, Invulnerable, Withdrawn }

internal readonly record struct KinCast(KinMove A, KinMove B, KinMove Priest, KinMove C = KinMove.None)
{
    internal KinMove this[KinRole role] => role switch
    {
        KinRole.A => A, KinRole.B => B, KinRole.C => C, _ => Priest,
    };

    internal static KinCast Preview(int id) => id switch
    {
        65 => new(0, KinMove.Slash, 0),
        66 => new(KinMove.Throw, 0, 0),
        67 or 68 or 69 => new(0, 0, (KinMove)id),
        >= 81 and <= 92 => new(FollowerMove(id - 81), FollowerMove(id - 80), ((id - 81) % 4) switch
        {
            0 => KinMove.Frail, 1 => KinMove.Weak, 2 => KinMove.Beam, _ => KinMove.Ritual
        }),
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    private static KinMove FollowerMove(int phase) => (phase % 3) switch
    {
        0 => KinMove.Dance, 1 => KinMove.Slash, _ => KinMove.Throw
    };

    // Priest and one surviving dancer determine a unique cell in the 4 x 3 cycle.
    internal int Scene()
    {
        if (Priest == KinMove.None || (A == KinMove.None && B == KinMove.None)) return 0;
        for (var i = 81; i <= 92; ++i)
        {
            var expected = Preview(i);
            if (expected.Priest == Priest && (A == 0 || expected.A == A) && (B == 0 || expected.B == B))
                return i;
        }
        return 0;
    }
}

internal readonly record struct KinGroup(KinRole Role, KinPart Part)
{
    internal KinMove Move => Part switch
    {
        KinPart.Slash => KinMove.Slash,
        KinPart.Out or KinPart.Back => KinMove.Throw,
        KinPart.Frail => KinMove.Frail,
        KinPart.Weak => KinMove.Weak,
        _ => KinMove.Beam
    };
}

internal readonly record struct KinBeat(int At, KinGroup Group, KinSide Side, bool Fold, bool Last);
// In 89 and 92 a single visible hook connects two distinct damage groups.
// Animation, sound and the first returning shield cue share these contacts.
internal readonly record struct KinHand(KinBeat Outgoing, KinBeat Incoming)
{
    internal int Grab => Outgoing.At + 7;
    internal int Release => Incoming.At - 21;
    internal int Edge => Incoming.At - 14;
}

internal readonly record struct KinShade(int Start, int Stop, int End, int From, int To, int Width, KinPart Part)
{
    internal float Center(float frame) => From + (To - From) * Math.Clamp((frame - Start) / (Stop - Start), 0, 1);
    internal bool Lit(float frame) => frame >= Start && frame < End + 1;
    internal bool Covers(float frame, float x, float halfWidth) =>
        Math.Abs(x - Center(frame)) + halfWidth <= Width * 0.5f;
}

// The lip extends ten pixels beyond the centre line. The same edge drives drawing,
// hit tests and grazing, including when a shrink effect changes the SOUL hitbox.
internal readonly record struct KinSweep(int Start, bool Below, KinGroup Group,
    int MinX = -1000, int MaxX = 1000)
{
    internal bool Active(float frame) => frame >= Start && frame < Start + 6;
    internal bool Safe(float x, float y, float halfX, float halfY) =>
        (Below ? y : -y) >= 10 + halfY && x >= MinX + halfX && x <= MaxX - halfX;
}

internal sealed class KinScore
{
    internal static readonly KinRole[] Roles = [KinRole.A, KinRole.B, KinRole.Priest, KinRole.C];
    internal int Id { get; private set; }
    internal KinCast Cast { get; }
    internal int Difficulty { get; }
    internal bool Paint { get; }
    internal bool RedIn { get; }
    internal bool ReturnsShield => RedIn && Shades.Count > 0;
    internal int Slam { get; private set; } = -1;
    internal int End { get; private set; }
    // Only the first uninterrupted 81 winds up during the painted entrance.
    internal bool WindUpInPaint => Paint && Id == 81 && Cast.C < KinMove.Slash;
    internal int Start => Id == 81 ? WindUpInPaint ? 45 : 29 : 0;
    internal bool IsPrelude { get; private init; }
    internal bool HasDamage => Beats.Count + Sweeps.Count + Shades.Count > 0;
    internal List<KinBeat> Beats { get; } = [];
    internal List<KinSweep> Sweeps { get; } = [];
    internal List<KinShade> Shades { get; } = [];
    internal int ChooseAt { get; private set; } = -1;
    internal int ChooseFrom => Id == 88 ? 87 : 0;
    internal bool Intercepted { get; private set; }
    internal int Clap { get; private set; } = -1;
    internal KinHand? GiantHand { get; private set; }
    internal const int FinaleHold = 10;

    private KinScore(KinCast cast, int difficulty, bool red, bool paint)
    {
        Cast = cast;
        Difficulty = difficulty;
        RedIn = red;
        Paint = paint;
    }

    internal static KinScore Create(KinCast cast, int difficulty, bool red, bool paint, int seed)
    {
        var score = new KinScore(cast, difficulty, red && !paint, paint);
        score.Arrange(seed);
        return score;
    }

    internal KinScore? ThirdFollower()
    {
        if (Cast.C < KinMove.Slash) return null;
        var scene = new KinScore(Cast, Difficulty, RedIn, false) { Id = (int)Cast.C, IsPrelude = true };
        if (Cast.C == KinMove.Slash)
        {
            if (RedIn) scene.Sweeps.Add(new(42, true, new(KinRole.C, KinPart.Slash)));
            else scene.Line(KinRole.C, KinPart.Slash, "L", 30);
            scene.End = RedIn ? 66 : 48;
        }
        else
        {
            if (RedIn)
            {
                scene.Sweeps.Add(new(42, true, new(KinRole.C, KinPart.Out)));
                scene.Sweeps.Add(new(72, false, new(KinRole.C, KinPart.Back)));
            }
            else
            {
                scene.Line(KinRole.C, KinPart.Out, "U", 30);
                scene.Line(KinRole.C, KinPart.Back, "D", 60);
            }
            scene.End = RedIn ? 96 : 78;
        }
        return scene;
    }

    private void Arrange(int seed)
    {
        Id = Cast.Scene();
        if (RedIn && Cast.Priest == KinMove.Beam
            && (Id is 83 or 91 || (Cast.A == 0 && Cast.B == 0)))
        {
            if (Id == 0) Id = 69;
            RedBeams();
            return;
        }
        // A broken cycle (or a solo priest) uses the surviving moves, not ghost partners.
        if (Cast.A < KinMove.Slash && Cast.B < KinMove.Slash && Cast.Priest < KinMove.Slash)
        {
            Id = 0;
            return;
        }

        if (Id == 88 && Cast.B == 0) Id = 84;
        if (Id == 91) Id = Cast.B == 0 ? 87 : 0;
        var only = new[] { KinRole.Priest, KinRole.A, KinRole.B }.Where(r => Cast[r] >= KinMove.Slash).ToArray();
        if (Id is 0 or 83 || (only.Length == 1 && Id is not (84 or 92)))
        {
            Id = (int)Cast[only[0]];
            foreach (var role in only) Single(role, solo: only.Length == 1);
            return;
        }
        Duet(seed);
    }

    private static KinSide Side(char c) => char.ToUpperInvariant(c) switch
    {
        'L' => KinSide.Left, 'R' => KinSide.Right, 'U' => KinSide.Up, 'D' => KinSide.Down,
        _ => throw new ArgumentOutOfRangeException(nameof(c))
    };

    internal static KinSide Opposite(KinSide side) => (KinSide)(((int)side + 2) % 4);
    private static KinSide Mirror(KinSide side) => side is KinSide.Right or KinSide.Left ? Opposite(side) : side;

    // Lower case is a fold. Letters always denote the *arrival* edge, including folds.
    private void Line(KinRole role, KinPart part, string line, params int[] frames)
    {
        if (line.Length != frames.Length) throw new ArgumentException("Misaligned Kin contacts");
        var group = new KinGroup(role, part);
        if (Cast[role] != group.Move) return;
        for (var i = 0; i < line.Length; ++i)
            Beats.Add(new(frames[i], group, Side(line[i]), char.IsLower(line[i]), i == line.Length - 1));
    }

    private void Duet(int seed)
    {
        const KinRole a = KinRole.A, b = KinRole.B, p = KinRole.Priest;
        switch (Id)
        {
            case 81:
                Line(p, KinPart.Frail, "UURD", 66, 80, 92, 104);
                Line(b, KinPart.Slash, "LLULR", 122, 132, 142, 154, 168);
                End = 189;
                break;
            case 82:
                Line(b, KinPart.Out, "LURR", 30, 41, 51, 60);
                Line(p, KinPart.Weak, "DLUu", 71, 81, 91, 100);
                Line(a, KinPart.Slash, "RDLR", 111, 121, 131, 161);
                End = 239;
                break;
            case 84:
                Line(Cast.B == KinMove.Slash ? b : a, KinPart.Slash, "LLDRUULdRL", 54, 66, 76, 87, 103, 115, 126, 136, 146, 156);
                ChooseAt = 32;
                End = 177;
                break;
            case 85:
                Line(b, KinPart.Out, "LUU", 30, 39, 47);
                Line(p, KinPart.Frail, "RdDL", 56, 65, 74, 84);
                Line(b, KinPart.Back, "URRu", 95, 104, 112, 122);
                Line(a, KinPart.Slash, "DRL", 136, 145, 154);
                if ((seed & 1) != 0) ChangeEdges(a, Mirror);
                End = 172;
                break;
            case 86:
                Line(a, KinPart.Out, "RRUL", 33, 42, 52, 62);
                Line(p, KinPart.Weak, "DrUUR", 76, 86, 96, 104, 114);
                Line(a, KinPart.Back, "DDuL", 124, 132, 142, 152);
                End = 176;
                break;
            case 87:
                Line(p, KinPart.Light1, "LDdL", 30, 39, 48, 58);
                Line(p, KinPart.Light2, "RURu", 68, 77, 85, 93);
                Line(Cast.B == KinMove.Slash ? b : a, KinPart.Slash, "ULDR", 102, 110, 119, 128);
                Line(p, KinPart.Light3, "LLuD", 139, 147, 155, 165);
                End = 186;
                break;
            case 88:
                Line(b, KinPart.Out, "LUuRDDL", 30, 39, 48, 58, 67, 76, 86);
                Line(a, KinPart.Slash, "RRUlDR", 118, 127, 136, 145, 155, 164);
                ChooseAt = 100;
                End = 197;
                break;
            case 89:
                Line(a, KinPart.Out, "DdRUD", 30, 38, 46, 55, 64);
                Line(p, KinPart.Frail, "lUURlR", 74, 82, 91, 100, 109, 117);
                Line(a, KinPart.Back, "ULLdU", 131, 140, 149, 157, 166);
                ChangeEdges(null, edge => (KinSide)(((int)edge + seed) & 3));
                End = 186;
                break;
            case 90:
                Line(p, KinPart.Weak, "LLuDRrL", 30, 39, 48, 56, 65, 74, 83);
                Line(b, KinPart.Slash, "DUURdLR", 92, 100, 108, 117, 126, 134, 164);
                End = 198;
                break;
            case 92:
                Line(a, KinPart.Out, "LDdRLUL", 30, 38, 46, 55, 64, 72, 81);
                // Leave the hook motionless in the priest's palm for a beat.
                const int back = 112 + FinaleHold;
                Line(a, KinPart.Back, "RuDDLRdU", back, back + 8, back + 17, back + 25,
                    back + 34, back + 43, back + 51, back + 60);
                End = Beats[^1].At + 26;
                if (Cast.B == KinMove.Dance)
                {
                    Clap = Beats[^1].At + 24;
                    End = Clap + 38;
                }
                break;
            default: throw new InvalidOperationException($"No Kin staging for {Id}");
        }

        // Keep within-group timing intact after a kill. Never shorten a lock, the
        // deliberate silence before a slam or the pause when the giant hand closes.
        if (Id is not (81 or 84 or 88 or 92))
        {
            var tail = Id switch { 82 => Cast.B == 0 ? 34 : 78, 85 => 18, 86 => 24, 90 => 34, 89 => 20, _ => 21 };
            var trim = Math.Max(0, Beats[0].At - (Id == 86 ? 33 : 30));
            for (var i = 0; i < Beats.Count; ++i)
            {
                var beat = Beats[i];
                if (i > 0 && Beats[i - 1].Group != beat.Group)
                    trim += Math.Max(0, beat.At - trim - Beats[i - 1].At - 18);
                Beats[i] = beat with { At = beat.At - trim };
            }
            End = Beats[^1].At + tail;
        }

        if (Id is 89 or 92 && Cast.A == KinMove.Throw)
            GiantHand = new KinHand(Beats.Last(b => b.Group.Part == KinPart.Out),
                Beats.First(b => b.Group.Part == KinPart.Back));

        if ((Id is 82 or 90) && Beats[^1].Group.Part == KinPart.Slash)
        {
            Slam = Beats[^1].At;
            if (Id == 82 && Cast.B == KinMove.Throw)
            {
                var back = new KinGroup(b, KinPart.Back);
                Sweeps.Add(new(Slam + 37, true, back, MinX: -64));
                Sweeps.Add(new(Slam + 61, false, back, MaxX: 68));
            }
        }
        else if (Id == 82)
        {
            // Nobody is there to knock the SOUL into the returning boomerang.
            End = Beats[^1].At + 28;
        }
    }

    private void Single(KinRole role, bool solo)
    {
        var move = Cast[role];
        var hard = Difficulty > 0;
        var gap = hard ? 9 : 11;
        var f = Beats.Count == 0 ? 30 : Beats[^1].At + 24;
        void Add(KinPart part, string text)
        {
            Line(role, part, text, Enumerable.Range(0, text.Length).Select(i => f + gap * i).ToArray());
            f += gap * text.Length;
        }

        switch (move)
        {
            case KinMove.Slash:
                Add(KinPart.Slash, hard ? "LLDRUULdRL" : "LLDRUL");
                if (role == KinRole.A) ChangeEdges(role, Mirror);
                break;
            case KinMove.Throw:
                Add(KinPart.Out, hard ? "LDdRLU" : "LURR");
                if (solo && hard) ChooseAt = Beats[^1].At + 6;
                f = Beats[^1].At + 30;
                Add(KinPart.Back, hard ? "RuDDLRdU" : "DLUR");
                break;
            case KinMove.Frail:
                Add(KinPart.Frail, hard ? "UURDlUURlR" : "UURDLUR");
                break;
            case KinMove.Weak:
                Add(KinPart.Weak, hard ? "LLuDRrLDUUR" : "LLUuDRL");
                break;
            case KinMove.Beam:
                Add(KinPart.Light1, hard ? "LDdL" : "LDd");
                Add(KinPart.Light2, hard ? "RURu" : "RUR");
                Add(KinPart.Light3, hard ? "LLuD" : "LuD");
                break;
        }
        End = Beats[^1].At + 18;
    }

    private void ChangeEdges(KinRole? role, Func<KinSide, KinSide> change, KinPart? part = null)
    {
        for (var i = 0; i < Beats.Count; ++i)
        {
            var beat = Beats[i];
            if ((role == null || role == beat.Group.Role) && (part == null || part == beat.Group.Part))
                Beats[i] = beat with { Side = change(beat.Side) };
        }
    }

    internal void Lock(KinSide direction)
    {
        if (Id == 84 && direction == KinSide.Right) ChangeEdges(null, Mirror);
        if (Id == 88 && direction == KinSide.Left) ChangeEdges(KinRole.A, Mirror);
        if (Id == 66)
        {
            var angle = (int)Opposite(direction);
            ChangeEdges(null, side => (KinSide)(((int)side + angle) % 4), KinPart.Back);
        }
    }

    internal int WithdrawnEnd(KinBeat gone) => Math.Min(End, gone.At + 15);

    // On the first withdrawn contact, trim only a wholly vacant tail.
    // No later living attack can change its announced time. In 88 the
    // thrower's return has not been scheduled yet when A is charging.
    internal bool WithdrawTail(int next)
    {
        var gone = Beats[next - 1];
        if (Id == 88 && gone.Group.Role == KinRole.A) return false;
        for (var i = next; i < Beats.Count; i++)
            if (Beats[i].Group.Role != gone.Group.Role) return false;
        Beats.RemoveRange(next, Beats.Count - next);
        End = WithdrawnEnd(gone);
        GiantHand = null;
        Clap = -1;
        Slam = -1;
        Sweeps.Clear();
        return true;
    }

    // Only the synchronized final deflection can send B into A's waiting palm.
    internal void AnswerPalm(bool blocked)
    {
        if (Id != 84 || !blocked || Beats[^1].Side != KinSide.Left
            || Cast.A != KinMove.Dance || Cast.B != KinMove.Slash) return;
        Clap = Beats[^1].At + 21;
        End = Clap + 35;
    }

    internal void Catch(bool blocked, bool hookPresent = true)
    {
        if (Id != 88 || Beats[^1].At != 164) return;
        if (!hookPresent)
        {
            End = Beats[^1].At + 24;
            return;
        }
        Intercepted = blocked && Beats[^1].Side == KinSide.Right;
        if (Intercepted)
        {
            End = 211;
            return;
        }
        Line(KinRole.B, KinPart.Back, "RDl", 188, 198, 208);
        End = 230;
    }

    private void RedBeams()
    {
        const KinRole a = KinRole.A, b = KinRole.B, p = KinRole.Priest;
        void Sweep(KinRole role, KinPart part, params int[] times)
        {
            var group = new KinGroup(role, part);
            if (Cast[role] != group.Move) return;
            foreach (var t in times) Sweeps.Add(new(Math.Abs(t), t > 0, group));
        }

        if (Id == 91)
        {
            Shades.Add(new(78, 111, 119, 0, -104, 80, KinPart.Light1));
            Shades.Add(new(126, 184, 191, -104, 104, 80, KinPart.Light2));
            Shades.Add(new(203, 233, 252, 104, 0, 80, KinPart.Light3));
            Sweep(a, KinPart.Slash, 57, -78);
            Sweep(b, KinPart.Out, 99, -120, -141);
            Sweep(b, KinPart.Back, 161, -182, 204);
            Sweep(p, KinPart.Light3, -225);
            End = 276;
            return;
        }

        Shades.Add(new(57, 93, 98, 0, 128, 96, KinPart.Light1));
        Shades.Add(new(114, 153, 161, 128, 0, 96, KinPart.Light2));
        Shades.Add(new(177, 213, 224, 0, -120, 96, KinPart.Light3));
        if (Id == 83)
        {
            Sweep(a, KinPart.Out, -71, 96);
            Sweep(a, KinPart.Back, -123, 149);
        }
        if (Id == 69 && Difficulty > 0)
        {
            Sweep(p, KinPart.Light1, -71);
            Sweep(p, KinPart.Light2, 128);
            Sweep(p, KinPart.Light3, -191);
        }
        else Sweep(p, KinPart.Light3, -177, 203);
        End = 248;
    }
}
