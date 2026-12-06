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
/// 表现强度集中在 <c>Juice</c>（Z 键挤压、击退顿帧、斩击慢动作），不改点射次数和击退距离。
/// </summary>
internal static partial class ArchitectYellowCg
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

    private sealed partial class Performance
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

        private Node2D? _arrow;

        private ColorRect? _ring;

        private ShaderMaterial? _keyMaterial;

        private ShaderMaterial? _ringMaterial;

        private float _promptAlpha;

        /// <summary>Big Shot 出手之后键只许淡出，不许再被教学循环或收尾淡出拉回来。</summary>
        private bool _promptRetired;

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
                Say(architect, MainFile.Localization.Get("UI.architect.yellow", "What kind of power is this?!"));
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
                FreeNode(_flash);
                FreeNode(_chroma);
                FreeNode(_chromaCopy);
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
            PrepareJuice();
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
            BeginShootJuice();

            while (Alive())
            {
                var dt = Mathf.Min(await DanmakuFrameWait.NextClampedDeltaAsync(), 0.05f);
                _clock += dt;
                var motionDt = ConsumeMotionScale(dt);

                var down = IsZDown();
                var pressedEdge = down && !_zWasDown;
                _zWasDown = down;
                if (_promptEcho > 0f)
                    _promptEcho = Mathf.Max(0f, _promptEcho - dt);

                if (pressedEdge && (_prompt?.Visible ?? false) && !showCharge && _partShotId < 0)
                    _promptEcho = Juice.KeyPressEchoSec;

                if (down)
                {
                    idle = 0f;
                    showIdle = false;
                }
                else
                {
                    idle += dt;
                }

                if (!showCharge && !showIdle && idle > Juice.PromptIdleDelaySec && _partShotId < 0)
                    showIdle = true;

                DanmakuYellowSoulGameplay.Tick(_soul, motionDt);
                DanmakuYellowShotField.CopyActive(shots);
                Vector2? partPoint = null;
                foreach (var shot in shots)
                {
                    if (shot.Big)
                    {
                        NoteBigShot(shot.Id);
                        if (_partShotId < 0 && HitBolt(shot.GlobalCenter))
                        {
                            _partShotId = shot.Id;
                            fadingPrompt = true;
                            BeginParting();
                            OnBoltCleaved();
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
                        PunchKnock(knock);
                        DanmakuYellowShotField.Remove(shot.Id);
                        if (knock >= KnockCap)
                        {
                            showCharge = true;
                            OnChargeLatched();
                        }

                        continue;
                    }

                    if (!showCharge)
                        OnChargeLatched();

                    showCharge = true;
                    DanmakuYellowShotField.Redirect(shot.Id, RandomRicochet(shot.Velocity));
                }

                TickParting(partPoint, motionDt);

                if (_partShotId >= 0 && (_slices.Count == 0 || AllSlicesSplit()))
                {
                    partHold += dt;
                    var hold = _slices.Count == 0 ? Juice.SlashMissHoldSec : Juice.SlashLingerSec;
                    if (partHold >= hold)
                        break;
                }

                TickRecoil(dt);
                TickPrompt(showIdle, showCharge, fadingPrompt, dt, pressedEdge, _promptEcho > 0f);
                SyncCutout(_cutoutDim);
            }

            FinishShootJuice();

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
                var leftSeam = AttachSeam(left, halfW, band, innerOnRight: true);
                var rightSeam = AttachSeam(right, width - halfW, band, innerOnRight: false);
                _slices.Add(new BoltSlice
                {
                    Left = left,
                    Right = right,
                    LeftRest = leftRest,
                    RightRest = rightRest,
                    CenterY = (leftRest.Y + rightRest.Y) * 0.5f,
                    LeftSeam = leftSeam,
                    RightSeam = rightSeam,
                });
            }

            if (_slices.Count > 0)
                EnsureScar(height);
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
            var leftColor = new Color[_slices.Count];
            var rightColor = new Color[_slices.Count];
            for (var i = 0; i < _slices.Count; i++)
            {
                leftColor[i] = _slices[i].Left?.Modulate ?? Colors.White;
                rightColor[i] = _slices[i].Right?.Modulate ?? Colors.White;
            }

            await Run(Juice.SlashFadeSec, (t, _) =>
            {
                var fade = 1f - t;
                if (_bolt != null)
                    _bolt.Modulate = Colors.White with { A = fade };

                for (var i = 0; i < _slices.Count; i++)
                {
                    var left = _slices[i].Left;
                    if (left != null)
                    {
                        var color = leftColor[i];
                        left.Modulate = new Color(color.R, color.G, color.B, color.A * fade);
                    }

                    var right = _slices[i].Right;
                    if (right != null)
                    {
                        var color = rightColor[i];
                        right.Modulate = new Color(color.R, color.G, color.B, color.A * fade);
                    }
                }

                ApplyAftermathAlpha(fade);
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

        private void TickPrompt(bool idle, bool charge, bool fading, float dt, bool pressedEdge, bool echoing)
        {
            if (_prompt == null || _key == null || _arrow == null)
                return;

            _keyFlash = Mathf.MoveToward(_keyFlash, 0f, dt * Juice.KeyFlashDecay);
            _impactCooldown = Mathf.Max(0f, _impactCooldown - dt);

            if (_promptRetired)
            {
                _prompt.Visible = false;
                return;
            }

            // 出手之后不再走出现动画。切开时的淡出归零就 retire，收尾不能再把 alpha 拉回 1。
            var released = _releaseBurstId >= 0;
            if (released && _promptAlpha <= 0.001f)
            {
                RetirePrompt();
                return;
            }

            var show = idle || charge || fading || echoing;
            if (!show)
            {
                _prompt.Visible = false;
                _prompt.Scale = Vector2.One;
                _cuePress = 0f;
                _cuePressVel = 0f;
                _cueArrow = 0f;
                _cueArrowVel = 0f;
                _cueImpactArmed = true;
                _promptRumble = 0f;
                return;
            }

            _prompt.Visible = true;
            if (pressedEdge && !fading && !released)
            {
                _cuePressVel = Mathf.Max(_cuePressVel, Juice.KeyTapKick);
                _cueArrowVel = Mathf.Max(_cueArrowVel, Juice.ArrowTapKick);
                OnKeyImpact();
            }

            if (fading || (released && _partShotId >= 0))
            {
                _promptAlpha = Mathf.MoveToward(_promptAlpha, 0f, dt * Juice.PromptFadePerSec);
                _prompt.Modulate = Colors.White with { A = _promptAlpha };
                if (_promptAlpha <= 0.001f)
                {
                    RetirePrompt();
                    return;
                }

                PlacePrompt();
                return;
            }

            if (!released)
                _promptAlpha = Mathf.MoveToward(_promptAlpha, 1f, dt * Juice.PromptAppearPerSec);

            _prompt.Modulate = Colors.White with { A = _promptAlpha };
            if (charge)
                TickChargePrompt(dt);
            else if (echoing)
                TickEchoPrompt(dt);
            else
                TickIdlePrompt(dt);

            PlacePrompt();
        }

        private void RetirePrompt()
        {
            _promptRetired = true;
            _promptAlpha = 0f;
            if (_prompt == null)
                return;

            _prompt.Visible = false;
            _prompt.Modulate = Colors.White with { A = 0f };
        }

        private void TickIdlePrompt(float dt)
        {
            if (_ring != null)
                _ring.Visible = false;

            CueLoopTargets(_clock * Juice.KeyLoopHz, out var pressTarget, out var arrowTarget);
            SpringCue(pressTarget, arrowTarget, dt);
            _keyGlow = Mathf.MoveToward(_keyGlow, 0f, dt * 3f);
            _promptRumble = 0f;
            PlaceCue(0f, false);
        }

        /// <summary>玩家真的按下时，键先砸下去再弹起，不跟教学循环抢。</summary>
        private void TickEchoPrompt(float dt)
        {
            if (_ring != null)
                _ring.Visible = false;

            var u = 1f - Mathf.Clamp(_promptEcho / Mathf.Max(Juice.KeyPressEchoSec, 0.001f), 0f, 1f);
            var pressing = u < Juice.KeyEchoHoldPortion;
            SpringCue(pressing ? 1f : 0f, pressing ? 1.05f : 0f, dt);
            _promptRumble = 0f;
            PlaceCue(0f, false);
        }

        private void TickChargePrompt(float dt)
        {
            var fired = _releaseBurstId >= 0;
            var held = !fired && DanmakuYellowSoulGameplay.ShootHeld;
            var charge = DanmakuYellowSoulGameplay.Charge01;
            if (fired)
            {
                SpringCue(0f, 0f, dt);
                _keyGlow = Mathf.MoveToward(_keyGlow, 0f, dt * 4f);
                _promptRumble = Mathf.MoveToward(_promptRumble, 0f, dt * Juice.RumbleDecayPxPerSec);
                PlaceCue(1f, true);
                return;
            }

            if (held)
            {
                SpringCue(1f, 1f, dt);
                var full = charge >= 0.999f;
                _keyGlow = full
                    ? 1f + 0.22f * (0.5f + 0.5f * Mathf.Sin(_clock * Juice.ChargeFullPulseHz))
                    : charge;
                _promptRumble = full ? Juice.ChargeFullRumblePx : charge * Juice.ChargeRumblePx;
                PlaceCue(charge, true);
                return;
            }

            CueLoopTargets(_clock * Juice.KeyLoopHz * Juice.ChargeInviteSlow, out var pressTarget, out var arrowTarget);
            SpringCue(pressTarget, arrowTarget, dt);
            _keyGlow = 0.12f + 0.08f * Mathf.Sin(_clock * 3.2f);
            _promptRumble = 0f;
            PlaceCue(0f, true);
        }

        private static void CueLoopTargets(float phase, out float pressTarget, out float arrowTarget)
        {
            var cycle = Mathf.PosMod(phase, 1f);
            if (cycle < Juice.KeyLoopApproach)
            {
                pressTarget = 0f;
                arrowTarget = 1f;
            }
            else if (cycle < Juice.KeyLoopRelease)
            {
                pressTarget = 1f;
                arrowTarget = 1f;
            }
            else
            {
                pressTarget = 0f;
                arrowTarget = 0f;
            }
        }

        private void PlaceCue(float progress, bool showRing)
        {
            var press = _cuePress;
            var clampedPress = Mathf.Clamp(press, 0f, 1f);
            var keyH = 95f * KeyScale;
            var travel = 14f * KeyScale;
            var keyTop = -keyH * 0.5f + travel * clampedPress;
            if (_arrow != null)
            {
                const float tip = 16f;
                var above = keyTop - tip - 18f;
                var onKey = keyTop - tip + 2f;
                var along = Mathf.Clamp(_cueArrow, -0.08f, 1.12f);
                _arrow.Position = new Vector2(0f, Mathf.Lerp(above, onKey, along));
                var hit = Mathf.Clamp((along - 0.72f) / 0.28f, 0f, 1.35f);
                _arrow.Scale = new Vector2(1f + 0.26f * hit, 1f - 0.22f * hit);
                _arrow.Modulate = new Color(1f, 1f - 0.08f * _keyFlash, 1f - 0.25f * _keyFlash, 1f);
            }

            var sx = 1f + Juice.KeySquashX * press;
            var sy = 1f - Juice.KeySquashY * press;
            if (_cuePressVel < 0f)
            {
                var release = Mathf.Clamp(-_cuePressVel * Juice.KeyReleaseStretch, 0f, Juice.KeyReleaseMax);
                sy += release;
                sx -= release * 0.5f;
            }

            sx = Mathf.Clamp(sx, 0.84f, 1.22f);
            sy = Mathf.Clamp(sy, 0.74f, 1.28f);
            if (_key != null)
            {
                _key.Scale = new Vector2(sx, sy) * KeyScale;
                _key.Position = new Vector2(0f, Juice.KeyDipPx * clampedPress);
            }

            _keyMaterial?.SetShaderParameter("press", clampedPress);
            _keyMaterial?.SetShaderParameter("flash", Mathf.Clamp(_keyFlash, 0f, 1f));
            _keyMaterial?.SetShaderParameter("glow", Mathf.Clamp(_keyGlow, 0f, 1.6f));
            if (_prompt != null)
                _prompt.Scale = Vector2.One * (1f + Juice.PromptPop * _keyFlash);

            if (_ring == null)
                return;

            _ring.Visible = showRing;
            var pulse = progress >= 0.999f
                ? 1f + Juice.RingFullPulse * Mathf.Sin(_clock * Juice.ChargeFullPulseHz)
                : 1f;
            _ring.Scale = Vector2.One * pulse;
            _ringMaterial?.SetShaderParameter("progress", Mathf.Clamp(progress, 0f, 1f));
            _ringMaterial?.SetShaderParameter("glow", Mathf.Clamp(_keyGlow, 0f, 1.6f));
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
                if (_prompt != null && !_promptRetired && _prompt.Visible)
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
            if (_prompt == null || _promptRetired || !_prompt.Visible)
            {
                RetirePrompt();
                return;
            }

            var start = _prompt.Modulate.A;
            if (start <= 0.001f)
            {
                RetirePrompt();
                return;
            }

            await Run(0.35f * start, (t, _) =>
            {
                if (_prompt != null && !_promptRetired)
                    _prompt.Modulate = Colors.White with { A = start * (1f - t) };
            });
            RetirePrompt();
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
            _keyMaterial.SetShaderParameter("flash", 0f);
            _keyMaterial.SetShaderParameter("glow", 0f);
            _key = new Sprite2D
            {
                Texture = keyTex,
                Centered = true,
                Scale = Vector2.One * KeyScale,
                Material = _keyMaterial,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            _prompt.AddChild(_key);

            _arrow = new Node2D { Name = "ZArrow", Position = new Vector2(0f, -40f) };
            _arrow.AddChild(new Polygon2D
            {
                Color = Colors.White,
                Polygon =
                [
                    new Vector2(-3.2f, -20f),
                    new Vector2(3.2f, -20f),
                    new Vector2(3.2f, 1f),
                    new Vector2(-3.2f, 1f),
                ],
            });
            _arrow.AddChild(new Polygon2D
            {
                Color = Colors.White,
                Polygon =
                [
                    new Vector2(0f, 16f),
                    new Vector2(-11f, 1f),
                    new Vector2(11f, 1f),
                ],
            });
            _prompt.AddChild(_arrow);

            _ringMaterial = new ShaderMaterial { Shader = RingShader };
            _ringMaterial.SetShaderParameter("progress", 0f);
            _ringMaterial.SetShaderParameter("glow", 0f);
            _ringMaterial.SetShaderParameter("ring_color", Juice.RingColor);
            _ringMaterial.SetShaderParameter("track_color", Juice.RingTrackColor);
            var ringSize = 95f * KeyScale + Juice.RingPadding;
            _ring = new ColorRect
            {
                Size = new Vector2(ringSize, ringSize),
                Position = new Vector2(-ringSize, -ringSize) * 0.5f,
                PivotOffset = new Vector2(ringSize, ringSize) * 0.5f,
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
            var rumble = _promptRumble > 0.05f
                ? new Vector2(Mathf.Sin(_clock * 92f), Mathf.Cos(_clock * 77f)) * _promptRumble
                : Vector2.Zero;
            _prompt.GlobalPosition = _host.ToGlobal(new Vector2(right, mid)) + rumble;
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

            var center = _host.ToGlobal(_soulLocal + _soulKick);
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

            internal float LeftLag;

            internal float RightLag;

            internal float LeftGapMul = 1f;

            internal float RightGapMul = 1f;

            internal float LeftSpin = 0.4f;

            internal float RightSpin = 0.4f;

            internal float LeftFallMul = 1f;

            internal float RightFallMul = 1f;

            internal Line2D? LeftSeam;

            internal Line2D? RightSeam;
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
                uniform float flash = 0.0;
                uniform float glow = 0.0;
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
                    float pressed = clamp(press, 0.0, 1.0);
                    if (y < cap_bottom)
                        tex.rgb *= mix(1.0, 0.72, pressed);
                    vec2 px = TEXTURE_PIXEL_SIZE * 1.8;
                    vec2 lo = vec2(0.0);
                    vec2 hi = vec2(1.0);
                    float a1 = texture(TEXTURE, clamp(uv + vec2(px.x, 0.0), lo, hi)).a;
                    float a2 = texture(TEXTURE, clamp(uv - vec2(px.x, 0.0), lo, hi)).a;
                    float a3 = texture(TEXTURE, clamp(uv + vec2(0.0, px.y), lo, hi)).a;
                    float a4 = texture(TEXTURE, clamp(uv - vec2(0.0, px.y), lo, hi)).a;
                    float edge = clamp(tex.a - min(min(a1, a2), min(a3, a4)), 0.0, 1.0);
                    float g = clamp(glow, 0.0, 1.6);
                    vec3 rim = vec3(1.0, 0.9, 0.32);
                    tex.rgb += rim * edge * (0.45 + g * 0.85);
                    tex.rgb += rim * tex.a * g * 0.16;
                    tex.rgb = mix(tex.rgb, vec3(1.0), clamp(flash, 0.0, 1.0) * tex.a);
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
                uniform float glow = 0.0;
                uniform vec4 ring_color : source_color = vec4(1.0, 0.86, 0.22, 1.0);
                uniform vec4 track_color : source_color = vec4(1.0, 0.9, 0.5, 0.38);
                void fragment() {
                    vec2 p = UV - vec2(0.5);
                    float r = length(p);
                    float band = smoothstep(0.30, 0.38, r) * (1.0 - smoothstep(0.48, 0.56, r));
                    float core = smoothstep(0.39, 0.435, r) * (1.0 - smoothstep(0.435, 0.48, r));
                    float ang = atan(p.x, -p.y);
                    if (ang < 0.0)
                        ang += TAU;
                    float t = clamp(progress, 0.0, 1.0);
                    float on = ang <= t * TAU + 0.001 ? 1.0 : 0.0;
                    float head = 0.0;
                    if (t > 0.02 && t < 0.992) {
                        float d = abs(ang - t * TAU);
                        head = smoothstep(0.16, 0.0, d) * on;
                    }
                    float g = clamp(glow, 0.0, 1.6);
                    vec3 col = mix(track_color.rgb, ring_color.rgb, on);
                    col += vec3(1.0, 0.96, 0.75) * (head * 0.85 + core * on * 0.45);
                    col *= 1.0 + g * (0.25 + on * 0.7);
                    float alpha = band * mix(track_color.a, 1.0, on);
                    alpha += core * on * (0.35 + g * 0.25);
                    COLOR = vec4(col, alpha) * COLOR;
                }
                """,
        };
    }
}
