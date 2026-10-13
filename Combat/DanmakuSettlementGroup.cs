namespace BBT_STR.Combat;

/// <summary>
/// 覆盖 <c>damagePerBullet</c> 的默认「每发都扣同一伤害」。
/// 一组里第一次真正造成伤害的命中扣 <see cref="FirstHitDamage"/>，之后扣 <see cref="FollowHitDamage"/>。
/// 无敌帧内的重叠不算命中，不翻转 <see cref="GroupHit"/>，也不扣血、不刷新无敌。
/// 伤害 0 的子弹不要放进结算组。
/// </summary>
internal sealed class DanmakuSettlementGroup
{
    internal DanmakuSettlementGroup(int firstHitDamage, int followHitDamage)
    {
        FirstHitDamage = firstHitDamage;
        FollowHitDamage = followHitDamage;
    }

    internal int FirstHitDamage { get; }

    internal int FollowHitDamage { get; }

    internal bool GroupHit { get; private set; }

    /// <summary>调用方须已确认目标不在无敌帧内。</summary>
    internal int ConsumeHit()
    {
        var damage = GroupHit ? FollowHitDamage : FirstHitDamage;
        GroupHit = true;
        return damage;
    }
}
