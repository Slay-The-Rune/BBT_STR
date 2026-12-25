using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeRig
{
    // One transparent render shared by every distant window. Use a single live
    // slot group from the installed rig. Never export the texture.
    internal Texture2D? EchoHand(Node owner)
    {
        if (!Valid || DisplayServer.GetName() == "headless" || !_body.HasMethod("get_skeleton_data_res")) return null;
        var viewport = new SubViewport
        {
            Name = "PalmEcho",
            Size = new Vector2I(368, 212),
            TransparentBg = true,
            Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once
        };
        owner.AddChild(viewport);
        try
        {
            if (ClassDB.Instantiate("SpineSprite").AsGodotObject() is not Node2D actor)
                throw new InvalidOperationException("No SpineSprite");
            viewport.AddChild(actor);
            actor.Call("set_skeleton_data_res", _body.Call("get_skeleton_data_res"));
            var skeleton = actor.Call("get_skeleton").AsGodotObject();
            if (skeleton == null) throw new InvalidOperationException("Missing hand skeleton");
            if (actor.HasMethod("update_skeleton") && actor.GetMethodArgumentCount("update_skeleton") == 1)
                actor.Call("update_skeleton", 0f);
            var order = skeleton.Call("get_draw_order").AsGodotArray();
            var meshes = actor.GetChildren(true).OfType<CanvasItem>().Where(m => m.IsClass("SpineMesh2D")).ToArray();
            if (meshes.Length != order.Count) throw new InvalidOperationException("Unexpected hand batching");
            for (int i = 0; i < order.Count; i++)
            {
                var slot = order[i].AsGodotObject().Call("get_data").AsGodotObject().Call("get_name").AsString();
                meshes[i].Visible = slot.StartsWith("hand_6_", StringComparison.Ordinal);
            }
            Vector2 Point(string name)
            {
                var bone = skeleton.Call("find_bone", name).AsGodotObject();
                return new Vector2(bone.Call("get_world_x").AsSingle(), bone.Call("get_world_y").AsSingle());
            }
            var wrist = Point("hand_6_a");
            var axis = Point("middle_6_b") - wrist;
            actor.Rotation = -axis.Angle();
            actor.Scale = Vector2.One * (208 / Mathf.Max(1, axis.Length()));
            actor.Position = new Vector2(49, 109) - wrist.Rotated(actor.Rotation) * actor.Scale;
            actor.ProcessMode = Node.ProcessModeEnum.Disabled;
            return viewport.GetTexture();
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn("Hand reflection unavailable: " + ex.Message);
            viewport.QueueFree();
            return null;
        }
    }
}
