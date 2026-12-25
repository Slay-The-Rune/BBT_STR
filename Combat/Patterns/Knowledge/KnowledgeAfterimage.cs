using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeRig
{
    // Each pose is shared by every distant window. Use a single live
    // slot group from the installed rig. Never export the texture.
    internal Texture2D? EchoHand(Node owner, int id)
    {
        if (!Valid || DisplayServer.GetName() == "headless" || !_body.HasMethod("get_skeleton_data_res")) return null;
        var viewport = new SubViewport
        {
            Name = "PalmEcho" + id,
            Size = new Vector2I(440, 384),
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
            // For a pinch, oppose the thumb to the index finger while the
            // other fingers stay together. Pose once before caching this view.
            void Pinch(GodotObject _)
            {
                var names = new[] { "thumb_6_a", "thumb_6_b", "thumb_6_c" };
                Vector2 basePoint = default;
                foreach (var name in names)
                {
                    var joint = new Joint(name, "", skeleton.Call("find_bone", name).AsGodotObject());
                    if (name == names[0]) basePoint = joint.Position;
                    var aim = (joint.Position - basePoint).Rotated(-.52f) * 1.50f;
                    joint.Place(basePoint + aim, -.52f, 1.44f);
                }
            }
            if (id == 6 && actor.HasSignal("world_transforms_changed"))
                actor.Connect("world_transforms_changed", Callable.From<GodotObject>(Pinch), (uint)GodotObject.ConnectFlags.OneShot);
            if (actor.HasMethod("update_skeleton") && actor.GetMethodArgumentCount("update_skeleton") == 1)
                actor.Call("update_skeleton", 0f);
            var order = skeleton.Call("get_draw_order").AsGodotArray();
            var meshes = actor.GetChildren(true).OfType<CanvasItem>().Where(m => m.IsClass("SpineMesh2D")).ToArray();
            if (meshes.Length != order.Count) throw new InvalidOperationException("Unexpected hand batching");
            for (int i = 0; i < order.Count; i++)
            {
                var slot = order[i].AsGodotObject().Call("get_data").AsGodotObject().Call("get_name").AsString();
                meshes[i].Visible = slot.StartsWith($"hand_{id}_", StringComparison.Ordinal);
            }
            Vector2 Point(string name)
            {
                var bone = skeleton.Call("find_bone", name).AsGodotObject();
                return new Vector2(bone.Call("get_world_x").AsSingle(), bone.Call("get_world_y").AsSingle());
            }
            var wrist = Point(id == 6 ? "hand_6_a" : "hand_2_a");
            var axis = Point($"middle_{id}_b") - wrist;
            actor.Rotation = -axis.Angle();
            actor.Scale = Vector2.One * (208 / Mathf.Max(1, axis.Length()));
            actor.Position = new Vector2(60, 192) - wrist.Rotated(actor.Rotation) * actor.Scale;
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
