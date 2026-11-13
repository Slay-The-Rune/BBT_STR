namespace BBT_STR.Combat;

/// <summary>本轮眼睛一旦死亡就撤回所有假身；即使稍后复活，也留待下一轮重新生成。</summary>
internal sealed class DanmakuFogmogEyeParticipation(Func<bool> isAlive, Action withdraw)
{
    private bool _withdrawn;

    internal bool Check()
    {
        if (!_withdrawn && !isAlive())
            Withdraw();
        return !_withdrawn;
    }

    internal void Withdraw()
    {
        if (_withdrawn)
            return;
        _withdrawn = true;
        withdraw();
    }
}
