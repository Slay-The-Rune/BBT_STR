using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private bool _recess;
    private readonly float[] _pressure = [0, 0];
    private readonly bool[] _landed = [false, false];
    private readonly List<Task> _contacts = [];
    private float _beatTime = -2, _launch = -1, _spread, _curl;
    private Vector2 _kickedFrom, _landing;
    private int _hitMask;
    private bool _protected;
    private KnowledgeTempo? _tempo;
    private BackBufferCopy? _palmCopy;
    private ShaderMaterial? _shade;

    private void Depth()
    {
        if (_spread <= .001f || _lens == null) return;
        if (_shade == null)
        {
            _shade = new ShaderMaterial { Shader = new Shader { Code = KnowledgeFire.Palm } };
            _shade.SetShaderParameter("size", Screen);
            _lens.Material = _shade;
            _lens.ZIndex = 66;
            _lens.Show();
            // The monochrome pass above the hand must sample its shaded wrist.
            _palmCopy = new BackBufferCopy { CopyMode = BackBufferCopy.CopyModeEnum.Viewport, ZAsRelative = false, ZIndex = 177 };
            _room.AddChild(_palmCopy);
        }
        _shade.SetShaderParameter("center", _grip / Screen);
        _shade.SetShaderParameter("spread", _spread);
        _shade.SetShaderParameter("clasp", _curl);
    }

    private async Task Presses()
    {
        _vision = Vision.Seal;
        _tempo = new KnowledgeTempo();
        _formation = 1;
        _recess = true;
        _arena.SetDefaultChromeVisible(false);
        foreach (var soul in _arena.Souls) soul.SetDrawAboveWorldVfx(true);
        var third = 2 * KnowledgeRules.HalfBeat;
        Fx("snd_heavyswing", .39f, .68f);
        while (Live)
        {
            _beatTime = _tempo.Time;
            _memoryHeart = P;
            if (_beatTime >= third) break;
            for (int i = 0; i < 2; i++)
            {
                var since = _beatTime - i * KnowledgeRules.HalfBeat;
                _pressure[i] = Mathf.SmoothStep(-.095f, .028f, since) * (1 - Mathf.SmoothStep(.059f, .153f, since));
                if (since < 0 || _landed[i]) continue;
                _landed[i] = true;
                Contact(i);
            }
            Recoil();
            // The moving seam must never leave the heart outside the drawing.
            for (int i = 0; i < 2; i++)
            {
                if (_pressure[i] <= 0 || !KnowledgeRules.Crushed(Box, Size.Y, i)) continue;
                var clearance = Math.Abs(P.X - Mid.X) + 21;
                _pressure[i] = Math.Min(_pressure[i], Sat((Mid.X - clearance) / (Mid.X + 1)));
            }
            PoseHands(_beatTime);
            Paint();
            await Step();
            if (!Live) return;
            _world += _dt;
            _night += _dt;
            _tempo.Advance(_dt);
        }
        if (!Live) return;
        _pressure[0] = _pressure[1] = 0;
        _recess = false;
        _arena.SetDefaultChromeVisible(true);
        _beatTime = third;
        PoseHands(third);
        Paint();
        Fx("heavier_impact", .56f, .85f);
        if (!Live) return;
        // Submit the final joint transforms before pausing the scene tree.
        _rig?.FinishGrip();
    }

    private void Contact(int hit)
    {
        if (hit == 0 && _me != null) _protected = DanmakuInvulnerability.IsInvulnerable(_me.Creature);
        Fx(hit == 0 ? "impact" : "snd_punchmed", hit == 0 ? .43f : .52f, hit == 0 ? 1.09f : .99f);
        if (_me == null || _me.Creature.IsDead) return;
        if (Soul == null || !KnowledgeRules.Crushed(Box, Size.Y, hit))
        {
            if (DanmakuBulletResolveAction.UsesActionQueue)
                _contacts.Add(DanmakuBulletResolveAction.ResolveContactAsync(_me.Creature, _enemy, 0,
                    "knowledge.press", (uint)hit, reportMiss: true));
            return;
        }
        _kickedFrom = P;
        _landing = KnowledgeRules.Eject(P, Size, hit);
        _launch = _beatTime;
        _hitMask |= 1 << hit;
        var ownProtection = hit == 1 && (_hitMask & 1) != 0 && !_protected;
        _contacts.Add(DanmakuBulletResolveAction.ResolveContactAsync(_me.Creature, _enemy, _damage,
            "knowledge.press", (uint)hit, ignoreInvulnerability: ownProtection, reportMiss: true));
    }

    private void Recoil()
    {
        if (_launch < 0 || Soul is not { } soul) return;
        var u = Sat((_beatTime - _launch) / .129f);
        var p = _kickedFrom.Lerp(_landing, 1 - Mathf.Pow(1 - u, 3));
        soul.Node.Position += p - P;
        soul.ClampIntoPlayable();
        if (u >= 1) _launch = -1;
    }

    private void PoseHands(float time)
    {
        var rise = Ease((time - .137f) / .145f);
        var third = KnowledgeRules.HalfBeat * 2;
        _spread = Ease((time - .126f) / .148f);
        _curl = .65f * Ease((time - .345f) / (third - .345f));
        _grip = Corner + P + Down * 16;
        for (int i = 0; i < 6; i++)
        {
            int side = i < 3 ? 1 : -1;
            var row = i % 3;
            var t = Ease((_formation - (row == 1 ? 0 : row == 2 ? .09f : .16f)) / .82f);
            var pos = Center + new Vector2(side * Screen.X * .56f, Screen.Y * (row == 0 ? .42f : row == 1 ? -.22f : .18f));
            var scale = 1.8f;
            float rotation, alpha = t;
            if (row == 0)
            {
                var rest = Center + new Vector2(side * 233, 360 + Mathf.Sin(_world * 2 + i) * 13);
                pos = pos.Lerp(rest, t);
                rotation = -Mathf.Pi * .5f - side * .33f;
                scale = 2.49f;
                if (i == 0)
                {
                    scale = Mathf.Lerp(2.49f, 6.3f, rise);
                    rotation = Mathf.LerpAngle(rotation, -1.34f - _curl * .12f, rise);
                    var sink = Ease((time + .10f) / .26f);
                    var from = pos.Lerp(Center + new Vector2(57, Screen.Y * .58f), sink);
                    pos = from.Lerp(_grip + new Vector2(44, 119), rise);
                    alpha *= 1 - .90f * sink * (1 - Ease((time - .226f) / .067f));
                }
                else alpha *= 1 - Ease((time - .09f) / .265f);
            }
            else
            {
                var high = row == 1;
                var squeeze = _pressure[high ? 0 : 1];
                var ready = Ease((time + (high ? 1.25f : .94f)) / .55f);
                var edge = high ? -108 : 108;
                scale = high ? 2.45f : 2.40f;
                var seam = Mid.X - squeeze * (Mid.X + 1);
                var x = seam + Mathf.Lerp(182, high ? 83 : 51, ready);
                var y = edge + Mathf.Sin(_world * 2.7f + i) * 9 * (1 - squeeze);
                pos = pos.Lerp(Center + new Vector2(side * x, y + 95), t);
                rotation = -Mathf.Pi * .5f - side * (.41f - .34f * ready - .07f * squeeze);
                alpha *= 1 - Ease((time - (high ? .07f : .26f)) / .149f);
            }
            _wrists[i] = pos;
            _palms[i] = pos + Dir(rotation) * (scale * 26);
            _angles[i] = rotation;
            _scales[i] = scale;
            _fades[i] = alpha;
        }
        _rig?.Hands(_wrists, _angles, _scales, _fades, _spread, _curl, time < .27f);
        Depth();
    }

    private void PressureShape()
    {
        if (!_recess) return;
        var width = Size.X;
        var height = Size.Y;
        var a = KnowledgeRules.Edge(height, 0);
        var b = KnowledgeRules.Edge(height, 1);
        var border = _arena.CurrentFrameThickness;
        var l = -border * .5f;
        var r = width - l;
        var top = _pressure[0] * (Mid.X + 1);
        var bottom = _pressure[1] * (Mid.X + 1);
        Vector2[] outline = [
            new(l+top,l),new(r-top,l),new(r-top,a-8),new(r,a+6),
            new(r,b-6),new(r-bottom,b+8),new(r-bottom,height-l),
            new(l+bottom,height-l),new(l+bottom,b+8),new(l,b-6),new(l,a+6),new(l+top,a-8)
        ];
        _ink.DrawColoredPolygon(outline, DanmakuArena.FrameInteriorFill);
        for (int i = 0; i < outline.Length; i++)
        {
            var p = outline[i];
            var q = outline[(i + 1) % outline.Length];
            _ink.DrawLine(p, q, DanmakuArena.FrameGreen, border);
            _ink.DrawRect(new Rect2(p - Vector2.One * (border / 2), Vector2.One * border), DanmakuArena.FrameGreen);
        }
        for (int n = 0; n < 2; n++)
        {
            var until = _beatTime - n * KnowledgeRules.HalfBeat;
            var sweep = 1 - Sat(Math.Abs(until + .73f) / .19f);
            var danger = Ease((until + 1.24f) / .38f) * (1 - Ease((until + .065f) / .085f)) *
                (.47f + .53f * Mathf.Max(sweep, Ease((until + .35f) / .25f)));
            if (danger < .01f) continue;
            var low = n == 0 ? 0 : b;
            var high = n == 0 ? a : height;
            for (int side = 0; side < 2; side++)
            {
                var dir = side == 0 ? 1 : -1;
                var origin = Right * (side * width + dir * _pressure[n] * Mid.X);
                for (int j = 0; j < 8; j++)
                    _ink.DrawRect(new Rect2(origin + new Vector2(dir == 1 ? j * 9 : -(j + 1) * 9, low),
                        new Vector2(9, high - low)), A(Berry, (.21f - .024f * j) * danger));
                var edgeX = origin + Right * dir * 2;
                Line(_ink, edgeX + Down * low, edgeX + Down * high, A(Gold, danger), 5);
                for (int j = 0; j < 3; j++)
                {
                    var x = Mathf.PosMod(_world * 63 + j * 17, 51);
                    var m = edgeX + new Vector2(dir * x, (low + high) * .5f);
                    var shade = A(Gold, danger * (1 - x / 56));
                    Line(_ink, m - Down * 14, m + Right * dir * 12, shade, 2.4f);
                    Line(_ink, m + Down * 14, m + Right * dir * 12, shade, 2.4f);
                }
            }
        }
        if (_launch >= 0)
        {
            var v = P - _kickedFrom;
            for (int k = 0; k < 8; k++)
                _ink.DrawCircle(P - v * (1 - k / 8f), 6 + k * .7f, A(Berry, .025f * k));
        }
    }
}
