using Godot;

namespace BBT_STR.Combat;

internal sealed partial class CyanPocketWatch
{
    // Pitch radius = module * tooth count / 2. The escape wheel is the last
    // wheel on the right, with the balance above it and the pallet between.
    private const float WheelModule = 5f;
    private const float CrankRadius = 17f;
    private const float PalletPivot = 44f;
    private static readonly int[] ToothCounts = [21, 14, 18, 12, 11];
    private static readonly Vector2 BalanceCenter = new(44, -76);
    private readonly List<(Node2D Wheel, float Phase, float Step)> _wheelTrain = new(5);
    private Node2D _balanceWheel = null!, _palletLever = null!;
    private float _leverAxis, _leverSpan;

    private static readonly Color BluedIron = new("26333e"), CutSteel = new("536574"),
        Nickel = new("94a4aa"), SilverEdge = new("dce2dc"), OldCopper = new("936849"),
        CopperEdge = new("d1aa77"), WheelWell = new("111b25"), OilJewel = new("466f79");

    private static float PitchRadius(int i) => ToothCounts[i] * (WheelModule * 0.5f);

    private void BuildMovement(Node2D parent)
    {
        // Leave the central arbor clear. Compute centres from the bearings so
        // the gears remain tangent without rounding their positions to pixels.
        ReadOnlySpan<float> bearings = [101, 32, -3, -58];
        var hubs = new Vector2[ToothCounts.Length];
        hubs[0] = new(-66, -51);
        for (int i = 1; i < hubs.Length; i++)
            hubs[i] = hubs[i-1] + Vector2.FromAngle(Mathf.DegToRad(bearings[i-1])) *
                (PitchRadius(i-1) + PitchRadius(i));

        var axis = (BalanceCenter - hubs[^1]).Normalized();
        var pivot = hubs[^1] + axis * PalletPivot;
        _leverAxis = axis.Angle();
        _leverSpan = pivot.DistanceTo(BalanceCenter);
        Part(parent, "Recesses", c => DrawWheelWells(c, hubs));

        // Work backwards from the escape wheel. At each line of centres the
        // two tooth coordinates must sum to half a pitch (tooth against gap).
        var phase = _leverAxis;
        for (int i = hubs.Length - 1; i >= 0; i--)
        {
            int index = i;
            var wheel = Part(parent, "TrainWheel" + i, c => DrawTrainWheel(c, index));
            wheel.Position = hubs[i];
            float pitch = Mathf.Tau / ToothCounts[i];
            _wheelTrain.Add((wheel, phase, (i & 1) == 0 ? pitch : -pitch));
            if (i == 0) break;
            float bearing = (hubs[i-1] - hubs[i]).Angle();
            float fraction = Mathf.PosMod((bearing - phase) / pitch, 1f);
            phase = bearing + Mathf.Pi - (0.5f - fraction) * Mathf.Tau / ToothCounts[i-1];
        }

        _balanceWheel = Part(parent, "CompensationBalance", DrawBalanceWheel);
        _balanceWheel.Position = BalanceCenter;
        _palletLever = Part(parent, "PalletLever", DrawPalletLever);
        _palletLever.Position = pivot;
        Part(parent, "EngravedBridges", c => DrawMovementBridges(c, hubs, pivot));
        TickMovement(0, 0, 0);
    }

    private void TickMovement(float seconds, float release, float impulseSteps)
    {
        // A confirmed stroke advances one tooth on every wheel. During the
        // final intake the same train winds forward with increasing speed.
        var travel = seconds * 0.14f + impulseSteps + release * release * 1.15f;
        foreach (var (wheel, phase, step) in _wheelTrain)
            wheel.Rotation = phase + step * travel;

        // The fork follows the eccentric impulse pin rather than swinging
        // independently. One complete rock of the lever releases one tooth.
        float swing = 0.31f * Mathf.Sin(Mathf.Tau * travel);
        _balanceWheel.Rotation = _leverAxis + Mathf.Pi + swing;
        _palletLever.Rotation = _leverAxis - Mathf.Atan2(CrankRadius * Mathf.Sin(swing),
            _leverSpan - CrankRadius * Mathf.Cos(swing));
    }

