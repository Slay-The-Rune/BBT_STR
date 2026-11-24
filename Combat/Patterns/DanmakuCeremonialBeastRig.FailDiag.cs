using System.Globalization;
using System.Text;
using Godot;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 临时探针，查仪式兽拼刀失败时鹿为什么看不见。不改位移、节奏或抬层。
/// 游戏控制台和 BBT_STR 日志里搜 <c>[BeastFailDiag]</c>。
/// 默认关闭：<see cref="BeastFailDiagEnabled"/> 是 false。正式包和日常 Debug 安装都不要跑这条约 2000 行的探针。
/// 只有单独排障时才改成 true，查完改回。每帧 <c>get_animation_state</c> / <c>get_slots</c> 会重新包装骨架并把放慢倍率冲掉，计时会被带偏。
/// <c>frame_pre_draw</c> 和清根位移回调里的读数只在失败收步（<c>plow_end</c>）期间挂上，
/// 冲撞和橙魂 CG 不走。关掉时这些入口直接返回，不接绘制回调，也不读骨架。
/// 删掉本文件后，主文件里没有实现的 partial 声明会连同调用一起被编译器去掉。
/// </summary>
internal sealed partial class DanmakuCeremonialBeastRig
{
    /// <summary>日常安装保持 false。true 才会接上绘制前探针并读骨架。</summary>
    private const bool BeastFailDiagEnabled = false;

    private const int BeastFailDiagLineCap = 2500;

    private const int BeastFailDiagTreeCap = 80;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private bool _failDiagConnected;

    private bool _failDiagStopped;

    private int _failDiagLines;

    private int _failDiagTrees;

    private int _failDiagPre;

    private int _failDiagHot;

    private int _failDiagInvalidLogs;

    private bool _failDiagGuide;

    /// <summary>
    /// <see cref="Engine.GetProcessFrames"/> 在 Godot 4.4 的 C# 绑定里是 ulong，有的 4.5 绑定是 long。
    /// 存成 long，调用处显式转换，两种绑定都能编过。
    /// </summary>
    private long _failDiagHookPf = -1;

    private GodotObject? _failDiagState;

    private bool _failDiagHookTiny;

    private string _failDiagHookTrace = "";

    private string _failDiagSig = "";

    private string _failDiagMark = "-";

    private Callable _failDiagPreDraw;

    private Shot _failDiagShot = new();

    private PinInfo _failDiagPin;

    private Node? _failDiagAnimTree;

    private int _failDiagAnimTreeMiss;

    private Node? _failDiagAnimPlayer;

    private int _failDiagAnimPlayerMiss;

    private int _failDiagPlayback;

    private int _failDiagPlaybackTries;

    #region BeastFailDiag

    partial void BeastFailDiagArm()
    {
        if (_phantom)
            return;

        if (!BeastFailDiagEnabled || _failDiagStopped || _failDiagGuide)
            return;

        _failDiagGuide = true;
        FailDiagWrite(
            "GUIDE temporary probe. Default is off (release and daily Debug packs must leave BeastFailDiagEnabled false). Toggle: BeastFailDiagEnabled in DanmakuCeremonialBeastRig.FailDiag.cs. " +
            "frame_pre_draw connects only while EndPlow fail-guard is on (PlayEndCharge). " +
            "Charge, hurt, and the d=0 orange CG do not get per-frame spine reads, and their snaps skip anim/slots (anim=- slots=skip) so they do not wrap the animation state. " +
            "SNAP=state (predraw is just before the frame draws; other where= values are the call itself). " +
            "PIN=reapply-before -> reapply-after; catch-up's update_skeleton sits between them. " +
            "CATCH=which object update_skeleton is called on. TREE/OUT=parents and odd nodes, only when the signature changes. " +
            "effZ adds ancestor CanvasItem z while ZAsRelative=1, skipping plain Nodes, and stops at the first absolute z. behind=ShowBehindParent and does not by itself lower effZ. " +
            "inFound=0 means there is no interior sample; occ is the arena then. meshBelow=1 means a mesh effZ is under occ. behind=1 with meshBelow=0 is not under the box. " +
            "cover=fraction of the hit bounds inside the opaque interior. " +
            "alphaHide tintHide slotsEmpty scaleHide rootTiny boundsTiny orphan spriteMiss vlHide clipHit diffLayer diffVp are separate readings. offscreen and a z tie are logged but are not anyHide. " +
            "hook trace is root_adjust local x,y,sx,sy at before_world_transforms during fail-guard only, pre then post our zeroing; a second pair is update_skeleton(0). " +
            "slotFix counts frames where every slot attachment was cleared and setup attachments were put back before the mesh rebuild. slots-restored is the first frame of such a streak. " +
            "flags are 1 only for a positive reading. dense lines while fail-guard. " +
            "restore is the last sample before position and z are put back. " +
            "Repro: d=0 CG run should be smooth (no per-frame probe). dm 61 2, let one charge stay visible, miss once (deer stays visible, slotFix>0 if the clip clears attachments), succeed once (slash still above the deer). Copy from GUIDE through disarm.");
        FailDiagWrite("arm guide-only");
    }

    partial void BeastFailDiagWatch(bool on)
    {
        if (_phantom)
            return;

        if (on)
            FailDiagConnect();
        else
            BeastFailDiagDisarm();
    }

    partial void BeastFailDiagNote(string message)
    {
        if (_phantom)
            return;

        if (!BeastFailDiagEnabled || _failDiagStopped)
            return;

        FailDiagWrite(message);
    }

    private void FailDiagConnect()
    {
        if (!BeastFailDiagEnabled || _failDiagConnected || _failDiagStopped)
            return;

        try
        {
            var server = Engine.GetSingleton("RenderingServer");
            if (server == null)
            {
                FailDiagWrite("arm-no-rendering-server");
                return;
            }

            _failDiagPreDraw = Callable.From(() => FailDiagOnPreDraw());
            var err = server.Connect("frame_pre_draw", _failDiagPreDraw);
            _failDiagConnected = err == Error.Ok;
            _failDiagHot = Math.Max(_failDiagHot, 8);
            FailDiagWrite("watch connect=" + err.ToString());
        }
        catch (Exception ex)
        {
            FailDiagWrite("arm-ex " + FailDiagOne(ex.Message));
        }
    }

    partial void BeastFailDiagDisarm()
    {
        if (!_failDiagConnected)
            return;

        _failDiagConnected = false;
        FailDiagWrite("disarm");
        try
        {
            var server = Engine.GetSingleton("RenderingServer");
            if (server != null && server.IsConnected("frame_pre_draw", _failDiagPreDraw))
                server.Disconnect("frame_pre_draw", _failDiagPreDraw);
        }
        catch (Exception ex)
        {
            FailDiagWrite("disarm-ex " + FailDiagOne(ex.Message));
        }
    }

    partial void BeastFailDiagHook(string phase)
    {
        if (_phantom)
            return;

        // 冲撞和 CG 的清根位移回调不读骨架。每帧包一层动画状态会把放慢冲掉，跑起来一抽一抽。
        if (!BeastFailDiagEnabled || !_guardRootScale || _rootBone == null || !GodotObject.IsInstanceValid(_rootBone))
            return;

        try
        {
            var pf = FailDiagFrame();
            if (pf != _failDiagHookPf)
            {
                _failDiagHookPf = pf;
                _failDiagHookTrace = "";
                _failDiagHookTiny = false;
            }

            var x = FailDiagCallF(_rootBone, "get_x");
            var y = FailDiagCallF(_rootBone, "get_y");
            var sx = FailDiagCallF(_rootBone, "get_scale_x");
            var sy = FailDiagCallF(_rootBone, "get_scale_y");
            if (Mathf.Abs(sx) < 0.02f || Mathf.Abs(sy) < 0.02f)
                _failDiagHookTiny = true;

            if (_failDiagHookTrace.Length == 0)
            {
                var anim = _rootHookAnim.Length == 0 ? "-" : _rootHookAnim;
                _failDiagHookTrace = "g=" + B(_guardRootScale) + "|anim=" + FailDiagClean(anim) + "|";
            }

            if (_failDiagHookTrace.Length < 280)
            {
                if (!_failDiagHookTrace.EndsWith('|'))
                    _failDiagHookTrace += ">";
                _failDiagHookTrace += phase
                    + ":" + F(x) + "," + F(y) + "," + F(sx) + "," + F(sy);
            }
        }
        catch
        {
            // 探针失败不能挡住清根位移。
        }
    }

