using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeRig
{
    private sealed partial class Handhold
    {
        // The native short forearm has only four bend bones. Stretching it
        // across the entire tall frame inverts its quads at the elbow. Sweep
        // a tapered, folded skin between the actual shoulder and carpus.
        private const int Rows = 57, Columns = 15;
        private static readonly int[] Faces = SkinFaces();
        private readonly Vector2[] _skin = new Vector2[Rows * Columns];
        private readonly Vector2[] _web = new Vector2[4];
        private readonly Color[] _shade = new Color[Rows * Columns];

        private static int[] SkinFaces()
        {
            var indices = new int[(Rows - 1) * (Columns - 1) * 6];
            int n = 0;
            for (int y = 0; y < Rows - 1; y++)
            for (int x = 0; x < Columns - 1; x++)
            {
                int i = y * Columns + x;
                indices[n++] = i;
                indices[n++] = i + 1;
                indices[n++] = i + Columns;
                indices[n++] = i + Columns;
                indices[n++] = i + 1;
                indices[n++] = i + Columns + 1;
            }
            return indices;
        }

        private static float Belly(float u, float center, float span)
        {
            float a = Math.Max(0, 1 - Math.Abs(u - center) / span);
            return a * a * (3 - 2 * a);
        }

        internal void Draw(Node2D c, float opacity)
        {
            if (_mix <= 0) return;
            Trace();
            float turn = _time * 1.31f + _id * 1.74f;
            float twist = MathF.Sin(turn) * .034f + _weight * .041f;
            for (int y = 0; y < Rows; y++)
            {
                float u = y / (Rows - 1f);
                var center = _path[y] + (_d - _c).Normalized() * (12 * Smooth((u - .88f) / .12f));
                var tangent = _path[Math.Min(Rows - 1, y + 1)] - _path[Math.Max(0, y - 1)];
                var n = tangent.Normalized().Orthogonal() * _side;
                float shoulder = Belly(u, .19f + .026f * _row, .32f);
                float joint = Belly(u, Elbow + .015f, .09f);
                float forearm = Belly(u, .786f + twist + .021f * _row, .188f);
                float wrist = Smooth((u - .89f) / .11f);
                float ripple = MathF.Sin(16 * u + _id + .6f * MathF.Sin(turn));
                float kink = Belly(u, .63f + .033f * _side, .046f);
                float tuck = Belly(u, .874f, .043f);
                float width = 3.49f + 6.68f * shoulder + 2.66f * joint + 7.42f * forearm +
                    (_row < 0 ? 6 : 3.15f) * wrist;
                width *= 1 + _roll[y];
                if (_id == 3) center += n * (1.9f * wrist);
                float left = width * (1 + .168f * ripple + .092f * MathF.Cos(32 * u + _id)) + kink * 2.27f;
                float right = width * (1 - .121f * ripple + .094f * MathF.Sin(37 * u + _id)) + tuck * 2.33f;
                float seam = .34f * MathF.Sin(19 * u + .67f * _id + twist) + .12f * (forearm - joint);
                float face = width * seam;
                float strand = Mathf.Lerp(-left, face, .49f + .19f * ripple);
                float overlap = Mathf.Lerp(face, right, .52f + .13f * MathF.Sin(23 * u + _id));
                float groove = Math.Min(1, .97f * forearm + .67f * shoulder + joint);
                float level = .318f + .023f * ripple + .047f * forearm + .066f * wrist + .065f * _roll[y] -
                    .054f * joint + .020f * MathF.Sin(32 * u + _id) - .041f * kink;
                float alpha = opacity * Smooth(u / .093f);
                int i = y * Columns;
                void Vertex(float offset, float light, float coverage = 1)
                {
                    _skin[i] = center + n * offset;
                    _shade[i++] = new Color(light, light - .005f, light + .007f, alpha * coverage);
                }
                Vertex(-left - .93f, level - .10f, 0);
                Vertex(-left, level - .09f);
                Vertex(Mathf.Lerp(-left, strand, .42f), level - .018f);
                Vertex(Mathf.Lerp(-left, strand, .74f), level + .023f * groove);
                Vertex(strand, level - .053f * (shoulder + forearm));
                Vertex(Mathf.Lerp(strand, face, .31f), level + .004f);
                Vertex(Mathf.Lerp(strand, face, .78f), level - .021f);
                Vertex(face, level - .081f * groove);
                Vertex(Mathf.Lerp(face, overlap, .36f), level + .036f * groove);
                Vertex(Mathf.Lerp(face, overlap, .73f), level + .018f * forearm);
                Vertex(overlap, level - .059f * (joint + forearm));
                Vertex(Mathf.Lerp(overlap, right, .33f), level + .017f * shoulder);
                Vertex(Mathf.Lerp(overlap, right, .76f), level - .011f);
                Vertex(right, level - .080f);
                Vertex(right + .93f, level - .1f, 0);
            }
            RenderingServer.CanvasItemAddTriangleArray(c.GetCanvasItem(), Faces, _skin, _shade);
            if (_row < 0 && _growth > .01f)
            {
                // These two palms face up in the idle rig. When the fingers
                // spread, bridge the web beneath the separate knuckle sprites.
                var palm = _inward.Rotated(_pitch) * _growth;
                var across = palm.Orthogonal() * -_side;
                _web[0] = _d + palm * 27;
                _web[1] = _d + palm * 39 + across * 21;
                _web[2] = _d + palm * 52 + across * 12;
                _web[3] = _d + palm * 47 - across * 3;
                c.DrawColoredPolygon(_web, new Color(.324f, .316f, .329f, opacity * _mix));
            }
        }
    }
}
