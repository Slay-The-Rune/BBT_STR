using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>单颗弹幕的框内精灵节点（纯 Godot Control，避免 mod 程序集桥接 JIT 问题）。</summary>
internal static class DanmakuBulletVisual
{
    internal static Control Create(DanmakuBullet data) =>
        data.TypeId switch
        {
            Patterns.DanmakuFogmogChargePattern.ChargeTypeId
                or DanmakuLouseWebHit.TypeId
                or Patterns.DanmakuLousePouncePattern.ContactTypeId => CreateInvisible(data),
            Patterns.DanmakuTunnelerBitePattern.DirtType or Patterns.DanmakuBowlbugHoneyPattern.BulletType
                => CreateThrownObject(data),
            DanmakuKnifeFanBullet.TypeId => CreateKnifeFan(data),
            DanmakuShrinkWaveBullet.TypeId => CreateShrinkWave(data),
            DanmakuAcidGoopBullet.TypeId => CreateAcidGoop(data),
            DanmakuNibbitScratchBullet.TypeId => CreateNibbitScratch(data),
            DanmakuEffigyZSleepBullet.TypeId => CreateEffigyZSleep(data),
            DanmakuRotatingSlashBeamBullet.TypeId => CreateInvisible(data),
            DanmakuSlimeTackleBullet.TypeId => DanmakuSlimeTackleBullet.CreateVisual(data),
            DanmakuSlimeGoopBullet.TypeId => DanmakuSlimeGoopBullet.CreateVisual(data),
            DanmakuSlimeTwigBullet.TypeId => DanmakuSlimeTwigBullet.CreateVisual(data),
            DanmakuCubexLaserBullet.TypeId => CreateInvisible(data),
            DanmakuMaggotSurgeBullet.VolumeTypeId => CreateInvisible(data),
            DanmakuShrinkerEaterBullet.TypeId => CreateInvisible(data),
            DanmakuMaggotBullet.TypeId => CreateMaggot(data),
            DanmakuMaggotSurgeBullet.TypeId => CreateMaggot(data),
            DanmakuMaggotXBullet.TypeId => CreateMaggot(data),
            DanmakuJaxEnergyBallBullet.TypeId => CreateJaxEnergyBall(data),
            DanmakuFlyconidSporeBullet.TypeId => CreateFlyconidSpore(data),
            DanmakuCeremonialBeastDeathStarBullet.TypeId => DanmakuCeremonialBeastDeathStarBullet.CreateVisual(data),
            DanmakuCeremonialBeastCryStarBullet.TypeId => DanmakuCeremonialBeastCryStarBullet.CreateVisual(data),
            DanmakuCeremonialBeastRubbleBullet.TypeId => DanmakuCeremonialBeastRubbleBullet.CreateVisual(data),
            DanmakuWrigglerWalkerBullet.TypeId => DanmakuWrigglerWalkerBullet.CreateVisual(data),
            DanmakuMawlerStrikeBullet.TypeId => DanmakuMawlerStrikeBullet.CreateVisual(data),
            DanmakuVantomInkDotBullet.TypeId => DanmakuVantomInkDotBullet.CreateVisual(data),
            DanmakuVantomLanceBullet.TypeId => DanmakuVantomLanceBullet.CreateVisual(data),
            DanmakuVantomLanceZone.TypeId => data.VantomLanceZone!.CreateVisual(),
            DanmakuKnightToothBullet.TypeId => DanmakuKnightToothBullet.CreateVisual(data),
            DanmakuSpinyToadSpike.TypeId => data.SpinyToadSpike!.CreateVisual(data),
            DanmakuGreenSpearBullet.TypeId => DanmakuGreenSpearBullet.CreateVisual(data),
            DanmakuVineShamblerGraspingVinesBullet.TypeId => DanmakuVineShamblerGraspingVinesBullet.CreateVisual(data),
            DanmakuSlitheringStranglerPiston.TypeId => DanmakuSlitheringStranglerPiston.CreateVisual(data),
            DanmakuSlitheringStranglerBullets.TailTypeId => DanmakuSlitheringStranglerBullets.CreateTailVisual(data),
            DanmakuInkletBallBullet.TypeId => DanmakuInkletBallBullet.CreateVisual(data),
            DanmakuRubyRaiderBullets.SwingAxeTypeId
                or DanmakuRubyRaiderBullets.HeavyAxeTypeId
                or DanmakuRubyRaiderBullets.FistTypeId
                or DanmakuRubyRaiderBullets.BoltTypeId
                or DanmakuRubyRaiderBullets.DashTypeId => DanmakuRubyRaiderBullets.CreateVisual(data),
            DanmakuRubyRaiderAimBullet.TypeId => DanmakuRubyRaiderAimBullet.CreateVisual(data),
            DanmakuRubyRaiderHoundBullet.TypeId => DanmakuRubyRaiderHoundBullet.CreateVisual(data),
            DanmakuBulletResolveNetAction.WeakSpitTypeId when data.BowlbugSpitRuntime != null => Patterns.DanmakuBowlbugSpitPattern.CreateVisual(data),
            Patterns.DanmakuMyteProjectiles.BubbleTypeId or Patterns.DanmakuMyteProjectiles.DropTypeId
                or Patterns.DanmakuMyteProjectiles.PuddleTypeId or Patterns.DanmakuMyteProjectiles.DebrisTypeId
                => Patterns.DanmakuMyteProjectiles.CreateVisual(data),
            _ => CreateLegacy(data),
        };