    partial void BeastFailDiag(string where)
    {
        if (_phantom)
            return;

        if (!BeastFailDiagEnabled || _failDiagStopped)
            return;

        try
        {
            if (where == "reapply-before")
            {
                if (!IsValid)
                    return;

                FailDiagCollect();
                _failDiagPin = FailDiagTakePin();
                return;
            }

            if (where == "reapply-after")
            {
                if (!IsValid)
                {
                    FailDiagWrite(FailDiagTag("PIN") + " invalid");
                    return;
                }

                FailDiagCollect();
                FailDiagWritePin(FailDiagTakePin());
                return;
            }

            if (where is "create" or "lift" or "PlayCharge" or "PlayHurt" or "PlayEndCharge" or "restore"
                or "lift-invalid" or "PlayEndCharge-invalid" or "PlayEndCharge-notbeast")
                _failDiagMark = where;

            if (where == "PlayCharge")
                _failDiagHot = Math.Max(_failDiagHot, 30);
            else if (where == "PlayHurt")
                _failDiagHot = Math.Max(_failDiagHot, 48);
            else if (where is "create" or "lift")
                _failDiagHot = Math.Max(_failDiagHot, 8);

            var forceTree = where is "create" or "lift" or "PlayCharge" or "PlayHurt" or "PlayEndCharge" or "restore"
                || where == "catch-before"
                || where.StartsWith("catch:", StringComparison.Ordinal);
            if (where == "catch-before" || where.StartsWith("catch:", StringComparison.Ordinal))
                FailDiagWriteCatch(where);

            FailDiagWriteSnap(where, forceTree);
        }
        catch (Exception ex)
        {
            FailDiagWrite("probe-error where=" + where + " " + FailDiagOne(ex.ToString()));
        }
    }

    private void FailDiagOnPreDraw()
    {
        if (!BeastFailDiagEnabled || _failDiagStopped || !_failDiagConnected || !_guardRootScale)
            return;

        try
        {
            BeastFailDiag("predraw");
        }
        catch (Exception ex)
        {
            FailDiagWrite("predraw-ex " + FailDiagOne(ex.Message));
        }
    }

    private void FailDiagWriteSnap(string where, bool forceTree)
    {
        if (_failDiagStopped)
            return;

        if (!IsValid)
        {
            if (_failDiagInvalidLogs++ < 3)
                FailDiagWrite(FailDiagTag("SNAP") + " where=" + where + " invalid=1 ev=" + _failDiagMark);
            return;
        }

        FailDiagCollect();
        var sig = FailDiagSig();
        var changed = sig != _failDiagSig;
        if (changed)
            _failDiagSig = sig;

        if (where == "predraw")
        {
            if (_failDiagHot > 0)
                _failDiagHot--;
            _failDiagPre++;
            var dense = _guardRootScale || _failDiagHot > 0 || _failDiagShot.PartialOverlap || _failDiagShot.AnyHide;
            if (!forceTree && !changed && !dense && _failDiagPre % 12 != 0)
                return;
        }

        FailDiagWrite(FailDiagFormatSnap(where));
        if ((forceTree || changed) && _failDiagTrees < BeastFailDiagTreeCap)
        {
            _failDiagTrees++;
            FailDiagWriteChain();
            FailDiagWriteOutliers();
        }
    }

    private void FailDiagCollect()
    {
        _failDiagShot = new Shot
        {
            Cover = -1f,
            MinA = float.NaN,
            SkelA = float.NaN,
            HookAge = -1,
            ClipRemain = 1f,
        };
        var shot = _failDiagShot;
        shot.Guard = _guardRootScale;
        shot.Lifted = _lifted;
        shot.CatchPend = _catchUpPose;
        shot.LiftZ = _liftZ;
        shot.Hooked = _hooked;
        try
        {
            shot.Orange = DanmakuOrangeSoulGameplay.IsActive;
        }
        catch
        {
            shot.Orange = false;
        }

        try
        {
            // 没进失败收步就不要包动画状态。create / PlayCharge 各包一次也会在 CG 里把包装对象留到奔跑段。
            shot.Anim = _guardRootScale || _failDiagState != null
                ? FailDiagCachedAnimName()
                : "-";
        }
        catch
        {
            shot.Anim = "err";
        }

        FailDiagFillHook(shot);
        FailDiagFillBody(shot);
        FailDiagFillSprite(shot);
        FailDiagFillRoot(shot);
        FailDiagFillBounds(shot);
        FailDiagFillArena(shot);
        FailDiagFillMesh(shot);
        FailDiagFillSlots(shot);
        FailDiagFillAnim(shot);
        FailDiagFinishFlags(shot);
    }

    private void FailDiagFillHook(Shot shot)
    {
        shot.HookTrace = _failDiagHookTrace.Length == 0 ? "-" : _failDiagHookTrace;
        shot.HookTiny = _failDiagHookTiny;
        if (_failDiagHookPf < 0)
        {
            shot.HookAge = -1;
            return;
        }

        try
        {
            var age = FailDiagFrame() - _failDiagHookPf;
            shot.HookAge = age < 0 || age > int.MaxValue ? -1 : (int)age;
        }
        catch
        {
            shot.HookAge = -1;
        }
    }

    private void FailDiagFillBody(Shot shot)
    {
        try
        {
            var body = _body;
            shot.BodyVis = body.Visible;
            shot.BodyTree = body.IsVisibleInTree();
            shot.BodyMod = body.Modulate;
            shot.BodySelf = body.SelfModulate;
            shot.BodyPos = body.GlobalPosition;
            shot.BodyScale = body.Scale;
            shot.BodyGScale = body.GlobalScale;
            shot.BodyZ = body.ZIndex;
            shot.BodyRel = body.ZAsRelative;
            shot.BodyBehind = body.ShowBehindParent;
            shot.BodyEff = FailDiagEffZ(body);
            shot.BodyTop = body.TopLevel;
            shot.BodyClip = FailDiagClipToken(body);
            shot.BodyYSort = body.YSortEnabled;
            shot.BodyVl = body.VisibilityLayer;
            shot.BodyLayer = FailDiagLayer(body);
            shot.BodyVp = FailDiagVp(body);
            shot.BodyChainA = FailDiagChainA(body);
            shot.HomeDelta = body.GlobalPosition - _homeGlobal;
        }
        catch
        {
            shot.BodyErr = true;
        }
    }

    private void FailDiagFillSprite(Shot shot)
    {
        try
        {
            var sprite = FailDiagSpriteNode();
            shot.Sprite = sprite;
            if (sprite == null)
            {
                shot.SpriteMiss = true;
                return;
            }

            shot.SpriteCls = sprite.GetClass().ToString();
            shot.SpriteId = sprite.GetInstanceId();
            shot.SpriteUnder = FailDiagUnder(sprite, _body);
            shot.SameBody = sprite == _body;
            var parent = sprite.GetParent();
            shot.SpriteParent = parent == null
                ? "-"
                : FailDiagClean(parent.Name.ToString()) + ":" + parent.GetClass();
            if (sprite is CanvasItem item)
            {
                shot.SpriteVis = item.Visible;
                shot.SpriteTree = item.IsVisibleInTree();
                shot.SpriteMod = item.Modulate;
                shot.SpriteSelf = item.SelfModulate;
                shot.SpriteZ = item.ZIndex;
                shot.SpriteRel = item.ZAsRelative;
                shot.SpriteBehind = item.ShowBehindParent;
                shot.SpriteEff = FailDiagEffZ(item);
                shot.SpriteClip = FailDiagClipToken(item);
                shot.SpriteVl = item.VisibilityLayer;
                shot.SpriteMat = FailDiagMat(item);
            }

            if (sprite is Node2D node2D)
            {
                shot.SpriteTop = node2D.TopLevel;
                shot.SpriteGScale = node2D.GlobalScale;
            }

            shot.SpriteChild = sprite.GetChildCount();
            shot.SpriteLayer = FailDiagLayer(sprite);
            shot.SpriteVp = FailDiagVp(sprite);
            shot.SpriteChainA = FailDiagChainA(sprite);
            if (sprite.HasMethod("get_time_scale"))
                shot.SpriteTs = sprite.Call("get_time_scale").AsSingle();
            else
                shot.SpriteTs = float.NaN;
            shot.Kids = FailDiagKids(sprite);
        }
        catch
        {
            shot.SpriteErr = true;
        }
    }

    private void FailDiagFillRoot(Shot shot)
    {
        if (_rootBone == null || !GodotObject.IsInstanceValid(_rootBone))
        {
            shot.RootMiss = true;
            return;
        }

        shot.RootX = FailDiagCallF(_rootBone, "get_x");
        shot.RootY = FailDiagCallF(_rootBone, "get_y");
        shot.RootSx = FailDiagCallF(_rootBone, "get_scale_x");
        shot.RootSy = FailDiagCallF(_rootBone, "get_scale_y");
        shot.RootRot = FailDiagCallF(_rootBone, "get_rotation");
        shot.RootWx = FailDiagCallF(_rootBone, "get_world_x");
        shot.RootWy = FailDiagCallF(_rootBone, "get_world_y");
        shot.RootTiny = Mathf.Abs(shot.RootSx) < 0.02f || Mathf.Abs(shot.RootSy) < 0.02f;
    }

    private void FailDiagFillBounds(Shot shot)
    {
        shot.BoundsOk = _shapeValid && _bounds.Size.X > 0.5f && _bounds.Size.Y > 0.5f;
        shot.Bounds = _bounds;
        if (!shot.BoundsOk)
            return;

        var center = _bounds.GetCenter();
        shot.PoseOff = center - shot.BodyPos;
        shot.BoundsTiny = _bounds.Size.X < 4f || _bounds.Size.Y < 4f;
        try
        {
            var view = _body.GetViewport()?.GetVisibleRect() ?? default;
            shot.View = view;
            if (view.Size.X > 1f && view.Size.Y > 1f)
                shot.Offscreen = !view.Intersects(_bounds, includeBorders: true);
        }
        catch
        {
            shot.Offscreen = false;
        }
    }

