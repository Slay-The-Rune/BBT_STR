using System.Runtime.CompilerServices;
using Godot;

// Only the visual/audio entry points are stubbed. Pathfinding, stomps and attacks
// come from the same source file as combat. Never instantiate a Godot object here.
namespace MegaCrit.Sts2.Core.Commands
{
    internal static class SfxCmd { internal static void Play(string _) { } }
}

namespace MegaCrit.Sts2.Core.Helpers
{
    internal static class LabExtensions
    {
        internal static void AddChildSafely(this Node parent, Node child) => throw new NotSupportedException();
    }
}

namespace BBT_STR.Combat
{
    // A repeatable patrol sequence for maps with multiple patrol nodes.
    internal sealed class RandomNumberGenerator
    {
        private uint _state;
        internal void Randomize() => _state = 1;
        internal int RandiRange(int lo, int hi)
        {
            _state = unchecked(_state * 1664525u + 1013904223u);
            return lo + (int)(_state % (hi - lo + 1));
        }
    }

    internal sealed partial class SoulSimulation
    {
        // Blue's session consists solely of value fields. Each branch owns its
        // snapshot. Solids stay in this one synchronous course and are reset
        // from the branch's timers before taking another step.
        private Type? _blue;
        internal object SaveBlue()
        {
            _blue ??= _controllers.Keys.Single(t => t.DeclaringType == typeof(DanmakuBlueSoulGameplay));
            return _controllers[_blue];
        }
        internal void LoadBlue(object saved) => _controllers[_blue!] = LabCopies.Copy(saved);
    }

    internal static class LabCopies
    {
        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "MemberwiseClone")]
        internal static extern object Copy(object value);

        [UnsafeAccessor(UnsafeAccessorKind.Constructor)]
        internal static extern DanmakuCelesteSeeker Spawn(Vector2 position, IEnumerable<Vector2> patrol,
            float scale, float w, float h, List<Rect2> barriers, Node2D? bird = null, TextureRect? stun = null);

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_path")]
        private static extern ref List<Vector2> Path(DanmakuCelesteSeeker s);
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_blockers")]
        private static extern ref List<Rect2> Blocks(DanmakuCelesteSeeker s);
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_rng")]
        private static extern ref RandomNumberGenerator Rng(DanmakuCelesteSeeker s);

        internal static DanmakuCelesteSeeker Fork(DanmakuCelesteSeeker source)
        {
            var next = (DanmakuCelesteSeeker)Copy(source);
            Path(next) = [..Path(source)];
            Blocks(next) = [];
            Rng(next) = (RandomNumberGenerator)Copy(Rng(source));
            return next;
        }
    }
}
