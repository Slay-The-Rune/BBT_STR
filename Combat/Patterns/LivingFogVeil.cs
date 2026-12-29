using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>One layer per simulation, even when the minion is the first enemy to open the box.</summary>
internal sealed class LivingFogVeil
{
    private const string ShaderPath = "res://BBT_STR/images/danmaku/vfx/living_fog.gdshader";
    private static readonly ConditionalWeakTable<DanmakuArena, LivingFogVeil> Active = new();
    private readonly DanmakuArena _arena;
    private readonly int _generation;
    private readonly ShaderMaterial _skin = new() { Shader = GD.Load<Shader>(ShaderPath) };
    private readonly ColorRect _fog;
    private readonly Node2D _ash = new() { Name = "FogAsh", ZIndex = 1 };
    private readonly List<Breach> _breaches = [];
    private readonly List<Control> _bombBars = [];
    private int _users;
    private float _time;
    private bool _disposed;

    private LivingFogVeil(DanmakuArena arena, bool opening)
    {
        _arena = arena;
        _generation = arena.BulletField.SimulationGeneration;
        var size = arena.BulletCoordinateBounds.Size;
        _fog = new ColorRect
        {
            Name = "LivingFogVeil",
            Size = size,
            Material = _skin,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _skin.SetShaderParameter("extent", size);
        _skin.SetShaderParameter("light_radius", LivingFogPlan.LightRadius);
        _skin.SetShaderParameter("wall_depth", LivingFogPlan.Wall);
        Fill(opening ? 0f : 1f);
        arena.Interior.AddChild(_fog);
        arena.Interior.MoveChild(_fog, 0);
        arena.Interior.AddChild(_ash);
        _ash.Draw += Draw;
        arena.FrameHidden += Remove;
        // The first bomb slot straddles the right edge. Its HP must not stick
        // out from behind the wall when the minion is flying or has exploded.
        if (NCombatRoom.Instance is { } room)
        {
            foreach (var node in room.CreatureNodes)
            {
                if (node.Entity.Monster is not GasBomb ||
                    node.GetNodeOrNull<Control>("%HealthBar") is not { Visible: true } bar) continue;
                _bombBars.Add(bar);
                bar.Hide();
            }
        }
    }

    internal static LivingFogVeil Join(DanmakuArena arena, bool opening)
    {
        if (Active.TryGetValue(arena, out var old) && old._generation != arena.BulletField.SimulationGeneration)
            old.Remove();
        var veil = Active.GetValue(arena, a => new LivingFogVeil(a, opening));
        veil._users++;
        return veil;
    }

    internal void Leave()
    {
        if (--_users == 0) Remove();
    }

    private void Remove()
    {
        if (_disposed) return;
        _disposed = true;
        _arena.FrameHidden -= Remove;
        Active.Remove(_arena);
        foreach (var bar in _bombBars)
            if (GodotObject.IsInstanceValid(bar)) bar.Show();
        if (GodotObject.IsInstanceValid(_ash))
        {
            _ash.Draw -= Draw;
            _ash.QueueFree();
        }
        if (GodotObject.IsInstanceValid(_fog)) _fog.QueueFree();
    }

    internal void Fill(float amount) => _skin.SetShaderParameter("fill", amount);

    internal void Swell(LivingFogPlan.Vent vent, float amount)
    {
        _skin.SetShaderParameter("vent", new Vector4(vent.Point.X, vent.Point.Y, vent.Inward.X, vent.Inward.Y));
        _skin.SetShaderParameter("swell", amount);
    }

    internal void Update(float elapsed, Vector2 center)
    {
        // Both attacks start at phase.Ready. Adding their deltas would double the drift speed.
        _time = Mathf.Max(_time, elapsed);
        _skin.SetShaderParameter("time_s", _time);
        _skin.SetShaderParameter("heart", center);
        if (_breaches.Count == 0) return;
        _skin.SetShaderParameter("breach_a", _breaches[0].Mask(_time));
        if (_breaches.Count > 1)
            _skin.SetShaderParameter("breach_b", _breaches[1].Mask(_time));
        _ash.QueueRedraw();
    }

    internal void Burst(Vector2 center, float radius, Vector2 velocity, Random random)
    {
        var cinders = new FogCinder[59];
        for (var i = 0; i < cinders.Length; i++)
        {
            var axis = Vector2.FromAngle(random.NextSingle() * Mathf.Tau);
            var phase = random.NextSingle() * Mathf.Tau;
            var r = 1.2f + 3.8f * random.NextSingle();
            var impulse = velocity * (.13f + .22f * random.NextSingle())
                + axis * (95f + random.NextSingle() * 278f);
            cinders[i] = new(center + axis * (radius * random.NextSingle() * .58f),
                impulse, phase, r, 1.24f + random.NextSingle() * .96f);
        }
        _breaches.Add(new(center, radius, _time, cinders));
    }

    private sealed record Breach(Vector2 Center, float Radius, float Start, FogCinder[] Cinders)
    {
        internal Vector4 Mask(float t) => new(Center.X, Center.Y, Radius * 1.38f, t - Start);
    }

    private void Draw()
    {
        foreach (var breach in _breaches)
        {
            var age = _time - breach.Start;
            var p = breach.Center;
            var r = breach.Radius;
            if (age < .44f)
            {
                var t = age / .44f;
                var shock = 1f - (1f - t) * (1f - t);
                _ash.DrawCircle(p, r * (1f - t * .6f), new Color(1f, .74f, .48f, Mathf.Pow(1f - t, 5f)));
                _ash.DrawArc(p, r * (.58f + .84f * shock), 0, Mathf.Tau, 48,
                    new Color(1f, .82f, .64f, 1f - t), 1.3f + 3.3f * (1f - t));
                for (var i = 0; i < 13; i++)
                {
                    var dir = Vector2.FromAngle(Mathf.Tau * i / 13f);
                    var end = p + dir * (r * (.82f + shock * (i % 2 == 0 ? 1f : .65f)));
                    _ash.DrawLine(end - dir * ((1f - t) * .68f * r), end,
                        new Color(1f, .92f, .78f, 1f - t), 1f + 2.5f * (1f - t));
                }
            }

            foreach (var c in breach.Cinders)
            {
                if (age >= c.Life) continue;
                var life = 1f - age / c.Life;
                var pos = c.At(age).Round();
                var radius = c.Radius * (.55f + life * .75f);
                var alpha = Mathf.Min(1f, life * 2.5f);
                _ash.DrawCircle(pos, radius + 1.1f, new Color(.32f, .26f, .4f, alpha * .65f));
                var soot = new Color(.008f, .005f, .017f, alpha);
                _ash.DrawCircle(pos, radius, soot);
                if (radius > 2.5f)
                {
                    var offset = Vector2.FromAngle(c.Phase + age * 3f) * radius;
                    _ash.DrawCircle(pos + offset, radius * .62f, soot);
                    _ash.DrawCircle(pos - offset * .77f, radius * .7f, soot);
                }
            }
        }
    }
}