    private void FailDiagFillArena(Shot shot)
    {
        DanmakuArena? arena = null;
        try
        {
            arena = DanmakuArenaHost.Arena;
            if (arena == null || !GodotObject.IsInstanceValid(arena.Node))
                return;

            shot.ArenaOk = true;
            var node = arena.Node;
            shot.ArenaZ = node.ZIndex;
            shot.ArenaRel = node.ZAsRelative;
            shot.ArenaEff = FailDiagEffZ(node);
            shot.HasOcclusion = true;
            shot.OcclusionEff = shot.ArenaEff;
            shot.ArenaModA = node.Modulate.A * node.SelfModulate.A;
            shot.ArenaRect = node.GetGlobalRect();
            shot.ArenaLayer = FailDiagLayer(node);
            shot.ArenaVp = FailDiagVp(node);
            var deerVp = shot.SpriteMiss ? shot.BodyVp : shot.SpriteVp;
            shot.VpSame = deerVp != 0 && shot.ArenaVp != 0 && deerVp == shot.ArenaVp;
            shot.DiffVp = deerVp != 0 && shot.ArenaVp != 0 && deerVp != shot.ArenaVp;
            var arenaParent = node.GetParent();
            var deerParent = _node.GetParent();
            shot.SameParent = arenaParent != null && arenaParent == deerParent;
            if (shot.SameParent)
            {
                shot.ArenaIndex = node.GetIndex();
                shot.DeerIndex = _node.GetIndex();
            }
        }
        catch
        {
            shot.ArenaErr = true;
            return;
        }

        if (arena == null || !shot.ArenaOk)
            return;

        try
        {
            var interior = arena.Interior;
            if (interior != null && GodotObject.IsInstanceValid(interior))
            {
                var inRect = interior.GetGlobalRect();
                var inZ = interior.ZIndex;
                var inEff = FailDiagEffZ(interior);
                var inModA = interior.Modulate.A * interior.SelfModulate.A;
                var inA = float.NaN;
                if (interior is ColorRect color)
                    inA = color.Color.A;
                shot.InRect = inRect;
                shot.InZ = inZ;
                shot.InEff = inEff;
                shot.InModA = inModA;
                shot.InA = inA;
                shot.BoxOpaque = inA * inModA > 0.9f;
                shot.InteriorFound = true;
                shot.OcclusionEff = inEff;
                if (shot.BoundsOk)
                    shot.Cover = FailDiagCover(shot.Bounds, inRect);
            }
        }
        catch
        {
            shot.InteriorFound = false;
        }

        try
        {
            if (arena.LocalSoul?.Node is CanvasItem soul && GodotObject.IsInstanceValid(soul))
            {
                shot.SoulOk = true;
                shot.SoulZ = soul.ZIndex;
                shot.SoulEff = FailDiagEffZ(soul);
                shot.SoulVis = soul.IsVisibleInTree();
            }
        }
        catch
        {
            shot.SoulOk = false;
        }

        shot.Dim = FailDiagDim();
    }

    private void FailDiagFillMesh(Shot shot)
    {
        var mesh = new MeshRoll
        {
            ZMin = int.MaxValue,
            ZMax = int.MinValue,
            EffMin = int.MaxValue,
            EffMax = int.MinValue,
        };
        shot.Outliers = [];
        if (shot.Sprite is Node sprite && GodotObject.IsInstanceValid(sprite))
            FailDiagWalk(sprite, 0, shot, ref mesh);

        shot.Mesh = mesh;
    }

    private void FailDiagWalk(Node node, int depth, Shot shot, ref MeshRoll mesh)
    {
        if (depth > 5 || !GodotObject.IsInstanceValid(node))
            return;

        var childCount = node.GetChildCount();
        for (var i = 0; i < childCount; i++)
        {
            Node child;
            try
            {
                child = node.GetChild(i);
            }
            catch
            {
                continue;
            }

            if (!GodotObject.IsInstanceValid(child))
                continue;

            if (child is CanvasItem item)
            {
                try
                {
                    var cls = item.GetClass().ToString();
                    var meshClass = cls.Contains("Mesh", StringComparison.Ordinal);
                    var eff = FailDiagEffZ(item);
                    if (meshClass)
                        FailDiagAddMesh(shot, item, eff, ref mesh);
                    else
                        mesh.Other++;

                    if (shot.Outliers.Count < 12)
                    {
                        if (FailDiagOutlier(item, eff, meshClass, shot))
                            shot.Outliers.Add(FailDiagDescribe(item, eff, shot));
                    }
                    else if (FailDiagOutlier(item, eff, meshClass, shot))
                    {
                        mesh.OutlierMore++;
                    }
                }
                catch
                {
                    mesh.Err++;
                }
            }

            FailDiagWalk(child, depth + 1, shot, ref mesh);
        }
    }

    private static void FailDiagAddMesh(Shot shot, CanvasItem item, int eff, ref MeshRoll mesh)
    {
        mesh.N++;
        if (item.Visible)
            mesh.Vis++;
        if (item.IsVisibleInTree())
            mesh.Tree++;
        if (item.ShowBehindParent)
            mesh.Behind++;
        if (item.ZAsRelative)
            mesh.Rel++;
        else
            mesh.Abs++;
        if (item.Modulate.A * item.SelfModulate.A < 0.05f)
            mesh.ALow++;
        if (item.VisibilityLayer == 0)
            mesh.Vl0++;
        if (FailDiagClipToken(item) != "0")
            mesh.Clip++;
        if (item.Material != null)
            mesh.Mat++;
        if (item is Node2D node2D
            && (Mathf.Abs(node2D.GlobalScale.X) < 0.02f || Mathf.Abs(node2D.GlobalScale.Y) < 0.02f))
            mesh.Scale0++;
        if (item.ZIndex < mesh.ZMin)
            mesh.ZMin = item.ZIndex;
        if (item.ZIndex > mesh.ZMax)
            mesh.ZMax = item.ZIndex;
        if (eff < mesh.EffMin)
            mesh.EffMin = eff;
        if (eff > mesh.EffMax)
            mesh.EffMax = eff;
        if (!shot.HasOcclusion)
            return;
        if (eff < shot.OcclusionEff)
            mesh.Below++;
        else if (eff == shot.OcclusionEff)
            mesh.Tie++;
    }

    private static bool FailDiagOutlier(CanvasItem item, int eff, bool meshClass, Shot shot)
    {
        if (!item.Visible || !item.IsVisibleInTree())
            return true;
        if (item.Modulate.A * item.SelfModulate.A < 0.9f)
            return true;
        if (item is Node2D node2D
            && (Mathf.Abs(node2D.GlobalScale.X) < 0.05f || Mathf.Abs(node2D.GlobalScale.Y) < 0.05f))
            return true;
        if (FailDiagClipToken(item) != "0" || item.Material != null || item.VisibilityLayer == 0)
            return true;
        if (!item.ZAsRelative || FailDiagTop(item))
            return true;
        if (item.ZAsRelative && (item.ZIndex < -1 || item.ZIndex > 1))
            return true;
        return meshClass && shot.HasOcclusion && eff <= shot.OcclusionEff;
    }

    private void FailDiagFillSlots(Shot shot)
    {
        if (!_guardRootScale && _slotCache == null)
        {
            shot.Slots = "skip";
            return;
        }

        // 不要每帧 get_skeleton()。那会再 Connect 一次失效信号，冲撞和收步都会抽。
        GodotObject? skel = null;
        try
        {
            skel = _skeleton?.BoundObject;
        }
        catch
        {
            skel = null;
        }

        if (skel == null || !GodotObject.IsInstanceValid(skel))
        {
            shot.Slots = "unread";
            return;
        }

        var skelA = float.NaN;
        try
        {
            if (skel.HasMethod("get_color"))
            {
                var color = skel.Call("get_color");
                if (color.VariantType == Variant.Type.Color)
                    skelA = color.AsColor().A;
            }
        }
        catch
        {
            skelA = float.NaN;
        }

        shot.SkelA = skelA;
        Godot.Collections.Array? slots;
        try
        {
            slots = SlotCache();
        }
        catch
        {
            shot.Slots = "unread";
            return;
        }

        if (slots == null)
        {
            shot.Slots = "no-slots";
            return;
        }

        var n = 0;
        var att = 0;
        var low = 0;
        var read = 0;
        var minA = float.NaN;
        var names = new StringBuilder();
        foreach (var item in slots)
        {
            n++;
            var slot = item.AsGodotObject();
            if (slot == null || !GodotObject.IsInstanceValid(slot))
                continue;

            var hasAtt = false;
            GodotObject? attObj = null;
            try
            {
                if (slot.HasMethod("get_attachment"))
                {
                    var attachment = slot.Call("get_attachment");
                    if (attachment.VariantType == Variant.Type.Object)
                    {
                        attObj = attachment.AsGodotObject();
                        hasAtt = attObj != null;
                    }
                }
            }
            catch
            {
                hasAtt = false;
            }

            if (!hasAtt)
                continue;

            att++;
            var slotA = float.NaN;
            var attA = float.NaN;
            try
            {
                if (slot.HasMethod("get_color"))
                {
                    var color = slot.Call("get_color");
                    if (color.VariantType == Variant.Type.Color)
                        slotA = color.AsColor().A;
                }
            }
            catch
            {
                slotA = float.NaN;
            }

            try
            {
                if (attObj != null && attObj.HasMethod("get_color"))
                {
                    var color = attObj.Call("get_color");
                    if (color.VariantType == Variant.Type.Color)
                        attA = color.AsColor().A;
                }
            }
            catch
            {
                attA = float.NaN;
            }

            if (float.IsNaN(slotA) && float.IsNaN(attA))
                continue;

            read++;
            var effA = float.IsNaN(slotA) ? 1f : slotA;
            if (!float.IsNaN(attA))
                effA *= attA;
            if (!float.IsNaN(skelA))
                effA *= skelA;
            if (float.IsNaN(minA) || effA < minA)
                minA = effA;
            if (effA >= 0.05f)
                continue;

            low++;
            if (names.Length >= 80)
                continue;
            if (names.Length > 0)
                names.Append(',');
            names.Append(FailDiagClean(FailDiagSlotName(slot)));
        }

        shot.SlotN = n;
        shot.Att = att;
        shot.Low = low;
        shot.SlotRead = read;
        shot.MinA = minA;
        shot.SlotsRead = true;
        shot.Slots = "n=" + n.ToString(Inv)
            + ",att=" + att.ToString(Inv)
            + ",read=" + read.ToString(Inv)
            + ",low=" + low.ToString(Inv)
            + ",minA=" + F(minA)
            + ",skelA=" + F(skelA)
            + (names.Length > 0 ? ",lowNames=" + names : "");
    }

