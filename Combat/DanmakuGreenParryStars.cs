using Godot;

namespace BBT_STR.Combat;

internal static class DanmakuGreenParryStars
{
    // 用像素四芒星代替未收录的 spr_organ_enemy_particle3。
    private static readonly Vector2[] Outline =
    [
        new(-1,-11), new(1,-11), new(2,-4), new(4,-2), new(10,-1), new(10,1),
        new(4,2), new(2,4), new(1,11), new(-1,11), new(-2,4), new(-4,2),
        new(-10,1), new(-10,-1), new(-4,-2), new(-2,-4),
    ];

    internal static void Spawn(CanvasItem parent, Vector2 center, Vector2 facing, Vector2 travel)
    {
        // 捕获本次格挡的比例，后续切换形态不能改变已生成粒子的运动。
        var pixelScale = DanmakuGreenSoulGameplay.ShieldPixelScale;
        for (var i = 0; i < 3; i++)
        {
            // 原作的横、纵分量分别在盾面 ±30° 内取样。
            var x = facing.Rotated(Mathf.DegToRad(Random.Shared.Next(-30, 31))).X;
            var y = facing.Rotated(Mathf.DegToRad(Random.Shared.Next(-30, 31))).Y;
            var origin = center + new Vector2(x, y) * (36f * pixelScale);
            var speed = Random.Shared.Next(4, 10) * pixelScale;
            var scale = 0.4f + Random.Shared.NextSingle() * 0.3f;
            var star = new Polygon2D { Polygon = Outline, Color = new Color("e5d000"), ZIndex = 5 };
            parent.AddChild(star);
            void Draw(float elapsed)
            {
                var frame = Mathf.FloorToInt(elapsed * 30f);
                var decay = Mathf.Pow(0.85f, frame);
                star.Position = origin + travel * (speed * (1f - decay) / 0.15f);
                star.Scale = Vector2.One * (scale * pixelScale * decay);
                star.RotationDegrees = -45f * frame;
                star.Modulate = Colors.White with { A = Mathf.Min(1f, 0.2f * (frame + 1)) };
            }
            Draw(0f);
            var seconds = Mathf.Ceil(Mathf.Log(0.08f / scale) / Mathf.Log(0.85f)) / 30f;
            var tween = star.CreateTween();
            tween.TweenMethod(Callable.From<float>(Draw), 0f, seconds, seconds);
            tween.TweenCallback(Callable.From(star.QueueFree));
        }
    }
}
