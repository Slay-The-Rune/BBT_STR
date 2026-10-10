using System.Threading.Tasks;
using BBT_STR.Combat;
using BBT_STR.Equipments;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Events;

/// <summary>
/// 建筑师闪电停在命中前。红魂按 Spamton NEO 开场转两次后闪耀成朝上的黄魂，
/// 点射击退闪电，大人物沿弹道斩开。建筑师说完后仍走原版通关击杀。
/// </summary>
internal static class ArchitectYellowCg
{
    private const string LightningEvokeSfx = "event:/sfx/characters/defect/defect_lightning_evoke";

    private const string KeyZPath = "res://BBT_STR/images/ui/KeyZ.png";

    private const float SoulScale = 1f;

    private const float CutoutDim = 0.62f;

    private const float ShineRingSpread = 0.38f;

    private const float TipRight = -Mathf.Pi / 2f;

    private const float TipUp = -Mathf.Pi;

    private const float YellowTipUp = -Mathf.Pi / 2f;

    private const float KeyScale = 0.5f;

    private const int KnockCap = 3;

    internal static bool ShouldPlay(TheArchitect evt) =>
        evt.Owner?.RunState is RunState state
        && SoulEquipmentRunState.TryGetFirstCollected(state, out var kind)
        && kind == SoulEquipmentKind.Yellow;

    internal static async Task PlayEndingAsync(TheArchitect evt)
    {
        var owner = evt.Owner;
        if (owner == null || !LocalContext.IsMe(owner))
            return;

        try
        {
            await new Performance(owner.Creature).PlayAsync();
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"Architect yellow CG failed: {ex}");
        }

        if (owner.RunState.Players.Count > 1)
            NCombatRoom.Instance?.SetWaitingForOtherPlayersOverlayVisible(true);