    private void FailDiagFillAnim(Shot shot)
    {
        if (!_guardRootScale && _failDiagState == null)
        {
            shot.Sm = "skip";
            shot.Ap = "skip";
            shot.Tracks = "-";
            return;
        }

        shot.Sm = FailDiagState(ref _failDiagAnimTree, ref _failDiagAnimTreeMiss, "AnimationTree", stateMachine: true);
        shot.Ap = FailDiagState(ref _failDiagAnimPlayer, ref _failDiagAnimPlayerMiss, "AnimationPlayer", stateMachine: false);
        shot.Tracks = FailDiagTracks(shot.Sprite);
    }

    private void FailDiagFinishFlags(Shot shot)
    {
        try
        {
            FailDiagFillClip(shot);
        }
        catch
        {
            shot.ClipOn = false;
        }

        var bodyFade = !shot.BodyTree || shot.BodyChainA < 0.05f;
        var spriteFade = !shot.SpriteMiss && (!shot.SpriteTree || shot.SpriteChainA < 0.05f);
        var meshFade = shot.Mesh.N > 0 && shot.Mesh.ALow * 2 >= shot.Mesh.N;
        shot.AlphaHide = shot.BodyErr || bodyFade || spriteFade || meshFade;
        shot.ScaleHide = shot.RootTiny
            || Mathf.Abs(shot.BodyGScale.X) < 0.02f
            || Mathf.Abs(shot.BodyGScale.Y) < 0.02f;
        shot.SlotsEmpty = shot.SlotsRead && shot.SlotN > 0 && shot.Att == 0;
        shot.TintHide = (shot.SlotsRead && shot.SkelA < 0.05f)
            || (shot.SlotRead > 0 && shot.Low * 2 >= shot.SlotRead);
        shot.MeshBelow = shot.ArenaOk && shot.Mesh.Below > 0;
        var deerLayer = shot.SpriteMiss ? shot.BodyLayer : shot.SpriteLayer;
        shot.DiffLayer = shot.ArenaOk && deerLayer != shot.ArenaLayer;
        shot.VlHide = shot.BodyVl == 0 || (!shot.SpriteMiss && shot.SpriteVl == 0);
        shot.Orphan = !shot.SpriteMiss && !shot.SpriteUnder;
        shot.ClipHit = shot.ClipNoRect || (shot.ClipOn && shot.BoundsOk && shot.ClipRemain < 0.2f);
        shot.PartialOverlap = shot.Cover > 0.05f && shot.Cover < 0.98f;
        shot.AnyHide = shot.AlphaHide
            || shot.ScaleHide
            || shot.BoundsTiny
            || shot.SlotsEmpty
            || shot.TintHide
            || shot.MeshBelow
            || shot.DiffLayer
            || shot.DiffVp
            || shot.ClipHit
            || shot.SpriteMiss
            || shot.Orphan
            || shot.VlHide;
    }

    private void FailDiagFillClip(Shot shot)
    {
        var start = shot.Sprite ?? (Node)_body;
        var guard = 0;
        for (Node? node = start; node != null && guard++ < 16; node = node.GetParent())
        {
            if (node is not CanvasItem item)
                continue;
            var clips = FailDiagClipToken(item) != "0";
            if (!clips)
                continue;

            shot.ClipOn = true;
            if (node is Control control)
            {
                var rect = control.GetGlobalRect();
                if (rect.Size.X < 1f || rect.Size.Y < 1f)
                    shot.ClipNoRect = true;
                else if (shot.BoundsOk)
                    shot.ClipRemain = Mathf.Min(shot.ClipRemain, FailDiagCover(shot.Bounds, rect));
            }
            else
            {
                shot.ClipNoRect = true;
            }
        }
    }

