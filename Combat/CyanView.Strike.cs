using Godot;

namespace BBT_STR.Combat;

internal sealed partial class CyanView
{
    private const float Beat = CyanCounter.LayerSeconds;

    private sealed class StrikeFx(CyanRebound flight,CyanCounter? count)
    {
        internal CyanRebound Flight => flight;
        internal CyanCounter? Count => count;

        internal void Draw(CyanView view)
        {
            var art = view._art;
            var hits = flight.Path;
            var root = flight.Start;
            var dir = flight.Direction;
            var age = flight.StrikeAge;
            var head = flight.Position;
            if (!flight.Released && age < 0.19f)
            {
                var t = age / 0.19f;
                view.Glow(root, 38, new Color(Ice, (1 - t) * 0.48f));
                var cross = dir.Rotated(0.47f);
                view.Glint(root - cross*(32*(1-t)),root + cross*(12 + Ease(t)*21),1-t,1);
                var angle = dir.Angle() - 1.72f;
                art.DrawArc(flight.Origin, root.DistanceTo(flight.Origin) + 7, angle + t * 2.6f, angle + 3.25f,
                    28, new Color(Ice, 1-t), 5*(1-t),true);
            }

            // A split ring shows suspended momentum. After release the wake
            // follows the starter as it closes on a moving target.
            if (flight.Broken == 0)
            {
                var forward = head-root;
                var normal = flight.Released ? forward.Normalized().Orthogonal() : dir.Orthogonal();
                var pulse = 0.5f + 0.5f*Mathf.Sin(age*6);
                view.Glow(head,23 + 4*pulse,new Color(Ice,0.27f));
                var tail = head-forward.LimitLength(flight.Released ? 72 : 18);
                if (head.DistanceSquaredTo(tail)>1)
                {
                    view.Glint(tail,head,0.82f,flight.Released ? 1 : 0.65f);
                    for (int i=-1;i<=1;i+=2)
                        art.DrawLine(tail + normal*i*4,head + normal*i*7,Ice,1.3f,true);
                }
                if (!flight.Released)
                {
                    for (var i=0;i<2;i++)
                    {
                        var angle = dir.Angle()+i*Mathf.Pi;
                        art.DrawArc(head,13,angle+0.48f,angle+2.66f,14,Ice,2,true);
                    }
                    view.Arrow(head+dir*16,dir,6,Snow);
                }
            }
            if (!flight.Released) return;

            var now = flight.FlightAge;
            for (var i=0;i<hits.Length;i++)
            {
                var elapsed = now-flight.ImpactAt(i);
                if (elapsed > CyanRebound.ShardSeconds) continue;
                var p = flight.ImpactPoint(i);
                var from = i<=1 ? root : flight.ImpactPoint(hits[i].Parent);
                if (i>=2 && elapsed>=-Beat && elapsed<0.28f)
                {
                    var end = from.Lerp(p,Ease(Mathf.Clamp(1+elapsed/Beat,0,1)));
                    view.Glint(from,end,1-Mathf.Max(0,elapsed)/0.28f,0.82f);
                    if (elapsed<0) art.DrawCircle(end,3.4f,Snow);
                }
                if (elapsed<0) continue;
                if (elapsed<0.24f && (i!=0 || hits.Length==1))
                    view.Burst(p,(p-from).Normalized(),elapsed/0.24f,i<=1);
                view.Shards(p,i,elapsed);
            }
            var finish = (now-flight.LastImpact)/0.28f;
            if (hits.Length>=8 && finish is >=0 and <1)
            {
                var fade = (1-finish)*(1-finish);
                var last = flight.ImpactPoint(hits.Length-1);
                view.Glow(last,76,new Color(Ice,fade*0.64f));
                view.Star(last,13+23*fade,fade);
            }
        }
    }

    private void Glint(Vector2 a, Vector2 b, float fade, float width)
    {
        var space = b - a;
        if (space.LengthSquared() < 1 || fade < 0.01f) return;
        var middle = a.Lerp(b, 0.43f);
        var n = space.Normalized().Orthogonal() * width * fade;
        _art.DrawLine(a, b, new Color(Sea, 0.25f * fade), 14 * fade * width, true);
        _art.DrawColoredPolygon([a, middle + n * 6, b, middle - n * 6], new Color(Ice, 0.82f * fade));
        _art.DrawColoredPolygon([a - space * 0.1f, middle + n * 2.6f, b + space * 0.16f, middle - n * 2.6f],
            new Color(Snow, fade));
    }

    private void Burst(Vector2 p, Vector2 v, float t, bool large)
    {
        var fade = 1 - t;
        var r = (large ? 37 : 25) * Ease(t);
        Glow(p, large ? 54 : 42, new Color(Ice, fade * fade * 0.78f));
        _art.DrawArc(p, 3 + r, 0, Mathf.Tau, 32, new Color(Ice, fade * fade), 1 + fade * 3, true);
        _art.DrawCircle(p, 12 * fade, new Color(Snow, fade * fade));
        v = v.Rotated(-0.71f);
        var length = r * fade * 1.95f;
        Glint(p - v * length, p + v * length, fade, 0.64f);
        Star(p, 22 * fade, fade);
    }

    private void Star(Vector2 p, float size, float alpha)
    {
        if (size < 1 || alpha < 0.01f) return;
        for (var i = 0; i < 4; i++)
        {
            var v = Vector2.FromAngle(i * Mathf.Pi / 2);
            var h = v.Orthogonal() * size * 0.14f;
            _art.DrawColoredPolygon([p + h, p + v * size, p - h], new Color(Snow, alpha));
        }
    }

    // A sharp outward kick, drag, then a slower fall. Keep fading fragments
    // distinguishable from ordinary bright bullets even during a twenty-hit burst.
    private void Shards(Vector2 p, int index, float age)
    {
        var life = age / CyanRebound.ShardSeconds;
        if (life >= 1) return;
        var scatter = 1 - Mathf.Exp(-age*17);
        var alpha = (1 - Mathf.SmoothStep(0.32f,1,life)) * (0.66f + 0.34f*(1-scatter));
        for (var i=0;i<6;i++)
        {
            var n = index*103 + i*37;
            var dir = Vector2.FromAngle(i*Mathf.Tau/6 + (n%17)*0.29f);
            var center = p + dir*((14+n%19)*scatter + 17*age)
                + Vector2.Down*(72*age*age - (n%29)*age);
            if (center.Y>_size.Y+42) continue;
            var longSide = dir.Rotated((n%7)*0.5f + (2+n%6)*age) * (2.9f+(n%5)*0.82f);
            var side = longSide.Orthogonal()*0.49f;
            _art.DrawColoredPolygon([center+longSide,center-longSide+side,center-side],
                new Color(i%3==0 ? Snow : i%2==0 ? Sea : Ice,alpha));
            if (n%5==0) Star(center,3.8f,alpha);
        }
    }
}
