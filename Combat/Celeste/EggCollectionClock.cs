namespace BBT_STR.Combat.Celeste;

// Each follower ages independently, including while its leader is airborne.
// Only the first ordinary egg is allowed to make progress on safe ground.
internal struct EggCollectionClock
{
    private const float FollowDelay = 0.3f;
    private const float SettleTime = 0.15f;
    private float _age;
    private float _settled;

    internal bool Advance(float dt, bool first, bool safe)
    {
        _age = Math.Min(FollowDelay, _age + dt);
        if (!first)
        {
            _settled = -SettleTime;
            return false;
        }
        if (!safe || _age < FollowDelay)
        {
            _settled = Math.Min(0f, _settled);
            return false;
        }
        _settled += dt;
        return _settled > SettleTime;
    }
}
