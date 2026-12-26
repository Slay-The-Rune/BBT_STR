using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;

namespace MegaCrit.Sts2.Core.Entities.Creatures
{
    internal sealed class Creature;
}

namespace MegaCrit.Sts2.Core.Models
{
    internal sealed class MonsterModel;
}

namespace BBT_STR
{
    internal static class MainFile
    {
        internal static class Logger
        {
            internal static void Warn(string message) => Console.WriteLine(message);
        }
    }
}

namespace BBT_STR.Combat
{
    internal sealed partial class DanmakuSoul
    {
        internal float HitShift { get; set; }
    }

    internal sealed class DanmakuBullet
    {
        internal bool Consumed { get; set; }
    }

    internal sealed class DanmakuArena(List<string> events)
    {
        internal DanmakuSoul[] Souls { get; set; } = [];
        internal int BulletCoordinateBounds => 0;
        internal DanmakuBulletField BulletField { get; } = new(events);
    }

    internal sealed class DanmakuBulletField(List<string> events)
    {
        internal int SimulationGeneration { get; private set; }
        internal int Leases { get; private set; }
        internal bool FailDuringBegin { get; set; }
        internal List<DanmakuBullet> Bullets { get; } = [];

        internal void ConfigureBounds(int bounds) => events.Add("bounds");
        internal bool IsSimulationLive(int generation) => Leases > 0 && SimulationGeneration == generation;

        internal void BeginSimulation(MonsterModel enemy, DanmakuSoul soul)
        {
            Leases++;
            events.Add("begin");
            if (FailDuringBegin)
                throw new InvalidOperationException("begin");
        }

        internal void EndSimulation()
        {
            Leases--;
            events.Add("end");
            if (Leases == 0)
                ForceEndSimulation();
        }

        internal void ForceEndSimulation()
        {
            Leases = 0;
            SimulationGeneration++;
            Bullets.Clear();
        }

        internal DanmakuBullet SpawnAt(DanmakuBullet bullet, MonsterModel enemy, string site, uint ordinal)
        {
            Bullets.Add(bullet);
            return bullet;
        }

        internal bool AnyUnconsumed(Func<DanmakuBullet, bool> match) =>
            Bullets.Any(bullet => !bullet.Consumed && match(bullet));

        internal int RemoveBulletsWhere(Func<DanmakuBullet, bool> match)
        {
            events.Add("stars");
            return Bullets.RemoveAll(bullet => match(bullet));
        }
    }

    internal static class DanmakuArenaHost
    {
        internal static DanmakuArena? Attached { get; set; }
        internal static bool IsAttachedArena(DanmakuArena arena) => Attached == arena;
        internal static bool IsCurrentArena(DanmakuArena arena) =>
            Attached == arena && !DanmakuPhase.WorkCancellation.IsCancellationRequested;
    }

    internal static class DanmakuPhase
    {
        internal static CancellationToken WorkCancellation { get; set; }
    }

    internal static class DanmakuOrangeSoulGameplay
    {
        internal static bool Hitstop { get; set; }
        internal static void SetHitShiftX(DanmakuSoul soul, float pixels) => soul.HitShift = pixels;
    }

    internal static class DanmakuBulletResolveAction
    {
        internal static List<(Creature Player, MonsterModel Attacker, int Damage, string Site, uint Ordinal)> Contacts { get; } = [];
        internal static Task Completion { get; set; } = Task.CompletedTask;

        internal static Task ResolveContactAsync(Creature player, MonsterModel enemy, int damage, string site, uint ordinal)
        {
            Contacts.Add((player, enemy, damage, site, ordinal));
            return Completion;
        }
    }

    internal sealed class DanmakuCeremonialBeastHitFx
    {
        internal bool Cleared { get; private set; }
        internal void Clear() => Cleared = true;
    }
}

namespace BBT_STR.Combat.Patterns
{
    internal sealed class DanmakuCeremonialBeastRig(string name, List<string> events)
    {
        internal bool IsValid { get; init; } = true;
        internal float Speed { get; set; } = 0.75f;
        internal int RestoreCount { get; private set; }
        internal float? GetSpineTimeScale() => Speed;
        internal void SetSpineTimeScale(float speed) => Speed = speed;

        internal void Restore()
        {
            RestoreCount++;
            events.Add(name);
        }
    }
}
