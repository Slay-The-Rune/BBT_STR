using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Achievements;

/// <summary>
/// 常驻层：Steam 式弹窗。用内置 CanvasLayer + ProcessFrame，避免自定义 Node 子类触发 Godot/MonoMod JIT 异常。
/// </summary>
internal static class StrAchievementRuntime
{
    internal const string NodeName = "BBT_STR_AchievementRuntime";

    private static Callable? _processFrameCallable;

    internal static CanvasLayer? Instance { get; private set; }

    internal static void Ensure()
    {
        if (Instance != null && GodotObject.IsInstanceValid(Instance))
        {
            ConnectProcessFrame();
            return;
        }

        var tree = NGame.Instance?.GetTree() ?? Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
        {
            MainFile.Logger.Warn("BBT_STR achievements: no scene tree yet.");
            return;
        }

        var layer = new CanvasLayer
        {
            Name = NodeName,
            Layer = 128,
            ProcessMode = Node.ProcessModeEnum.Always,
        };
        tree.Root.CallDeferred(Node.MethodName.AddChild, layer);
        Instance = layer;
        StrAchievementToastHost.Attach(layer);
        ConnectProcessFrame();
    }

    private static void ConnectProcessFrame()
    {
        var tree = Instance?.GetTreeOrNull() ?? Engine.GetMainLoop() as SceneTree;
        if (tree == null)
            return;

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
