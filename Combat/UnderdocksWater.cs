using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

// One sheet per playable frame. Pausing, opening another screen or stopping time
// freezes both the waterline and the depth used for movement.
internal sealed class UnderdocksWater
{
    private readonly ColorRect _sheet;
    private readonly ShaderMaterial _material;
    private float _time;
    private float _impact = -10;
    private SceneTree? _tree;

    internal static bool InRegion(ICombatState? combat) =>
        combat?.RunState.Act is Underdocks ||
        // The console can start an Underdocks encounter from a different act.
        combat?.Encounter is { } encounter &&
        ModelDb.Act<Underdocks>().AllEncounters.Any(e => e.Id == encounter.Id);

    internal UnderdocksWater(Control interior)
    {
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://BBT_STR/images/danmaku/vfx/underdocks_water.gdshader") };
        _sheet = new ColorRect
        {
            Name = "UnderdocksWater", Material = _material, ZIndex = 1,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _sheet.Resized += Resize;
        _sheet.TreeEntered += () =>
        {
            _tree = _sheet.GetTree();
            _tree.ProcessFrame += Tick;
        };
        _sheet.TreeExiting += () =>
        {
            if (_tree != null) _tree.ProcessFrame -= Tick;
            _tree = null;
        };
        interior.AddChild(_sheet);
        _sheet.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Resize();
    }

    private void Resize()
    {
        var size = _sheet.Size.Max(Vector2.One);
        _material.SetShaderParameter("extent", size);
        _material.SetShaderParameter("level", UnderdocksFlow.AirGap(size.Y));
    }

    private void Tick()
    {
        if (!_sheet.IsVisibleInTree() || _tree is not { Paused: false } || DanmakuTimeStopController.IsActive ||
            DanmakuDeathPresentationGate.IsBlocking || DanmakuBlueSoulGameplay.IsDashFreezeActive ||
            DanmakuArenaHost.IsOverlayBlocking() || StrControlsPanel.IsOpen || RunManager.Instance?.IsPaused == true) return;
        _time += Mathf.Min(.05f, (float)_sheet.GetProcessDeltaTime()) * DanmakuCyanSoulGameplay.ImpactScale();
        _material.SetShaderParameter("phase", _time);
    }

    internal void Strike(float height)
    {
        _impact = _time;
        _material.SetShaderParameter("impact", new Vector2(_impact, height));
    }

    // Keep forced movement, invulnerability, attack timing and input polling on
    // their usual clocks. Only the player's own swimming speed changes.
    internal static float MovementFactor(DanmakuSoul soul)
    {
        if (SoulSimulation.IsPractice || DanmakuArenaHost.Arena?.Water is not { } water) return 1f;
        var p = soul.GetPlayableClampCenter();
        return UnderdocksFlow.Drag(p, water._sheet.Size.Y, water._time, water._time - water._impact);
    }
}