        RunManager.Instance.ActChangeSynchronizer.SetLocalPlayerReady();
    }

    private sealed class Performance
    {
        private static readonly (string Path, float Hold)[] Descent =
        [
            ("res://images/vfx/vfx_lightning/vfx_lightning_00_crop.png", 0.06f),
            ("res://images/vfx/vfx_lightning/vfx_lightning_01b_crop.png", 0.07f),
            ("res://images/vfx/vfx_lightning/vfx_lightning_03_crop.png", 0.08f),
            ("res://images/vfx/vfx_lightning/vfx_lightning_04_crop.png", 0.1f),
        ];

        private readonly Creature _player;

        private NCombatRoom? _room;

        private Control? _layer;

        private Node2D? _host;

        private Control? _present;

        private ColorRect? _cutout;

        private ShaderMaterial? _cutoutMaterial;

        private float _cutoutDim;

        private Control? _box;

        private Sprite2D? _bolt;

        private DanmakuSoul? _soul;

        private Sprite2D? _soulRingFast;

        private Sprite2D? _soulRingSlow;

        private Texture2D? _redHeart;

        private Texture2D? _yellowHeart;

        private Vector2 _soulLocal;

        private Vector2 _boltRest;

        private bool _frozeTree;

        private double _savedTimeScale = 1;

        private float _clock;

        private Node2D? _prompt;

        private Sprite2D? _key;

        private Polygon2D? _arrow;

        private ColorRect? _ring;

        private ShaderMaterial? _keyMaterial;

        private ShaderMaterial? _ringMaterial;

        private float _promptAlpha;

        private float _chargeLoop;

        private int _partShotId = -1;

        private readonly List<BoltSlice> _slices = [];

        internal Performance(Creature player) => _player = player;

        internal async Task PlayAsync()
        {
            try
            {
                if (!TryStage())
                {
                    await PlayVanillaStrikeAsync();
                    return;
                }

                DismissSpeech();
                var architect = FindArchitect();
                if (architect != null)
                    await CreatureCmd.TriggerAnim(architect, "Attack", 0.5f);

                if (!Alive())
                    return;

                await DescendAsync();
                if (!Alive())
                    return;

                FreezeTime();
                await FrameSoulAsync();
                if (!Alive())
                    return;

                await FlashWhiteAsync(0f);
                await HoldAsync(0.45f);
                await RotateSoulAsync(0f, TipRight);
                await HoldAsync(10f / 30f);
                await RotateSoulAsync(TipRight, TipUp);
                await HoldAsync(14f / 30f);
                await ShineYellowAsync();
                if (!Alive())
                    return;

                await PlayShootAsync();
                await FadePresentationAsync();
                await EaseCutoutAsync(0f, 0.45f);
                ReleaseTime();
                await HoldAsync(0.2f);
                Say(architect, "这是怎样的力量！");
                await HoldAsync(1.7f);
            }
            finally
            {
                ReleaseTime();
                DanmakuTutorialSounds.StopSpearRise();
                DanmakuYellowSoulGameplay.EndPresentation();
                FreeNode(_soul?.Node);
                FreeNode(_host);
                FreeNode(_prompt);
                FreeNode(_cutout);
            }
        }

        private bool TryStage()
        {
            _room = NCombatRoom.Instance;
            _layer = _room?.CombatVfxContainer;
            var playerNode = _room?.GetCreatureNode(_player);
            if (_room == null || _layer == null || playerNode == null)
                return false;

            _redHeart = LoadTexture(DanmakuSoul.TexturePath);
            _yellowHeart = DanmakuYellowSoulAssets.HeartFrame(0);
            if (_redHeart == null || _yellowHeart == null || LoadTexture(Descent[^1].Path) == null)
                return false;

            _cutoutMaterial = new ShaderMaterial { Shader = CutoutShader };
            _cutoutMaterial.SetShaderParameter("soul_tex", _redHeart);
            _cutoutMaterial.SetShaderParameter("dim", 0f);
            _cutout = new ColorRect
            {
                Name = "ArchitectYellowCutout",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = Colors.White,
                Material = _cutoutMaterial,
                ZIndex = 8,
            };
            _layer.AddChildSafely(_cutout);
            _cutout.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

            _host = new Node2D { Name = "ArchitectYellowCg", ZIndex = 18 };
            _layer.AddChildSafely(_host);
            _host.GlobalPosition = playerNode.GlobalPosition;
            _present = new Control
            {
                Name = "YellowSoulLayer",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ZIndex = 14,
            };
            _host.AddChild(_present);

            _bolt = new Sprite2D { Centered = true, ZIndex = 2 };
            _host.AddChild(_bolt);

            _soulLocal = _host.ToLocal(playerNode.VfxSpawnPosition);
            _soulLocal = new Vector2(Mathf.Round(_soulLocal.X), Mathf.Round(_soulLocal.Y));
            _soulRingSlow = HeartSprite(_redHeart, 12);
            _soulRingFast = HeartSprite(_redHeart, 13);
            _host.AddChild(_soulRingSlow);
            _host.AddChild(_soulRingFast);

            _soul = DanmakuSoul.Create();
            _soul.SetInputEnabled(false);
            _soul.Node.ZIndex = 2;
            _present.AddChildSafely(_soul.Node);
            _soul.SetGlobalHitboxCenter(_host.ToGlobal(_soulLocal));
            _soul.SetSpriteRotation(0f);
            HideSoul();

            _box = GD.Load<PackedScene>(DanmakuArena.ScenePath).Instantiate<Control>();
            _box.MouseFilter = Control.MouseFilterEnum.Ignore;
            _box.ZIndex = 1;
            _box.Visible = false;
            _host.AddChild(_box);
            LayoutBattleBox(TangentOuter());

            BuildPrompt();
            return true;
        }

        private async Task DescendAsync()
        {
            if (_bolt == null)
                return;

            var stopTip = BoltTipStopY();
            var tip = stopTip - 520f;
            for (var i = 0; i < Descent.Length; i++)
            {
                var texture = LoadTexture(Descent[i].Path);
                if (texture == null)
                    return;

                var target = i == Descent.Length - 1
                    ? stopTip
                    : Mathf.Lerp(stopTip - 520f, stopTip, (i + 1f) / Descent.Length);
                var from = tip;
                var held = 0f;
                while (held < Descent[i].Hold)
                {
                    if (!Alive())
                        return;

                    var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                    held += dt;
                    _clock += dt;
                    tip = Mathf.Lerp(from, target, EaseOutCubic(Mathf.Clamp(held / Descent[i].Hold, 0f, 1f)));
                    PlaceBolt(texture, tip);
                }
            }

            var heldTexture = LoadTexture(Descent[^1].Path);
            if (heldTexture != null)
                PlaceBolt(heldTexture, stopTip);

            _boltRest = _bolt.Position;
            SfxCmd.Play(LightningEvokeSfx);
        }

        private float BoltTipStopY()
        {
            var heartHalf = (_redHeart?.GetSize().Y ?? 40f) * SoulScale * 0.5f;
            return _soulLocal.Y - heartHalf - 18f;
        }

        private void PlaceBolt(Texture2D texture, float tipY)
        {
            if (_bolt == null)
                return;

            _bolt.Texture = texture;
            _bolt.Position = new Vector2(0f, tipY - texture.GetHeight() * 0.5f);
        }

        private async Task FrameSoulAsync()
        {
            if (_soul == null)
                return;

            _soul.SetSoulVisible(true);
            _soul.SetSpriteRotation(0f);
            _soul.Node.Modulate = Colors.White with { A = 0f };
            DanmakuTutorialSounds.PlayNoise();
            if (_box != null)
                _box.Visible = true;

            var tangent = TangentOuter();
            LayoutBattleBox(tangent * 2.35f);
            await Run(0.75f, (t, _) =>
            {
                var e = EaseOutCubic(t);
                if (_soul != null)
                    _soul.Node.Modulate = Colors.White with { A = e };
                LayoutBattleBox(Mathf.Lerp(tangent * 2.35f, tangent, e));
                SyncCutout(Mathf.Lerp(0f, CutoutDim, e));
            });
        }

        /// <summary>教程 <c>scr_oflash</c>：白描边大约 10 帧淡掉。</summary>
        private async Task FlashWhiteAsync(float rotation)
        {
            if (_host == null || _redHeart == null)
                return;

            var flash = new Sprite2D
            {
                Texture = _redHeart,
                Centered = true,
                Position = _soulLocal,
                Rotation = rotation,
                ZIndex = 20,
                Material = new ShaderMaterial { Shader = WhiteFlashShader },
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            _host.AddChild(flash);

            var alpha = 1f;
            while (alpha > 0f && Alive())
            {
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                _clock += dt;
                alpha -= dt / (10f / 30f);
                flash.Modulate = Colors.White with { A = Mathf.Max(alpha, 0f) };
            }

            if (GodotObject.IsInstanceValid(flash))
                flash.QueueFree();
        }

        private async Task RotateSoulAsync(float from, float to)
        {
            DanmakuTutorialSounds.PlayNoise();
            await Run(10f / 30f, (t, _) =>
                _soul?.SetSpriteRotation(Mathf.Lerp(from, to, EaseOutCubic(t))));
        }

        private async Task ShineYellowAsync()
        {
            if (_soul == null || _soulRingFast == null || _soulRingSlow == null || _yellowHeart == null)
                return;

            _soul.ApplyExternalSoulTexture(_yellowHeart);
            _soul.SetSpriteRotation(YellowTipUp);
            _soul.Node.Modulate = Colors.White;
            _soulRingFast.Texture = _yellowHeart;
            _soulRingSlow.Texture = _yellowHeart;
            _soulRingFast.Rotation = YellowTipUp;
            _soulRingSlow.Rotation = YellowTipUp;
            _soulRingFast.Visible = true;
            _soulRingSlow.Visible = true;
            DanmakuCombatSounds.PlayGreatShine(0.8f);
            DanmakuCombatSounds.PlayGreatShine(1f);
            DanmakuTutorialSounds.PlayClosetImpact();

            var siner = 0f;
            while (siner < 42f)
            {
                if (!Alive())
                    return;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                _clock += dt;
                siner += 52f * dt;
                ApplyShine(siner);
            }

            _soulRingFast.Visible = false;
            _soulRingSlow.Visible = false;
            _cutoutMaterial?.SetShaderParameter("soul_tex", RotateCounterClockwise(_yellowHeart) ?? _yellowHeart);
        }

        private void ApplyShine(float siner)
        {
            if (_soulRingFast == null || _soulRingSlow == null)
                return;

            var fast = SoulScale * (1f + (siner / 4f - 1f) * ShineRingSpread);
            _soulRingFast.Position = _soulLocal;
            _soulRingFast.Scale = Vector2.One * fast;
            _soulRingFast.Modulate = Colors.White with { A = Mathf.Max(0f, 1.6f - siner / 16f) };

            var slow = SoulScale * (1f + (siner / 8f - 1f) * ShineRingSpread);
            _soulRingSlow.Position = _soulLocal;
            _soulRingSlow.Scale = Vector2.One * slow;
            _soulRingSlow.Modulate = Colors.White with { A = Mathf.Max(0f, 1.6f - siner / 24f) };
        }

        private async Task PlayShootAsync()
        {
            if (_soul == null || _present == null)
                return;

            DanmakuYellowShotField.SetExternalParent(_present);
            DanmakuYellowSoulGameplay.BeginPresentation(Vector2.Up);
            _soul.SetSpriteRotation(YellowTipUp);

            var seen = new HashSet<int>();
            var shots = new List<DanmakuYellowShotField.ShotView>();
            var idle = 0f;
            var knock = 0;
            var showIdle = false;
            var showCharge = false;
            var fadingPrompt = false;
            var partHold = 0f;

            while (Alive())
            {
                var dt = Mathf.Min(await DanmakuFrameWait.NextClampedDeltaAsync(), 0.05f);
                _clock += dt;

                var down = IsZDown();
                if (down)
                {
                    idle = 0f;
                    showIdle = false;
                }
                else
                {
                    idle += dt;
                }

                if (!showCharge && !showIdle && idle > 2.15f && _partShotId < 0)
                    showIdle = true;

                DanmakuYellowSoulGameplay.Tick(_soul, dt);
                DanmakuYellowShotField.CopyActive(shots);
                Vector2? partPoint = null;
                foreach (var shot in shots)
                {
                    if (shot.Big)
                    {
                        if (_partShotId < 0 && HitBolt(shot.GlobalCenter))
                        {
                            _partShotId = shot.Id;
                            fadingPrompt = true;
                            BeginParting();
                        }

                        if (shot.Id == _partShotId)
                            partPoint = shot.GlobalCenter;

                        continue;
                    }

                    if (!seen.Add(shot.Id) || _partShotId >= 0)
                        continue;

                    if (!HitBolt(shot.GlobalCenter))
                    {
                        seen.Remove(shot.Id);
                        continue;
                    }

                    DanmakuTutorialSounds.PlayBell();
                    if (knock < KnockCap)
                    {
                        knock++;
                        if (_bolt != null)
                            _bolt.Position += new Vector2(0f, -36f);
                        DanmakuYellowShotField.Remove(shot.Id);
                        continue;
                    }

                    showCharge = true;
                    DanmakuYellowShotField.Redirect(shot.Id, RandomRicochet(shot.Velocity));
                }

                if (partPoint != null)
                    TickParting(partPoint.Value, dt);

                if (_partShotId >= 0 && (_slices.Count == 0 || AllSlicesSplit()))
                {
                    partHold += dt;
                    var hold = _slices.Count == 0 ? 0.28f : 0.42f;
                    if (partHold >= hold)
                        break;
                }

                TickPrompt(showIdle, showCharge, fadingPrompt, dt);
            }

            await FadeBoltAsync();
            await FadePromptAsync();
        }

        private void BeginParting()
        {
            if (_host == null || _bolt?.Texture == null || _slices.Count > 0)
                return;

            var texture = _bolt.Texture;
            var width = texture.GetWidth();
            var height = texture.GetHeight();
            if (width < 2 || height < 8)
                return;

            const int count = 8;
            var cursor = height;
            _bolt.Visible = false;
            for (var i = 0; i < count; i++)
            {
                var band = i == count - 1 ? cursor : height / count;
                if (band <= 0)
                    break;

                cursor -= band;
                var yFromTop = cursor;
                var halfW = width * 0.5f;
                var left = MakeSliceSprite(texture, new Rect2(0f, yFromTop, halfW, band));
                var right = MakeSliceSprite(texture, new Rect2(halfW, yFromTop, width - halfW, band));
                var leftRest = SliceRest(_bolt.Position, width, height, 0f, yFromTop, halfW, band);
                var rightRest = SliceRest(_bolt.Position, width, height, halfW, yFromTop, width - halfW, band);
                left.Position = leftRest;
                right.Position = rightRest;
                _host.AddChild(left);
                _host.AddChild(right);
                _slices.Add(new BoltSlice
                {
                    Left = left,
                    Right = right,
                    LeftRest = leftRest,
                    RightRest = rightRest,
                    CenterY = (leftRest.Y + rightRest.Y) * 0.5f,
                });
            }
        }

        private static Vector2 SliceRest(
            Vector2 boltCenter,
            float texW,
            float texH,
            float regionX,
            float regionY,
            float regionW,
            float regionH)
        {
            var regionCenter = new Vector2(regionX + regionW * 0.5f, regionY + regionH * 0.5f);
            var textureCenter = new Vector2(texW, texH) * 0.5f;
            return boltCenter + (regionCenter - textureCenter);
        }

        private static Sprite2D MakeSliceSprite(Texture2D texture, Rect2 region) =>
            new()
            {
                Texture = texture,
                Centered = true,
                RegionEnabled = true,
                RegionRect = region,
                ZIndex = 4,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };

        private void TickParting(Vector2 shotGlobal, float dt)
        {
            if (_host == null || _slices.Count == 0)
                return;

            var shotY = _host.ToLocal(shotGlobal).Y;
            foreach (var slice in _slices)
            {
                if (!slice.Split && shotY <= slice.CenterY)
                {
                    slice.Split = true;
                    DanmakuTutorialSounds.PlayBomb();
                }

                if (!slice.Split || slice.Left == null || slice.Right == null)
                    continue;

                slice.Age += dt;
                var open = EaseOutCubic(Mathf.Clamp(slice.Age / 0.22f, 0f, 1f));
                var gap = Mathf.Lerp(0f, 52f, open);
                slice.Left.Position = slice.LeftRest + new Vector2(-gap, 0f);
                slice.Right.Position = slice.RightRest + new Vector2(gap, 0f);
                var hot = Mathf.Clamp(1f - slice.Age / 0.12f, 0f, 1f);
                var flash = new Color(1f + hot * 0.85f, 1f + hot * 0.7f, 1f, 1f);
                slice.Left.Modulate = flash;
                slice.Right.Modulate = flash;
            }
        }

        private bool AllSlicesSplit()
        {
            if (_slices.Count == 0)
                return false;

            foreach (var slice in _slices)
            {
                if (!slice.Split)
                    return false;
            }

            return true;
        }

        private bool HitBolt(Vector2 center)
        {
            if (_bolt?.Texture == null || _host == null)
                return false;

            var boltCenter = _host.ToGlobal(_bolt.Position);
            var size = _bolt.Texture.GetSize();
            var rect = new Rect2(boltCenter - size * 0.5f, size);
            return rect.Grow(12f).HasPoint(center);
        }

        private async Task FadeBoltAsync()
        {
            await Run(0.4f, (t, _) =>
            {
                var color = Colors.White with { A = 1f - t };
                if (_bolt != null)
                    _bolt.Modulate = color;
                foreach (var slice in _slices)
                {
                    if (slice.Left != null)
                        slice.Left.Modulate = color;
                    if (slice.Right != null)
                        slice.Right.Modulate = color;
                }
            });
            if (_bolt != null)
                _bolt.Visible = false;
            foreach (var slice in _slices)
            {
                if (slice.Left != null)
                    slice.Left.Visible = false;
                if (slice.Right != null)
                    slice.Right.Visible = false;
            }
        }

        private void TickPrompt(bool idle, bool charge, bool fading, float dt)
        {
            if (_prompt == null || _key == null || _arrow == null)
                return;

            var show = idle || charge || fading;
            if (!show)
            {
                _prompt.Visible = false;
                return;
            }

            _prompt.Visible = true;
            PlacePrompt();
            if (fading)
            {
                _promptAlpha = Mathf.MoveToward(_promptAlpha, 0f, dt * 2.4f);
                _prompt.Modulate = Colors.White with { A = _promptAlpha };
                return;
            }

            _promptAlpha = Mathf.MoveToward(_promptAlpha, 1f, dt * 3f);
            _prompt.Modulate = Colors.White with { A = _promptAlpha };
            if (charge)
                TickChargePrompt(dt);
            else
                TickIdlePrompt();
        }

        private void TickIdlePrompt()
        {
            if (_ring != null)
                _ring.Visible = false;

            var cycle = Mathf.PosMod(_clock * 1.15f, 1f);
            float arrow;
            float press;
            if (cycle < 0.38f)
            {
                arrow = EaseOutCubic(cycle / 0.38f);
                press = 0f;
            }
            else if (cycle < 0.5f)
            {
                arrow = 1f;
                press = EaseOutCubic((cycle - 0.38f) / 0.12f);
            }
            else if (cycle < 0.7f)
            {
                arrow = 1f;
                press = 1f;
            }
            else
            {
                var u = (cycle - 0.7f) / 0.3f;
                arrow = 1f - EaseOutCubic(u);
                press = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp(u / 0.45f, 0f, 1f));
            }

            PlaceCue(arrow, press, 0f, showRing: false);
        }

        private void TickChargePrompt(float dt)
        {
            _chargeLoop += dt;
            if (_chargeLoop > 1.4f)
                _chargeLoop = 0f;

            float arrow;
            float press;
            float progress;
            if (_chargeLoop < 0.14f)
            {
                arrow = EaseOutCubic(_chargeLoop / 0.14f);
                press = 0f;
                progress = 0f;
            }
            else if (_chargeLoop < 0.26f)
            {
                arrow = 1f;
                press = EaseOutCubic((_chargeLoop - 0.14f) / 0.12f);
                progress = 0f;
            }
            else if (_chargeLoop < 1.12f)
            {
                arrow = 1f;
                press = 1f;
                progress = (_chargeLoop - 0.26f) / 0.86f;
            }
            else
            {
                var u = (_chargeLoop - 1.12f) / 0.28f;
                arrow = 1f - EaseOutCubic(Mathf.Clamp(u, 0f, 1f));
                press = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp(u / 0.4f, 0f, 1f));
                progress = 1f;
            }

            PlaceCue(arrow, press, progress, showRing: true);
        }

        private void PlaceCue(float arrowDown, float press, float progress, bool showRing)
        {
            var keyH = 95f * KeyScale;
            var travel = 14f * KeyScale;
            var keyTop = -keyH * 0.5f + travel * press;
            if (_arrow != null)
            {
                var tip = 16f;
                var above = keyTop - tip - 12f;
                var onKey = keyTop - tip + 1f;
                _arrow.Position = new Vector2(0f, Mathf.Lerp(above, onKey, arrowDown));
            }

            _keyMaterial?.SetShaderParameter("press", press);
            if (_ring == null)
                return;

            _ring.Visible = showRing;
            _ringMaterial?.SetShaderParameter("progress", progress);
        }

        private static Vector2 RandomRicochet(Vector2 incoming)
        {
            var speed = Mathf.Max(incoming.Length(), 360f) * (float)GD.RandRange(0.72, 1.08);
            var heading = Mathf.Pi * 0.5f + (float)GD.RandRange(-1.65, 1.65);
            return Vector2.FromAngle(heading) * speed;
        }

        private async Task FadePresentationAsync()
        {
            await Run(0.7f, (t, _) =>
            {
                var e = EaseInCubic(t);
                var color = Colors.White with { A = 1f - e };
                if (_host != null)
                    _host.Modulate = color;
                if (_soul != null && GodotObject.IsInstanceValid(_soul.Node))
                    _soul.Node.Modulate = color;
                if (_prompt != null)
                    _prompt.Modulate = color;
            });

            _soul?.SetSoulVisible(false);
            if (_box != null)
                _box.Visible = false;
        }

        private async Task EaseCutoutAsync(float alpha, float seconds)
        {
            var start = _cutoutDim;
            await Run(seconds, (t, _) => SyncCutout(Mathf.Lerp(start, alpha, EaseOutCubic(t))));
        }

        private async Task FadePromptAsync()
        {
            await Run(0.35f, (t, _) =>
            {
                if (_prompt != null)
                    _prompt.Modulate = Colors.White with { A = 1f - t };
            });
            if (_prompt != null)
                _prompt.Visible = false;
        }

        private void BuildPrompt()
        {
            if (_host == null)
                return;

            _prompt = new Node2D { Name = "YellowZPrompt", ZIndex = 30, Visible = false };
            _layer?.AddChildSafely(_prompt);

            var keyTex = LoadKeyZ();
            if (keyTex == null)
                MainFile.Logger.Error("Architect yellow CG could not load KeyZ.png");

            _keyMaterial = new ShaderMaterial { Shader = KeyPressShader };
            _keyMaterial.SetShaderParameter("press", 0f);
            _keyMaterial.SetShaderParameter("cap_end", 32f / 95f);
            _keyMaterial.SetShaderParameter("travel", 14f / 95f);
            _key = new Sprite2D
            {
                Texture = keyTex,
                Centered = true,
                Scale = Vector2.One * KeyScale,
                Material = _keyMaterial,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            _prompt.AddChild(_key);

            _arrow = new Polygon2D
            {
                Color = Colors.White,
                Polygon = new[]
                {
                    new Vector2(0f, 16f),
                    new Vector2(-11f, 0f),
                    new Vector2(11f, 0f),
                },
                Position = new Vector2(0f, -34f),
            };
            _prompt.AddChild(_arrow);

            _ringMaterial = new ShaderMaterial { Shader = RingShader };
            _ringMaterial.SetShaderParameter("progress", 0f);
            _ringMaterial.SetShaderParameter("ring_color", DanmakuArena.FrameGreen);
            var ringSize = 95f * KeyScale + 22f;
            _ring = new ColorRect
            {
                Size = new Vector2(ringSize, ringSize),
                Position = new Vector2(-ringSize, -ringSize) * 0.5f,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Material = _ringMaterial,
                Visible = false,
                ZIndex = -1,
            };
            _prompt.AddChild(_ring);
        }

        private void PlacePrompt()
        {
            if (_prompt == null || _box == null || _host == null)
                return;

            var right = _box.Position.X + _box.Size.X + 52f;
            var mid = _box.Position.Y + _box.Size.Y * 0.5f;
            _prompt.GlobalPosition = _host.ToGlobal(new Vector2(right, mid));
        }

        private static bool IsZDown() =>
            Input.IsPhysicalKeyPressed(Key.Z) || DanmakuInput.IsShootHeld();

        private void LayoutBattleBox(float outer)
        {
            if (_box == null || !GodotObject.IsInstanceValid(_box))
                return;

            var border = DanmakuArena.FrameBorderWidth;
            var size = new Vector2(outer, outer);
            _box.CustomMinimumSize = size;
            _box.Size = size;
            _box.Position = _soulLocal - size * 0.5f;
            if (_box.GetNodeOrNull<Control>("Border") is { } frame)
            {
                frame.Size = size;
                SizeEdge(frame, "Top", Vector2.Zero, new Vector2(outer, border));
                SizeEdge(frame, "Bottom", new Vector2(0f, outer - border), new Vector2(outer, border));
                SizeEdge(frame, "Left", Vector2.Zero, new Vector2(border, outer));
                SizeEdge(frame, "Right", new Vector2(outer - border, 0f), new Vector2(border, outer));
            }

            if (_box.GetNodeOrNull<ColorRect>("Interior") is { } interior)
            {
                interior.Position = new Vector2(border, border);
                interior.Size = new Vector2(Mathf.Max(1f, outer - border * 2f), Mathf.Max(1f, outer - border * 2f));
                interior.Color = DanmakuArena.FrameInteriorFill;
            }
        }

        private static void SizeEdge(Control frame, string name, Vector2 position, Vector2 size)
        {
            if (frame.GetNodeOrNull<Control>(name) is not { } edge)
                return;

            edge.Position = position;
            edge.Size = size;
        }

        private float TangentOuter() =>
            (_redHeart?.GetSize().X ?? 40f) * SoulScale + DanmakuArena.FrameBorderWidth * 2f;

        private void SyncCutout(float dim)
        {
            _cutoutDim = dim;
            if (_cutoutMaterial == null || _cutout == null || _redHeart == null || !GodotObject.IsInstanceValid(_cutout))
                return;

            var rect = _cutout.GetGlobalRect();
            if (rect.Size.X < 1f || rect.Size.Y < 1f || _host == null)
                return;

            var center = _host.ToGlobal(_soulLocal);
            var size = _redHeart.GetSize() * SoulScale;
            _cutoutMaterial.SetShaderParameter("soul_center_uv", (center - rect.Position) / rect.Size);
            _cutoutMaterial.SetShaderParameter("soul_size_uv", size / rect.Size);
            _cutoutMaterial.SetShaderParameter("dim", dim);
        }

        private Sprite2D HeartSprite(Texture2D texture, int z) =>
            new()
            {
                Texture = texture,
                Centered = true,
                Position = _soulLocal,
                Scale = Vector2.One * SoulScale,
                ZIndex = z,
                Visible = false,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };

        private void HideSoul()
        {
            _soul?.SetSoulVisible(false);
            if (_soulRingFast != null)
                _soulRingFast.Visible = false;
            if (_soulRingSlow != null)
                _soulRingSlow.Visible = false;
        }

        private static Texture2D? LoadKeyZ()
        {
            var imported = LoadTexture(KeyZPath);
            if (imported != null && imported.GetWidth() > 0)
                return imported;

            using var stream = typeof(ArchitectYellowCg).Assembly.GetManifestResourceStream("BBT_STR/images/ui/KeyZ.png");
            if (stream == null)
                return null;

            var bytes = new byte[stream.Length];
            var read = 0;
            while (read < bytes.Length)
            {
                var n = stream.Read(bytes, read, bytes.Length - read);
                if (n <= 0)
                    break;
                read += n;
            }

            var image = new Image();
            if (image.LoadPngFromBuffer(bytes) != Error.Ok)
                return null;

            return ImageTexture.CreateFromImage(image);
        }

        private static Texture2D? RotateCounterClockwise(Texture2D texture)
        {
            var image = texture.GetImage();
            if (image == null)
                return null;

            image.Rotate90(ClockDirection.Counterclockwise);
            return ImageTexture.CreateFromImage(image);
        }

        private void Say(Creature? architect, string line)
        {
            if (architect == null || _layer == null)
                return;

            var bubble = NSpeechBubbleVfx.Create(line, architect, 2.6, VfxColor.DarkGray);
            if (bubble == null)
                return;

            bubble.ZIndex = 40;
            _layer.AddChildSafely(bubble);
        }

        private void DismissSpeech()
        {
            if (_layer == null)
                return;

            foreach (var child in _layer.GetChildren())
            {
                if (child is NSpeechBubbleVfx bubble)
                    TaskHelper.RunSafely(bubble.AnimOut());
            }
        }

        private async Task PlayVanillaStrikeAsync()
        {
            var architect = FindArchitect();
            if (architect != null)
                await CreatureCmd.TriggerAnim(architect, "Attack", 0.5f);

            VfxCmd.PlayOnCreature(_player, VfxCmd.lightningPath);
            var burst = NFireBurstVfx.Create(_player, 1f);
            if (burst != null)
                NCombatRoom.Instance?.CombatVfxContainer.AddChildSafely(burst);

            await Cmd.Wait(0.5f);
        }

        private Creature? FindArchitect() =>
            _room?.CreatureNodes.FirstOrDefault(node => node.Entity.Side == CombatSide.Enemy)?.Entity;

        private void FreezeTime()
        {
            if (_frozeTree)
                return;

            _savedTimeScale = Engine.TimeScale;
            Engine.TimeScale = 0;
            _frozeTree = true;
        }

        private void ReleaseTime()
        {
            if (!_frozeTree)
                return;

            Engine.TimeScale = _savedTimeScale > 0.0001 ? _savedTimeScale : 1;
            _frozeTree = false;
        }

        private async Task Run(float seconds, Action<float, float> step)
        {
            var elapsed = 0f;
            while (elapsed < seconds)
            {
                if (!Alive())
                    return;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                elapsed += dt;
                _clock += dt;
                step(Mathf.Clamp(elapsed / seconds, 0f, 1f), dt);
            }
        }

        private async Task HoldAsync(float seconds) => await Run(seconds, (_, _) => { });

        private bool Alive() => _host != null && GodotObject.IsInstanceValid(_host);

        private static Texture2D? LoadTexture(string? path)
        {
            if (string.IsNullOrEmpty(path) || !ResourceLoader.Exists(path))
                return null;

            return GD.Load<Texture2D>(path);
        }

        private static void FreeNode(Node? node)
        {
            if (node != null && GodotObject.IsInstanceValid(node))
                node.QueueFree();
        }

        private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);

        private static float EaseInCubic(float t) => t * t * t;

        private sealed class BoltSlice
        {
            internal Sprite2D? Left;

            internal Sprite2D? Right;

            internal Vector2 LeftRest;

            internal Vector2 RightRest;

            internal float CenterY;

            internal bool Split;

            internal float Age;
        }

        private static Shader CutoutShader { get; } = new()
        {
            Code =
                """
                shader_type canvas_item;
                uniform sampler2D soul_tex : filter_nearest, repeat_disable;
                uniform vec2 soul_center_uv = vec2(0.5);
                uniform vec2 soul_size_uv = vec2(0.05);
                uniform float dim = 0.0;
                void fragment() {
                    vec2 suv = (UV - soul_center_uv) / soul_size_uv + vec2(0.5);
                    float mask = 0.0;
                    if (suv.x > 0.0 && suv.x < 1.0 && suv.y > 0.0 && suv.y < 1.0)
                        mask = texture(soul_tex, suv).a;
                    float hole = smoothstep(0.08, 0.45, mask);
                    COLOR = vec4(0.0, 0.0, 0.0, dim * (1.0 - hole));
                }
                """,
        };

        private static Shader KeyPressShader { get; } = new()
        {
            Code =
                """
                shader_type canvas_item;
                uniform float press = 0.0;
                uniform float cap_end = 0.337;
                uniform float travel = 0.147;
                void fragment() {
                    float t = clamp(press, 0.0, 1.0) * travel;
                    float y = UV.y;
                    if (y < t) {
                        COLOR = vec4(0.0);
                        return;
                    }
                    vec2 uv = UV;
                    float cap_bottom = t + cap_end;
                    if (y < cap_bottom) {
                        uv.y = y - t;
                    } else {
                        float span = max(1.0 - cap_bottom, 0.001);
                        uv.y = mix(cap_end, 1.0, (y - cap_bottom) / span);
                    }
                    vec4 tex = texture(TEXTURE, uv);
                    if (y < cap_bottom)
                        tex.rgb *= mix(1.0, 0.9, clamp(press, 0.0, 1.0));
                    COLOR = tex * COLOR;
                }
                """,
        };

        private static Shader WhiteFlashShader { get; } = new()
        {
            Code =
                """
                shader_type canvas_item;
                void fragment() {
                    float mask = texture(TEXTURE, UV).a;
                    COLOR = vec4(1.0, 1.0, 1.0, mask * COLOR.a);
                }
                """,
        };

        private static Shader RingShader { get; } = new()
        {
            Code =
                """
                shader_type canvas_item;
                uniform float progress = 0.0;
                uniform vec4 ring_color : source_color = vec4(0.0, 1.0, 0.0, 1.0);
                void fragment() {
                    vec2 p = UV - vec2(0.5);
                    float r = length(p);
                    float ring = smoothstep(0.34, 0.40, r) * (1.0 - smoothstep(0.46, 0.52, r));
                    float ang = atan(p.x, -p.y);
                    if (ang < 0.0)
                        ang += TAU;
                    float on = ang <= progress * TAU ? 1.0 : 0.0;
                    COLOR = vec4(ring_color.rgb, ring * on);
                }
                """,
        };
    }
}
