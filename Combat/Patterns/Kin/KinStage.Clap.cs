using Godot;
using static BBT_STR.Combat.Patterns.KinMotion;
using static BBT_STR.Combat.Patterns.KinArt;
using Pose = BBT_STR.Combat.Patterns.KinRig.Pose;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KinStage
{
    private bool Clapping => _score.Clap >= 0 && Present(KinRole.A) && Present(KinRole.B);
    private Vector2 ClapPoint => (_score.Id == 92 ? new Vector2(0, -318) : new Vector2(-378, -105))
        + Vector2.Down * (5 * Pulse(_f - _score.Clap, 2, 3) + 9 * Ease(_f - _score.Clap, 4, 9));

    // A offers a raised, empty palm. B sees it a beat later, crouches and
    // springs up to meet it. The feet come back to rest on the top rail.
    private Pose HighFive(bool a, float age, bool final)
    {
        var side = a ? -1 : 1;
        var near = Ease(age, -23, -2) * (1 - Ease(age, 9, 20));
        var scale = final ? 0.258f + 0.069f * near : 0.211f + 0.035f * near;
        var offer = Ease(age, a ? -26 : -14, a ? -17 : -8);
        var ready = offer * (1 - Ease(age, 12, 20));
        var thrust = Ease(age, a ? -7 : -5, 0) * (1 - Ease(age, 8, 14));
        var crouch = Pulse(age, a ? -9 : -7, 4);
        var jump = Ease(age, a ? -9 : -7, 0) * (1 - Ease(age, 5, a ? 16 : 14));
        var plant = Pulse(age, a ? 17 : 15, 4);
        var recoil = Pulse(age, a ? 12 : 11, 5);
        var bounce = Pulse(age, 2, 2.5f);
        var x = 155 + 12 * near + 9 * crouch - 49 * thrust + 15 * recoil;
        var y = 11 * crouch - 62 * jump + 5 * bounce + 10 * plant;
        var center = final ? new Vector2(0, -180 - scale * 232) : new Vector2(-378, -41);
        var spot = center + new Vector2(side * x * (scale / 0.258f), y);
        return new Pose(spot, scale, side * (0.16f * crouch + 0.18f * recoil - 0.05f * thrust),
            1 - 0.19f * crouch + 0.04f * jump - 0.06f * bounce - 0.16f * plant,
            a, "attack_boomerang", 14, Look: -7 * ready + 8 * thrust + 11 * plant,
            Stride: (a ? 61 : -48) * jump - 32 * crouch, Lift: (a ? 58 : -67) * jump,
            Palm: ready, Reach: thrust);
    }

    private void ClapBurst()
    {
        if (!Clapping) return;
        var age = _f - _score.Clap;
        if (age is < -25 or > 23) return;
        // The light passes from the waiting palm to its partner before they meet.
        var a = Ease(age, -24, -17);
        var b = Ease(age, -14, -8);
        var fade = 1 - Ease(age, -4, 0);
        if (fade > 0)
        {
            Stamp(_back, Glow, Hand(KinRole.A) + Vector2.Up * 13, new(142, 135), 0, Opacity(Straw, 0.69f * a * fade));
            Stamp(_back, Glow, Hand(KinRole.B) + Vector2.Up * 13, new(142, 135), 0, Opacity(Straw, 0.69f * b * fade));
        }
        if (_score.Id == 92)
            Stamp(_back, Glow, new(0, -284), new(612, 287), 0,
                Opacity(LeafGold, 0.52f * Ease(age, -21, -1) * (1 - Ease(age, 4, 19))));
        if (age < -5) return;
        var p = ClapPoint + Vector2.Up * 12;
        var strength = _score.Id == 92 ? 1.23f : 0.93f;
        // All light lives behind the rendered palms, even on the impact frame.
        Stamp(_back, Glow, p, new Vector2(241, 158) * strength, 0,
            Opacity(Flame, Ease(age, -5, 0) * (1 - Ease(age, 2, 16)) * 0.74f));
        if (age < 0) return;
        Stamp(_back, Flash, p, Vector2.One * (79 + age * 4) * strength, 0.21f,
            Opacity(Ice, 1 - Ease(age, 0, 7)));
        for (var i = 0; i < 22; ++i)
        {
            var dir = Vector2.FromAngle((i * 2.4f) - 0.77f);
            var v = new Vector2(dir.X * (6 + i % 7), -8 + dir.Y * (5 + i % 4));
            var q = p + (v * age + Vector2.Down * age * age * 0.54f) * strength;
            Stamp(_back, i % 5 == 0 ? Leaf : Hay, q, i % 5 == 0 ? new(31, 13) : new(8, 20),
                i + age * 0.48f, Opacity(i % 3 == 0 ? Bright : Sun, 1 - Ease(age, 9 + i % 4, 23)));
        }
    }
}
