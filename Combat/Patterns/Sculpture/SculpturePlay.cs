using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class SculptureStage
{
    // The inscription is a single line on a wide slab. Other models keep
    // their original square cells and hit areas.
    private Vector2 CellSize => _rules.Columns == _rules.Rows
        ? Vector2.One * (352 / _rules.Columns) : new Vector2(18, 24);
    private Vector2 FaceSize => new Vector2(_rules.Columns, _rules.Rows) * CellSize;
    private Vector2 Corner => Stone - FaceSize / 2;
    private Vector2 CellCenter(int i) =>
        Corner + new Vector2(i % _rules.Columns + .5f, i / _rules.Columns + .5f) * CellSize;
    private int CellAt(Vector2 p)
    {
        if (!new Rect2(Corner, FaceSize).HasPoint(p)) return -1;
        var grid = (Vector2I)((p - Corner) / CellSize);
        return grid.Y * _rules.Columns + grid.X;
    }

    private Vector2? _pointer;
    private static readonly Rect2 SubmitArea = new(362, 4, 92, 34);
    private readonly SculptureSubmission _submission = new();
    private bool _aimSubmit;
    private float _carveStart;
    private int? _finger;
    private float _swing = -2, _nextTap;
    private string _hint = "";
    private Texture2D? _rage;
    private readonly List<Shard> _shards = [];
    private sealed class Shard(Vector2 velocity)
    {
        internal readonly Vector2 Speed = velocity;
        internal Vector2 Position = Stone;
    }

    private void CancelPointer() { _aimSubmit = _dragging = false; _pointer = null; _finger = null; }

    private void AimSubmit(InputEvent input)
    {
        if (_beat != Beat.Carve || Paused || input.Device == InputEvent.DeviceIdEmulation) return;
        if (input is InputEventScreenTouch { Pressed: true, Canceled: false }
            or InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, Canceled: false })
        {
            CancelPointer();
            _aimSubmit = true;
        }
    }
    private void Touch(InputEvent input)
    {
        if (_beat != Beat.Carve || Paused || input.Device == InputEvent.DeviceIdEmulation) return;
        switch (input)
        {
            case InputEventScreenTouch touch:
                Point(touch.Index, touch.Position, touch.Pressed, touch.Canceled);
                break;
            case InputEventScreenDrag drag when drag.Index == _finger:
                _dragging = true;
                _pointer = Corner + drag.Position;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse:
                Point(-1, mouse.Position, mouse.Pressed, mouse.Canceled);
                break;
            case InputEventMouseMotion move when _finger == -1:
                _dragging = true;
                _pointer = Corner + move.Position;
                break;
        }
    }

    private void Point(int finger, Vector2 at, bool pressed, bool cancel)
    {
        if (_finger != null && _finger != finger) return;
        if (cancel) { CancelPointer(); return; }
        _aimSubmit = false;
        _dragging = false;
        _finger = pressed ? finger : null;
        _pointer = Corner + at;
    }

    private async Task Carve()
    {
        var settings = DanmakuInput.GetSettings();
        _hint = DanmakuArenaHost.TouchPad != null || settings.Shoot.Count == 0 ? Ui("touch") :
            Ui("keys").Replace("{key}", DanmakuKeycap.Caption(settings.Shoot))
                .Replace("{slow}", DanmakuKeycap.Caption(settings.SlowMove));
        var input = new Control { Name = "ChiselSurface", Position = Corner, Size = FaceSize,
            MouseFilter = Control.MouseFilterEnum.Stop };
        var submit = new Control { Name = "SubmitSurface", Position = SubmitArea.Position, Size = SubmitArea.Size,
            MouseFilter = Control.MouseFilterEnum.Stop };
        _front.AddChild(input);
        _front.AddChild(submit);
        input.GuiInput += Touch;
        submit.GuiInput += AimSubmit;
        _carveStart = _clock;
        Lock(false);
        try
        {
            await Play(Beat.Carve, _rules.Seconds, () =>
            {
                if (_elapsed < .5f)
                    _artist?.Move(Other + Rest + new Vector2(17, 0), 1, .84f, 0);
                if (_arena.LocalSoul is { } soul && Present(soul))
                {
                    bool strike = DanmakuInput.IsShootHeld();
                    if (DanmakuInput.ReadMoveDirection() != Vector2.Zero) CancelPointer();
                    var at = soul.GetHitbox().GetCenter();
                    if (_aimSubmit)
                    {
                        // A tap walks to the inscription without carving a path.
                        // Keyboard, mouse and touch all use the same dwell test.
                        var to = at.MoveToward(SubmitArea.GetCenter(), DanmakuSoul.MoveSpeedPxPerSec * _dt);
                        soul.Node.Position += to - at;
                        at = to;
                        strike = false;
                    }
                    else if (_pointer is { } target)
                    {
                        // A tap travels with the SOUL and only chips the destination.
                        // A continuous stroke also cuts cells crossed while dragging.
                        target = target.Clamp(Corner + Vector2.One, Corner + FaceSize - Vector2.One);
                        var to = at.MoveToward(target, DanmakuSoul.MoveSpeedPxPerSec * _dt);
                        soul.Node.Position += to - at;
                        at = to;
                        strike = at == target || (_finger.HasValue && _dragging);
                        if (!_finger.HasValue && at == target) _pointer = null;
                    }
                    _submission.Advance(SubmitArea.HasPoint(at), _dt);
                    int cell = CellAt(at);
                    if (strike && cell >= 0 && !_sync.Shared.Has(cell))
                    {
                        _sync.Carve(cell);
                        _swing = _clock;
                    }
                }
                RevealCuts();
            }, finished: () => _submission.Complete || _arena.LocalSoul is not { } local || !Present(local));
        }
        finally
        {
            if (GodotObject.IsInstanceValid(input))
            {
                input.GuiInput -= Touch;
                input.Hide();
                input.QueueFree();
            }
            if (GodotObject.IsInstanceValid(submit))
            {
                submit.GuiInput -= AimSubmit;
                submit.Hide();
                submit.QueueFree();
            }
            CancelPointer();
            if (Live) Lock(true);
        }
        if (!Live) return;
        Fx("bell", .5f, 1.18f);
        _sync.Finish();
        while (Live && !_sync.Sealed())
            await Play(Beat.Wait, .04f, RevealCuts);
        if (Live) RevealCuts();
    }

    private bool _dragging;

    private void RevealCuts()
    {
        var next = _sync.Shared & _rules.Block;
        if (_cuts == next) return;
        for (int i = 0; i < _rules.CellCount; i++)
            if (next.Has(i) && !_cuts.Has(i)) Chip(CellCenter(i), i);
        _cuts = next;
        if (_clock >= _nextTap)
        {
            Fx(SoulChisel, .37f, .97f + .025f * (_cuts.Count % 4));
            _nextTap = _clock + .055f;
        }
    }

    private async Task Celebrate()
    {
        _artist?.Think(0, 0);
        Lock(false);
        Fx("snd_badexplosion", .64f);
        // No DanmakuBullet, damage contact or collision action exists for this shower.
        var random = DanmakuPatternRandom.Create("sculpture.marble");
        for (int i = 0; i < 36; i++)
        {
            var angle = (i + random.NextSingle() * .6f) * Mathf.Tau / 36;
            var shard = new Shard(Vector2.FromAngle(angle) * (150 + random.NextSingle() * 200) + Vector2.Up * 76);
            _shards.Add(shard);
            Field.RegisterGrazeTarget(new DanmakuGrazeTarget
            {
                GrazePoints = 2,
                GetHitbox = () => new Rect2(shard.Position - Vector2.One * 6, Vector2.One * 12)
            });
        }
        await Play(Beat.Burst, 1.94f, () =>
        {
            foreach (var shard in _shards)
                shard.Position = Stone + shard.Speed * _elapsed + Vector2.Down * (182 * _elapsed * _elapsed);
        });
        if (Live) Lock(true);
        _shards.Clear();
    }

    private static Vector2 PalmSlot(int i, int count) =>
        new((i - (count - 1) * .5f) * 39, -5 - Mathf.Abs(i - (count - 1) * .5f) * 4);

    private void Carry(int count)
    {
        for (int i = 0; i < count; i++)
            if (Present(_class[i])) _class[i].SetMovementCenter(_hand + PalmSlot(i, count));
    }

    private async Task Punish(int damage)
    {
        var feet = Rest;
        var palm = feet + new Vector2(-135, -130);
        for (int i = 0; i < _class.Length && Live; i++)
        {
            var seat = Mid + Seat(i, _class.Length);
            var arrival = seat + new Vector2(113, 42);
            var grip = seat - PalmSlot(i, i + 1);
            var caught = false;
            await Play(Beat.Gather, i == 0 ? .8f : .52f, () =>
            {
                float u = Sat(_progress / .63f), lift = Ease((_progress - .63f) / .37f);
                _hand = Arc(palm, grip, u, 38) + Vector2.Up * (66 * lift);
                _artist?.Move(Arc(feet, arrival, u, 29), 1, .88f, -.23f * Mathf.Sin(_progress * Mathf.Pi));
                if (!caught && u >= 1)
                {
                    caught = true;
                    Fx("snd_smallswing", .44f, 1 + .11f * i);
                }
                if (!caught && i > 0) _hand.X -= 19.5f * Ease(u);
                _artist?.Hold(_hand, i == 0 ? Ease(u) : 1);
                Carry(caught ? i + 1 : i);
            });
            feet = arrival;
            palm = _hand;
        }
        if (!Live) return;
        // Keep all students at a common striking height. The first downstroke
        // places the point under the SOUL and the head just above the beret.
        var stance = Mid + new Vector2(151, 174);
        var point = stance + SculptorPose.Tip;
        var anvil = point + new Vector2(6, -20);
        await Play(Beat.Gather, .59f, () =>
        {
            _hand = Arc(palm, stance + new Vector2(-119, -158), _progress, 35);
            _artist?.Move(Arc(feet, stance, _progress, 27), 1, .88f + .12f * Ease(_progress), 0);
            _artist?.Hold(_hand, 1 - Ease((_progress - .64f) / .36f));
            Carry(_class.Length);
        });
        void FollowGrip(Vector2 center)
        {
            if (!Live || Paused) return;
            _hand = center;
            Carry(_class.Length);
        }
        for (int i = 0; i < _hits && Live && enemy.CombatState!.Players.Any(p => p.Creature.IsAlive); i++)
        {
            bool firstBlow = i == 0;
            _artist?.BeginBlow(firstBlow ? FollowGrip : null);
            SfxCmd.Play("event:/sfx/enemy/enemy_attacks/devoted_sculptor/devoted_sculptor_attack");
            await Play(Beat.Strike, SculptorPose.Contact, () =>
            {
                _artist?.Swing(SculptorPose.Contact * _progress);
                if (!firstBlow)
                {
                    // The bare hammer now lands on the pinned row. Its head
                    // in frame nine is higher than the point of the chisel.
                    var down = anvil - Y * 10 - SculptorPose.Hammer;
                    _artist?.Move(stance.Lerp(down, Ease((_progress - .5f) * 2)), 1, 1, 0);
                }
            });
            if (!Live) return;
            _pinned = true;
            _artist?.LeavePin(true);
            _hand = anvil + Y * 9;
            Carry(_class.Length);
            Fx("impact", .74f, firstBlow ? .95f : .84f);
            for (int j = 0; j < _class.Length; j++) Chip(_hand + PalmSlot(j, _class.Length), j, true);
            // Keep the contact pose through the hit and any network wait.
            await Strike(damage, (uint)i);
            if (!Live) return;
            var hit = _artist?.Feet ?? stance;
            await Play(Beat.Strike, SculptorPose.Length - SculptorPose.Contact, () =>
            {
                _artist?.Swing(Mathf.Lerp(SculptorPose.Contact, SculptorPose.Length, _progress));
                _artist?.Move(hit.Lerp(stance, Ease(_progress * 1.5f)), 1, 1, 0);
                _hand = anvil + Y * (9 * (1 - Ease(_progress * 3)));
                Carry(_class.Length);
            });
            _artist?.EndBlow();
        }
        if (!Live) return;
        _pinned = false;
        _artist?.LeavePin(false);
        await Play(Beat.Gather, .4f, () =>
        {
            for (int i = 0; i < _class.Length; i++)
                if (Present(_class[i])) _class[i].SetMovementCenter(Arc(anvil + PalmSlot(i, _class.Length),
                    Mid + Seat(i, _class.Length), _progress, 46));
        });
    }

    private bool _pinned;
    private async Task Strike(int damage, uint ordinal)
    {
        const string site = "sculpture.chisel";
        var combat = enemy.CombatState!;
        if (LocalContext.GetMe(combat) is { Creature.IsAlive: true } me)
            await DanmakuBulletResolveAction.ResolveContactAsync(me.Creature, enemy, damage, site, ordinal,
                ignoreInvulnerability: true);
        if (!DanmakuBulletResolveAction.UsesActionQueue || DanmakuBulletNetworkState.PatternEmission is not { } emission) return;
        var ledger = DanmakuBulletNetworkState.For(combat);
        var key = emission.Contact(site, ordinal);
        while (Live && combat.Players.Any(p => p.Creature.IsAlive && DanmakuSculptureSync.Connected(p.NetId)
            && !ledger.HasSettled(key, combat.RoundNumber, p.NetId)))
            await DanmakuFrameWait.NextClampedDeltaAsync();
    }
}
