namespace BBT_STR.Achievements;

internal readonly record struct StrAchievementDef(
    StrAchievementId Id,
    string LocKey,
    bool Hidden,
    int ProgressTarget = 0)
{
    internal string InternalName => LocKey.ToLowerInvariant();
}
