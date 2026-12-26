using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private KnowledgeVespers? _prayer;
    private const string PreludeSite = "knowledge.vespers";
    private const string PreludeEndSite = "knowledge.vespers.end";
    private readonly List<DanmakuGrazeTarget> _prayerGraze = [];
    private readonly Rect2[] _nearby = new Rect2[KnowledgeVespers.Groups];
    private bool _preludeClosed;
    private int _preludeHits, _seenGroups;
    private int _soundGates, _soundLocks, _soundWheels;
    private int _nextChime;
    private float _nextWind;

    private void StartPrelude()
    {
        _prayer = new KnowledgeVespers();
        foreach (var soul in _arena.Souls) soul.SetDrawAboveWorldVfx(true);
        // A whole curtain has a single grazing voice, even when several
        // adjacent pearls pass through the graze mask on the same frame.
        for (int i = 0; i < _nearby.Length; i++)
        {
            int group = i;
            _nearby[group] = Outside;
            var target = new DanmakuGrazeTarget
            {
                GrazePoints = 1.15f, GetHitbox = () => _nearby[group], OnFirstGraze = PearlGraze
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
        if (GodotObject.IsInstanceValid(_front)) _front.QueueRedraw();
    }

    private static readonly Rect2 Outside = new(-4096, -4096, 1, 1);

    private void SampleGrazes(KnowledgeVespers pattern, Vector2 heart)
    {
        Array.Fill(_nearby, Outside);
        Span<float> nearest = stackalloc float[KnowledgeVespers.Groups];
        nearest.Fill(float.PositiveInfinity);
        foreach (var bead in pattern.Beads)
        {
            if (!bead.Active) continue;
            float distance = bead.Center.DistanceSquaredTo(heart);
            if (distance >= nearest[bead.Group]) continue;
            nearest[bead.Group] = distance;
            var half = Vector2.One * bead.Radius;
            _nearby[bead.Group] = new Rect2(Mid + bead.Center - half, 2 * half);
        }
        for (int i = 0; i < pattern.Imprints; i++)
        {
            var v = KnowledgeVespers.Verses[i];
            if (!KnowledgeVespers.Firing(_world - v.At)) continue;
            var point = pattern.Stamp(i) + Mid;
            _nearby[KnowledgeVespers.RecallBase + i] = v.Horizontal
                ? new Rect2(0, point.Y - 7.5f, Size.X, 15)
                : new Rect2(point.X - 7.5f, 0, 15, Size.Y);
        }
    }

    private void Prelude()
    {
        if (_prayer is not { } pattern) return;
        var box = Box;
        var at = box.GetCenter() - Mid;
        int contacts = pattern.Advance(_world, at, box.Size / 2);
        _seenGroups |= contacts;
        SampleGrazes(pattern, at);
        Sing(pattern);

        if (_me == null || _me.Creature.IsDead || _preludeClosed) return;
        if (Soul != null && pattern.ContactKey >= 0 &&
            !DanmakuInvulnerability.IsInvulnerable(_me.Creature) && pattern.ClaimContact())
        {
            _preludeHits = pattern.ResolvedCount;
            _contacts.Add(DanmakuBulletResolveAction.ResolveContactAsync(_me.Creature, _enemy,
                _damage, PreludeSite, (uint)pattern.ContactKey));
        }
        // Each peer queues one end marker after its own actual contacts. The
        // barrier therefore does not need to predict another SOUL's hit count.
        if (_world < 8.10f) return;
        _preludeClosed = true;
        if (DanmakuBulletResolveAction.UsesActionQueue)
            _contacts.Add(DanmakuBulletResolveAction.ResolveContactAsync(_me.Creature, _enemy,
                0, PreludeEndSite, 0, reportMiss: true));
    }

    private void PearlGraze()
    {
        if (_prayer == null || _world < _nextGraze) return;
        _nextGraze = _world + .14f;
        bool soften = false;
        foreach (var v in KnowledgeVespers.Verses)
            soften |= Mathf.Abs(_world - v.At - KnowledgeVespers.LockTime) < .113f;
        foreach (int i in DeathOrder)
            soften |= Mathf.Abs(_world - Deaths[i] - .04f) < .126f;
        Fx("graze", soften ? .255f : .40f, 1);
    }

    private void Sing(KnowledgeVespers pattern)
    {
        if (_soundGates < KnowledgeVespers.Choir.Length && _world >= KnowledgeVespers.Choir[_soundGates].At + .356f)
        {
            while (_soundGates < KnowledgeVespers.Choir.Length && _world >= KnowledgeVespers.Choir[_soundGates].At + .356f) _soundGates++;
            if (_world >= _nextWind) Fx("snd_swing", .142f, 1.14f + _soundGates * .03f);
            _nextWind = _world + .19f;
        }
        if (_soundLocks < pattern.Imprints && _world >= KnowledgeVespers.Verses[_soundLocks].At + KnowledgeVespers.LockTime)
        {
            Fx("snd_smallswing", .31f, 1.29f);
            _soundLocks++;
        }
        if (_soundWheels < KnowledgeVespers.Irises.Length && _world >= KnowledgeVespers.Irises[_soundWheels].At + .17f)
        {
            Fx("snd_heavyswing", .21f, .81f + .12f * _soundWheels);
            _soundWheels++;
        }
        bool last = _nextChime == DeathOrder.Length - 1;
        if (_nextChime < DeathOrder.Length && _world >= Deaths[DeathOrder[_nextChime]] + (last ? .33f : .08f))
        {
            Fx("snd_bell_bounce_short", last ? .155f : .14f, .72f);
            _nextChime++;
        }
    }
}
