using Godot;

namespace BBT_STR.Combat;

internal sealed partial class CyanPocketWatch
{
    private readonly Node2D _return = new() { Name = "Rewind", Visible = false };
    private CyanWatchPose _lastPose;
    private Vector2 _gate;
    private float _intake;
    internal float Intake => _intake;

    private void BuildTransfer()
    {
        _hinge.AddChild(_return);
        _return.Draw += DrawTransfer;
    }

    private void TickTransfer(CyanWatchPose pose, float release)
    {
        _intake = release;
        _return.Visible = release > 0;
        if (!_return.Visible || SoulSimulation.CurrentArena is not { } arena) return;
        var field = arena.BulletField;
        var rect = field.Node.GetGlobalTransformWithCanvas() * field.PlayableBounds;
        _gate = new Vector2(rect.Position.X, rect.GetCenter().Y);
        if (SoulSimulation.Practice is { PracticeView: var view })
            _gate = view.GetGlobalTransformWithCanvas() * (_gate * view.Size / field.Node.GetViewportRect().Size);
        _lastPose = pose;
        _return.QueueRedraw();
    }

    // The four light channels lift off the bezel, meet at the jewel, and
    // pass behind the left wall. CyanTide takes over at the same point.
    private void DrawTransfer()
    {
        var p = _lastPose;
        var t = _intake;
        var unit = p.Radius / 250;
        var cyan = new Color("39e4ed");
        var glow = new Color("1da4bb");
        var alpha = Mathf.SmoothStep(0,0.27f,t);
        var distance = _gate.DistanceTo(p.Center);
        Span<Vector2> points = stackalloc Vector2[33];
        Span<Color> rim = stackalloc Color[33];
        Span<Color> light = stackalloc Color[33];
        Span<Color> core = stackalloc Color[33];
        for (var i=0;i<4;i++)
        {
            var sign = i%2==0 ? 1 : -1;
            var lift = sign * Mathf.Min(p.Radius * (i<2 ? 0.76f : 0.32f),distance * 0.42f);
            var a = p.Center + new Vector2(distance * 0.28f,lift);
            var b = _gate + new Vector2(-distance * 0.19f,-lift*0.38f);
            for (var j=0;j<points.Length;j++)
            {
                var u = j/32f;
                var close = Mathf.SmoothStep(0.05f,0.58f,t+0.13f*u);
                var launch = Mathf.SmoothStep(0.38f,1.10f,t+0.24f*u-i*0.013f);
                var v = Ray((i+u)*Mathf.Pi*0.5f - close*1.3f);
                var arc = p.Project(v * 234 * (1-close));
                points[j] = arc + p.Center.BezierInterpolate(a,b,_gate,launch) - p.Center;
                var intensity = alpha * Mathf.SmoothStep(0,0.46f,u) * (1 - Mathf.SmoothStep(0.85f,1,u));
                rim[j] = new Color(glow,0.19f*intensity);
                light[j] = new Color(cyan,0.74f*intensity);
                core[j] = new Color(Ivory,0.82f*intensity);
            }
            if (points[0].DistanceSquaredTo(points[^1]) < 0.05f) continue;
            _return.DrawPolylineColors(points,rim,12*unit,true);
            _return.DrawPolylineColors(points,light,3.6f*unit,true);
            _return.DrawPolylineColors(points,core,1.3f*unit,true);
            _return.DrawCircle(points[26],3.1f*unit,new Color(Mint,alpha));
        }
        var focus = p.Center.Lerp(_gate,Mathf.SmoothStep(0.38f,0.98f,t));
        var k = alpha*unit;
        if (k<0.01f) return;
        _return.DrawCircle(focus,17*k,new Color(glow,0.19f*alpha));
        _return.DrawCircle(focus,7*k,new Color(cyan,0.73f*alpha));
        _return.DrawCircle(focus,3*k,new Color(Ivory,alpha));
    }
}