    private static void DrawWheelWells(Node2D c, Vector2[] hubs)
    {
        for (int i = 0; i < hubs.Length; i++)
        {
            var p = hubs[i] + new Vector2(0, 2);
            float r = PitchRadius(i);
            c.DrawArc(p, r - 4, 0, Mathf.Tau, 64, Shadow, 13, true);
            c.DrawArc(p, r - 10, 0, Mathf.Pi, 36, BluedIron, 2, true);
            c.DrawArc(p, r - 14, 2.6f, 5.0f, 32, CutSteel, 1, true);
        }
        c.DrawSetTransform(hubs[0], 0);
        Disc(c, 43, WheelWell);
        DrawCoil(c, 38, 4.5f, OldCopper, 2.8f);
        c.DrawSetTransform(BalanceCenter, 0);
        Disc(c, 46, WheelWell);
        Ring(c, 46, 2, CutSteel);
        DrawCoil(c, 29, 3.25f, CutSteel, 1.7f);
        c.DrawSetTransform(Vector2.Zero, 0);
    }

    private static void DrawCoil(Node2D c, float radius, float turns, Color metal, float width)
    {
        var strip = new Vector2[161];
        for (int i = 0; i < strip.Length; i++)
        {
            float t = i / (strip.Length - 1f);
            strip[i] = Ray(Mathf.Tau * turns * t) * Mathf.Lerp(7, radius, t);
        }
        c.DrawPolyline(strip, metal, width, true);
        for (int i = 0; i < strip.Length; i++) strip[i].Y -= width * 0.43f;
        c.DrawPolyline(strip, metal.Lightened(0.32f), 0.9f, true);
    }

    private static void DrawTrainWheel(Node2D c, int index)
    {
        int teeth = ToothCounts[index];
        float r = PitchRadius(index);
        float pitch = Mathf.Tau / teeth;
        bool copper = index is 0 or 3;
        Color metal = copper ? OldCopper : Nickel;
        Color light = copper ? CopperEdge : SilverEdge;
        Color side = copper ? new Color("51392d") : CutSteel;
        Ring(c, r - 8.5f, 6.8f, side);
        Ring(c, r - 8.5f, 4.8f, metal);
        Ring(c, r - 10.5f, 1, light);
        for (int i = 0; i < teeth; i++)
        {
            float a = i * pitch;
            // Stub teeth with a tapered tip, a wider root and clearance at
            // both flanks. Bearing angles above use the same local +X origin.
            var left = Vector2.FromAngle(a - 0.31f * pitch) * (r - 5.7f);
            var right = Vector2.FromAngle(a + 0.31f * pitch) * (r - 5.7f);
            var tipA = Vector2.FromAngle(a - 0.12f * pitch) * (r + 4.1f);
            var tipB = Vector2.FromAngle(a + 0.12f * pitch) * (r + 4.1f);
            c.DrawColoredPolygon([left, tipA, tipB, right], metal);
            // Inset the bevels so they don't fill the gap between meshing teeth.
            var bevel = Vector2.FromAngle(a) * 0.7f;
            c.DrawLine(left.Lerp(right, 0.10f), tipA.Lerp(tipB, 0.16f) - bevel, light, 1.2f, true);
            c.DrawLine(tipA - bevel, tipB - bevel, light, 1.3f, true);
            c.DrawLine(tipB.Lerp(tipA, 0.22f) - bevel, right.Lerp(left, 0.14f), side, 1.7f, true);
        }

        int spokes = index switch { 0 => 3, 2 => 6, 4 => 4, _ => 5 };
        for (int i = 0; i < spokes; i++)
        {
            var d = Ray(Mathf.Tau * i / spokes + 0.23f);
            var n = d.Orthogonal();
            var a = d * 6;
            var b = d * (r - 9);
            c.DrawLine(a, b, side, 6, true);
            c.DrawLine(a + n, b + n, metal, 3.8f, true);
            c.DrawLine(a + n * 2, b + n * 2, light, 1, true);
            if (index is 0 or 2)
            {
                c.DrawCircle(b, 2.6f, side);
                c.DrawCircle(b - Vector2.One * 0.4f, 1.4f, light);
            }
        }
        Disc(c, 10, side);
        Ring(c, 9, 2, light);
    }

