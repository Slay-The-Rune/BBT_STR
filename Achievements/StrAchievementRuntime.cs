using Godot;

namespace BBT_STR.Achievements;

/// <summary>
/// 常驻层：Steam 式弹窗。用内置 CanvasLayer + ProcessFrame，避免自定义 Node 子类触发 Godot/MonoMod JIT 异常。
/// </summary>
internal static class StrAchievementRuntime
{
    internal const string NodeName = "BBT_STR_AchievementRuntime";

    private static Callable? _processFrameCallable;
    private static bool _attachPending;

    internal static CanvasLayer? Instance { get; private set; }

    internal static void Ensure()
    {
        if (_attachPending || GodotObject.IsInstanceValid(Instance))
            return;

        if (Engine.GetMainLoop() is not SceneTree tree)
            return;

        // Mod initialization runs while the scene tree is still adding its root children.
        _attachPending = true;
        Callable.From(() => Attach(tree)).CallDeferred();
    }

    private static void Attach(SceneTree tree)
    {
        _attachPending = false;
        if (!GodotObject.IsInstanceValid(tree) || tree.Root is not { } root || !root.IsInsideTree())
            return;

        var layer = new CanvasLayer
        {
            Name = NodeName,
            Layer = 128,
            ProcessMode = Node.ProcessModeEnum.Always,
        };
        root.AddChild(layer);
        Instance = layer;
        StrAchievementToastHost.Attach(layer);

        _processFrameCallable ??= Callable.From(OnProcessFrame);
        if (!tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
            tree.Connect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
    }

    private static void OnProcessFrame()
    {
        if (Instance == null || !GodotObject.IsInstanceValid(Instance) || !Instance.IsInsideTree())
            return;

        StrAchievementToastHost.Tick(Instance.GetProcessDeltaTime());
    }
}
