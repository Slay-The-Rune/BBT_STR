using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class SludgeSpinnerPattern
{
    // Regions of "oil blob 3" and "oil blob 1" in the installed Spine atlas.
    // Fall back to the original mouth particle if the game repacks the atlas.
    private const string Atlas = "res://animations/monsters/sludge_spinner/sludge_spinner.png";
    private const string Particle = "res://images/vfx/monsters/sludge_spinner/sludge_spinner_particle_1.png";
    private static Texture2D OilTexture(Rect2 region)
    {
        if (ResourceLoader.Exists(Atlas) && GD.Load<Texture2D>(Atlas) is { } page &&
            page.GetSize() == new Vector2(745, 173))
            return new AtlasTexture { Atlas = page, Region = region, FilterClip = true };
        return GD.Load<Texture2D>(Particle);
    }
    private readonly Texture2D _blob = OilTexture(new(675, 5, 16, 16));
    private readonly Texture2D _strand = OilTexture(new(675, 23, 28, 12));
    private static readonly Color Foam = new("bcfff4");
    private static readonly Color Glint = new("83e5e2");

    private void Draw()
    {
        if (_line is { } line)
        {
            var start = line.Start.Clamp(Vector2.Zero, _box);
            DanmakuExclamationWarning.DrawCharge(_art, start, SpinnerPath.Wall(_box, line), 64, _warning * .35f);
        }
        if (_flash > 0)
            _art.DrawArc(_actor.Center, 49 + 12 * (1 - _flash), 0, MathF.Tau, 40, new Color(Foam, _flash), 3, true);
        if (_shell is { Consumed: false })
        {
            var tail = -Vector2.Left.Rotated(_actor.Angle);
            for (int i = 0; i < 16; i++)
            {
                float s = Mathf.PosMod(.618f * i + 3.8f * _time, 1);
                var p = _actor.Center + tail * (34 + s * 104) + tail.Orthogonal() * ((i % 2 == 0 ? 1 : -1)
                    * (8 + i * 1.6f + s * 10));
                _art.DrawLine(p, p + tail * (5 + i), new Color(Glint, .72f * (1 - s)), 1 + i % 3, true);
            }
        }
        float age = (_time - _hitAt) / .5f;
        if (age < 1)
        {
            var inward = (_box / 2 - _contact);
            inward = (_contact.X == 0 || _contact.X == _box.X) ? Vector2.Right * MathF.Sign(inward.X)
                : Vector2.Down * MathF.Sign(inward.Y);
            float wave = 1 - (1 - age) * (1 - age);
            _art.DrawArc(_contact, 14 + 100 * wave, inward.Angle() - 1.54f, inward.Angle() + 1.54f,
                40, new Color(Foam, 1 - age), 1 + 5 * (1 - age), true);
            for (int i = 0; i < 17; i++)
            {
                var ray = inward.Rotated((i - 8) * .18f);
                var p = _contact + ray * (wave * (60 + i * 23 % 89)) + Vector2.Up * (age * age * 22);
                _art.DrawCircle(p, 1 + i % 4, new Color(Foam, 1 - age), false, 1.4f, true);
            }
        }
        foreach (var drop in _drops)
        {
            var b = drop.Bullet;
            if (b.Consumed) continue;
            var head = b.GetHitbox().GetCenter();
            var life = _time - drop.Born;
            var velocity = drop.Speed * MathF.Exp(-.54f * life) + Vector2.Up * (26 * life);
            var r = b.HitboxSize.X / 2;
            float length = MathF.Min(velocity.Length() * .132f, life * 340);
            _art.DrawSetTransform(head, velocity.Angle());
            if (length > 2)
            {
                _art.DrawTextureRect(_strand, new(-length - 2, -r * .56f, length, 1.12f * r), false);
                _art.DrawTextureRect(_blob, new(-length - 9, -2, 5, 5), false);
            }
            // Keep the oil black. A two-colour meniscus separates its damaging
            // head from the non-damaging tail even in the darkest water.
            _art.DrawCircle(Vector2.Zero, r + 1.3f, new Color("080d18"), true, -1, true);
            _art.DrawTextureRect(_blob, new(-r, -r, 2 * r, 2 * r), false);
            _art.DrawArc(Vector2.Zero, r + 1, -2.4f, 1.9f, 21, Glint, 1.6f, true);
            _art.DrawArc(Vector2.Zero, r - 2, .36f, 2.14f, 12, new Color("77528f"), 2, true);
            _art.DrawArc(Vector2.Zero, r * .63f, -1.5f, -.68f, 8, Foam, 1.7f, true);
            _art.DrawSetTransform(Vector2.Zero);
        }
    }
}
