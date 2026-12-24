using Godot;

namespace BBT_STR.Combat;

/// <summary>Time stop is shared. The arm, aim, unspent knives and warnings belong to this player.</summary>
internal static class DanmakuCyanSoulGameplay
{
    private static Session Data => SoulSimulation.State<Session>();
    private sealed class Session
    {
        internal int Charges = 1;
        internal CyanBlade Blade = new();
        internal CyanCuts? Cuts;
        internal readonly List<Rect2> Hazards = [];
    }

    internal static bool IsActive =>
        DanmakuSoulColorOverride.TryGetActive(out var color) && color == DanmakuSoulColor.Cyan;
    internal static int Charges => Data.Charges;
    internal static CyanCuts? Cuts => Data.Cuts;
    internal static float ImpactScale(bool forSoul = false) => Cuts?.ImpactScale(forSoul) ?? 1;
    internal static CyanBlade Blade => Data.Blade;

    internal static void Reset()
    {
        DanmakuTimeStopController.ForceEnd();
        ClearEffects();
        Data.Charges = 1;
        Data.Blade = new CyanBlade();
    }

    internal static void ClearEffects()
    {
        Data.Cuts?.Dispose();
        Data.Cuts = null;
        Data.Hazards.Clear();
    }

    internal static void Begin(DanmakuArena arena)
    {
        Data.Charges = 0;
        if (DanmakuCyanSoulAssets.HeartForCharges(0) is { } texture)
            foreach (var soul in arena.Souls)
                if (GodotObject.IsInstanceValid(soul.Node))
                {
                    soul.GrazeAppear.Reset();
                    soul.ApplyExternalSoulTexture(texture);
                }
        Data.Cuts = new CyanCuts(arena);
        if (arena.BulletField.Reading)
            Data.Blade = new CyanBlade(Data.Cuts.ChainLimit);
        CancelAim();
    }

    internal static void CancelAim() =>
        Blade.Disarm(DanmakuInput.IsTimeStopHeld(), DanmakuInput.IsSlowMoveHeld());

    internal static void End(bool cancelled)
    {
        CancelAim();
        if (cancelled) ClearEffects();
        else Cuts?.Thaw();
    }

    internal static void Tick(DanmakuSoul soul, double delta)
    {
        if (!IsActive || !soul.ParticipatesInDanmaku || !soul.IsBoundToLocalPlayer()) return;
        if (SoulSimulation.CurrentArena?.BulletField.Reading != true &&
            Blade.Travel(DanmakuInput.IsTimeStopHeld(), DanmakuInput.IsSlowMoveHeld(), DanmakuInput.ReadMoveDirection())
            && Charges > 0)
            DanmakuTimeStopController.TryBeginFromLocal();
        if (!DanmakuTimeStopController.IsActive)
            soul.TickRedMovement(delta);
    }

    internal static void TickFrozen(DanmakuArena arena, float dt, bool blocked, float intro, float remaining)
    {
        if (Cuts is not { } cuts) return;
        cuts.WindUp(dt);
        var soul = SoulSimulation.Practice?.Soul ?? arena.LocalSoul;
        var field = arena.BulletField;
        var blade = Blade;
        var hazards = Data.Hazards;
        hazards.Clear();
        if (blocked || soul is not { ParticipatesInDanmaku: true } || !GodotObject.IsInstanceValid(soul.Node))
        {
            CancelAim();
            cuts.View.Tick(dt, blocked, intro, remaining, null, blade, cuts, hazards);
            return;
        }

        var hitbox = field.SoulRectInField(soul);
        var z = DanmakuInput.IsTimeStopHeld();
        var x = DanmakuInput.IsSlowMoveHeld();
        cuts.ReadField();
        if (!DanmakuTimeStopController.AllowsSoulMovement)
        {
            // Release of the activation key, even after the reveal, must never fire.
            blade.Disarm(z, x);
        }
        else
        {
            var path = blade.Step(cuts.Choices, hitbox.GetCenter(), cuts.CanAim, z, x, DanmakuInput.ReadMoveDirection());
            if (path != null) cuts.Submit(hitbox.GetCenter(), blade.Direction, path);
            if (!blade.Aiming)
            {
                // Frozen surfaces must not pull or bounce a travelling SOUL.
                soul.Node.Position += DanmakuInput.ReadMoveDirection().Normalized()
                    * soul.GetColorScaledMoveSpeedPxPerSec(1) * dt;
                soul.ClampIntoPlayable();
                hitbox = field.SoulRectInField(soul);
            }
        }
        blade.Track(cuts.Choices, hitbox.GetCenter(), cuts.CanAim);
        field.CollectLandingHazards(soul, hitbox, hazards);
        cuts.View.Tick(dt, false, intro, remaining, hitbox.GetCenter(), blade, cuts, hazards);
    }
}