    internal static void SyncFromData(Control node, DanmakuBullet data)
    {
        if (DanmakuRubyRaiderBullets.IsRuby(data.TypeId))
        {
            DanmakuRubyRaiderBullets.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuRubyRaiderAimBullet.TypeId)
        {
            DanmakuRubyRaiderAimBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuRubyRaiderHoundBullet.TypeId)
        {
            DanmakuRubyRaiderHoundBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuKnifeFanBullet.TypeId)
        {
            DanmakuKnifeFanBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuShrinkWaveBullet.TypeId)
        {
            DanmakuShrinkWaveBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuAcidGoopBullet.TypeId)
        {
            DanmakuAcidGoopBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuNibbitScratchBullet.TypeId)
        {
            DanmakuNibbitScratchBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuEffigyZSleepBullet.TypeId)
        {
            DanmakuEffigyZSleepBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuMaggotXBullet.TypeId)
        {
            DanmakuMaggotXBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuMaggotBullet.TypeId
            || data.TypeId == DanmakuMaggotSurgeBullet.TypeId)
        {
            DanmakuMaggotBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuJaxEnergyBallBullet.TypeId)
        {
            DanmakuJaxEnergyBallBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuFlyconidSporeBullet.TypeId)
        {
            DanmakuFlyconidSporeBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuCeremonialBeastDeathStarBullet.TypeId)
        {
            DanmakuCeremonialBeastDeathStarBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuCeremonialBeastCryStarBullet.TypeId)
        {
            DanmakuCeremonialBeastCryStarBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuCeremonialBeastRubbleBullet.TypeId)
        {
            DanmakuCeremonialBeastRubbleBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuWrigglerWalkerBullet.TypeId)
        {
            DanmakuWrigglerWalkerBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuMawlerStrikeBullet.TypeId)
        {
            DanmakuMawlerStrikeBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuVantomInkDotBullet.TypeId)
        {
            DanmakuVantomInkDotBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuVantomLanceBullet.TypeId)
        {
            DanmakuVantomLanceBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuKnightToothBullet.TypeId)
        {
            DanmakuKnightToothBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuGreenSpearBullet.TypeId)
        {
            DanmakuGreenSpearBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuVineShamblerGraspingVinesBullet.TypeId)
        {
            DanmakuVineShamblerGraspingVinesBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuSlitheringStranglerPiston.TypeId)
        {
            DanmakuSlitheringStranglerPiston.SyncVisual(data);
            return;
        }

        if (data.TypeId == DanmakuSlitheringStranglerBullets.TailTypeId)
        {
            DanmakuSlitheringStranglerBullets.SyncTail(data);
            return;
        }

        if (data.TypeId == DanmakuInkletBallBullet.TypeId)
        {
            DanmakuInkletBallBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuSlimeTackleBullet.TypeId)
        {
            DanmakuSlimeTackleBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuSlimeGoopBullet.TypeId)
        {
            DanmakuSlimeGoopBullet.SyncVisual(node, data);
            return;
        }

        if (data.TypeId == DanmakuRotatingSlashBeamBullet.TypeId
            || data.TypeId == DanmakuCubexLaserBullet.TypeId
            || data.TypeId == DanmakuMaggotSurgeBullet.VolumeTypeId)
            return;

        if (data.TypeId == Patterns.DanmakuSpinyToadLickPattern.SpitTypeId)
        {
            Patterns.DanmakuSpinyToadLickPattern.SyncSpit(node, data);
            return;
        }

        if (data.BowlbugSpitRuntime != null)
        {
            Patterns.DanmakuBowlbugSpitPattern.SyncVisual(node, data);
            return;
        }

        if (data.TypeId is Patterns.DanmakuTunnelerBitePattern.DirtType or Patterns.DanmakuBowlbugHoneyPattern.BulletType)
        {
            node.Position = data.Position;
            node.QueueRedraw();
            return;
        }

        node.Scale = data.FlipHorizontal ? new Vector2(-1f, 1f) : Vector2.One;
        node.Position = data.FlipHorizontal
            ? new Vector2(data.Position.X + data.VisualSize.X, data.Position.Y)
            : data.Position;
    }

