using Godot;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

internal sealed class IceShockVfx
{
    private const string SnowflakePath = "res://BBT_STR/images/iceshock/snowflake.png";
    private const string FrozenMessagePath = "res://BBT_STR/images/iceshock/frozen.png";
    private const int FramesPerSecond = 30;
    private const int BurstFrame = 10;
    private const int ImpactFrame = 15;
    private const int FreezeFrames = 20;
    private const int EndFrame = 60;
    private const int ScatterFrames = 19;
    private const float MaxCaptureSize = 1536f;

    private static readonly Vector2[] FlakeOffsets = [new(-25, -20), new(25, -20), new(0, 20)];
    private static readonly Vector2[] ScatterPath = BuildScatterPath();
    private static Shader? _iceShader;

    private readonly TaskCompletionSource _presentation = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Node2D _node = new() { Name = "IceShock", TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
    private readonly NCreature _target;
    private readonly bool _replaceDeath;
    private SceneTree? _tree;
    private Vector2 _messagePosition;
    private ulong _startTicks;
    private float _frame = 1;
    private bool _impacted;
    private Texture2D? _snowflake;
    private Texture2D? _frozenMessage;
    private ShaderMaterial? _statueMaterial;

    private IceShockVfx(NCreature target, bool replaceDeath)
    {
        _target = target;
        _replaceDeath = replaceDeath;
    }

    internal static Task? TryStart(NCreature target, bool replaceDeath)
    {
        if (NCombatRoom.Instance is not { } room || !target.IsInsideTree())
            return null;

        var effect = new IceShockVfx(target, replaceDeath);
        try
        {
            float scale = 2f * room.SceneContainer.Scale.X;
            Vector2 center = target.VfxSpawnPosition;
            Rect2 bounds = target.Hitbox.GetGlobalRect().Abs();

            room.CombatVfxContainer.AddChild(effect._node, forceReadableName: true);
            if (!effect._node.IsInsideTree())
            {
                effect._node.QueueFree();
                return null;
            }

            effect._node.GlobalPosition = center;
            effect._node.GlobalScale = Vector2.One * scale;
            effect._messagePosition = effect._node.ToLocal(new Vector2(bounds.GetCenter().X, bounds.Position.Y))
                + Vector2.Up * 10f;
            effect.Start();
            return effect._presentation.Task;
        }
        catch (Exception error)
        {
            MainFile.Logger.Warn($"IceShock could not start: {error}");
            effect._node.QueueFree();
            return null;
        }
    }

    private void Start()
    {
        _snowflake = GD.Load<Texture2D>(SnowflakePath);
        _frozenMessage = GD.Load<Texture2D>(FrozenMessagePath);
        _startTicks = Time.GetTicksUsec();
        DanmakuCombatSounds.PlayIceShock();

        if (_replaceDeath && _target.SpineAnimation.IsValid && !_target.Visuals.IsUsingPhobiaModeBody)
        {
            _target.SetAnimationTrigger("Hit");
            using var track = _target.SpineAnimation.GetCurrentTrack();
            if (track?.GetAnimationName() == "hurt")
            {
                track.SetMixDuration(0f);
                track.SetTrackTime(Mathf.Min(0.1f, track.GetAnimationEnd()));
            }
            _target.SpineAnimation.SetTimeScale(0f);
        }

        _node.Draw += Draw;
        _node.TreeExiting += OnTreeExiting;
        _tree = _node.GetTree();
        _tree.ProcessFrame += Tick;
    }

    private void Tick()
    {
        // The execution can resolve during a slow-motion or hitstop effect.
        _frame = 1f + (Time.GetTicksUsec() - _startTicks) * (FramesPerSecond / 1_000_000f);
        if (!_impacted && _frame >= ImpactFrame)
        {
            _impacted = true;
            try
            {
                if (_replaceDeath && GodotObject.IsInstanceValid(_target) && _target.IsInsideTree())
                    CaptureStatue();
                DanmakuCombatSounds.PlayPetrify();
            }
            catch (Exception error)
            {
                MainFile.Logger.Warn($"IceShock could not finish drawing the statue: {error}");
            }
        }

        if (_impacted)
        {
            float progress = Mathf.Clamp((_frame - ImpactFrame) / FreezeFrames, 0f, 1f);
            _statueMaterial?.SetShaderParameter("ice_progress", progress);
            if (progress >= 1f && !_presentation.Task.IsCompleted)
                FinishPresentation();
        }

        _node.QueueRedraw();
        if (_frame >= EndFrame)
        {
            StopTicking();
            if (_statueMaterial == null)
                _node.QueueFree();
        }
    }

    private void OnTreeExiting()
    {
        StopTicking();
        FinishPresentation();
    }

    private void StopTicking()
    {
        if (_tree != null)
        {
            _tree.ProcessFrame -= Tick;
            _tree = null;
        }
    }

    private void FinishPresentation()
    {
        if (_replaceDeath && GodotObject.IsInstanceValid(_target) && !_target.IsQueuedForDeletion())
            _target.QueueFree();
        _presentation.TrySetResult();
    }

    private void CaptureStatue()
    {
        var visuals = _target.Visuals;
        var body = visuals.GetCurrentBody();
        if (!GodotObject.IsInstanceValid(body) || !body.IsInsideTree() || !body.IsVisibleInTree())
            return;

        Rect2 bounds = _target.Hitbox.GetGlobalRect().Abs();
        if (visuals.HasSpineAnimation && !visuals.IsUsingPhobiaModeBody
            && visuals.SpineBody?.GetSkeleton() is { } skeleton)
        {
            var spineBounds = (body.GlobalTransform * skeleton.GetBounds()).Abs();
            if (spineBounds.HasArea())
                bounds = spineBounds;
        }
        else if (body is Sprite2D sprite && sprite.Texture != null)
        {
            bounds = (body.GlobalTransform * sprite.GetRect()).Abs();
        }

        if (!bounds.HasArea())
            return;

        bounds = bounds.Grow(8f);
        float resolution = Math.Min(1f, MaxCaptureSize / Math.Max(bounds.Size.X, bounds.Size.Y));
        Vector2 size = bounds.Size * resolution;
        var capture = new SubViewport
        {
            Size = new Vector2I(Mathf.CeilToInt(size.X), Mathf.CeilToInt(size.Y)),
            TransparentBg = true,
            Disable3D = true,
            GuiDisableInput = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        _node.AddChild(capture);

        // Move the same body the combat room was drawing, preserving skin, pose and facing.
        Transform2D pose = body.GlobalTransform;
        pose.Origin -= bounds.Position;
        body.Reparent(capture, keepGlobalTransform: false);
        body.Transform = pose.Scaled(Vector2.One * resolution);
        body.ProcessMode = Node.ProcessModeEnum.Disabled;

        _iceShader ??= new Shader
        {
            Code = """
                shader_type canvas_item;
                render_mode unshaded;
                uniform float ice_progress : hint_range(0.0, 1.0) = 0.0;

                void fragment() {
                    vec4 body = texture(TEXTURE, UV);
                    vec2 d = TEXTURE_PIXEL_SIZE * 2.0;
                    float rim = max(max(texture(TEXTURE, UV + d).a, texture(TEXTURE, UV - d).a),
                        max(texture(TEXTURE, UV + vec2(d.x, -d.y)).a,
                            texture(TEXTURE, UV + vec2(-d.x, d.y)).a));
                    float edge = 1.0 - ice_progress;
                    float frozen = smoothstep(edge - d.y, edge + d.y, UV.y) * step(0.001, ice_progress);
                    float lightness = dot(body.rgb, vec3(0.299, 0.587, 0.114));
                    vec3 ice = mix(vec3(0.12, 0.34, 0.67), vec3(0.84, 0.95, 1.0), lightness);
                    float rim_alpha = max(0.0, rim - body.a) * frozen * 0.8;
                    float alpha = max(body.a, rim_alpha);
                    vec3 rgb = mix(body.rgb, mix(body.rgb, ice, 0.70), frozen);
                    rgb = mix(rgb, vec3(0.39, 0.67, 0.99), rim_alpha / max(alpha, 0.001));
                    COLOR = vec4(rgb, alpha);
                }
                """
        };
        _statueMaterial = new ShaderMaterial { Shader = _iceShader };
        var statue = new Sprite2D
        {
            Name = "FrozenStatue",
            Texture = capture.GetTexture(),
            Centered = false,
            Material = _statueMaterial,
            ShowBehindParent = true,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear
        };
        _node.AddChild(statue);
        statue.GlobalPosition = bounds.Position;
        statue.GlobalScale = Vector2.One / resolution;
        capture.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    private void Draw()
    {
        if (_snowflake != null)
        {
            int frame = (int)_frame;
            for (int origin = 0; origin < FlakeOffsets.Length; origin++)
            {
                Vector2 offset = FlakeOffsets[origin];
                if (frame >= 1 + origin * 3 && frame <= BurstFrame)
                    DrawCentered(_snowflake, offset, 1.5f);

                int age = frame - BurstFrame;
                if (age < 0 || age >= ScatterFrames)
                    continue;

                float alpha = Mathf.Clamp(1f - (age - 9) * 0.1f, 0f, 1f);
                for (int ray = 0; ray < 6; ray++)
                {
                    Vector2 position = offset + ScatterPath[age].Rotated(Mathf.DegToRad(-60f * ray));
                    DrawCentered(_snowflake, position, 0.75f, alpha, Mathf.DegToRad(-8f * age));
                }
            }
        }

        if (_frozenMessage != null && _frame >= ImpactFrame && _frame < EndFrame)
        {
            float age = _frame - ImpactFrame;
            float scale = 0.80f + 0.27f * Mathf.Clamp(age / 3f, 0f, 1f)
                - 0.07f * Mathf.Clamp((age - 3f) / 4f, 0f, 1f);
            float alpha = Mathf.Clamp((EndFrame - _frame) / 12f, 0f, 1f);
            DrawCentered(_frozenMessage, _messagePosition + Vector2.Up * Math.Min(age * 0.7f, 13f), scale, alpha);
        }

        _node.DrawSetTransform(Vector2.Zero);
    }

    private void DrawCentered(Texture2D texture, Vector2 offset, float scale, float alpha = 1f, float angle = 0f)
    {
        _node.DrawSetTransform(offset, angle, Vector2.One * scale);
        _node.DrawTexture(texture, -texture.GetSize() * 0.5f, new Color(1, 1, 1, alpha));
    }

    private static Vector2[] BuildScatterPath()
    {
        var path = new Vector2[ScatterFrames];
        for (int frame = 1; frame < path.Length; frame++)
        {
            float speed = 8f - (frame - 1) * 0.2f;
            path[frame] = path[frame - 1] + Vector2.Right.Rotated(Mathf.DegToRad(-12f * frame)) * speed;
        }
        return path;
    }
}