    private string FailDiagFormatSnap(string where)
    {
        var s = _failDiagShot;
        var sb = new StringBuilder(1400);
        sb.Append(FailDiagTag("SNAP"));
        sb.Append(" where=").Append(where);
        sb.Append(" ev=").Append(_failDiagMark);
        sb.Append(" hot=").Append(_failDiagHot.ToString(Inv));
        sb.Append(" orange=").Append(B(s.Orange));
        sb.Append(" guard=").Append(B(s.Guard));
        sb.Append(" lifted=").Append(B(s.Lifted));
        sb.Append(" catchPend=").Append(B(s.CatchPend));
        sb.Append(" liftZ=").Append(s.LiftZ.ToString(Inv));
        sb.Append(" hooked=").Append(B(s.Hooked));
        sb.Append(" slotFix=").Append(_slotRestores.ToString(Inv));
        sb.Append(" anim=").Append(FailDiagClean(s.Anim));
        sb.Append(" sm=").Append(s.Sm);
        sb.Append(" ap=").Append(s.Ap);
        sb.Append(" tr=").Append(s.Tracks);
        sb.Append(" body[");
        if (s.BodyErr)
        {
            sb.Append("err");
        }
        else
        {
            sb.Append("vis=").Append(B(s.BodyVis));
            sb.Append(" tree=").Append(B(s.BodyTree));
            sb.Append(" mod=").Append(FailDiagColor(s.BodyMod));
            sb.Append(" self=").Append(FailDiagColor(s.BodySelf));
            sb.Append(" gpos=").Append(F(s.BodyPos.X)).Append(',').Append(F(s.BodyPos.Y));
            sb.Append(" dx=").Append(F(s.HomeDelta.X)).Append(',').Append(F(s.HomeDelta.Y));
            sb.Append(" gsc=").Append(F(s.BodyGScale.X)).Append(',').Append(F(s.BodyGScale.Y));
            sb.Append(" sc=").Append(F(s.BodyScale.X)).Append(',').Append(F(s.BodyScale.Y));
            sb.Append(" z=").Append(s.BodyZ.ToString(Inv));
            sb.Append(" rel=").Append(B(s.BodyRel));
            sb.Append(" behind=").Append(B(s.BodyBehind));
            sb.Append(" eff=").Append(s.BodyEff.ToString(Inv));
            sb.Append(" top=").Append(B(s.BodyTop));
            sb.Append(" clip=").Append(s.BodyClip);
            sb.Append(" ysort=").Append(B(s.BodyYSort));
            sb.Append(" vl=").Append(s.BodyVl.ToString(Inv));
            sb.Append(" layer=").Append(s.BodyLayer.ToString(Inv));
            sb.Append(" vp=").Append(s.BodyVp.ToString(Inv));
            sb.Append(" chainA=").Append(F(s.BodyChainA));
        }

        sb.Append("] sprite[");
        if (s.SpriteErr)
            sb.Append("err");
        else if (s.SpriteMiss)
            sb.Append("missing");
        else
        {
            sb.Append("cls=").Append(FailDiagClean(s.SpriteCls));
            sb.Append(" id=").Append(s.SpriteId.ToString(Inv));
            sb.Append(" sameBody=").Append(B(s.SameBody));
            sb.Append(" under=").Append(B(s.SpriteUnder));
            sb.Append(" parent=").Append(s.SpriteParent);
            sb.Append(" vis=").Append(B(s.SpriteVis));
            sb.Append(" tree=").Append(B(s.SpriteTree));
            sb.Append(" mod=").Append(FailDiagColor(s.SpriteMod));
            sb.Append(" self=").Append(FailDiagColor(s.SpriteSelf));
            sb.Append(" gsc=").Append(F(s.SpriteGScale.X)).Append(',').Append(F(s.SpriteGScale.Y));
            sb.Append(" z=").Append(s.SpriteZ.ToString(Inv));
            sb.Append(" rel=").Append(B(s.SpriteRel));
            sb.Append(" behind=").Append(B(s.SpriteBehind));
            sb.Append(" eff=").Append(s.SpriteEff.ToString(Inv));
            sb.Append(" top=").Append(B(s.SpriteTop));
            sb.Append(" clip=").Append(s.SpriteClip);
            sb.Append(" vl=").Append(s.SpriteVl.ToString(Inv));
            sb.Append(" layer=").Append(s.SpriteLayer.ToString(Inv));
            sb.Append(" vp=").Append(s.SpriteVp.ToString(Inv));
            sb.Append(" chainA=").Append(F(s.SpriteChainA));
            sb.Append(" child=").Append(s.SpriteChild.ToString(Inv));
            sb.Append(" ts=").Append(F(s.SpriteTs));
            sb.Append(" mat=").Append(s.SpriteMat);
            sb.Append(" kids=").Append(s.Kids);
        }

        sb.Append("] root[");
        if (s.RootMiss)
            sb.Append("missing");
        else
        {
            sb.Append("x=").Append(F(s.RootX));
            sb.Append(" y=").Append(F(s.RootY));
            sb.Append(" sx=").Append(F(s.RootSx));
            sb.Append(" sy=").Append(F(s.RootSy));
            sb.Append(" rot=").Append(F(s.RootRot));
            sb.Append(" wx=").Append(F(s.RootWx));
            sb.Append(" wy=").Append(F(s.RootWy));
        }

        sb.Append("] hook[age=").Append(s.HookAge.ToString(Inv));
        sb.Append(" tiny=").Append(B(s.HookTiny));
        sb.Append(" ").Append(s.HookTrace);
        sb.Append("] bounds[");
        if (!s.BoundsOk)
            sb.Append("invalid");
        else
        {
            sb.Append("xywh=").Append(F(s.Bounds.Position.X)).Append(',').Append(F(s.Bounds.Position.Y));
            sb.Append(',').Append(F(s.Bounds.Size.X)).Append(',').Append(F(s.Bounds.Size.Y));
            sb.Append(" poseOff=").Append(F(s.PoseOff.X)).Append(',').Append(F(s.PoseOff.Y));
            sb.Append(" cover=").Append(F(s.Cover));
            sb.Append(" tiny=").Append(B(s.BoundsTiny));
            sb.Append(" off=").Append(B(s.Offscreen));
            sb.Append(" view=").Append(F(s.View.Position.X)).Append(',').Append(F(s.View.Position.Y));
            sb.Append(',').Append(F(s.View.Size.X)).Append(',').Append(F(s.View.Size.Y));
        }

        sb.Append("] arena[");
        if (s.ArenaErr)
            sb.Append("err");
        else if (!s.ArenaOk)
            sb.Append("missing");
        else
        {
            sb.Append("z=").Append(s.ArenaZ.ToString(Inv));
            sb.Append(" rel=").Append(B(s.ArenaRel));
            sb.Append(" eff=").Append(s.ArenaEff.ToString(Inv));
            sb.Append(" modA=").Append(F(s.ArenaModA));
            sb.Append(" rect=").Append(FailDiagRect(s.ArenaRect));
            sb.Append(" layer=").Append(s.ArenaLayer.ToString(Inv));
            sb.Append(" vp=").Append(s.ArenaVp.ToString(Inv));
            sb.Append(" vpSame=").Append(B(s.VpSame));
            sb.Append(" sib=");
            if (!s.SameParent)
                sb.Append("diff");
            else
                sb.Append(s.DeerIndex.ToString(Inv)).Append('/').Append(s.ArenaIndex.ToString(Inv));
            sb.Append(" inFound=").Append(B(s.InteriorFound));
            sb.Append(" inA=").Append(F(s.InA));
            sb.Append(" inModA=").Append(F(s.InModA));
            sb.Append(" inZ=").Append(s.InZ.ToString(Inv));
            sb.Append(" inEff=").Append(s.InEff.ToString(Inv));
            sb.Append(" inRect=").Append(FailDiagRect(s.InRect));
            sb.Append(" opaque=").Append(B(s.BoxOpaque));
            if (s.SoulOk)
            {
                sb.Append(" soulZ=").Append(s.SoulZ.ToString(Inv));
                sb.Append(" soulEff=").Append(s.SoulEff.ToString(Inv));
                sb.Append(" soulVis=").Append(B(s.SoulVis));
            }
            else
            {
                sb.Append(" soul=missing");
            }

            sb.Append(' ').Append(s.Dim);
        }

        var m = s.Mesh;
        sb.Append("] mesh[n=").Append(m.N.ToString(Inv));
        sb.Append(" vis=").Append(m.Vis.ToString(Inv));
        sb.Append(" tree=").Append(m.Tree.ToString(Inv));
        sb.Append(" behind=").Append(m.Behind.ToString(Inv));
        sb.Append(" rel=").Append(m.Rel.ToString(Inv));
        sb.Append(" abs=").Append(m.Abs.ToString(Inv));
        sb.Append(" aLow=").Append(m.ALow.ToString(Inv));
        sb.Append(" sc0=").Append(m.Scale0.ToString(Inv));
        sb.Append(" clip=").Append(m.Clip.ToString(Inv));
        sb.Append(" mat=").Append(m.Mat.ToString(Inv));
        sb.Append(" vl0=").Append(m.Vl0.ToString(Inv));
        sb.Append(" other=").Append(m.Other.ToString(Inv));
        sb.Append(" err=").Append(m.Err.ToString(Inv));
        sb.Append(" below=").Append(m.Below.ToString(Inv));
        sb.Append(" tie=").Append(m.Tie.ToString(Inv));
        sb.Append(" occ=").Append(s.HasOcclusion ? s.OcclusionEff.ToString(Inv) : "na");
        if (m.N > 0)
        {
            sb.Append(" z=").Append(m.ZMin.ToString(Inv)).Append("..").Append(m.ZMax.ToString(Inv));
            sb.Append(" eff=").Append(m.EffMin.ToString(Inv)).Append("..").Append(m.EffMax.ToString(Inv));
        }

        sb.Append("] slots[").Append(s.Slots);
        sb.Append("] clip[on=").Append(B(s.ClipOn));
        sb.Append(" noRect=").Append(B(s.ClipNoRect));
        sb.Append(" remain=").Append(F(s.ClipRemain));
        sb.Append("] flags[alphaHide=").Append(B(s.AlphaHide));
        sb.Append(" scaleHide=").Append(B(s.ScaleHide));
        sb.Append(" rootTiny=").Append(B(s.RootTiny));
        sb.Append(" boundsTiny=").Append(B(s.BoundsTiny));
        sb.Append(" offscreen=").Append(B(s.Offscreen));
        sb.Append(" slotsEmpty=").Append(B(s.SlotsEmpty));
        sb.Append(" tintHide=").Append(B(s.TintHide));
        sb.Append(" meshBelow=").Append(B(s.MeshBelow));
        sb.Append(" diffLayer=").Append(B(s.DiffLayer));
        sb.Append(" diffVp=").Append(B(s.DiffVp));
        sb.Append(" clipHit=").Append(B(s.ClipHit));
        sb.Append(" spriteMiss=").Append(B(s.SpriteMiss));
        sb.Append(" orphan=").Append(B(s.Orphan));
        sb.Append(" vlHide=").Append(B(s.VlHide));
        sb.Append(" anyHide=").Append(B(s.AnyHide));
        sb.Append(" overlap=").Append(B(s.PartialOverlap));
        sb.Append(']');
        return sb.ToString();
    }

    private string FailDiagSig()
    {
        var s = _failDiagShot;
        var attBucket = !s.SlotsRead ? -1 : s.Att == 0 ? 0 : s.SlotN > 0 && s.Att >= s.SlotN ? 2 : 1;
        var poseBucket = s.BoundsOk ? Mathf.FloorToInt(s.PoseOff.Length() / 256f) : -1;
        var hookAgeBucket = s.HookAge < 0 ? -1 : s.HookAge == 0 ? 0 : s.HookAge == 1 ? 1 : 2;
        return string.Concat(
            s.Anim, "|", s.Sm, "|", s.Ap, "|",
            B(s.Guard), B(s.Lifted), B(s.Hooked),
            s.BodyZ.ToString(Inv), ",", s.SpriteZ.ToString(Inv), ",", s.SpriteEff.ToString(Inv), ",",
            s.Mesh.EffMin.ToString(Inv), ",", s.Mesh.EffMax.ToString(Inv), ",",
            s.Mesh.Behind.ToString(Inv), ",", s.Mesh.Below.ToString(Inv), ",", s.Mesh.Tie.ToString(Inv), ",",
            s.Mesh.N.ToString(Inv), ",", s.Mesh.Abs.ToString(Inv), ",",
            B(s.AlphaHide), B(s.ScaleHide), B(s.RootTiny), B(s.HookTiny), B(s.BoundsTiny),
            B(s.SlotsEmpty), B(s.TintHide), B(s.MeshBelow), B(s.DiffLayer), B(s.DiffVp),
            B(s.ClipHit), B(s.SpriteMiss), B(s.Orphan), B(s.VlHide), B(s.BoxOpaque),
            attBucket.ToString(Inv), ",", FailDiagQuartile(s.Cover).ToString(Inv), ",",
            poseBucket.ToString(Inv), ",", hookAgeBucket.ToString(Inv), ",",
            s.BodyVl.ToString(Inv), ",", s.SpriteVl.ToString(Inv));
    }

