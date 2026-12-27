using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// Attack 前半段保留原版蓄力/喷射；<c>launch_start</c> 起隐藏 Spine 酸液（含回落），改由弹幕接替。
/// </summary>
internal static class DanmakuFuzzyWurmAcidVisual
{
    /// <summary>出弹后继续藏 Spine 酸液的时长，盖住「升出屏外再落入屏内」的后半段。</summary>
    internal const float SuppressAfterLaunchSeconds = 1.65f;

    private static int _suppressDepth;

    /// <summary>仅在 launch_start 之后为 true；挡原版 <c>TurnOnTrail</c>，并每帧藏酸液。</summary>
    internal static bool IsSuppressingVanillaAcid => _suppressDepth > 0;

    private static readonly string[] AcidBones =
    [
        "loogie",
        "acid_wad",
        "acid_wad_shine",
        "spit_base",
        "particle_attach",
    ];

    private static readonly string[] AcidSlots =
    [
        "loaded_acid",
        "acid wad",
        "acid shine",
        "loogie",
        "acid_wad",
        "acid_wad_shine",
        "spit_base",
    ];

    /// <summary>
    /// 播 Attack：蓄力段不藏酸液；<c>launch_start</c> 出弹并开始压制回落段。
    /// </summary>
    /// <param name="awaitPostSuppress">
    /// false 时在出弹回调结束后立即返回，回落压制在后台继续（便于连发射击节奏）。
    /// </param>
    internal static async Task PlayAttackAndSpawnAsync(
        MonsterModel enemy,
        Func<Task> onLaunchStartAsync,
        float fallbackLaunchSeconds = 0.5f,
        float postLaunchSuppressSeconds = SuppressAfterLaunchSeconds,
        bool awaitPostSuppress = true)
    {
        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature);
        if (creatureNode?.Visuals == null)
        {
            await onLaunchStartAsync();
            return;
        }

        var spine = creatureNode.Visuals.SpineBody;
        var launchTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Callable? eventCallable = null;
        Callable? processCallable = null;
        SceneTree? tree = null;
        var suppressing = false;
        var handedOffPostSuppress = false;

        if (spine != null)
        {
            eventCallable = Callable.From<GodotObject, GodotObject, GodotObject, GodotObject>(
                (_, _, _, spineEvent) =>
                {
                    try
                    {
                        var eventName = new MegaEvent(spineEvent).GetData().GetEventName();
                        if (eventName == "launch_start")
                            launchTcs.TrySetResult();
                    }
                    catch
                    {
                        // ignore malformed spine events
                    }
                });
            spine.ConnectAnimationEvent(eventCallable.Value);
        }

