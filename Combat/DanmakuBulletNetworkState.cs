using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace BBT_STR.Combat;

internal record struct DanmakuBulletId(DanmakuCastId Cast, ulong Stream, uint Index) : IPacketSerializable
{
    private const ulong HashPrime = 1099511628211UL;

    internal DanmakuBulletId Child(string emission, uint index)
    {
        // Split order can vary across frames. Scope each child stream to the parent that produced it.
        var parent = unchecked((Stream ^ Index) * HashPrime);
        return new DanmakuBulletId(Cast, HashStream(emission, parent), index);
    }

    internal Random CreateRandom(string purpose)
    {
        unchecked
        {
            var hash = HashStream(purpose, Stream ^ Cast.Combat.RunSeed);
            hash = (hash ^ (uint)Cast.Round) * HashPrime;
            hash = (hash ^ Cast.Attacker) * HashPrime;
            hash = (hash ^ Cast.Number) * HashPrime;
            hash = (hash ^ Index) * HashPrime;
            return new Random((int)(hash ^ (hash >> 32)));
        }
    }

    internal static ulong HashStream(string emission, ulong hash = 14695981039346656037UL)
    {
        foreach (var character in emission)
            hash = unchecked((hash ^ character) * HashPrime);
        return hash;
    }

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Cast);
        writer.WriteULong(Stream);
        writer.WriteUInt(Index);
    }

    public void Deserialize(PacketReader reader)
    {
        Cast = reader.Read<DanmakuCastId>();
        Stream = reader.ReadULong();
        Index = reader.ReadUInt();
    }
}

internal sealed class DanmakuBulletSequence(DanmakuCastId cast)
{
    internal DanmakuCastId Cast { get; } = cast;
    private readonly Dictionary<ulong, uint> _indices = [];

    internal DanmakuBulletId Next(ulong stream)
    {
        var index = _indices.GetValueOrDefault(stream);
        _indices[stream] = index + 1;
        return new DanmakuBulletId(Cast, stream, index);
    }
}

internal sealed class DanmakuHitLedger
{
    private readonly HashSet<(DanmakuBulletId Bullet, ulong Player)> _pending = [];
    private readonly HashSet<(DanmakuBulletId Bullet, ulong Player)> _queuedConsumes = [];
    private readonly HashSet<(DanmakuBulletId Bullet, ulong Player)> _resolved = [];
    private readonly HashSet<DanmakuBulletId> _consumed = [];
    private TaskCompletionSource? _drained;

    internal bool IsConsumed(DanmakuBulletId bullet) => _consumed.Contains(bullet);

    internal bool TryRequest(DanmakuBulletId bullet, ulong player, bool applyDamage)
    {
        if (_consumed.Contains(bullet) || _resolved.Contains((bullet, player))
            || (applyDamage && _queuedConsumes.Any(hit => hit.Bullet == bullet)))
            return false;

        return MarkPending(bullet, player);
    }

    internal void MarkQueued(DanmakuBulletId bullet, ulong player, bool applyDamage)
    {
        MarkPending(bullet, player);
        if (!applyDamage)
            _queuedConsumes.Add((bullet, player));
    }

    internal bool TryResolve(DanmakuBulletId bullet, ulong player, bool indestructible) =>
        _resolved.Add((bullet, player)) && (indestructible || _consumed.Add(bullet));

    internal void Complete(DanmakuBulletId bullet, ulong player)
    {
        _pending.Remove((bullet, player));
        _queuedConsumes.Remove((bullet, player));
        if (_pending.Count == 0)
        {
            _drained?.TrySetResult();
            _drained = null;
        }
    }

    internal async Task WaitUntilDrainedAsync(CancellationToken cancellation)
    {
        while (_drained is { } drained)
            await drained.Task.WaitAsync(cancellation);
    }

    private bool MarkPending(DanmakuBulletId bullet, ulong player)
    {
        if (!_pending.Add((bullet, player)))
            return false;

        _drained ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return true;
    }
}