    private void FailDiagWriteCatch(string where)
    {
        GodotObject? chosen = null;
        GodotObject? bound = null;
        Node? found = null;
        try
        {
            chosen = SpineRuntimeObject();
        }
        catch
        {
            chosen = null;
        }

        try
        {
            if (_node.Visuals.SpineBody?.BoundObject is GodotObject obj && GodotObject.IsInstanceValid(obj))
                bound = obj;
        }
        catch
        {
            bound = null;
        }

        try
        {
            found = SpineSpriteNode();
        }
        catch
        {
            found = null;
        }

        FailDiagWrite(
            FailDiagTag("CATCH")
            + " where=" + FailDiagClean(where)
            + " chosen=" + FailDiagId(chosen)
            + " chosenCls=" + FailDiagCls(chosen)
            + " chosenHas=" + B(FailDiagHas(chosen, "update_skeleton"))
            + " bound=" + FailDiagId(bound)
            + " boundCls=" + FailDiagCls(bound)
            + " boundHas=" + B(FailDiagHas(bound, "update_skeleton"))
            + " found=" + FailDiagId(found)
            + " foundCls=" + FailDiagCls(found)
            + " foundHas=" + B(FailDiagHas(found, "update_skeleton"))
            + " same=" + B(bound != null && found != null && bound.GetInstanceId() == found.GetInstanceId()));
    }

    private void FailDiagWritePin(PinInfo now)
    {
        if (!_failDiagPin.Valid)
        {
            FailDiagWrite(FailDiagTag("PIN") + " missing-before");
            return;
        }

        var a = _failDiagPin;
        FailDiagWrite(
            FailDiagTag("PIN")
            + " anim " + FailDiagClean(a.Anim) + "->" + FailDiagClean(now.Anim)
            + " root " + F(a.RootX) + "," + F(a.RootY) + "," + F(a.RootSx) + "," + F(a.RootSy)
            + "->" + F(now.RootX) + "," + F(now.RootY) + "," + F(now.RootSx) + "," + F(now.RootSy)
            + " bodyZ " + a.BodyZ.ToString(Inv) + "->" + now.BodyZ.ToString(Inv)
            + " spriteMiss " + B(a.SpriteMiss) + "->" + B(now.SpriteMiss)
            + " spriteZ " + a.SpriteZ.ToString(Inv) + "->" + now.SpriteZ.ToString(Inv)
            + " spriteRel " + B(a.SpriteRel) + "->" + B(now.SpriteRel)
            + " spriteBehind " + B(a.SpriteBehind) + "->" + B(now.SpriteBehind)
            + " spriteEff " + a.SpriteEff.ToString(Inv) + "->" + now.SpriteEff.ToString(Inv)
            + " meshN " + a.MeshN.ToString(Inv) + "->" + now.MeshN.ToString(Inv)
            + " vis " + a.Vis.ToString(Inv) + "->" + now.Vis.ToString(Inv)
            + " behind " + a.Behind.ToString(Inv) + "->" + now.Behind.ToString(Inv)
            + " rel " + a.Rel.ToString(Inv) + "->" + now.Rel.ToString(Inv)
            + " abs " + a.Abs.ToString(Inv) + "->" + now.Abs.ToString(Inv)
            + " eff " + a.EffMin.ToString(Inv) + ".." + a.EffMax.ToString(Inv)
            + "->" + now.EffMin.ToString(Inv) + ".." + now.EffMax.ToString(Inv)
            + " below " + a.Below.ToString(Inv) + "->" + now.Below.ToString(Inv)
            + " tie " + a.Tie.ToString(Inv) + "->" + now.Tie.ToString(Inv)
            + " att " + a.Att.ToString(Inv) + "->" + now.Att.ToString(Inv)
            + " minA " + F(a.MinA) + "->" + F(now.MinA));
    }

    private PinInfo FailDiagTakePin()
    {
        var s = _failDiagShot;
        return new PinInfo
        {
            Valid = true,
            Anim = s.Anim,
            RootX = s.RootX,
            RootY = s.RootY,
            RootSx = s.RootSx,
            RootSy = s.RootSy,
            BodyZ = s.BodyZ,
            SpriteMiss = s.SpriteMiss,
            SpriteZ = s.SpriteZ,
            SpriteRel = s.SpriteRel,
            SpriteBehind = s.SpriteBehind,
            SpriteEff = s.SpriteEff,
            MeshN = s.Mesh.N,
            Vis = s.Mesh.Vis,
            Behind = s.Mesh.Behind,
            Rel = s.Mesh.Rel,
            Abs = s.Mesh.Abs,
            EffMin = s.Mesh.N > 0 ? s.Mesh.EffMin : 0,
            EffMax = s.Mesh.N > 0 ? s.Mesh.EffMax : 0,
            Below = s.Mesh.Below,
            Tie = s.Mesh.Tie,
            Att = s.Att,
            MinA = s.MinA,
        };
    }

    private void FailDiagWriteChain()
    {
        var start = _failDiagShot.Sprite ?? (Node)_body;
        if (!GodotObject.IsInstanceValid(start))
            return;

        var sb = new StringBuilder(512);
        sb.Append(FailDiagTag("CHAIN"));
        var guard = 0;
        for (Node? node = start; node != null && guard++ < 12; node = node.GetParent())
        {
            if (guard > 1)
                sb.Append(" > ");
            sb.Append(FailDiagClean(node.Name.ToString()));
            sb.Append('#').Append(node.GetIndex().ToString(Inv));
            sb.Append(':').Append(node.GetClass());
            if (node is CanvasItem item)
            {
                sb.Append("{v=").Append(B(item.Visible));
                sb.Append(",tree=").Append(B(item.IsVisibleInTree()));
                sb.Append(",a=").Append(F(item.Modulate.A * item.SelfModulate.A));
                sb.Append(",z=").Append(item.ZIndex.ToString(Inv));
                sb.Append(",rel=").Append(B(item.ZAsRelative));
                sb.Append(",behind=").Append(B(item.ShowBehindParent));
                sb.Append(",eff=").Append(FailDiagEffZ(item).ToString(Inv));
                sb.Append(",ys=").Append(B(item.YSortEnabled));
                sb.Append(",top=").Append(B(FailDiagTop(node)));
                sb.Append(",clip=").Append(FailDiagClipToken(item));
                sb.Append(",vl=").Append(item.VisibilityLayer.ToString(Inv));
                sb.Append('}');
            }
            else if (node is CanvasLayer layer)
            {
                sb.Append("{canvasLayer=").Append(layer.Layer.ToString(Inv)).Append('}');
            }
        }

        FailDiagWrite(sb.ToString());
    }

    private void FailDiagWriteOutliers()
    {
        var outliers = _failDiagShot.Outliers;
        if (outliers.Count == 0 && _failDiagShot.Mesh.OutlierMore == 0)
        {
            FailDiagWrite(FailDiagTag("OUT") + " none");
            return;
        }

        foreach (var line in outliers)
            FailDiagWrite(FailDiagTag("OUT") + " " + line);
        if (_failDiagShot.Mesh.OutlierMore > 0)
            FailDiagWrite(FailDiagTag("OUT") + " more=" + _failDiagShot.Mesh.OutlierMore.ToString(Inv));
    }

    private Node? FailDiagSpriteNode()
    {
        if (SpineRuntimeObject() is Node runtime && GodotObject.IsInstanceValid(runtime))
            return runtime;

        var found = SpineSpriteNode();
        return found != null && GodotObject.IsInstanceValid(found) ? found : null;
    }

    private string FailDiagState(ref Node? cache, ref int misses, string cls, bool stateMachine)
    {
        try
        {
            if (cache != null && GodotObject.IsInstanceValid(cache))
                return stateMachine ? FailDiagStateMachine(cache) : FailDiagAnimPlayer(cache);
            if (misses > 20)
                return "missing";

            cache = FailDiagFindClass(_node, cls, 0);
            if (cache == null)
            {
                misses++;
                return "missing";
            }

            return stateMachine ? FailDiagStateMachine(cache) : FailDiagAnimPlayer(cache);
        }
        catch
        {
            return "err";
        }
    }

    private string FailDiagStateMachine(Node tree)
    {
        if (_failDiagPlayback != 1 && _failDiagPlaybackTries < 8)
        {
            _failDiagPlaybackTries++;
            _failDiagPlayback = FailDiagHasPlayback(tree) ? 1 : 2;
        }

        if (_failDiagPlayback != 1)
            return "no-playback";

        try
        {
            var playback = tree.Get("parameters/playback");
            if (playback.VariantType != Variant.Type.Object)
                return "no-playback";

            var player = playback.AsGodotObject();
            if (player == null || !player.HasMethod("get_current_node"))
                return "no-current";

            var current = player.Call("get_current_node");
            return FailDiagClean(current.VariantType == Variant.Type.Nil ? "-" : current.ToString());
        }
        catch
        {
            _failDiagPlayback = 2;
            return "err";
        }
    }