    private static Control CreateInvisible(DanmakuBullet data) =>
        new()
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };

    private static Control CreateEffigyZSleep(DanmakuBullet data)
    {
        var visualSize = data.VisualSize;
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = visualSize,
            Size = visualSize,
        };

        if (ResourceLoader.Exists(data.TexturePath))
        {
            var texture = GD.Load<Texture2D>(data.TexturePath);
            node.AddChildSafely(new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep,
                CustomMinimumSize = visualSize,
                Size = visualSize,
            });
        }

        DanmakuEffigyZSleepBullet.SyncVisual(node, data);
        return node;
    }

    private static Control CreateNibbitScratch(DanmakuBullet data)
    {
        var visualSize = data.VisualSize;
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = visualSize,
            Size = visualSize,
            Position = data.Position,
        };

        var texture = DanmakuNibbitScratchBullet.GetFrameTexture(
            data.NibbitScratchRuntime?.Vertical ?? false,
            0);
        if (texture == null && ResourceLoader.Exists(data.TexturePath))
            texture = GD.Load<Texture2D>(data.TexturePath);

        if (texture != null)
        {
            node.AddChildSafely(new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep,
                CustomMinimumSize = visualSize,
                Size = visualSize,
            });
        }

        DanmakuNibbitScratchBullet.SyncVisual(node, data);
        return node;
    }

    private static Control CreateAcidGoop(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            Position = data.Position,
            PivotOffset = data.VisualSize * 0.5f,
        };

        if (ResourceLoader.Exists(data.TexturePath))
        {
            var texture = GD.Load<Texture2D>(data.TexturePath);
            var sprite = new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = data.VisualSize,
            };
            node.AddChildSafely(sprite);
        }

        DanmakuAcidGoopBullet.AttachTrail(node);
        DanmakuAcidGoopBullet.SyncVisual(node, data);
        return node;
    }

    private static Control CreateJaxEnergyBall(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            PivotOffset = data.VisualSize * 0.5f,
            Position = data.Position,
            Rotation = data.RotationRadians,
        };

        DanmakuJaxEnergyBallBullet.AttachVisual(node, data);
        return node;
    }

    private static Control CreateFlyconidSpore(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            PivotOffset = data.VisualSize * 0.5f,
            Position = data.Position,
            Rotation = data.RotationRadians,
        };

        var texture = DanmakuFlyconidSporeBullet.CreateAtlasTexture();
        if (texture != null)
        {
            node.AddChildSafely(new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = data.VisualSize,
            });
        }

        DanmakuFlyconidSporeBullet.SyncVisual(node, data);
        return node;
    }

    private static Control CreateMaggot(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            PivotOffset = data.VisualSize * 0.5f,
            Position = data.Position,
            Rotation = data.RotationRadians,
        };

        if (data.TypeId == DanmakuMaggotXBullet.TypeId)
        {
            node.ZAsRelative = false;
            node.ZIndex = DanmakuMaggotXBullet.VisualZIndex;
        }

        if (ResourceLoader.Exists(data.TexturePath))
        {
            var texture = GD.Load<Texture2D>(data.TexturePath);
            node.AddChildSafely(new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep,
                Size = data.VisualSize,
            });
        }

        return node;
    }

    // Position is the hitbox corner for both projectiles. Keep the bright rim on the solid
    // part and the much fainter streak behind it, even as gravity reverses the vertical speed.
    private static Control CreateThrownObject(DanmakuBullet data)
    {
        var root = new Control
        {
            Name = $"Bullet_{data.TypeId}", Position = data.Position, Size = data.HitboxSize,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var honey = data.BowlbugHoney != null;
        var center = data.HitboxSize * 0.5f;
        var size = data.VisualSize;
        var rim = new Color(honey ? "ffe886" : "ffc597");
        root.Draw += () =>
        {
            var tail = -data.Velocity.Normalized();
            var len = Mathf.Clamp(data.Velocity.Length() * 0.042f, 6, 26);
            var normal = new Vector2(-tail.Y, tail.X) * size.Y * 0.29f;
            root.DrawColoredPolygon([center + normal, center - normal, center + tail * (len + center.X)],
                new Color(rim, 0.32f));
            if (honey)
            {
                root.DrawCircle(center, 11.5f, rim, antialiased: true);
                root.DrawCircle(center, 10, new Color("ed870d"), antialiased: true);
                if (data.TextureOverride is { } drop)
                    root.DrawTextureRect(drop, new Rect2(center - size * 0.45f, size * 0.9f), false, data.TextureTint);
                root.DrawCircle(center + tail * (len + 16), 2.4f, new Color(rim, 0.65f), antialiased: true);
                root.DrawArc(center, 8, 3.5f, 4.9f, 10, Colors.White, 2f, true);
                root.DrawCircle(center + new Vector2(4, 5), 1.7f, rim, antialiased: true);
            }
            else
            {
                root.DrawSetTransform(center, data.Velocity.Angle() * 2);
                var r = size.X * 0.53f;
                Vector2[] contour = [new(-r,0),new(-0.62f*r,-0.78f*r),new(0.46f*r,-0.85f*r),
                    new(r,-0.25f*r),new(0.66f*r,0.68f*r),new(-0.4f*r,0.86f*r),new(-r,0)];
                root.DrawColoredPolygon(contour, new Color("9b503c"));
                if (data.TextureOverride is { } texture)
                    root.DrawTextureRect(texture, new Rect2(-size*0.5f,size), false, new Color(2.9f,2.35f,2));
                root.DrawPolyline(contour, rim, 1.8f, true);
                root.DrawLine(contour[1],contour[2],Colors.White,2,true);
            }
        };
        return root;
    }

    private static Control CreateLegacy(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            Position = data.Position,
        };

        SyncFromData(node, data);

        var texture = data.TextureOverride;
        if (texture == null && !string.IsNullOrEmpty(data.TexturePath) && ResourceLoader.Exists(data.TexturePath))
            texture = GD.Load<Texture2D>(data.TexturePath);
        if (texture != null)
        {
            var sprite = new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = data.TextureOverride == null ? TextureRect.StretchModeEnum.Keep : TextureRect.StretchModeEnum.Scale,
                Position = data.TextureOverride == null ? Vector2.Zero : (data.HitboxSize - data.VisualSize) * 0.5f,
                Size = data.VisualSize,
                SelfModulate = data.TextureTint,
            };
            node.AddChildSafely(sprite);
        }

        return node;
    }

    private static Control CreateKnifeFan(DanmakuBullet data)
    {
        var visualSize = data.VisualSize;
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = data.Position,
        };

        if (ResourceLoader.Exists(data.TexturePath))
        {
            var texture = GD.Load<Texture2D>(data.TexturePath);
            var sprite = new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep,
                Size = visualSize,
                Position = new Vector2(-visualSize.X, -visualSize.Y * 0.5f),
                Modulate = DanmakuKnifeFanBullet.GetSpriteModulate(data),
            };
            node.AddChildSafely(sprite);
        }

        DanmakuKnifeFanBullet.SyncVisual(node, data);
        return node;
    }

    private static Control CreateShrinkWave(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            Position = data.Position,
        };

        node.AddChildSafely(DanmakuShrinkWaveVisual.CreateArcNode());

        DanmakuShrinkWaveBullet.SyncVisual(node, data);
        return node;
    }
}
