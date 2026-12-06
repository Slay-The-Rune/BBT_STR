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
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Events;

/// <summary>
/// 建筑师劈下闪电的瞬间时间停止：正常大小的灵魂被战斗框相切框住，框外浅黑、心形挖空高亮，
/// 再闪耀变紫。丝线从屏幕上方左右飞入，把闪电撕成两半。建筑师说「有趣」后仍走原版通关击杀。
/// </summary>
internal static class ArchitectPurpleCg
{
    private const string LightningEvokeSfx = "event:/sfx/characters/defect/defect_lightning_evoke";

    private const float SoulScale = 1f;

    private const float CutoutDim = 0.62f;

    /// <summary>光圈只保留公式扩张的一小部分，本体维持正常灵魂大小。</summary>
    private const float ShineRingSpread = 0.38f;

    private const int ThreadPoints = 9;

    internal static bool ShouldPlay(TheArchitect evt) =>
        evt.Owner?.RunState is RunState state
        && SoulEquipmentRunState.TryGetFirstCollected(state, out var kind)
        && kind == SoulEquipmentKind.Purple;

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
            MainFile.Logger.Error($"Architect purple CG failed: {ex}");
        }

        if (owner.RunState.Players.Count > 1)
            NCombatRoom.Instance?.SetWaitingForOtherPlayersOverlayVisible(true);

        RunManager.Instance.ActChangeSynchronizer.SetLocalPlayerReady();
    }

    private sealed class Performance
    {
        /// <summary>
        /// 紫魂 CG 的节奏旋钮。单位是秒，除了写明像素或倍率的几项。
        /// 冻结之后 Engine.TimeScale 为 0，这些等待都吃未缩放 delta。
        /// 画面（贴图、颜色、框、丝线形状）不在这里改。
        /// </summary>
        private static class Juice
        {
            internal const float DescentTravelPx = 520f;

            internal const float ImpactFlickerSec = 0.16f;

            internal const float FrameSec = 0.78f;

            internal const float TightenSec = 0.36f;

            internal const float FrameTightenOverlap = 0.16f;

            internal const float HighlightMidScale = 1.55f;

            internal const float ShineRate = 48f;

            internal const float ShineLimit = 42f;

            internal const float ShineTurnAt = 16f;

            internal const float ShineSettleSpan = 10f;

            internal const float ThreadWindowSec = 0.32f;

            internal const float ThreadThrowSec = 0.14f;

            internal const float StrainSec = 0.62f;

            internal const float StrainPeakSec = 0.08f;

            internal const float RipSec = 0.62f;

            internal const float HangMinSec = 0.48f;

            internal const float HangMaxSec = 2.3f;

            internal const float DepartSec = 0.5f;

            internal const float BeforeLineSec = 0.1f;

            internal const float LineHoldSec = 1.7f;

            internal const float StageFadeSec = 0.55f;

            internal const float ShardSpeedX = 720f;

            internal const float ShardSpeedXRight = 780f;

            internal const float ShardSpeedYLeft = 180f;

            internal const float ShardSpeedYRight = 150f;

            internal const float ShardGravity = 2700f;

            internal const float ShardDrag = 0.12f;

            internal const float ShardSpinLeft = -0.55f;

            internal const float ShardSpinRight = 0.6f;
        }

        private static readonly BoltStep[] Descent =
        [
            new("res://images/vfx/vfx_lightning/vfx_lightning_00_crop.png", new Vector2(-21f, -733f), 0.06f),
            new("res://images/vfx/vfx_lightning/vfx_lightning_01b_crop.png", new Vector2(-7f, -429f), 0.07f),
            new("res://images/vfx/vfx_lightning/vfx_lightning_03_crop.png", new Vector2(-21f, -311f), 0.08f),
            new("res://images/vfx/vfx_lightning/vfx_lightning_04_crop.png", new Vector2(-4f, -243f), 0.1f),
        ];

        private const string SparkPath = "res://images/vfx/vfx_lightning/vfx_lightning_02_crop.png";

        private static Shader? _splitShader;

        private readonly Creature _player;

        private NCombatRoom? _room;

        private Control? _layer;

        private Node2D? _host;

        private ColorRect? _cutout;

        private ShaderMaterial? _cutoutMaterial;

        private float _cutoutDim;

        private Control? _box;

        private Node2D? _magic;

        private Node2D? _threadHost;

        private bool _frozeTree;

        private double _savedTimeScale = 1;

        private ColorRect? _flash;

        private ColorRect? _spot;

        private Sprite2D? _bolt;

        private Sprite2D? _leftHalf;

        private Sprite2D? _rightHalf;

        private Sprite2D? _spark;

        private Line2D? _seam;

        private Sprite2D? _soulBody;

        private Sprite2D? _soulRingFast;

        private Sprite2D? _soulRingSlow;

        private Sprite2D? _soulOutline;

        private Texture2D? _redHeart;

        private Texture2D? _purpleHeart;

        private Texture2D?[] _descentFrames = [];

        private Texture2D? _sparkTexture;

        private Vector2[] _leftGrabs = [];

        private Vector2[] _rightGrabs = [];

        private bool _splitReady;

        private readonly Vector2[] _seamPoints = new Vector2[2];

        private Vector2 _boltRest;

        private Vector2 _soulLocal;

        private readonly Silk?[] _threads = new Silk?[6];

        private float _clock;

        private float _effortPull;

        private float _effortJitter;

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

                await ShineOnceAsync();
                if (!Alive())
                    return;

                SpawnThreads();
                await ExtendThreadsAsync();
                if (!Alive())
                    return;

                await StrainAsync();
                SplitBolt();
                await RipAsync();
                if (!Alive())
                    return;

                await HangAsync();
                ReleaseTime();
                await HoldAsync(Juice.BeforeLineSec);
                SayInteresting(architect);
                var lineLead = Mathf.Max(0f, Juice.LineHoldSec - Juice.StageFadeSec);
                await HoldAsync(lineLead);
                await FadeStageAsync();
            }
            finally
            {
                ReleaseTime();
                DanmakuTutorialSounds.StopSpearRise();
                RetainThreadsUntilDeath(_threadHost, _player);
                _threadHost = null;
                FreeNode(_host);
                FreeNode(_magic);
                FreeNode(_cutout);
                FreeNode(_flash);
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
            _purpleHeart = DanmakuPurpleSoulAssets.Heart;
            var held = LoadTexture(Descent[^1].Path);
            if (_redHeart == null || _purpleHeart == null || held == null)
                return false;

            _descentFrames = new Texture2D[Descent.Length];
            for (var i = 0; i < Descent.Length; i++)
            {
                var frame = i == Descent.Length - 1 ? held : LoadTexture(Descent[i].Path);
                if (frame == null)
                    return false;

                _descentFrames[i] = frame;
            }

            _sparkTexture = LoadTexture(SparkPath);
            _leftGrabs = PickGrabs(held, left: true);
            _rightGrabs = PickGrabs(held, left: false);
            _ = SplitMaterial(true);
            _ = SplitMaterial(false);

            _cutoutMaterial = new ShaderMaterial { Shader = CutoutShader };
            _cutoutMaterial.SetShaderParameter("soul_tex", _redHeart);
            _cutoutMaterial.SetShaderParameter("dim", 0f);
            _cutout = new ColorRect
            {
                Name = "ArchitectSoulCutout",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = Colors.White,
                Material = _cutoutMaterial,
                ZIndex = 8,
            };
            _flash = CreateVeil(Colors.White, 12);
            _layer.AddChildSafely(_cutout);
            _layer.AddChildSafely(_flash);
            FitVeil(_cutout);
            FitVeil(_flash);

            _host = new Node2D
            {
                Name = "ArchitectPurpleBolt",
                ZIndex = 4,
            };
            _magic = new Node2D
            {
                Name = "ArchitectPurpleMagic",
                ZIndex = 18,
            };
            _layer.AddChildSafely(_host);
            _layer.AddChildSafely(_magic);
            _host.GlobalPosition = playerNode.GlobalPosition;
            _magic.GlobalPosition = playerNode.GlobalPosition;

            _boltRest = Descent[^1].Offset;
            _bolt = new Sprite2D
            {
                Centered = true,
                ZIndex = 2,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            var glow = new Sprite2D
            {
                Centered = true,
                Scale = new Vector2(1.05f, 1.05f),
                Modulate = new Color(0.45f, 0.75f, 1f, 0.38f),
                ZIndex = -1,
                ShowBehindParent = true,
            };
            _bolt.AddChild(glow);
            _host.AddChild(_bolt);

            _soulLocal = _magic.ToLocal(playerNode.VfxSpawnPosition);
            _soulLocal = new Vector2(Mathf.Round(_soulLocal.X), Mathf.Round(_soulLocal.Y));
            _soulOutline = CreateHeart(LoadTexture(DanmakuHeartOutlineBurst.TexturePath), 11);
            _soulRingSlow = CreateHeart(_redHeart, 12);
            _soulRingFast = CreateHeart(_redHeart, 13);
            _soulBody = CreateHeart(_redHeart, 14);
            _box = CreateBattleBox();
            _spot = CreateHighlightCircle();
            _magic.AddChild(_box);
            _magic.AddChild(_spot);
            _magic.AddChild(_soulOutline);
            _magic.AddChild(_soulRingSlow);
            _magic.AddChild(_soulRingFast);
            _magic.AddChild(_soulBody);
            HideSoul();
            PrepareSplit();
            return true;
        }

        private async Task DescendAsync()
        {
            if (_bolt == null || _descentFrames.Length == 0)
                return;

            var stopTip = BoltTipStopY();
            var startTip = stopTip - Juice.DescentTravelPx;
            var total = 0f;
            for (var i = 0; i < Descent.Length; i++)
                total += Descent[i].HoldSeconds;

            if (total < 0.001f)
                total = 0.31f;

            var elapsed = 0f;
            while (elapsed < total)
            {
                if (!Alive())
                    return;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                elapsed += dt;
                _clock += dt;
                var t = Mathf.Clamp(elapsed / total, 0f, 1f);
                var tip = Mathf.Lerp(startTip, stopTip, EaseOutCubic(t));
                var texture = _descentFrames[DescentFrame(elapsed)];
                if (texture != null)
                    PlaceBolt(texture, tip, showGlow: false);
            }

            var heldTexture = _descentFrames[^1];
            if (heldTexture != null)
                PlaceBolt(heldTexture, stopTip, showGlow: true);

            _boltRest = _bolt.Position;
            _bolt.Modulate = Colors.White;
            SfxCmd.Play(LightningEvokeSfx);
            NGame.Instance?.ScreenShake(ShakeStrength.VeryWeak, ShakeDuration.Short);

            var flicker = 0f;
            var flickerSec = Juice.ImpactFlickerSec;
            while (flicker < flickerSec)
            {
                if (!Alive())
                    return;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                flicker += dt;
                _clock += dt;
                var envelope = Mathf.Sin(Mathf.Pi * Mathf.Clamp(flicker / flickerSec, 0f, 1f));
                var pulse = 1f - 0.14f * envelope * Mathf.Abs(Mathf.Sin(flicker * 36f));
                _bolt.Modulate = new Color(pulse, pulse, 1f, 1f);
            }

            _bolt.Modulate = Colors.White;
        }

        private int DescentFrame(float elapsed)
        {
            var cursor = 0f;
            for (var i = 0; i < Descent.Length; i++)
            {
                cursor += Descent[i].HoldSeconds;
                if (elapsed < cursor)
                    return i;
            }

            return Descent.Length - 1;
        }

        /// <summary>闪电尖端停在灵魂上方，不穿进角色。</summary>
        private float BoltTipStopY()
        {
            var heartHalf = ((_redHeart?.GetSize().Y ?? 40f) * SoulScale - 8f) * 0.5f;
            return _soulLocal.Y - heartHalf - 12f;
        }

        private void PlaceBolt(Texture2D texture, float tipY, bool showGlow)
        {
            if (_bolt == null)
                return;

            _bolt.Texture = texture;
            _bolt.Position = new Vector2(0f, tipY - texture.GetHeight() * 0.5f);
            if (_bolt.GetChildCount() > 0 && _bolt.GetChild(0) is Sprite2D glow)
            {
                glow.Texture = texture;
                glow.Visible = showGlow;
            }
        }

        private async Task FrameSoulAsync()
        {
            if (_soulBody == null || _box == null)
                return;

            _soulBody.Texture = _redHeart;
            _soulBody.Visible = true;
            _soulBody.Position = _soulLocal;
            _soulBody.Scale = Vector2.One * SoulScale;
            _soulBody.Modulate = Colors.White with { A = 0f };
            PlaceHighlight(HighlightStartScale, 0f);
            DanmakuTutorialSounds.PlayNoise();

            _box.Visible = true;
            var tangent = TangentOuterSize();
            LayoutBattleBox(tangent * 2.35f);
            SyncCutout(0f);
            PrepareSplit();

            var frameSec = Juice.FrameSec;
            var tightenSec = Juice.TightenSec;
            var overlap = Mathf.Min(Juice.FrameTightenOverlap, frameSec);
            var total = frameSec + tightenSec - overlap;
            await Run(total, (t, _) =>
            {
                var time = t * total;
                var frameT = Mathf.Clamp(time / frameSec, 0f, 1f);
                var e = EaseOutCubic(frameT);
                if (_soulBody != null)
                    _soulBody.Modulate = Colors.White with { A = e };

                var mid = Mathf.Lerp(HighlightStartScale, Juice.HighlightMidScale, e);
                var tightenT = Mathf.Clamp((time - (frameSec - overlap)) / tightenSec, 0f, 1f);
                var highlight = Mathf.Lerp(mid, HighlightEndScale, EaseOutCubic(tightenT));
                PlaceHighlight(highlight, e);
                LayoutBattleBox(Mathf.Lerp(tangent * 2.35f, tangent, e));
                SyncCutout(Mathf.Lerp(0f, CutoutDim, e));
            });
        }

        private async Task ShineOnceAsync()
        {
            if (_soulBody == null || _soulRingFast == null || _soulRingSlow == null)
                return;

            if (_spot != null)
                _spot.Visible = false;

            _soulBody.Texture = _redHeart;
            _soulRingFast.Texture = _redHeart;
            _soulRingSlow.Texture = _redHeart;
            _soulBody.Visible = true;
            _soulRingFast.Visible = true;
            _soulRingSlow.Visible = true;
            if (_soulOutline != null)
                _soulOutline.Visible = false;

            DanmakuCombatSounds.PlayGreatShine(0.8f);
            DanmakuCombatSounds.PlayGreatShine(1f);
            DanmakuTutorialSounds.PlayClosetImpact();
            var turned = false;
            var siner = 0f;
            var limit = Juice.ShineLimit;
            var turnAt = Juice.ShineTurnAt;
            while (siner < limit)
            {
                if (!Alive())
                    return;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                _clock += dt;
                siner += Juice.ShineRate * dt;
                if (!turned && siner >= turnAt)
                {
                    turned = true;
                    _soulBody.Texture = _purpleHeart;
                    _soulRingFast.Texture = _purpleHeart;
                    _soulRingSlow.Texture = _purpleHeart;
                }

                ApplyShine(siner, fadeBody: false);
                var settle = Mathf.Clamp((siner - (limit - Juice.ShineSettleSpan)) / Juice.ShineSettleSpan, 0f, 1f);
                _soulBody.Scale = Vector2.One * Mathf.Lerp(SoulScale * 1.06f, SoulScale, EaseOutCubic(settle));
            }

            if (_soulRingFast != null)
                _soulRingFast.Visible = false;
            if (_soulRingSlow != null)
                _soulRingSlow.Visible = false;
            if (_soulBody != null)
            {
                _soulBody.Texture = _purpleHeart;
                _soulBody.Scale = Vector2.One * SoulScale;
                _soulBody.Modulate = Colors.White;
            }
        }

        private void ApplyShine(float siner, bool fadeBody)
        {
            if (_soulBody == null || _soulRingFast == null || _soulRingSlow == null)
                return;

            _soulBody.Position = _soulLocal;
            _soulBody.Scale = Vector2.One * (fadeBody ? SoulScale : SoulScale * 1.06f);
            _soulBody.Modulate = fadeBody
                ? Colors.White with { A = Mathf.Clamp(siner / 8f, 0f, 1f) }
                : Colors.White;

            var fast = RingScale(siner / 4f);
            _soulRingFast.Position = _soulLocal;
            _soulRingFast.Scale = Vector2.One * fast;
            _soulRingFast.Modulate = Colors.White with { A = Mathf.Max(0f, 1.6f - siner / 16f) };
            _soulRingFast.Visible = _soulRingFast.Modulate.A > 0.02f;

            var slow = RingScale(siner / 8f);
            _soulRingSlow.Position = _soulLocal;
            _soulRingSlow.Scale = Vector2.One * slow;
            _soulRingSlow.Modulate = Colors.White with { A = Mathf.Max(0f, 1.6f - siner / 24f) };
            _soulRingSlow.Visible = _soulRingSlow.Modulate.A > 0.02f;
        }

        private void SpawnThreads()
        {
            if (_host == null || _bolt == null || _layer == null || Stage is not { } stage)
                return;

            var bounds = _layer.GetGlobalRect();
            var topY = bounds.Position.Y;
            var boltX = _bolt.GlobalPosition.X;
            var texture = _bolt.Texture;
            var leftGrabs = _leftGrabs.Length >= 3 ? _leftGrabs : PickGrabs(texture, left: true);
            var rightGrabs = _rightGrabs.Length >= 3 ? _rightGrabs : PickGrabs(texture, left: false);
            var specs = new (Vector2 Grab, bool Left, float OriginX, float Lift, float Delay, float Width, float Phase)[]
            {
                (leftGrabs[0], true, boltX - 250f, 24f, 0f, 3.2f, 0.4f),
                (leftGrabs[1], true, boltX - 175f, 78f, 0.018f, 3.55f, 1.7f),
                (leftGrabs[2], true, boltX - 110f, 42f, 0.032f, 3.15f, 2.8f),
                (rightGrabs[0], false, boltX + 48f, 30f, 0.008f, 3.3f, 0.9f),
                (rightGrabs[1], false, boltX + 112f, 86f, 0.024f, 3.6f, 2.2f),
                (rightGrabs[2], false, boltX + 176f, 48f, 0.04f, 3.25f, 3.1f),
            };

            var coreGradient = MakeGradient(new Color(0.78f, 0.55f, 1f, 0.15f), new Color(0.98f, 0.95f, 1f, 1f));
            var glowGradient = MakeGradient(new Color(0.55f, 0.2f, 0.95f, 0f), new Color(0.72f, 0.28f, 1f, 0.55f));

            for (var i = 0; i < specs.Length; i++)
            {
                var spec = specs[i];
                var originGlobal = new Vector2(spec.OriginX, topY - spec.Lift);
                var silk = new Silk
                {
                    Left = spec.Left,
                    Delay = spec.Delay,
                    CoreWidth = spec.Width,
                    Phase = spec.Phase,
                    GrabLocal = spec.Grab,
                    Anchor = _bolt,
                    OriginLocal = stage.ToLocal(originGlobal),
                    Points = new Vector2[ThreadPoints],
                    Draw = new Vector2[2],
                    Glow = CreateLine(glowGradient, 4),
                    Core = CreateLine(coreGradient, 5),
                };
                EnsureThreadHost();
                _threadHost!.AddChild(silk.Glow);
                _threadHost.AddChild(silk.Core);
                _threads[i] = silk;
            }

            DanmakuCombatSounds.PlayWideSlashLow(1.4f);
        }

        private void EnsureThreadHost()
        {
            if (_threadHost != null && GodotObject.IsInstanceValid(_threadHost) || _layer == null || Stage == null)
                return;

            _threadHost = new Node2D
            {
                Name = "ArchitectPurpleThreads",
                ZIndex = 16,
            };
            _layer.AddChildSafely(_threadHost);
            _threadHost.GlobalPosition = Stage.GlobalPosition;
        }

        private static void RetainThreadsUntilDeath(Node2D? host, Creature player)
        {
            if (host == null || !GodotObject.IsInstanceValid(host))
                return;

            if (player.IsDead)
            {
                host.QueueFree();
                return;
            }

            void OnDied(Creature _)
            {
                player.Died -= OnDied;
                if (GodotObject.IsInstanceValid(host))
                    host.QueueFree();
            }

            player.Died += OnDied;
        }

        private static Vector2[] PickGrabs(Texture2D? texture, bool left)
        {
            var fallback = left
                ? new[] { new Vector2(-36f, -110f), new Vector2(-44f, 0f), new Vector2(-36f, 110f) }
                : new[] { new Vector2(36f, -110f), new Vector2(44f, 0f), new Vector2(36f, 110f) };
            var image = texture?.GetImage();
            if (image == null)
                return fallback;

            var width = image.GetWidth();
            var height = image.GetHeight();
            var mid = width / 2;
            var picks = new Vector2[3];
            for (var band = 0; band < 3; band++)
            {
                var y0 = height * band / 3;
                var y1 = height * (band + 1) / 3;
                var bestScore = float.MaxValue;
                var found = false;
                var best = fallback[band];
                var inner = left ? mid - 8 : mid + 8;
                var xStart = left ? 2 : mid + 2;
                var xEnd = left ? mid - 2 : width - 2;
                for (var y = y0; y < y1; y += 2)
                {
                    for (var x = xStart; x < xEnd; x += 2)
                    {
                        if (image.GetPixel(x, y).A < 0.4f)
                            continue;

                        var score = Mathf.Abs(x - inner) + Mathf.Abs(y - (y0 + y1) * 0.5f) * 0.2f;
                        if (score >= bestScore)
                            continue;

                        bestScore = score;
                        best = new Vector2(x - width * 0.5f, y - height * 0.5f);
                        found = true;
                    }
                }

                picks[band] = found ? best : fallback[band];
            }

            Array.Sort(picks, (a, b) => a.Y.CompareTo(b.Y));
            return picks;
        }

        private async Task ExtendThreadsAsync()
        {
            DanmakuTutorialSounds.PlaySwing();
            var window = Juice.ThreadWindowSec;
            await Run(window, (t, _) =>
            {
                var elapsed = t * window;
                for (var i = 0; i < _threads.Length; i++)
                {
                    var silk = _threads[i];
                    if (silk == null)
                        continue;

                    var local = Mathf.Clamp((elapsed - silk.Delay) / Juice.ThreadThrowSec, 0f, 1f);
                    var eased = EaseOutCubic(local);
                    var width = local >= 1f ? 1.65f : Mathf.Lerp(0.2f, 1.2f, eased);
                    WriteThread(silk, eased, 0f, 0f, 0f, width, _clock);
                }
            });
        }

        private async Task StrainAsync()
        {
            DanmakuTutorialSounds.PlayImpact();
            DanmakuTutorialSounds.PlaySpearRise(0.9f);
            await Run(Juice.StrainSec, (t, _) => HoldStrain(EaseOutCubic(t)));
            await Run(Juice.StrainPeakSec, (_, _) => HoldStrain(1f));
            DanmakuTutorialSounds.StopSpearRise();
        }

        private void HoldStrain(float pull)
        {
            if (_bolt == null)
                return;

            _effortPull = Mathf.Lerp(3f, 30f, pull);
            _effortJitter = Mathf.Lerp(1.4f, 15f, pull);
            var rate = Mathf.Lerp(42f, 118f, pull);
            var shake = Mathf.Sin(_clock * rate) * _effortJitter;
            _bolt.Position = _boltRest + new Vector2(shake, Mathf.Sin(_clock * 96f) * _effortJitter * 0.32f);
            _bolt.Scale = new Vector2(Mathf.Lerp(1f, 1.16f, pull), Mathf.Lerp(1f, 0.9f, pull));
            WriteAllThreads(1f, 0f, 0f, 0f, Mathf.Lerp(1.2f, 1.68f, pull), 0f);
        }

        private void PrepareSplit()
        {
            if (_splitReady || _host == null)
                return;

            var texture = _bolt?.Texture ?? (_descentFrames.Length > 0 ? _descentFrames[^1] : null);
            if (texture == null)
                return;
            _leftHalf = CreateHalf(texture, left: true);
            _rightHalf = CreateHalf(texture, left: false);
            _leftHalf.Modulate = Colors.White with { A = 0f };
            _rightHalf.Modulate = Colors.White with { A = 0f };
            _leftHalf.Visible = true;
            _rightHalf.Visible = true;
            _host.AddChild(_leftHalf);
            _host.AddChild(_rightHalf);

            if (_sparkTexture != null)
            {
                _spark = new Sprite2D
                {
                    Texture = _sparkTexture,
                    Centered = true,
                    Position = _boltRest + new Vector2(6f, 36f),
                    Scale = new Vector2(0.72f, 0.72f),
                    ZIndex = 7,
                    Visible = false,
                    Modulate = Colors.White with { A = 0f },
                };
                _host.AddChild(_spark);
            }

            _seam = new Line2D
            {
                DefaultColor = new Color(0.96f, 0.93f, 1f),
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Antialiased = true,
                Width = 16f,
                ZIndex = 9,
                Visible = false,
                Position = _boltRest,
            };
            _host.AddChild(_seam);
            _splitReady = true;
        }

        private void SplitBolt()
        {
            if (_host == null || _bolt == null)
                return;

            if (!_splitReady)
                PrepareSplit();

            _bolt.Visible = false;
            if (_leftHalf != null)
            {
                _leftHalf.Visible = true;
                _leftHalf.Modulate = Colors.White;
                _leftHalf.Rotation = 0f;
                _leftHalf.Position = _boltRest + new Vector2(-16f, 0f);
            }

            if (_rightHalf != null)
            {
                _rightHalf.Visible = true;
                _rightHalf.Modulate = Colors.White;
                _rightHalf.Rotation = 0f;
                _rightHalf.Position = _boltRest + new Vector2(16f, 0f);
            }

            for (var i = 0; i < _threads.Length; i++)
            {
                var silk = _threads[i];
                if (silk == null)
                    continue;

                silk.Anchor = silk.Left ? _leftHalf : _rightHalf;
            }

            if (_spark != null)
            {
                _spark.Visible = true;
                _spark.Position = _boltRest + new Vector2(6f, 36f);
                _spark.Modulate = Colors.White;
            }

            if (_seam != null)
            {
                _seam.Visible = true;
                _seam.Position = _boltRest;
            }

            DanmakuTutorialSounds.PlayBomb();
            DanmakuCombatSounds.PlaySmashBurst();
            if (_flash != null)
                _flash.Modulate = Colors.White with { A = 0.12f };
        }

        private async Task RipAsync()
        {
            await Run(Juice.RipSec, (t, _) =>
            {
                var travel = EaseOutCubic(t);
                _effortPull = Mathf.Lerp(18f, 0f, travel);
                _effortJitter = Mathf.Lerp(12f, 0f, travel);
                var shake = Mathf.Sin(_clock * 96f) * _effortJitter;
                var sep = Mathf.Lerp(16f, 168f, travel);
                var rot = 0.22f * travel;
                var drop = 14f * travel;
                PlaceHalf(_leftHalf, -sep + shake * 0.25f, drop, -rot, t);
                PlaceHalf(_rightHalf, sep - shake * 0.25f, drop * 0.9f, rot * 0.94f, t);
                WriteAllThreads(1f, 0f, 0f, 0f, Mathf.Lerp(1.4f, 1.05f, travel), 0f);
                WriteSeam(1f - t);
                if (_spark != null)
                {
                    var pop = 0.72f + 0.38f * Mathf.Sin(Mathf.Clamp(t * 2.2f, 0f, 1f) * Mathf.Pi);
                    _spark.Scale = Vector2.One * pop;
                    _spark.Modulate = Colors.White with { A = 1f - t };
                }

                if (_soulBody != null)
                {
                    var punch = 1f + 0.04f * Mathf.Sin(Mathf.Clamp(t, 0f, 1f) * Mathf.Pi);
                    _soulBody.Scale = Vector2.One * SoulScale * punch;
                }

                if (_flash != null)
                    _flash.Modulate = Colors.White with { A = 0.12f * (1f - t) };
            });
        }

        private async Task HangAsync()
        {
            _effortPull = 0f;
            _effortJitter = 0f;
            if (Stage == null)
            {
                ApplyDepart(1f);
                HideSoul();
                return;
            }

            var leftVel = new Vector2(-Juice.ShardSpeedX, Juice.ShardSpeedYLeft);
            var rightVel = new Vector2(Juice.ShardSpeedXRight, Juice.ShardSpeedYRight);
            var loose = new List<LooseThread>();
            foreach (var silk in _threads)
            {
                if (silk?.Anchor == null || silk.Glow == null || silk.Core == null)
                    continue;

                var grab = Stage.ToLocal(silk.Anchor.ToGlobal(silk.GrabLocal));
                loose.Add(LooseThread.Create(silk, grab));
            }

            BeginThreadSwing(loose);

            var elapsed = 0f;
            var fade = -1f;
            while (elapsed < Juice.HangMaxSec)
            {
                if (!Alive())
                    return;

                var dt = Mathf.Min(await DanmakuFrameWait.NextClampedDeltaAsync(), 0.05f);
                elapsed += dt;
                _clock += dt;
                StepShard(_leftHalf, ref leftVel, dt, Juice.ShardSpinLeft);
                StepShard(_rightHalf, ref rightVel, dt, Juice.ShardSpinRight);

                var off = ShardOffscreen(_leftHalf) && ShardOffscreen(_rightHalf);
                var timeToLeave = elapsed >= Juice.HangMaxSec - Juice.DepartSec;
                if (fade < 0f && (timeToLeave || (off && elapsed >= Juice.HangMinSec)))
                    fade = 0f;

                if (fade < 0f)
                    continue;

                fade += dt;
                ApplyDepart(Mathf.Clamp(fade / Juice.DepartSec, 0f, 1f));
                if (fade >= Juice.DepartSec && (off || elapsed >= Juice.HangMaxSec))
                    break;
            }

            ApplyDepart(1f);
            HideSoul();
        }

        private void BeginThreadSwing(List<LooseThread> loose)
        {
            if (Engine.GetMainLoop() is not SceneTree tree || _threadHost == null)
                return;

            var host = _threadHost;
            var player = _player;
            _threadHost = null;
            var lastMsec = Time.GetTicksMsec();
            var time = _clock;
            var frame = default(Callable);
            frame = Callable.From(() =>
            {
                if (!GodotObject.IsInstanceValid(host))
                {
                    Stop();
                    return;
                }

                var now = Time.GetTicksMsec();
                var dt = Mathf.Clamp((now - lastMsec) / 1000f, 0.001f, 0.05f);
                lastMsec = now;
                time += dt;
                foreach (var thread in loose)
                    thread.Step(dt, time);
            });

            void Stop()
            {
                player.Died -= OnDied;
                if (tree.IsConnected(SceneTree.SignalName.ProcessFrame, frame))
                    tree.Disconnect(SceneTree.SignalName.ProcessFrame, frame);
            }

            void OnDied(Creature _)
            {
                Stop();
                if (GodotObject.IsInstanceValid(host))
                    host.QueueFree();
            }

            tree.Connect(SceneTree.SignalName.ProcessFrame, frame);
            player.Died += OnDied;
        }

        private void StepShard(Sprite2D? shard, ref Vector2 velocity, float dt, float spin)
        {
            if (shard == null || !GodotObject.IsInstanceValid(shard))
                return;

            velocity.Y += Juice.ShardGravity * dt;
            velocity *= Mathf.Max(0f, 1f - Juice.ShardDrag * dt);
            shard.GlobalPosition += velocity * dt;
            shard.Rotation += spin * dt;
        }

        private bool ShardOffscreen(Sprite2D? shard)
        {
            if (shard == null || !GodotObject.IsInstanceValid(shard) || _layer == null)
                return true;

            var bounds = _layer.GetGlobalRect();
            var pos = shard.GlobalPosition;
            return pos.Y > bounds.End.Y + 160f
                || pos.X < bounds.Position.X - 220f
                || pos.X > bounds.End.X + 220f;
        }

        private void ApplyDepart(float t)
        {
            var e = SmoothStep(t);
            if (_soulBody != null)
            {
                _soulBody.Visible = true;
                _soulBody.Position = _soulLocal;
                _soulBody.Scale = Vector2.One * SoulScale;
                _soulBody.Modulate = Colors.White with { A = 1f - e };
            }

            if (_box != null)
                _box.Modulate = Colors.White with { A = 1f - e };

            if (_spot != null)
                _spot.Modulate = Colors.White with { A = 1f - e };

            if (_soulRingFast != null)
            {
                _soulRingFast.Visible = true;
                _soulRingFast.Texture = _purpleHeart;
                _soulRingFast.Position = _soulLocal;
                _soulRingFast.Scale = Vector2.One * Mathf.Lerp(SoulScale, SoulScale * 1.45f, e);
                _soulRingFast.Modulate = new Color(0.82f, 0.55f, 1f, 0.4f * (1f - e));
            }

            SyncCutout(Mathf.Lerp(CutoutDim, 0f, e));
        }

        private async Task FadeStageAsync()
        {
            var dimStart = _cutoutDim;
            var flashStart = _flash?.Modulate.A ?? 0f;
            await Run(Juice.StageFadeSec, (t, _) =>
            {
                var e = SmoothStep(t);
                if (_host != null)
                    _host.Modulate = Colors.White with { A = 1f - e };
                if (_magic != null)
                    _magic.Modulate = Colors.White with { A = 1f - e };
                SyncCutout(Mathf.Lerp(dimStart, 0f, e));
                if (_flash != null)
                    _flash.Modulate = Colors.White with { A = Mathf.Lerp(flashStart, 0f, e) };
            });
        }

        private void SayInteresting(Creature? architect)
        {
            if (architect == null || _layer == null)
                return;

            var line = MainFile.Localization.Get("UI.architect.purple", "Interesting.");
            var bubble = NSpeechBubbleVfx.Create(line, architect, 2.6, VfxColor.DarkGray);
            if (bubble == null)
                return;

            bubble.ZIndex = 40;
            _layer.AddChildSafely(bubble);
        }

        private void WriteAllThreads(float extend, float sagMix, float sway, float strain, float widthMul, float time)
        {
            for (var i = 0; i < _threads.Length; i++)
            {
                var silk = _threads[i];
                if (silk?.Anchor == null || !GodotObject.IsInstanceValid(silk.Anchor))
                    continue;

                WriteThread(silk, extend, sagMix, sway, strain, widthMul, time);
            }
        }

        private void WriteThread(Silk silk, float extend, float sagPx, float sway, float strain, float widthMul, float time)
        {
            if (_host == null || Stage is not { } stage || silk.Anchor == null || silk.Glow == null || silk.Core == null || silk.Points == null)
                return;

            var grabGlobal = silk.Anchor.ToGlobal(silk.GrabLocal);
            var tip = stage.ToLocal(grabGlobal);
            var effort = _effortPull + _effortJitter * Mathf.Sin(_clock * 84f + silk.Phase);
            tip.X += (silk.Left ? -1f : 1f) * effort;
            tip.X += silk.Left ? -strain : strain;
            var end = silk.OriginLocal.Lerp(tip, Mathf.Clamp(extend, 0f, 1f));
            if (sagPx <= 0.5f || silk.Points == null || silk.Points.Length < 2)
            {
                silk.Draw[0] = silk.OriginLocal;
                silk.Draw[1] = end;
                silk.Glow.Points = silk.Draw;
                silk.Core.Points = silk.Draw;
            }
            else
            {
                var count = silk.Points.Length;
                for (var i = 0; i < count; i++)
                {
                    var u = i / (float)(count - 1);
                    var p = silk.OriginLocal.Lerp(end, u);
                    var belly = 4f * u * (1f - u);
                    p.Y += belly * sagPx;
                    p.X += belly * sway;
                    silk.Points[i] = p;
                }

                silk.Glow.Points = silk.Points;
                silk.Core.Points = silk.Points;
            }

            _ = time;
            silk.Core.Width = silk.CoreWidth * widthMul;
            silk.Glow.Width = silk.CoreWidth * 3.6f * widthMul;
        }

        private void WriteSeam(float alpha)
        {
            if (_seam == null)
                return;

            var reach = Mathf.Lerp(40f, 210f, 1f - alpha);
            _seamPoints[0] = new Vector2(0f, -reach);
            _seamPoints[1] = new Vector2(0f, reach);
            _seam.Points = _seamPoints;
            _seam.Width = Mathf.Lerp(4f, 18f, alpha);
            _seam.Modulate = new Color(0.9f, 0.85f, 1f, alpha);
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

        private bool Alive() =>
            _host != null && GodotObject.IsInstanceValid(_host);

        private Sprite2D CreateHeart(Texture2D? texture, int z) =>
            new()
            {
                Texture = texture,
                Centered = true,
                Position = _soulLocal,
                ZIndex = z,
                Visible = false,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };

        private Sprite2D CreateHalf(Texture2D texture, bool left)
        {
            var sprite = new Sprite2D
            {
                Texture = texture,
                Centered = true,
                Position = _boltRest + new Vector2(left ? -16f : 16f, 0f),
                ZIndex = 2,
                Material = SplitMaterial(left),
            };
            var glow = new Sprite2D
            {
                Texture = texture,
                Centered = true,
                Scale = new Vector2(1.06f, 1.06f),
                Modulate = new Color(0.5f, 0.78f, 1f, 0.42f),
                ZIndex = -1,
                ShowBehindParent = true,
                Material = SplitMaterial(left),
            };
            sprite.AddChild(glow);
            return sprite;
        }

        private void PlaceHalf(Sprite2D? sprite, float x, float y, float rotation, float t)
        {
            if (sprite == null)
                return;

            sprite.Position = _boltRest + new Vector2(x, y);
            sprite.Rotation = rotation;
            var flare = 1f - Mathf.Clamp(t, 0f, 1f);
            sprite.Modulate = new Color(1f + flare * 0.85f, 1f + flare * 0.5f, 1f, 1f);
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

        private Node2D? Stage => _magic ?? _host;

        private static float RingScale(float formulaScale) =>
            SoulScale * (1f + (formulaScale - 1f) * ShineRingSpread);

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

        private void SyncCutout(float dim)
        {
            _cutoutDim = dim;
            if (_cutoutMaterial == null || _cutout == null || _redHeart == null || !GodotObject.IsInstanceValid(_cutout))
                return;

            var rect = _cutout.GetGlobalRect();
            if (rect.Size.X < 1f || rect.Size.Y < 1f)
                return;

            var center = Stage?.ToGlobal(_soulLocal) ?? _soulLocal;
            var size = _redHeart.GetSize() * SoulScale;
            _cutoutMaterial.SetShaderParameter("soul_tex", _redHeart);
            _cutoutMaterial.SetShaderParameter("soul_center_uv", (center - rect.Position) / rect.Size);
            _cutoutMaterial.SetShaderParameter("soul_size_uv", size / rect.Size);
            _cutoutMaterial.SetShaderParameter("dim", dim);
        }

        private Control CreateBattleBox()
        {
            var box = GD.Load<PackedScene>(DanmakuArena.ScenePath).Instantiate<Control>();
            box.Name = "ArchitectTangentBox";
            box.MouseFilter = Control.MouseFilterEnum.Ignore;
            box.ZIndex = 1;
            box.Visible = false;
            LayoutBattleBox(TangentOuterSize());
            return box;
        }

        private float TangentOuterSize()
        {
            var heart = (_redHeart?.GetSize().X ?? 40f) * SoulScale;
            return heart + DanmakuArena.FrameBorderWidth * 2f;
        }

        /// <summary>用战斗框场景本身缩小，内沿贴住灵魂，边框厚度不跟着缩放。</summary>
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
                frame.CustomMinimumSize = size;
                frame.Size = size;
                SizeBorder(frame, "Top", Vector2.Zero, new Vector2(outer, border));
                SizeBorder(frame, "Bottom", new Vector2(0f, outer - border), new Vector2(outer, border));
                SizeBorder(frame, "Left", Vector2.Zero, new Vector2(border, outer));
                SizeBorder(frame, "Right", new Vector2(outer - border, 0f), new Vector2(border, outer));
            }

            if (_box.GetNodeOrNull<ColorRect>("Interior") is { } interior)
            {
                interior.Position = new Vector2(border, border);
                interior.Size = new Vector2(outer - border * 2f, outer - border * 2f);
                interior.Color = DanmakuArena.FrameInteriorFill;
            }
        }

        private static void SizeBorder(Control frame, string name, Vector2 position, Vector2 size)
        {
            if (frame.GetNodeOrNull<Control>(name) is not { } edge)
                return;

            edge.Position = position;
            edge.Size = size;
        }

        private const float HighlightSize = 132f;

        private const float HighlightStartScale = 2.7f;

        private const float HighlightEndScale = 0.92f;

        private ColorRect CreateHighlightCircle()
        {
            var spot = new ColorRect
            {
                Name = "ArchitectHighlightCircle",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = Colors.White,
                Material = new ShaderMaterial { Shader = HighlightCircleShader },
                Size = new Vector2(HighlightSize, HighlightSize),
                PivotOffset = new Vector2(HighlightSize, HighlightSize) * 0.5f,
                ZIndex = 8,
                Visible = false,
            };
            PlaceHighlight(HighlightStartScale, 0f);
            return spot;
        }

        private void PlaceHighlight(float scale, float alpha)
        {
            if (_spot == null || !GodotObject.IsInstanceValid(_spot))
                return;

            _spot.Visible = alpha > 0.001f;
            _spot.Scale = new Vector2(scale, scale);
            _spot.Position = _soulLocal - _spot.Size * 0.5f;
            _spot.Modulate = Colors.White with { A = alpha };
        }

        private static Shader HighlightCircleShader { get; } = new()
        {
            Code =
                """
                shader_type canvas_item;
                void fragment() {
                    float d = length(UV - vec2(0.5));
                    float disk = 1.0 - smoothstep(0.34, 0.5, d);
                    float core = 1.0 - smoothstep(0.0, 0.2, d);
                    COLOR = vec4(1.0, 0.98, 0.92, disk * 0.72 + core * 0.28);
                }
                """,
        };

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

        private ColorRect CreateVeil(Color color, int z) =>
            new()
            {
                Name = z == 1 ? "ArchitectPurpleDim" : "ArchitectPurpleFlash",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = color,
                Modulate = Colors.White with { A = 0f },
                ZIndex = z,
            };

        private static void FitVeil(ColorRect? veil)
        {
            veil?.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        }

        private static async Task RunVeil(ColorRect? veil, float alpha, float seconds)
        {
            if (veil == null)
                return;

            var start = veil.Modulate.A;
            var elapsed = 0f;
            while (elapsed < seconds)
            {
                if (!GodotObject.IsInstanceValid(veil))
                    return;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                elapsed += dt;
                var t = Mathf.Clamp(elapsed / seconds, 0f, 1f);
                veil.Modulate = Colors.White with { A = Mathf.Lerp(start, alpha, EaseOutCubic(t)) };
            }
        }

        private Line2D CreateLine(Gradient gradient, int z) =>
            new()
            {
                Gradient = gradient,
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Antialiased = true,
                Width = 2f,
                ZIndex = z,
            };

        private static Gradient MakeGradient(Color from, Color to)
        {
            var gradient = new Gradient();
            gradient.SetColor(0, from);
            gradient.SetColor(1, to);
            return gradient;
        }

        private static ShaderMaterial SplitMaterial(bool left)
        {
            _splitShader ??= new Shader
            {
                Code =
                    """
                    shader_type canvas_item;
                    render_mode unshaded;
                    uniform float keep_left = 1.0;
                    void fragment() {
                        float tear = 0.5 + 0.075 * sin(UV.y * 34.0) + 0.04 * sin(UV.y * 15.0 + 2.1);
                        if (keep_left > 0.5 && UV.x > tear) {
                            discard;
                        }
                        if (keep_left <= 0.5 && UV.x < tear) {
                            discard;
                        }
                        COLOR = texture(TEXTURE, UV) * COLOR;
                        float edge = abs(UV.x - tear);
                        float hot = smoothstep(0.09, 0.0, edge);
                        COLOR.rgb += vec3(0.45, 0.32, 0.7) * hot * COLOR.a;
                    }
                    """,
            };

            var material = new ShaderMaterial { Shader = _splitShader };
            material.SetShaderParameter("keep_left", left ? 1f : 0f);
            return material;
        }

        private static Texture2D? LoadTexture(string? path)
        {
            if (string.IsNullOrEmpty(path) || !ResourceLoader.Exists(path))
                return null;

            return GD.Load<Texture2D>(path);
        }

        private void HideSoul()
        {
            if (_soulBody != null)
                _soulBody.Visible = false;
            if (_soulRingFast != null)
                _soulRingFast.Visible = false;
            if (_soulRingSlow != null)
                _soulRingSlow.Visible = false;
            if (_soulOutline != null)
                _soulOutline.Visible = false;
        }

        private static void FreeNode(Node? node)
        {
            if (node != null && GodotObject.IsInstanceValid(node))
                node.QueueFree();
        }

        private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);

        private static float SmoothStep(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp(t, 0f, 1f));

        private readonly record struct BoltStep(string Path, Vector2 Offset, float HoldSeconds);

        private sealed class LooseThread
        {
            private const int Count = 7;

            internal Silk Silk = null!;

            private Vector2[] _points = [];

            private Vector2[] _rest = [];

            private float[] _seg = [];

            private float _phase;

            private float _amp;

            internal static LooseThread Create(Silk silk, Vector2 grab)
            {
                var thread = new LooseThread
                {
                    Silk = silk,
                    _points = new Vector2[Count],
                    _rest = new Vector2[Count],
                    _seg = new float[Count - 1],
                    _phase = silk.Phase,
                    _amp = 0.045f + (Mathf.Abs(silk.Phase) % 1f) * 0.03f,
                };
                for (var i = 0; i < Count; i++)
                {
                    var u = i / (float)(Count - 1);
                    thread._rest[i] = silk.OriginLocal.Lerp(grab, u);
                    thread._points[i] = thread._rest[i];
                }

                for (var i = 0; i < Count - 1; i++)
                    thread._seg[i] = thread._rest[i].DistanceTo(thread._rest[i + 1]);

                return thread;
            }

            internal void Step(float dt, float time)
            {
                _ = dt;
                var silk = Silk;
                if (silk.Glow == null || silk.Core == null)
                    return;

                var origin = silk.OriginLocal;
                var last = Count - 1;
                var angle = _amp * Mathf.Sin(time * 1.35f + _phase);
                _points[0] = origin;
                for (var i = 1; i <= last; i++)
                {
                    var u = i / (float)last;
                    var rel = _rest[i] - origin;
                    var ang = angle * u;
                    var cos = Mathf.Cos(ang);
                    var sin = Mathf.Sin(ang);
                    _points[i] = origin + new Vector2(rel.X * cos - rel.Y * sin, rel.X * sin + rel.Y * cos);
                }

                for (var iter = 0; iter < 4; iter++)
                {
                    _points[0] = origin;
                    for (var i = 0; i < last; i++)
                    {
                        var delta = _points[i + 1] - _points[i];
                        var dist = delta.Length();
                        if (dist < 0.001f)
                            continue;

                        _points[i + 1] = _points[i] + delta * (_seg[i] / dist);
                    }
                }

                silk.Glow.Points = _points;
                silk.Core.Points = _points;
                silk.Core.Width = silk.CoreWidth;
                silk.Glow.Width = silk.CoreWidth * 3.4f;
            }
        }

        private sealed class Silk
        {
            internal bool Left;
            internal float Delay;
            internal float CoreWidth;
            internal float Phase;
            internal Vector2 GrabLocal;
            internal Vector2 OriginLocal;
            internal Sprite2D? Anchor;
            internal Vector2[]? Points;
            internal Vector2[] Draw = new Vector2[2];
            internal Line2D? Glow;
            internal Line2D? Core;
        }
    }
}