    private static bool FailDiagHasPlayback(Node tree)
    {
        try
        {
            foreach (var prop in tree.GetPropertyList())
            {
                if (prop["name"].AsString() == "parameters/playback")
                    return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static string FailDiagAnimPlayer(Node player)
    {
        if (!player.HasMethod("get_current_animation"))
            return "no-getter";

        return FailDiagClean(player.Call("get_current_animation").ToString());
    }

    private string FailDiagCachedAnimName()
    {
        var state = _failDiagState != null && GodotObject.IsInstanceValid(_failDiagState)
            ? _failDiagState
            : _heldAnimState;
        if (state != null && GodotObject.IsInstanceValid(state))
        {
            var name = FailDiagTrackName(state, 0);
            if (name.Length > 0)
                return name;
        }

        // 不调用 CurrentAnimation：那会释放动画状态包装，把放慢倍率冲成 1。
        return "-";
    }

    private string FailDiagTracks(Node? sprite)
    {
        if (sprite == null || !GodotObject.IsInstanceValid(sprite))
            return "-";

        try
        {
            var state = FailDiagCachedState(sprite);
            if (state == null || !state.HasMethod("get_current"))
                return "-";

            var sb = new StringBuilder();
            for (var track = 0; track < 4; track++)
            {
                var entryVar = state.Call("get_current", track);
                if (entryVar.VariantType != Variant.Type.Object)
                    continue;
                var entry = entryVar.AsGodotObject();
                if (entry == null)
                    continue;
                if (sb.Length > 0)
                    sb.Append(';');
                var name = "-";
                if (entry.HasMethod("get_animation"))
                {
                    var animVar = entry.Call("get_animation");
                    if (animVar.VariantType == Variant.Type.Object)
                    {
                        var anim = animVar.AsGodotObject();
                        if (anim != null && anim.HasMethod("get_name"))
                            name = anim.Call("get_name").ToString();
                    }
                }

                sb.Append(track.ToString(Inv)).Append(':').Append(FailDiagClean(name));
                if (entry.HasMethod("get_track_time"))
                    sb.Append("@").Append(F(entry.Call("get_track_time").AsSingle()));
                if (entry.HasMethod("get_alpha"))
                    sb.Append(",a").Append(F(entry.Call("get_alpha").AsSingle()));
                if (entry.HasMethod("get_time_scale"))
                    sb.Append(",ts").Append(F(entry.Call("get_time_scale").AsSingle()));
            }

            return sb.Length == 0 ? "-" : sb.ToString();
        }
        catch
        {
            return "err";
        }
    }

    /// <summary>动画状态只取一次并留着。每帧 <c>get_animation_state</c> 会把放慢倍率冲成 1，橙魂 CG 的奔跑就在抽。</summary>
    private GodotObject? FailDiagCachedState(Node sprite)
    {
        if (_failDiagState != null && GodotObject.IsInstanceValid(_failDiagState))
            return _failDiagState;

        if (_heldAnimState != null && GodotObject.IsInstanceValid(_heldAnimState))
        {
            _failDiagState = _heldAnimState;
            return _failDiagState;
        }

        if (!sprite.HasMethod("get_animation_state"))
            return null;

        _failDiagState = sprite.Call("get_animation_state").AsGodotObject();
        return _failDiagState;
    }

    private static string FailDiagTrackName(GodotObject state, int track)
    {
        try
        {
            if (!state.HasMethod("get_current"))
                return "";

            var entryVar = state.Call("get_current", track);
            if (entryVar.VariantType != Variant.Type.Object)
                return "";

            var entry = entryVar.AsGodotObject();
            if (entry == null || !entry.HasMethod("get_animation"))
                return "";

            var animVar = entry.Call("get_animation");
            if (animVar.VariantType != Variant.Type.Object)
                return "";

            var anim = animVar.AsGodotObject();
            if (anim == null || !anim.HasMethod("get_name"))
                return "";

            return anim.Call("get_name").ToString();
        }
        catch
        {
            return "";
        }
    }

    /// <summary>Godot 4.4 返回 ulong，有的 4.5 绑定返回 long。显式转成 long。</summary>
    private static long FailDiagFrame() => (long)Engine.GetProcessFrames();

    private static string FailDiagDim()
    {
        try
        {
            var room = NCombatRoom.Instance;
            if (room == null)
                return "dim=na";
            var node = room.GetNodeOrNull<CanvasItem>("DanmakuScreenDim");
            if (node == null || !GodotObject.IsInstanceValid(node))
                return "dim=none";
            var alpha = node is ColorRect color ? color.Color.A : node.Modulate.A;
            return "dim=z" + node.ZIndex.ToString(Inv)
                + "/rel" + B(node.ZAsRelative)
                + "/a" + F(alpha)
                + "/vis" + B(node.Visible)
                + "/eff" + FailDiagEffZ(node).ToString(Inv);
        }
        catch
        {
            return "dim=err";
        }
    }

    private static Node? FailDiagFindClass(Node node, string cls, int depth)
    {
        if (depth > 6 || !GodotObject.IsInstanceValid(node))
            return null;
        try
        {
            if (node.GetClass() == cls || node.IsClass(cls))
                return node;
        }
        catch
        {
            return null;
        }

        var count = node.GetChildCount();
        for (var i = 0; i < count; i++)
        {
            Node child;
            try
            {
                child = node.GetChild(i);
            }
            catch
            {
                continue;
            }

            var found = FailDiagFindClass(child, cls, depth + 1);
            if (found != null)
                return found;
        }

        return null;
    }

    private static string FailDiagKids(Node sprite)
    {
        var sb = new StringBuilder();
        var count = Mathf.Min(sprite.GetChildCount(), 6);
        for (var i = 0; i < count; i++)
        {
            Node child;
            try
            {
                child = sprite.GetChild(i);
            }
            catch
            {
                continue;
            }

            if (sb.Length > 0)
                sb.Append(',');
            sb.Append(child.GetClass());
        }

        return sb.Length == 0 ? "-" : sb.ToString();
    }

    private static string FailDiagDescribe(CanvasItem item, int eff, Shot shot)
    {
        var scale = item is Node2D node2D ? node2D.GlobalScale : Vector2.One;
        var below = shot.HasOcclusion && eff < shot.OcclusionEff;
        return FailDiagClean(item.Name.ToString())
            + ":" + item.GetClass()
            + " v=" + B(item.Visible)
            + " tree=" + B(item.IsVisibleInTree())
            + " a=" + F(item.Modulate.A * item.SelfModulate.A)
            + " z=" + item.ZIndex.ToString(Inv)
            + " rel=" + B(item.ZAsRelative)
            + " behind=" + B(item.ShowBehindParent)
            + " eff=" + eff.ToString(Inv)
            + " gsc=" + F(scale.X) + "," + F(scale.Y)
            + " clip=" + FailDiagClipToken(item)
            + " vl=" + item.VisibilityLayer.ToString(Inv)
            + " mat=" + FailDiagMat(item)
            + " below=" + B(below);
    }

    private static string FailDiagSlotName(GodotObject slot)
    {
        try
        {
            if (!slot.HasMethod("get_data"))
                return "-";
            var data = slot.Call("get_data").AsGodotObject();
            if (data == null)
                return "-";
            if (data.HasMethod("get_name"))
                return data.Call("get_name").ToString();
            if (data.HasMethod("get_slot_name"))
                return data.Call("get_slot_name").ToString();
        }
        catch
        {
            return "-";
        }

        return "-";
    }

    /// <summary>
    /// 相对 z 沿 CanvasItem 父链相加，到第一个绝对 z 停止。中间的普通 Node 跳过。
    /// <c>ShowBehindParent</c> 和 <c>TopLevel</c> 不改这个数；CHAIN 里另记 top / behind。
    /// </summary>
    private static int FailDiagEffZ(CanvasItem item)
    {
        var z = item.ZIndex;
        if (!item.ZAsRelative)
            return z;

        var guard = 0;
        Node? parent = item.GetParent();
        while (parent != null && guard++ < 16)
        {
            if (parent is CanvasItem canvas)
            {
                z += canvas.ZIndex;
                if (!canvas.ZAsRelative)
                    break;
            }

            parent = parent.GetParent();
        }

        return z;
    }

    private static int FailDiagLayer(Node node)
    {
        var guard = 0;
        for (Node? n = node; n != null && guard++ < 16; n = n.GetParent())
        {
            if (n is CanvasLayer layer)
                return layer.Layer;
        }

        return 0;
    }

    private static ulong FailDiagVp(Node node)
    {
        try
        {
            return node.GetViewport()?.GetInstanceId() ?? 0;
        }
        catch
        {
            return 0;
        }
    }

    private static float FailDiagChainA(Node start)
    {
        var alpha = 1f;
        var guard = 0;
        for (Node? node = start; node != null && guard++ < 16; node = node.GetParent())
        {
            if (node is not CanvasItem item)
                continue;
            alpha *= item.Modulate.A * item.SelfModulate.A;
        }

        return alpha;
    }

    private static bool FailDiagUnder(Node node, Node ancestor)
    {
        var guard = 0;
        for (Node? n = node; n != null && guard++ < 16; n = n.GetParent())
        {
            if (n == ancestor)
                return true;
        }

        return false;
    }

    private static float FailDiagCover(Rect2 deer, Rect2 box)
    {
        if (deer.Size.X <= 0.5f || deer.Size.Y <= 0.5f || box.Size.X <= 0.5f || box.Size.Y <= 0.5f)
            return 0f;
        if (!deer.Intersects(box, includeBorders: true))
            return 0f;

        var overlap = deer.Intersection(box);
        if (overlap.Size.X <= 0f || overlap.Size.Y <= 0f)
            return 0f;
        return overlap.Size.X * overlap.Size.Y / (deer.Size.X * deer.Size.Y);
    }

    private static string FailDiagClipToken(CanvasItem item)
    {
        var mode = (int)item.ClipChildren;
        var contents = item is Control control && control.ClipContents;
        if (mode == 0 && !contents)
            return "0";
        return mode.ToString(Inv) + (contents ? "+c" : "");
    }

    private static bool FailDiagTop(Node node) => node switch
    {
        Node2D node2D => node2D.TopLevel,
        Control control => control.TopLevel,
        _ => false,
    };

    private static string FailDiagMat(CanvasItem item)
    {
        var material = item.Material;
        if (material == null)
            return "-";
        var name = material.ResourceName;
        if (string.IsNullOrEmpty(name))
            name = material.GetClass();
        return FailDiagClean(name);
    }

    private static float FailDiagCallF(GodotObject obj, string method)
    {
        try
        {
            if (!GodotObject.IsInstanceValid(obj) || !obj.HasMethod(method))
                return float.NaN;
            return obj.Call(method).AsSingle();
        }
        catch
        {
            return float.NaN;
        }
    }

    private static string FailDiagRect(Rect2 rect) =>
        F(rect.Position.X) + "," + F(rect.Position.Y) + "," + F(rect.Size.X) + "," + F(rect.Size.Y);

    private static string FailDiagColor(Color color) =>
        F(color.R) + "," + F(color.G) + "," + F(color.B) + "," + F(color.A);

    private static int FailDiagQuartile(float cover)
    {
        if (cover < 0f)
            return -1;
        if (cover >= 0.98f)
            return 4;
        return Mathf.Clamp(Mathf.FloorToInt(cover * 4f), 0, 3);
    }

    private static string FailDiagId(GodotObject? obj) =>
        obj != null && GodotObject.IsInstanceValid(obj) ? obj.GetInstanceId().ToString(Inv) : "-";

    private static string FailDiagCls(GodotObject? obj)
    {
        try
        {
            return obj != null && GodotObject.IsInstanceValid(obj) ? FailDiagClean(obj.GetClass().ToString()) : "-";
        }
        catch
        {
            return "err";
        }
    }

    private static bool FailDiagHas(GodotObject? obj, string method)
    {
        try
        {
            return obj != null && GodotObject.IsInstanceValid(obj) && obj.HasMethod(method);
        }
        catch
        {
            return false;
        }
    }

    private static string FailDiagTag(string kind)
    {
        try
        {
            return kind
                + " pf=" + FailDiagFrame().ToString(Inv)
                + " df=" + Engine.GetFramesDrawn().ToString(Inv)
                + " ms=" + Time.GetTicksMsec().ToString(Inv);
        }
        catch
        {
            return kind;
        }
    }

    private void FailDiagWrite(string message)
    {
        if (_failDiagStopped)
            return;

        var line = "[BeastFailDiag] " + message.Replace('\n', ' ').Replace('\r', ' ');
        _failDiagLines++;
        if (_failDiagLines > BeastFailDiagLineCap)
        {
            _failDiagStopped = true;
            const string cap = "[BeastFailDiag] capped lines=" + "2500";
            try
            {
                GD.Print(cap);
            }
            catch
            {
                // 日志本身失败也不要打断战斗。
            }

            try
            {
                MainFile.Logger.Info(cap);
            }
            catch
            {
                // 同上。
            }

            return;
        }

        try
        {
            GD.Print(line);
        }
        catch
        {
            // 控制台失败时仍试文件日志。
        }

        try
        {
            MainFile.Logger.Info(line);
        }
        catch
        {
            // 文件日志失败时控制台那条还在。
        }
    }

    private static string F(float value)
    {
        if (float.IsNaN(value))
            return "na";
        if (float.IsInfinity(value))
            return "inf";
        return value.ToString("0.##", Inv);
    }

    private static string B(bool value) => value ? "1" : "0";

    private static string FailDiagClean(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return "-";
        if (value.Length > 48)
            value = value.Substring(0, 48);
        return value.Replace(' ', '_').Replace('\n', '_').Replace('\r', '_')
            .Replace('{', '(').Replace('}', ')').Replace('[', '(').Replace(']', ')');
    }

    private static string FailDiagOne(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return "-";
        if (value.Length > 180)
            value = value.Substring(0, 180);
        return value.Replace('\n', ' ').Replace('\r', ' ');
    }

    private sealed class Shot
    {
        internal string Anim = "-";
        internal string Sm = "-";
        internal string Ap = "-";
        internal string Tracks = "-";
        internal string Slots = "-";
        internal string Kids = "-";
        internal string HookTrace = "-";
        internal string SpriteCls = "-";
        internal string SpriteParent = "-";
        internal string SpriteClip = "0";
        internal string SpriteMat = "-";
        internal string BodyClip = "0";
        internal string Dim = "dim=na";
        internal Node? Sprite;
        internal List<string> Outliers = [];
        internal bool Guard;
        internal bool Lifted;
        internal bool CatchPend;
        internal int LiftZ;
        internal bool Hooked;
        internal bool Orange;
        internal int HookAge;
        internal bool HookTiny;
        internal bool BodyErr;
        internal bool BodyVis;
        internal bool BodyTree;
        internal Color BodyMod = Colors.White;
        internal Color BodySelf = Colors.White;
        internal Vector2 BodyPos;
        internal Vector2 BodyScale = Vector2.One;
        internal Vector2 BodyGScale = Vector2.One;
        internal Vector2 HomeDelta;
        internal int BodyZ;
        internal bool BodyRel;
        internal bool BodyBehind;
        internal int BodyEff;
        internal bool BodyTop;
        internal bool BodyYSort;
        internal uint BodyVl = 1;
        internal int BodyLayer;
        internal ulong BodyVp;
        internal float BodyChainA = 1f;
        internal bool SpriteErr;
        internal bool SpriteMiss;
        internal ulong SpriteId;
        internal bool SpriteUnder;
        internal bool SameBody;
        internal bool SpriteVis;
        internal bool SpriteTree;
        internal Color SpriteMod = Colors.White;
        internal Color SpriteSelf = Colors.White;
        internal Vector2 SpriteGScale = Vector2.One;
        internal int SpriteZ;
        internal bool SpriteRel = true;
        internal bool SpriteBehind;
        internal int SpriteEff;
        internal bool SpriteTop;
        internal uint SpriteVl = 1;
        internal int SpriteChild;
        internal int SpriteLayer;
        internal ulong SpriteVp;
        internal float SpriteChainA = 1f;
        internal float SpriteTs = float.NaN;
        internal bool RootMiss;
        internal float RootX;
        internal float RootY;
        internal float RootSx = 1f;
        internal float RootSy = 1f;
        internal float RootRot;
        internal float RootWx;
        internal float RootWy;
        internal bool RootTiny;
        internal bool BoundsOk;
        internal Rect2 Bounds;
        internal Vector2 PoseOff;
        internal float Cover;
        internal bool BoundsTiny;
        internal bool Offscreen;
        internal Rect2 View;
        internal bool ArenaOk;
        internal bool ArenaErr;
        internal int ArenaZ;
        internal bool ArenaRel;
        internal int ArenaEff;
        internal bool HasOcclusion;
        internal bool InteriorFound;
        internal int OcclusionEff;
        internal float ArenaModA = 1f;
        internal Rect2 ArenaRect;
        internal int ArenaLayer;
        internal ulong ArenaVp;
        internal bool VpSame;
        internal bool DiffVp;
        internal bool SameParent;
        internal int ArenaIndex;
        internal int DeerIndex;
        internal float InA = float.NaN;
        internal float InModA = 1f;
        internal int InZ;
        internal int InEff;
        internal Rect2 InRect;
        internal bool BoxOpaque;
        internal bool SoulOk;
        internal int SoulZ;
        internal int SoulEff;
        internal bool SoulVis;
        internal MeshRoll Mesh;
        internal bool SlotsRead;
        internal int SlotN;
        internal int Att;
        internal int Low;
        internal int SlotRead;
        internal float MinA;
        internal float SkelA;
        internal bool ClipOn;
        internal bool ClipNoRect;
        internal float ClipRemain = 1f;
        internal bool AlphaHide;
        internal bool ScaleHide;
        internal bool SlotsEmpty;
        internal bool TintHide;
        internal bool MeshBelow;
        internal bool DiffLayer;
        internal bool VlHide;
        internal bool Orphan;
        internal bool ClipHit;
        internal bool PartialOverlap;
        internal bool AnyHide;
    }

    private struct MeshRoll
    {
        internal int N;
        internal int Vis;
        internal int Tree;
        internal int Behind;
        internal int Rel;
        internal int Abs;
        internal int ALow;
        internal int Scale0;
        internal int Clip;
        internal int Mat;
        internal int Vl0;
        internal int Other;
        internal int Err;
        internal int Below;
        internal int Tie;
        internal int ZMin;
        internal int ZMax;
        internal int EffMin;
        internal int EffMax;
        internal int OutlierMore;
    }

    private struct PinInfo
    {
        internal bool Valid;
        internal string Anim;
        internal float RootX;
        internal float RootY;
        internal float RootSx;
        internal float RootSy;
        internal int BodyZ;
        internal bool SpriteMiss;
        internal int SpriteZ;
        internal bool SpriteRel;
        internal bool SpriteBehind;
        internal int SpriteEff;
        internal int MeshN;
        internal int Vis;
        internal int Behind;
        internal int Rel;
        internal int Abs;
        internal int EffMin;
        internal int EffMax;
        internal int Below;
        internal int Tie;
        internal int Att;
        internal float MinA;
    }

    #endregion
}