    private static void DrawBalanceWheel(Node2D c)
    {
        Ring(c, 39, 7.8f, OldCopper);
        Ring(c, 41.5f, 1.4f, CopperEdge);
        Ring(c, 36, 1.3f, CopperEdge);
        for (int i = 0; i < 12; i++)
        {
            var d = Vector2.FromAngle(i * Mathf.Tau / 12);
            c.DrawLine(d * 37, d * 43, BluedIron, 4.6f, true);
            c.DrawLine(d * 39, d * 43, Nickel, 3, true);
            if (i % 4 != 0) continue;
            c.DrawLine(d * 5, d * 36, CutSteel, 6, true);
            c.DrawLine(d * 5 + d.Orthogonal(), d * 36 + d.Orthogonal(), SilverEdge, 2, true);
        }
        Disc(c, 10, OldCopper);
        Ring(c, 9, 1.5f, CopperEdge);
        c.DrawCircle(new(CrankRadius, 0), 3, CopperEdge, true, -1, true);
    }

    private void DrawPalletLever(Node2D c)
    {
        float reach = _leverSpan - CrankRadius;
        c.DrawLine(Vector2.Zero, new(reach - 8, 0), Shadow, 9, true);
        c.DrawLine(Vector2.Zero, new(reach - 7, 0), CutSteel, 6, true);
        c.DrawLine(new(0,-2), new(reach - 7,-2), SilverEdge, 1.5f, true);
        for (int s = -1; s <= 1; s += 2)
        {
            Vector2[] fork = [new(reach-10, 0), new(reach-6, s*4.8f), new(reach+5, s*4.8f)];
            c.DrawPolyline(fork, Nickel, 3, true);
            var claw = Vector2.FromAngle(s * 1.25f * Mathf.Tau / ToothCounts[^1]) * 33.5f
                       - Vector2.Right * PalletPivot;
            Vector2[] arm = [new(0,0), new(-4,s*11), new(-10,s*19), claw];
            c.DrawPolyline(arm, Shadow, 8, true);
            c.DrawPolyline(arm, OldCopper, 5.5f, true);
            c.DrawPolyline(arm, CopperEdge, 1.4f, true);
            c.DrawCircle(claw, 3.8f, BluedIron);
            c.DrawCircle(claw, 2.7f, CopperEdge);
        }
    }

    private static void DrawMovementBridges(Node2D c, Vector2[] hubs, Vector2 pivot)
    {
        // Narrow arched bridges leave the meshing points and the openwork
        // spokes visible. Each has a fixed light edge above a darker bevel.
        Bridge(c, hubs[0], new(-32,-64), new(-43,-108), new(-18,-128));
        Bridge(c, hubs[1], new(-100,28), new(-110,44), new(-126,39));
        Bridge(c, hubs[2], new(-38,94), new(-4,111), new(-14,131));
        Bridge(c, hubs[3], new(93,96), new(102,69), new(118,58));
        Bridge(c, hubs[4], new(117,42), new(106,59), new(118,58));
        Bridge(c, BalanceCenter, new(64,-86), new(82,-60), new(107,-76));
        Screw(c, pivot, 6, 0.8f);
        foreach (var p in hubs) Screw(c, p, 8, p.Angle() + 0.35f);
        Screw(c, BalanceCenter, 8, -0.56f);
    }

    private static void Bridge(Node2D c, Vector2 a, Vector2 b, Vector2 d, Vector2 foot)
    {
        var line = new Vector2[21];
        for (int i = 0; i < line.Length; i++)
            line[i] = a.BezierInterpolate(b, d, foot, i / 20f);
        c.DrawPolyline(line, Shadow, 20, true);
        c.DrawPolyline(line, Nickel, 16, true);
        c.DrawPolyline(line, BluedIron, 13, true);
        c.DrawPolyline(line, CutSteel, 9, true);
        for (int i = 3; i < line.Length-3; i += 2)
        {
            var d1 = (line[i+1] - line[i-1]).Normalized();
            var cut = d1.Orthogonal() * 3.6f + d1 * 1.2f;
            c.DrawLine(line[i]-cut, line[i]+cut, BluedIron, 1, true);
        }
        Screw(c, foot, 9, foot.Angle() + 0.9f);
    }

    private static void Screw(Node2D c, Vector2 p, float r, float angle)
    {
        c.DrawCircle(p, r+2, Shadow, true, -1, true);
        c.DrawCircle(p, r, OldCopper, true, -1, true);
        c.DrawArc(p, r-0.8f, 2.6f, 5.2f, 18, CopperEdge, 1.6f, true);
        c.DrawCircle(p, r*0.68f, OilJewel, true, -1, true);
        c.DrawArc(p, r*0.55f, 2.4f, 5.6f, 18, SilverEdge, 1.4f, true);
        var slot = Vector2.FromAngle(angle) * (r * 0.5f);
        c.DrawLine(p - slot, p + slot, Shadow, 2, true);
    }
}
