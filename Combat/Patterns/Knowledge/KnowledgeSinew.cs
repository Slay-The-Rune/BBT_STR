using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeRig
{
    internal void DrawContacts(Node2D canvas, Texture2D? reflection = null)
    {
        foreach (var hand in _holds) hand.Contacts(canvas, reflection);
    }

    private sealed partial class Handhold
    {
        // Paint the contact shadows on the rail, then a sliver of reflected
        // green on the pads in room space. Leave the playable area clear.
        internal void Contacts(Node2D canvas, Texture2D? reflection)
        {
            float grip = (1 - _open) * _mix * Smooth((_reach - .96f) / .04f);
            if (grip < .02f) return;
            var down = _inward.Orthogonal() * _side;
            var seat = KnowledgeWildfire.Socket(_station);
            float pressure = grip * (.76f + .19f * _squeeze);
            for (int i = _row > 0 ? 0 : 1; i < _tips.Length; i++)
            {
                var delta = _d + _tips[i] - _socket;
                if (reflection == null)
                {
                    var point = seat + new Vector2(-_side * delta.Dot(_inward), delta.Dot(down));
                    var off = new Vector2(-_side * .63f, 1.65f);
                    canvas.DrawCircle(point + off, 6.6f, new Color(.025f, .068f, .052f, .26f * pressure));
                    canvas.DrawCircle(point + off, 5.4f, new Color(.024f, .058f, .032f, .40f * pressure));
                    continue;
                }
                var inward = _row < 0 && i >= 3 ? down : i == 0 ? -down : _inward;
                float depth = _row < 0 && i >= 3 || i == 0 ? 41 : 0;
                float gap = -delta.Dot(inward) - depth;
                if (gap is < 2 or > 12) continue;
                var center = _socket + delta + inward * (gap - 8);
                canvas.DrawTextureRect(reflection, new Rect2(center - Vector2.One * 7, Vector2.One * 14),
                    false, new Color(.27f, 1, .41f, .33f * pressure));
            }
        }

        // The native short forearm has only four bend bones. Stretching it
        // across the entire tall frame inverts its quads at the elbow. Sweep
        // a tapered, folded skin between the actual shoulder and carpus.
        private const int Rows = 57, Columns = 15;
        private static readonly int[] Faces = SkinFaces();
        private readonly Vector2[] _skin = new Vector2[Rows * Columns];
        private readonly Vector2[] _web = new Vector2[4], _thumb = new Vector2[3];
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
                var center = _path[y] + (_d - _c).Normalized() * ((_row < 0 ? 6 : 10) * Smooth((u - .88f) / .12f));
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
            DrawPalmWeb(c, opacity);
        }

        // The six native palm meshes were drawn for different poses. Fill in
        // the small areas exposed between separate sprites as the hand closes.
        private void DrawPalmWeb(Node2D c, float opacity)
        {
            float flex = _growth * _mix;
            if (flex < .025f) return;
            var palm = _inward.Rotated(_pitch);
            var across = palm.Orthogonal() * -_side;
            var basePoint = _d + palm * (28 * flex);
            var skin = new Color(.305f, .299f, .31f, opacity * _mix);
            if (_row < 0)
            {
                var socket = _d + (palm * 39 - across * 12) * flex;
                c.DrawLine(basePoint, socket, skin, 26 * flex, true);
                c.DrawCircle(socket, 12 * flex, skin);
                _web[0] = basePoint;
                _web[1] = _d + (palm * 39 + across * 21) * flex;
                _web[2] = _d + (palm * 52 + across * 12) * flex;
                _web[3] = _d + (palm * 47 - across * 3) * flex;
                c.DrawColoredPolygon(_web, new Color(.324f, .316f, .329f, opacity * _mix));
            }
            else if (_row > 0)
            {
                var baseOfPinky = _d + (palm * 34 + across * 18) * flex;
                c.DrawLine(basePoint, baseOfPinky, skin, 17 * flex, true);
                c.DrawCircle(baseOfPinky, 8.5f * flex, skin);
            }
            else if (_id == 3)
            {
                // Join the single thumb attachment to the base of the palm.
                var socket = _d + _thumbRoot * _mix;
                var joint = basePoint.Lerp(socket, .52f) + across * (5 * flex);
                _thumb[0] = basePoint;
                _thumb[1] = joint;
                _thumb[2] = socket;
                c.DrawLine(_d + palm * (43 * flex), joint, new Color(.284f, .28f, .30f, skin.A), 18 * flex, true);
                c.DrawPolyline(_thumb, new Color(.241f, .237f, .25f, skin.A), 16 * flex, true);
                c.DrawLine(basePoint, joint, skin, 14 * flex, true);
                c.DrawLine(joint, socket, new Color(.326f, .318f, .33f, skin.A), 14 * flex, true);
                c.DrawCircle(socket, 7.5f * flex, skin);
                c.DrawLine(joint + across * 3, socket - palm * 3 + across * 2, new Color(.392f, .385f, .40f, skin.A), 2 * flex, true);
            }
        }
    }
}
