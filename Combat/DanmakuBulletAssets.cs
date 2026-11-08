using Godot;

namespace BBT_STR.Combat;

/// <summary>弹幕精灵路径。</summary>
internal static class DanmakuBulletAssets
{
    private const string Root = "res://BBT_STR/images/danmaku/bullet";

    internal const string KnifeFan = Root + "/knifefan.png";

    internal const string ShrinkerHead = Root + "/shrinker/head.png";

    internal const string ShrinkerTrace = Root + "/shrinker/trace.png";

    internal const string ShrinkerEater = Root + "/shrinker/eater.png";

    internal const string FuzzyWurmLoadedAcid = Root + "/fuzzy-wurm/loaded_acid.png";

    internal const string FuzzyWurmAcidWad = Root + "/fuzzy-wurm/acid_wad.png";

    internal const string FuzzyWurmAcidShine = Root + "/fuzzy-wurm/acid_shine.png";

    /// <summary>原版嘴喷雾粒子贴图（拖尾用，不当碰撞体）。</summary>
    internal const string FuzzyWurmAcidPart = Root + "/fuzzy-wurm/acid_part.png";

    internal static string ColonSprite(int index) => $"{Root}/colon/colon_{index}.png";

    internal const string EffigySleepMini = Root + "/effigy/Effigy_0.png";

    internal const string EffigyWakeMini = Root + "/effigy/Effigy_1.png";

    internal const string EffigyZSleep = Root + "/effigy/z_sleep.png";

    internal const string CubexLaser = Root + "/cubex/laser.png";

    internal const string PhrogMaggot0 = Root + "/parasite/maggot_0.png";

    internal const string PhrogMaggot1 = Root + "/parasite/maggot_1.png";

    internal const string PhrogMaggot2 = Root + "/parasite/maggot_2.png";

    internal const string PhrogMaggot3 = Root + "/parasite/maggot_3.png";

    internal static string PhrogUnderFrame(int index) =>
        $"{Root}/parasite/anim/under_{index}.png";

    internal const int NibbitStrikeFrameCount = 6;

    internal static string NibbitStrikeHorizontal(int index) =>
        $"{Root}/nibbit/strike_F_{index}.png";

    internal static string NibbitStrikeVertical(int index) =>
        $"{Root}/nibbit/strike_u_{index}.png";

    /// <summary>id=36 挥舞：<c>spr_ruby_axe_handled</c>，带柄小白斧，约 32×30。强化档同一张，不换回折线 U 的旧图。</summary>
    internal const string RubyRaiderHandledAxe = Root + "/ruby-raider/spr_ruby_axe_handled.png";

    /// <summary>id=39 殴打：<c>spr_ruby_fist</c>，白灰拳，约 30×22。两档同一张。</summary>
    internal const string RubyRaiderFist = Root + "/ruby-raider/spr_ruby_fist.png";

    /// <summary>
    /// id=41 弩箭。STS2 <c>crossbow_ruby_raider</c> 图集附件 <c>arrow</c>
    /// （<c>bounds:226,101,48,38</c>，y 从页顶算）的当前画法。尖在左下，不再用绿魂矛。
    /// </summary>
    internal const string RubyRaiderBolt = Root + "/ruby-raider/ruby_raider_bolt.png";

    /// <summary>
    /// id=37 大力挥舞：Undertale <c>spr_whiteax2</c> image_index 0。
    /// 斧眼在左、刃朝右，约 190×80，无柄。d≥1 不换图。
    /// </summary>
    internal const string RubyRaiderWhiteAx2Frame0 = Root + "/ruby-raider/spr_whiteax2_0.png";

    /// <summary>id=37：<c>spr_whiteax2</c> image_index 1，斧眼在右、刃朝左。</summary>
    internal const string RubyRaiderWhiteAx2Frame1 = Root + "/ruby-raider/spr_whiteax2_1.png";

    /// <summary>原版贾克斯果 Cast 投射物 blob。</summary>
    internal const string JaxBlob = "res://images/vfx/monsters/snapping_jaxfruit/snapping_jaxfruit_blob.png";

    internal const string JaxRoundGlow = "res://images/packed/vfx/generic/round_glow.png";

    internal const string JaxTrail = "res://images/packed/vfx/trail2.png";

    internal const string AdditiveCanvasItem = "res://themes/canvas_item_material_additive_shared.tres";

    /// <summary>原版飞蝇菌子孢子粒子贴图（取顶部光斑作弹幕）。</summary>
    internal const string FlyconidSpore = "res://images/vfx/monsters/spore_particle.png";

    /// <summary>原版仪式兽死亡四角星粒子，d≥4 假动作身后弹用。</summary>
    internal const string CeremonialBeastDeathParticle =
        "res://images/vfx/monsters/ceremonial_beast/ceremonial_beast_death_particle.png";

    /// <summary>原版史莱姆受击团块图集（3 帧），飞行与落地痕迹共用。</summary>
    internal const string SlimeClumps = "res://images/vfx/vfx_slime_impact/slime_clumps.png";

    /// <summary>中史莱姆 Spine 里的 <c>projectile</c> 转正后的单图（48×111，圆头朝下、尾巴朝上）。所有吐出的黏液弹共用。只走 PCK。</summary>
    internal const string SlimeBullet = Root + "/slimes/slime.png";

    /// <summary>中叶史莱姆 Spine 图集，切 <c>projectile</c> 作伤害团块。</summary>
    internal const string LeafSlimeMAtlas = "res://animations/monsters/leaf_slime_m/leaf_slime_m.png";

    internal static readonly Rect2 LeafSlimeMProjectileRegion = new(240f, 389f, 112f, 50f);

    /// <summary>中枝史莱姆 Spine 图集，切 <c>projectile</c> 作戳刺团块。</summary>
    internal const string TwigSlimeMAtlas = "res://animations/monsters/twig_slime_m/twig_slime_m.png";

    internal static readonly Rect2 TwigSlimeMProjectileRegion = new(850f, 2f, 123f, 55f);

    /// <summary>幻灵 Spine 图集：墨点切 <c>head_blob_1</c>。</summary>
    internal const string VantomAtlas = "res://animations/monsters/vantom/vantom.png";

    internal const int MawlerStrikeFrameCount = 6;

    internal static string MawlerStrike(int index) =>
        $"{Root}/mawler/strike_{index}.png";

    /// <summary>饮水机雨 special 1：水球、雨滴、水花。白弹替身贴图。</summary>
    internal const string InkletRainBall = Root + "/inklet/spr_ball.png";

    internal const string InkletRaindrop = Root + "/inklet/spr_raindrop.png";

    internal const int InkletRainSplashFrames = 5;

    internal static string InkletRainSplash(int index) =>
        $"{Root}/inklet/spr_raindrop_splash_{index}.png";
}
