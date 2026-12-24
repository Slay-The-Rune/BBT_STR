using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private readonly List<string> _lines = [];
    private readonly List<string> _privateLines = [];
    private readonly Vector2[] _orbit = new Vector2[81];

    // These words are paint. Never publish them to the host, persist them, look
    // ahead into reward pools, or seed gameplay from their number or language.
    private void GatherWords()
    {
        _lines.AddRange([T("past"), T("now"), T("future"), T("offer"), T("which"), T("you")]);
        try
        {
            if (_me == null) return;
            foreach (var e in CombatManager.Instance.History.CardPlaysFinished.TakeLast(14))
                if (e.CardPlay.Card.Owner == _me) _lines.Add(e.CardPlay.Card.Title);
            foreach (var floor in _me.RunState.MapPointHistory.SelectMany(act => act).TakeLast(12))
            {
                foreach (var room in floor.Rooms)
                {
                    if (room.ModelId == null) continue;
                    var title = ModelDb.GetByIdOrNull<AbstractModel>(room.ModelId) switch
                    {
                        EncounterModel encounter => encounter.Title,
                        EventModel story => story.Title,
                        _ => null
                    };
                    if (title != null) _lines.Add(title.GetFormattedText());
                }
                var mine = floor.PlayerStats.FirstOrDefault(e => e.PlayerId == _me.NetId);
                if (mine == null) continue;
                foreach (var option in mine.EventChoices)
                    if (option.Title != null) _lines.Add(option.Title.GetFormattedText());
                foreach (var option in mine.RelicChoices)
                    if (!option.wasPicked && ModelDb.GetByIdOrNull<RelicModel>(option.choice) is { } relic)
                        _lines.Add("× " + relic.Title.GetFormattedText());
                foreach (var option in mine.CardChoices)
                    if (!option.wasPicked && option.Card?.Id is { } id && ModelDb.GetByIdOrNull<CardModel>(id) is { } card)
                        _lines.Add("× " + card.Title);
            }
            var p = SaveManager.Instance.Progress;
            if (p.TotalPlaytime > 0) _privateLines.Add(T("time") + "  " + p.TotalPlaytime / 60 + " min");
            if (p.EnemyStats.TryGetValue(_enemy.Id, out var battles))
            {
                _privateLines.Add(T("win") + "  " + battles.TotalWins);
                if (battles.TotalLosses > 0) _privateLines.Add(T("loss") + "  " + battles.TotalLosses);
            }
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn("Incomplete local text for Knowledge Demon: " + ex.GetType().Name);
        }
    }

    private Vector2 Orbit(Vector2 center, float angle, float radius, float height, float turn) =>
        center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * height).Rotated(turn) * radius;

    private Vector2 LinePointer() => Mid + new Vector2(_scene == Vision.Chase ?
        -124 + 123 * Ease(_elapsed / 1.84f) : 0, -304 + (_scene == Vision.Blank ? 13 * Mathf.Sin(_last * Mathf.Pi) : 0));

    private void Universe()
    {
        var world = Mid;
        var stopping = _scene == Vision.Stop;
        var spin = _clock * .14f + _stopped * 1.65f;
        var surge = Sat(_density);
        var ink = new Color("071920");
        if (surge > .001f)
        {
            _sky.DrawRect(new Rect2(Sight - Screen, Screen * 2), A(new Color("020912"), surge));
            Light(_sky, world, 1050, A(new Color("075f51"), .64f * surge));
            Light(_sky, world, 514, A(new Color("09775d"), surge));
            for (int i = 0; i < 245; i++)
            {
                var a = i * 2.4f + spin * (i % 3 + 1) * .14f;
                var r = 165 + Mathf.PosMod(i * 217 - 55 * spin, 1000);
                var p = world + Dir(a) * r;
                if (i % 19 == 0) Star(_sky, p, 5 + i % 8, A(Ivory, surge * .81f));
                else Line(_sky, p, p + Dir(a + 1.7f) * (stopping ? 15 : 2), A(Sea, surge * .45f));
            }

            for (int h = 0; h < 6; h++)
            {
                var angle = h * Mathf.Pi / 6 + spin * .09f;
                var radius = (345 + h * 48) * (.68f + .32f * surge);
                var k = .48f + h * .06f;
                for (int i = 0; i < _orbit.Length; i++)
                    _orbit[i] = Orbit(world, i * Mathf.Tau / (_orbit.Length - 1), radius, k, angle);
                _sky.DrawPolyline(_orbit, A(h % 2 == 0 ? Sea : Gold, surge * .3f), 1.35f, true);
            }
            Ring(_sky, world, 344, A(Gold, .82f * surge), 2);
            Ring(_sky, world, 338, A(Gold, .49f * surge));
            Ring(_sky, world, 369, A(Sea, .54f * surge));
            Rays(_sky, world, 344, 367, 120, spin * .32f, A(Gold, .67f * surge), 5);
            for (int i = 0; i < 12; i++)
            {
                var a = i * Mathf.Pi / 6 - spin * .21f;
                var p = world + Dir(a) * 339;
                Line(_sky, p, world + Dir(a + 5 * Mathf.Pi / 6) * 339, A(Gold, .45f * surge), 1.6f);
                Diamond(_sky, p, 8, A(Gold, surge));
                Ring(_sky, p, 95, A(Jade, .39f * surge));
            }

            for (int i = 0; i < 91; i++)
            {
                float a = i * 2.39996f + spin * (.65f + i % 8 * .08f);
                var r = 289 + Mathf.PosMod(i * 141 - 61 * spin, 625);
                var pos = world + Dir(a) * r;
                if (pos.X < -904 || pos.X > 1230 || pos.Y < -365 || pos.Y > 715) continue;
                _sky.DrawSetTransform(pos, a + (Mathf.Sin(a) < 0 ? 1 : -1) * Mathf.Pi / 2);
                Text(_sky, Vector2.Zero, _lines[i % _lines.Count], i % 6 == 0 ? 26 : 16,
                    A(i % 3 == 0 ? Ivory : Sea, (i % 6 == 0 ? .8f : .45f) * surge), 196);
            }
            _sky.DrawSetTransform(Vector2.Zero);
            for (int j = 0; j < 5; j++)
            {
                var y = Mathf.PosMod(j * 156 + 18 * _clock, 793) - 388;
                foreach (int side in new[] { -1, 1 })
                {
                    var x = (510 + (j % 3) * 111) * side;
                    var p = world + new Vector2(x, y);
                    var index = 2 * j + (side + 1) / 2;
                    var str = stopping && index < _privateLines.Count ? _privateLines[index] : _lines[(index + 6) % _lines.Count];
                    Text(_sky, p, str, 25, A(Ivory, .88f * surge), 308, true);
                }
            }

            // The one line that slips past the pointing finger survives every
            // input branch, including a completely still SOUL and an unused blade.
            var missing = _scene >= Vision.Blank;
            var target = Mid - Down * 332;
            var scroll = stopping ? Sat(_stopped * 2) : missing ? 1 : 0;
            var caption = target + Right * (-350 * scroll);
            _sky.DrawRect(new Rect2(target - new Vector2(211, 28), new Vector2(422, 56)), A(ink, .94f * surge));
            Line(_sky, target + new Vector2(-210, 26), target + new Vector2(210, 26), A(Gold, surge));
            Text(_sky, caption, T("passage"), 29, A(Ivory, (1 - scroll) * surge), 386);
            Diamond(_sky, target + Down * 26, 9, A(Gold, surge));
            if (_scene is Vision.Chase or Vision.Stop or Vision.Blank)
            {
                var finger = LinePointer();
                var wrist = _rig?.Point("hand_2_a") ?? (finger + new Vector2(181, 54));
                var last = wrist;
                var far = new Vector2(Sight.X + Screen.X * .56f, wrist.Y - 193);
                for (int i = 1; i <= 38; i++)
                {
                    var q = wrist.BezierInterpolate(wrist + new Vector2(280, 37),
                        far + new Vector2(-340, 295), far, i / 38f);
                    var normal = (q - last).Normalized().Orthogonal();
                    Line(_sky, last, q, new Color("464242"), 45);
                    Line(_sky, last + normal * 5, q + normal * 5, new Color("615d5e"), 25);
                    Line(_sky, last - normal * 12, q - normal * 12, new Color("6c686c"), 3);
                    if (i % 7 == 0) Line(_sky, q - normal * 21, q + normal * 19, Gold, 3);
                    last = q;
                }
                Light(_sky, finger, 25, Gold);
                Star(_sky, finger, 21, Ivory);
            }
            if (missing) Ring(_sky, target, 64 * Ease(_last), A(Ivory, (1 - _last) * surge), 3);
            return;
        }

        if (_scene is Vision.Prophecy or Vision.Prayers or Vision.Ash or Vision.Carry)
        {
            var c = Mid - Down * 318;
            var tone = _scene == Vision.Ash ? Berry : Gold;
            Light(_sky, c, 503, A(Gold, .47f * _carry));
            Ring(_sky, c, 328, A(tone, .63f * _carry), 3);
            Ring(_sky, c, 320, A(tone, .54f * _carry));
            Rays(_sky, c, 335, 390, 108, _clock * .09f, A(tone, .69f * _carry), 3);
            for (int i = 0; i < 14; i++)
            {
                var p = c + Dir(_clock * .06f + i * Mathf.Tau / 14) * 160;
                Ring(_sky, p, 171, A(tone, .23f * _carry));
            }
        }
    }

    private void Torrent()
    {
        var stop = _scene == Vision.Stop;
        var time = _clock + _stopped * 3.8f;
        for (int i = 0; i < 8; i++)
        {
            var p = Mid + Dir(i * Mathf.Pi / 4 + time * .24f) * 75;
            Ring(_ink, p, 84, A(Jade, .25f));
        }
        for (int i = 0; i < 43; i++)
        {
            var p = Mid + Dir(i * 2.4f + time * .31f) * (20 + Mathf.PosMod(i * 41 - time * 54, 136));
            Text(_ink, p, _lines[i % _lines.Count], 16, A(Sea, stop ? .14f : .27f), 73);
        }
        for (int i = 0; i < 22; i++)
        {
            var a = Dir(i * 2.4f);
            var u = Mathf.PosMod(i * .331f + _clock * .48f, 1);
            var p = Mid + a * 153 * u;
            Heart(_ink, p, 16, A(i % 2 == 0 ? Gold : Ivory, (stop ? .19f : .52f) * (1 - u * u)),
                Ease((u - .62f) * 4) * 11);
        }
        if (_scene == Vision.Chase)
        {
            var dir = (Mid - P).Normalized();
            if (dir == Vector2.Zero) dir = Vector2.Up;
            var q = P + dir * (1 - Ease(_near)) * 112;
            Light(_ink, q, 57, Sea);
            Heart(_ink, q, 31, Sea);
            Ring(_ink, P, 41, A(Sea, .7f), 3, -Mathf.Pi / 2, _near * Mathf.Tau);
            if (_teaching)
            {
                var f = Ease((_elapsed - 3.4f) / .45f);
                for (int i = 0; i < 12; i++)
                    Heart(_ink, P + Dir(i * Mathf.Tau / 12) * (90 - 65 * f), 20, A(Ivory, 1 - f), f * 16);
                Heart(_ink, q.Lerp(P, f), 34, Sea);
            }
        }
        if (_scene == Vision.Blank && DanmakuCyanSoulGameplay.Cuts is { FullChain: true } && _last > .45f)
        {
            for (int i = 0; i < 5; i++)
                Line(_ink, Mid + Dir(i * Mathf.Tau / 5) * 134,
                    Mid + Dir((i + 2) * Mathf.Tau / 5) * 134, A(Sea, Mathf.Sin((_last - .45f) * 5.7f)), 3);
        }
    }
}
