using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    // One population from the falling cloud to the hands. Each word keeps
    // its text, colour and lane even where the projected paths cross.
    private const int Processions = 12, PerLine = 38, WordCount = Processions * PerLine;
    private const int Divisions = 96, TypeSize = 23;
    private readonly record struct Letter(TextLine Layout, Vector2 Pen, Color Tone, float Seed, float Jitter,
        float Light, float Radius, float Phase, Vector2 Grid, int Palm);
    private Letter[] _lettersInFlight = [];
    private TextLine[] _typeset = [];
    private static readonly Color RimGreen = new("90f5db"), RimOrange = new("ffa98c");
    private readonly float[] _letterTurns = new float[WordCount];
    private float _writtenAt;
    private readonly Vector2[] _path = new Vector2[Divisions + 1];
    private readonly float[] _pathLength = new float[Divisions + 1];
    private readonly Vector2[] _ribbon = new Vector2[193];
    private readonly Vector2[][] _cubes = [new Vector2[16], new Vector2[16], new Vector2[16]];

    private void PrepareWords()
    {
        if (DisplayServer.GetName() == "headless") return;
        _lettersInFlight = new Letter[WordCount];
        // A word shares one shaped run with its echoes and the copies on
        // other lanes. The vocabulary includes combat-specific health and gold.
        var runs = new Dictionary<string, (TextLine Layout, Vector2 Pen)>();
        var face = Typeface.Value;
        var origin = (face.GetAscent(TypeSize) - face.GetDescent(TypeSize)) * .5f;
        for (int i = 0; i < WordCount; i++)
        {
            string word = Word(i);
            if (!runs.TryGetValue(word, out var run))
            {
                var layout = new TextLine { Alignment = HorizontalAlignment.Left };
                layout.AddString(word, face, TypeSize);
                float width = face.GetStringSize(word, fontSize: TypeSize).X;
                run = (layout, new Vector2(-width * .5f, origin - layout.GetLineAscent()));
                runs.Add(word, run);
            }
            float x = Hash(i, 19), y = Hash(i, 26), z = Hash(i, 5);
            var tint = (i % 10) switch { 0 => Gold, 1 => Plum, 2 => Berry, 3 => Sea, _ => Ivory.Lerp(Jade, x) };
            var grid = new Vector2((i % 19 + x * .81f) / 19 - .5f, (i / 19 + y * .86f) / 24 - .5f);
            float r = .025f + Mathf.Pow((i + .5f) / WordCount, 1.04f);
            float phase = i % 4 * Mathf.Pi * .5f + r * 5.8f + (x - .5f) * (.119f + .25f * z);
            int hand = (i / PerLine % 2 == 0 ? 3 : 0) + (i % 3);
            _lettersInFlight[i] = new Letter(run.Layout, run.Pen, tint, x, y, z, r, phase, grid, hand);
        }
        _typeset = runs.Values.Select(run => run.Layout).ToArray();
    }

    private Vector2 Polygon(Vector2 center, float radius, int sides, int step, float turn, float u, float aspect)
    {
        float a = u * sides;
        int j = Mathf.FloorToInt(a);
        float pitch = step * Mathf.Tau / sides;
        var p = Dir(j * pitch + turn).Lerp(Dir((j + 1) * pitch + turn), a - j);
        return center + new Vector2(p.X * aspect, p.Y) * radius;
    }

    private void Geometry(int lane, float time)
    {
        // Equal *distance* on this projection, not equal amounts of an
        // arbitrary parameter: no piles of words at a foreshortened edge.
        int sign = lane % 2 == 0 ? -1 : 1;
        float turn = sign * (.31f + time * .29f) + lane * .93f;
        var center = Screen * new Vector2(.5f + sign * .254f, .49f + .068f * Mathf.Sin(turn));
        center += (Mid - _memoryHeart) * .17f;
        float h = Screen.Y;
        var cube = _cubes[sign < 0 ? 2 : 1];
        for (int k = 0; k <= Divisions; k++)
        {
            float u = k / (float)Divisions;
            Vector2 point;
            if (lane is 4 or 5)
            {
                int j = k * 16 / Divisions % 16;
                int next = (j + 1) % 16;
                float mix = (k % 6) / 6f;
                point = cube[j ^ (j >> 1)].Lerp(cube[next ^ (next >> 1)], mix);
            }
            else if (lane is 6 or 7)
            {
                float a = u * Mathf.Tau;
                var loop = new Vector2(Mathf.Sin(a) * .755f, Mathf.Sin(a * 2) * .33f);
                point = Screen * .5f + loop.Rotated(.36f * Mathf.Sin(turn) + sign * .33f) * h;
            }
            else if (lane is 8 or 9)
            {
                point = Polygon(center, .36f * h, 5, 2, turn, u, 1.01f);
            }
            else if (lane is 10 or 11)
            {
                point = Polygon(center, h * .405f, 6, 1, turn * .65f, u, .90f);
            }
            else point = Polygon(center, h * (lane < 2 ? .4f : .335f), lane < 2 ? 3 : 4, 1, turn, u, 1);
            _path[k] = point;
            if (k > 0) _pathLength[k] = _pathLength[k - 1] + point.DistanceTo(_path[k - 1]);
        }
    }

    private Vector2 Along(float phase, out Vector2 tangent)
    {
        float distance = Mathf.PosMod(phase, 1) * _pathLength[^1];
        int lo = 0, hi = Divisions;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) / 2;
            if (_pathLength[mid] < distance) lo = mid;
            else hi = mid;
        }
        var delta = _path[hi] - _path[lo];
        float run = Mathf.Max(.001f, _pathLength[hi] - _pathLength[lo]);
        tangent = delta / run;
        return _path[lo] + tangent * (distance - _pathLength[lo]);
    }

    // A continuous racetrack around the *screen*, including the four rounded
    // corners. The top and bottom bands never cross the actual green arena.
    private static Vector2 Border(Vector2 screen, float inset, float distance, out Vector2 tangent)
    {
        float r = screen.Y * .06f;
        var half = screen * .5f - Vector2.One * (inset + r);
        float bend = r * Mathf.Pi * .5f;
        float lap = 4 * (half.X + half.Y + bend);
        float s = Mathf.PosMod(distance, lap);
        Vector2 p = new(-half.X, -half.Y - r);
        tangent = Right;
        for (int j = 0; j < 4; j++)
        {
            float run = (j % 2 == 0 ? half.X : half.Y) * 2;
            if (s <= run) return screen / 2 + p + tangent * s;
            p += tangent * run;
            s -= run;
            var inward = new Vector2(-tangent.Y, tangent.X);
            var center = p + inward * r;
            if (s <= bend)
            {
                tangent = tangent.Rotated(s / r);
                return screen / 2 + center + new Vector2(tangent.Y, -tangent.X) * r;
            }
            p = center + tangent * r;
            tangent = inward;
            s -= bend;
        }
        return new Vector2(inset + r, inset);
    }

    private static float Perimeter(Vector2 screen, float inset)
    {
        float r = screen.Y * .06f;
        return (screen.X + screen.Y) * 2 - 8 * (inset + r) + Mathf.Tau * r;
    }

    private void Selvedge(Node2D c, float alpha)
    {
        if (alpha < .001f) return;
        for (int i = 0; i < 3; i++)
        {
            float inset = Screen.Y * (i == 0 ? .010f : i == 1 ? .042f : .067f);
            float length = Perimeter(Screen, inset);
            for (int j = 0; j < _ribbon.Length; j++)
                _ribbon[j] = Border(Screen, inset, length * (j / (float)(_ribbon.Length - 1)), out _);
            var shade = i == 1 ? Sea : Jade;
            c.DrawPolyline(_ribbon, A(shade, (i == 1 ? .34f : .22f) * alpha), i == 1 ? 1.8f : 1.1f, true);
            for (int j = 0; j < 20; j++)
            {
                var place = Border(Screen, inset, length * j / 20 + _world * (i == 1 ? -863 : 1075), out var dir);
                Line(c, place, place - dir * (i == 1 ? 42 : 24), A(i == 1 ? Ivory : Sea, alpha * .59f), 1.56f);
            }
        }
    }

    private void LeadWord(Node2D c, int lane, float phase, float direction, float alpha, Color hue)
    {
        float span = Mathf.Min(.09f, 85 / Mathf.Max(1, _pathLength[^1]));
        var lead = Along(phase, out _);
        var previous = lead;
        // Follow the bends instead of cutting across them with a straight tail.
        for (int j = 1; j <= 10; j++)
        {
            float t = j / 10f;
            var point = Along(phase - span * direction * t, out _);
            Line(c, previous, point, A(hue, alpha * (1.07f - t)), 3.1f - 1.4f * t);
            previous = point;
        }
        Light(c, lead, 21, A(hue, .86f * alpha));
        Star(c, lead, lane < 2 ? 6.7f : 5.4f, A(Ivory, .85f * alpha));
    }

    private void ProcessionsInFlight(Node2D c)
    {
        if (_lettersInFlight.Length == 0 || _world < 1.13f || _world >= SealAt - .09f) return;
        float t = _world;
        var canvas = c.GetCanvasItem();
        float delta = Mathf.Max(0, t - _writtenAt);
        _writtenAt = t;
        var screen = Screen;
        float h = screen.Y;
        var center = screen * .5f;
        var eye = screen * new Vector2(.31f, .44f) + (Mid - _memoryHeart) * .32f;
        float spiral = Ease((t - 1.95f) / 1.19f);
        float nebula = spiral * (1 - Ease((t - 3.34f) / 1.32f));
        Light(c, eye, h * .43f, A(new Color("54267d"), nebula * .67f));
        Light(c, eye, h * .22f, A(Sea, nebula * .53f));
        Light(c, eye, h * .069f, A(Ivory, nebula * .68f));
        float zoom = .71f + .41f * Mathf.Clamp((t - 1.62f) / 2.69f, 0, 1);
        float emerge = Ease((t - 1.14f) / .86f);
        float ribbon = Ease((t - 4.40f) / .67f) * (1 - Ease((t - (SealAt - 1.50f)) / .82f));
        Selvedge(c, ribbon);
        for (int lane = 0; lane < Processions; lane++)
        {
            if (t > 3.05f) Geometry(lane, t);
            float dir = lane % 2 == 0 ? -1 : 1;
            float pace = ((lane * 7) % 5) * .036f + .291f;
            float progress = (t - 3.62f) * pace * dir + lane * .253f;
            float inset = h * (lane < 2 ? .026f : .054f);
            float lap = Perimeter(screen, inset);
            float travel = (t - 4.5f) * (lane < 2 ? 1100 : -894);
            bool primary = lane < 2 || lane >= 10;
            var thread = lane % 2 == 0 ? new Color("5bdbc1") : new Color("9bb2ff");
            if (t > 3.20f && t < SealAt - .73f)
            {
                float line = Ease((t - 3.18f) / 1.25f) * (1 - Ease((t - (SealAt - 1.60f)) / .85f));
                if (lane < 4) line *= 1 - Ease((t - 4.40f) / .67f);
                if (line > .002f)
                {
                    c.DrawPolyline(_path, A(primary ? thread : lane % 3 == 0 ? Plum : Sea, (primary ? .33f : .087f) * line),
                        primary ? 1.81f : 1.1f, true);
                    if (primary)
                    {
                        LeadWord(c, lane, progress, dir, line, thread);
                        LeadWord(c, lane, progress + .5f, dir, line, thread);
                    }
                }
            }
            for (int j = 0; j < PerLine; j++)
            {
                int id = lane * PerLine + j;
                ref readonly var letter = ref _lettersInFlight[id];
                float z = letter.Light;
                float show = Ease((t - 1.16f - z * .42f) / .64f);
                if (show <= .001f) continue;
                float a = letter.Phase - (t - Inhale) * 1.16f;
                float r = letter.Radius;
                var cloud = center + letter.Grid * screen + Dir(t * 1.6f + id) * letter.Jitter * 31;
                var disk = Dir(a) * (h * r * .91f);
                disk.Y = disk.Y * .67f + (letter.Jitter - .5f) * h * .052f;
                var pos = cloud.Lerp(eye + disk.Rotated(-.34f) * zoom, spiral);
                pos = _brain.Lerp(pos, show);
                float turn = spiral * .39f * Mathf.Sin(a);
                float size = Mathf.Lerp(15 + 26 * z * z, 10 + 11 * z + 6 * r, spiral);
                float alpha = show * emerge * (.25f + .64f * z * z + spiral * (.38f - .32f * r));
                var tint = letter.Tone;
                float shift = Ease((t - 3.06f - .54f * letter.Seed) / 1.04f);
                float band = lane < 4 ? Ease((t - 4.28f - .42f * letter.Jitter) / .80f) : 0;
                float collect = Ease((t - (SealAt - 1.57f) - .51f * letter.Seed) / .93f);
                var velocity = Vector2.Zero;
                if (shift > .0001f)
                {
                    var q = Along(j / (float)PerLine + progress, out var along);
                    float space = _pathLength[^1] / PerLine;
                    float fit = TypeSize * space / (6 - letter.Pen.X * 2);
                    float trajectorySize = Mathf.Clamp(Mathf.Min(12 + z * 13, fit), 9, 25);
                    if (band > 0)
                    {
                        float f = (j + lane % 2 * PerLine) / (PerLine * 2f);
                        var perimeter = Border(screen, inset, lap * f + travel, out var forward);
                        q = q.Lerp(perimeter, band);
                        along = along.Lerp(forward, band);
                        float slot = TypeSize * (lap / (2 * PerLine) - 6) / Mathf.Max(1, -letter.Pen.X * 2);
                        trajectorySize = Mathf.Lerp(trajectorySize, Mathf.Min(lane < 2 ? 23 : 15, slot), band);
                        tint = tint.Lerp(lane < 2 ? RimGreen : RimOrange, .43f * band);
                    }
                    pos = pos.Lerp(q, shift);
                    float heading = Mathf.Atan2(along.Y, along.X);
                    if (heading > Mathf.Pi / 2) heading -= Mathf.Pi;
                    if (heading < -Mathf.Pi / 2) heading += Mathf.Pi;
                    turn = Mathf.LerpAngle(turn, heading, shift);
                    velocity = along * Mathf.Lerp(dir, lane < 2 ? 1 : -1, band);
                    size = Mathf.Lerp(size, trajectorySize, shift);
                    if (primary) tint = tint.Lerp(thread, .68f * shift * (1 - band));
                    float intensity = primary ? .51f + z * .31f : .17f + z * .25f;
                    alpha = Mathf.Lerp(alpha, Mathf.Lerp(intensity, lane < 2 ? .89f : .59f, band), shift);
                }
                if (collect > 0)
                {
                    if (collect >= 1) continue;
                    var target = _palms[letter.Palm];
                    var b = pos + velocity * 281;
                    var d = target + Dir(_angles[letter.Palm]) * 134;
                    var path = pos.BezierInterpolate(b, d, target, collect);
                    velocity = pos.BezierDerivative(b, d, target, collect).Normalized();
                    pos = path;
                    size *= 1 - .78f * collect;
                    alpha *= 1 - Ease((collect - .70f) / .30f);
                    tint = tint.Lerp(Gold, collect);
                }
                // Carry the previous tangent through a corner instead of
                // flipping the whole word on the first frame past vertical.
                float prior = _letterTurns[id];
                float limit = delta * 14;
                turn = _letterTurns[id] = prior + Mathf.Clamp(Mathf.AngleDifference(prior, turn), -limit, limit);
                if (pos.X < -87 || pos.X > screen.X + 87 || pos.Y < -45 || pos.Y > screen.Y + 45) continue;
                float distance = (pos - center).Length();
                alpha *= .06f + .94f * Ease((distance - 241) / 123);
                if (alpha < .024f) continue;
                if (nebula > .006f)
                {
                    var wisp = pos + Dir(id * 2.4f + t) * (7 + letter.Jitter * 78);
                    c.DrawCircle(wisp, .76f + z, A(tint, nebula * (.09f + .51f * letter.Jitter)));
                    if (id % 4 == 1) Light(c, pos, 58 + z * 48, A(tint, nebula * .105f));
                }
                if (shift > .03f && (id % 3 == 0 || collect > .01f))
                {
                    Line(c, pos - velocity * (17 + 22 * z + 34 * collect), pos,
                        A(tint, alpha * shift * .39f), 1.22f);
                }
                var stretch = Vector2.One * (size / TypeSize);
                if (band > .23f && collect < .62f)
                {
                    float haze = alpha * band * (1 - collect);
                    c.DrawSetTransform(pos - velocity * 18, turn, stretch);
                    letter.Layout.Draw(canvas, letter.Pen, A(tint, haze * .071f));
                    c.DrawSetTransform(pos - velocity * 8, turn, stretch);
                    letter.Layout.Draw(canvas, letter.Pen, A(tint, haze * .145f));
                }
                c.DrawSetTransform(pos, turn, stretch);
                letter.Layout.Draw(canvas, letter.Pen, A(tint, alpha));
                c.DrawSetTransform(Vector2.Zero);
            }
        }
    }
}
