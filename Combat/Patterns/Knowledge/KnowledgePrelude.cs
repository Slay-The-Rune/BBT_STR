using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private KnowledgeSutra? _prayer;
    private const string PreludeSite = "knowledge.sutra";
    private const string PreludeEndSite = "knowledge.sutra.end";
    private readonly List<DanmakuGrazeTarget> _prayerGraze = [];
    private readonly Rect2[] _nearby = new Rect2[KnowledgeSutra.Rounds * 2 + 1];
    private bool _preludeClosed;
    private int _preludeHits;
    private UInt128 _seenGroups;
    private bool _charging, _detonated;
    private int _lifted, _splashes, _nextChime;

    private void StartPrelude()
    {
        _prayer ??= new KnowledgeSutra();
        foreach (var soul in _arena.Souls) soul.SetDrawAboveWorldVfx(true);
        // Keep one grazing voice for the group of flying signs and another
        // for its brush. A disappearing letter cannot leave an invisible graze.
        for (int i = 0; i < _nearby.Length; i++)
        {
            int group = i;
            _nearby[group] = Outside;
            var target = new DanmakuGrazeTarget
            {
                GrazePoints = 1.15f, GetHitbox = () => _nearby[group], OnFirstGraze = BrushGraze
            };
            _prayerGraze.Add(target);
            Field.RegisterGrazeTarget(target);
        }
    }

    private void EndPrelude()
    {
        foreach (var target in _prayerGraze) Field.UnregisterGrazeTarget(target);
        _prayerGraze.Clear();
        _prayer = null;
        if (GodotObject.IsInstanceValid(_leafClip)) _leafClip!.Hide();
        foreach (var eye in _eyes)
            if (GodotObject.IsInstanceValid(eye)) eye!.Hide();
        if (GodotObject.IsInstanceValid(_front)) _front.QueueRedraw();
    }

    private static readonly Rect2 Outside = new(-4096, -4096, 1, 1);

    private void SampleGrazes(KnowledgeSutra page, Vector2 heart)
    {
        Array.Fill(_nearby, Outside);
        Span<float> nearest = stackalloc float[KnowledgeSutra.Rounds * 2 + 1];
        nearest.Fill(float.PositiveInfinity);
        foreach (var mark in page.Letters)
        {
            if (!mark.Active) continue;
            int group = mark.Round * 2 + (mark.Nib ? 1 : 0);
            float distance = mark.Position.DistanceSquaredTo(heart);
            if (distance >= nearest[group]) continue;
            nearest[group] = distance;
            var half = Vector2.One * (mark.Nib ? 9 : 8.5f);
            _nearby[group] = new Rect2(Mid + mark.Position - half, 2 * half);
        }
    }

    private void Prelude()
    {
        if (_prayer is not { } page) return;
        var box = Box;
        var at = box.GetCenter() - Mid;
        _seenGroups |= page.Advance(_world, at, box.Size / 2);
        Gazes(page.Time, at);
        Sing(page.Time);
        if (_me == null || _me.Creature.IsDead || _preludeClosed) return;
        if (Soul != null && page.ContactKey >= 0 &&
            !DanmakuInvulnerability.IsInvulnerable(_me.Creature) && page.ClaimContact())
        {
            _preludeHits = page.ResolvedCount;
            _contacts.Add(DanmakuBulletResolveAction.ResolveContactAsync(_me.Creature, _enemy,
                _damage, PreludeSite, (uint)page.ContactKey));
        }
        SampleGrazes(page, at);
        if (_world < KnowledgeSutra.Clear) return;
        _preludeClosed = true;
        if (DanmakuBulletResolveAction.UsesActionQueue)
            _contacts.Add(DanmakuBulletResolveAction.ResolveContactAsync(_me.Creature, _enemy,
                0, PreludeEndSite, 0, reportMiss: true));
    }

    private void BrushGraze()
    {
        if (_prayer == null || _world < _nextGraze) return;
        _nextGraze = _world + .14f;
        Fx("graze", .28f, 1);
    }

    private void Sing(float time)
    {
        if (_lifted < KnowledgeSutra.Rounds && time >= KnowledgeSutra.StartOf(_lifted))
        {
            Fx("snd_swing", .142f, 1.14f + _lifted * .03f);
            _lifted++;
        }
        if (_splashes < KnowledgeSutra.Rounds && time >= KnowledgeSutra.StartOf(_splashes) + KnowledgeSutra.Strike)
        {
            Fx("snd_smallswing", .28f, 1.12f);
            _splashes++;
        }
        if (!_charging && time >= KnowledgeSutra.Hold)
        {
            _charging = true;
            Fx("paper_rise", .28f, 1.32f);
        }
        if (!_detonated && time >= KnowledgeSutra.Burst)
        {
            _detonated = true;
            Fx("heavier_impact", .33f, 1.23f);
            Fx("soulapart", .19f, .90f);
        }
        bool last = _nextChime == DeathOrder.Length - 1;
        if (_nextChime < DeathOrder.Length && time >= Deaths[DeathOrder[_nextChime]] + (last ? .33f : .08f))
        {
            Fx("snd_bell_bounce_short", last ? .155f : .14f, .72f);
            _nextChime++;
        }
    }
}