        try
        {
            var entry = enemy.Id.Entry.ToLowerInvariant();
            // 原版 AcidGoop 经 WithAttackerFx(null, AttackSfx) 在 TriggerAnim 前播放；弹幕路径须自行补上。
            SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_attack");
            await CreatureCmd.TriggerAnim(enemy.Creature, "Attack", waitTime: 0f);

            // 蓄力/喷射段：不 Suppress，让嘴边酸液与喷雾正常播。
            var startMsec = DanmakuTimeStopController.WorldMsec;
            var timeoutMsec = (ulong)Mathf.RoundToInt(fallbackLaunchSeconds * 1000f);
            while (!launchTcs.Task.IsCompleted)
            {
                if (DanmakuTimeStopController.WorldMsec - startMsec >= timeoutMsec)
                    break;

                await DanmakuFrameWait.NextClampedDeltaAsync();
            }

            // launch_start：弹幕接替喷射球，并开始藏原版（含后半段回落）。
            BeginSuppress(creatureNode, spine, ref suppressing, ref processCallable, ref tree);
            await onLaunchStartAsync();

            if (awaitPostSuppress)
            {
                await RunPostSuppressAsync(creatureNode, spine, postLaunchSuppressSeconds);
            }
            else if (suppressing)
            {
                // 后台压制：不阻塞下一组连射；结束时自行断开 ProcessFrame 并减 depth。
                handedOffPostSuppress = true;
                var capturedProcess = processCallable;
                var capturedTree = tree;
                _ = ContinuePostSuppressInBackgroundAsync(
                    creatureNode,
                    spine,
                    postLaunchSuppressSeconds,
                    capturedProcess,
                    capturedTree);
                processCallable = null;
                tree = null;
                suppressing = false;
            }
        }
        finally
        {
            if (spine != null && eventCallable is { } ec)
                spine.DisconnectAnimationEvent(ec);

            if (!handedOffPostSuppress)
            {
                if (tree != null && processCallable is { } pc && GodotObject.IsInstanceValid(tree))
                    tree.Disconnect(SceneTree.SignalName.ProcessFrame, pc);

                if (suppressing)
                {
                    SuppressAll(creatureNode, spine);
                    _suppressDepth = Math.Max(0, _suppressDepth - 1);
                }
            }
        }
    }

    private static async Task ContinuePostSuppressInBackgroundAsync(
        NCreature creatureNode,
        MegaSprite? spine,
        float postLaunchSuppressSeconds,
        Callable? processCallable,
        SceneTree? tree)
    {
        try
        {
            await RunPostSuppressAsync(creatureNode, spine, postLaunchSuppressSeconds);
        }
        finally
        {
            if (tree != null && processCallable is { } pc && GodotObject.IsInstanceValid(tree))
                tree.Disconnect(SceneTree.SignalName.ProcessFrame, pc);

            if (GodotObject.IsInstanceValid(creatureNode))
                SuppressAll(creatureNode, spine);

            _suppressDepth = Math.Max(0, _suppressDepth - 1);
        }
    }

    private static async Task RunPostSuppressAsync(
        NCreature creatureNode,
        MegaSprite? spine,
        float postLaunchSuppressSeconds)
    {
        var postStart = DanmakuTimeStopController.WorldMsec;
        var postMs = (ulong)Mathf.RoundToInt(Mathf.Max(postLaunchSuppressSeconds, 0f) * 1000f);
        while (DanmakuTimeStopController.WorldMsec - postStart < postMs)
        {
            if (!GodotObject.IsInstanceValid(creatureNode))
                return;

            SuppressAll(creatureNode, spine);
            await DanmakuFrameWait.NextClampedDeltaAsync();
        }
    }

    private static void BeginSuppress(
        NCreature creatureNode,
        MegaSprite? spine,
        ref bool suppressing,
        ref Callable? processCallable,
        ref SceneTree? tree)
    {
        if (suppressing)
            return;

        suppressing = true;
        _suppressDepth++;
        SuppressAll(creatureNode, spine);

        if (!creatureNode.IsInsideTree())
            return;

        tree = creatureNode.GetTree();
        processCallable = Callable.From(() =>
        {
            if (_suppressDepth <= 0)
                return;
            if (!GodotObject.IsInstanceValid(creatureNode))
                return;
            SuppressAll(creatureNode, spine);
        });
        tree.Connect(SceneTree.SignalName.ProcessFrame, processCallable.Value);
    }

    internal static void HideAcidBones(MegaSprite? spine)
    {
        var skeleton = spine?.GetSkeleton();
        if (skeleton == null)
            return;

        foreach (var boneName in AcidBones)
            skeleton.FindBone(boneName)?.Hide();

        ClearAcidSlots(skeleton);
    }

    private static void ClearAcidSlots(MegaSkeleton skeleton)
    {
        var skelObj = skeleton.BoundObject;
        if (skelObj == null || !skelObj.HasMethod("find_slot"))
            return;

        foreach (var slotName in AcidSlots)
        {
            try
            {
                var slotVar = skelObj.Call("find_slot", slotName);
                if (slotVar.VariantType != Variant.Type.Object)
                    continue;

                var slot = slotVar.AsGodotObject();
                if (slot == null)
                    continue;

                if (slot.HasMethod("set_attachment"))
                    slot.Call("set_attachment", default(Variant));
                else if (slot.HasMethod("set_attachment_name"))
                    slot.Call("set_attachment_name", "");

                if (slot.HasMethod("set_color"))
                    slot.Call("set_color", new Color(1f, 1f, 1f, 0f));
            }
            catch
            {
                // ignore slot API differences
            }
        }
    }

    private static void SuppressAll(NCreature creatureNode, MegaSprite? spine)
    {
        SuppressParticles(creatureNode);
        HideAcidBones(spine);
    }

    private static void SuppressParticles(NCreature creatureNode)
    {
        var spit = creatureNode.GetSpecialNode<Node2D>(DanmakuMonsterAnchor.FuzzyWurmSpitBonePath);
        if (spit == null || !GodotObject.IsInstanceValid(spit))
            return;

        spit.Visible = false;
        spit.Modulate = new Color(1f, 1f, 1f, 0f);

        var particles = spit.GetNodeOrNull<CpuParticles2D>("TrailParticles");
        if (particles != null && GodotObject.IsInstanceValid(particles))
            particles.Emitting = false;
    }
}
