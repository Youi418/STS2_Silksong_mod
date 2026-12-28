using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.TestSupport;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Cards;
using SilksongMod.Characters;

namespace SilksongMod.Vfx;

/// <summary>
/// 大黄蜂通用场景级战斗 VFX 播放层（纯表现层，绝不修改战斗逻辑状态，不使用任何随机数接口）：
/// 1. 弹道飞行：PlayProjectile（浮现 → 悬停 → 高速飞向目标 → 命中爆发）；
/// 2. 贯穿 / 冲刺：PlayBeam（沿起点→终点连线自动旋转对准并播放贯穿序列帧，可选叠加飞刃）；
/// 3. 目标 / 区域挂载：PlayAtPosition / PlayOnTarget / PlayOnEnemySide；
/// 4. 常驻标记：AttachPersistentMarker / RemovePersistentMarker。
/// 所有节点挂载在 <see cref="NCombatRoom.CombatVfxContainer"/>（后层使用 BackCombatVfxContainer），
/// 播放结束自动 QueueFree()，并统一附带安全兜底超时自毁；切房/战斗结束时由 NCombatRoom 自动回收。
/// </summary>
public static class HornetCombatVfx
{
    private const string AnimationName = "play";
    private const string GrowingIntroAnimationName = "intro";
    private const string GrowingLoopAnimationName = "loop";
    private const int MaxSequenceFrames = 120;
    private const string PollipTintMeta = "silksong_mod_pollip_vfx_tint";

    /// <summary>【花芯囊】激活时红色工具投射物 / 齿轮蜂统一紫毒染色（纯表现层）。</summary>
    private static readonly Color PollipProjectileTint = new(0.86f, 0.52f, 1.0f, 1f);

    // ---- Phase 6 三 Boss 原版技能特效（尼莱斯花粉 / 卡汗珊瑚矛 / 卡梅莉塔刃舞俯冲）----
    private const float PollenShotFps = 16f;
    private const int PollenShotFrameCount = 7;
    private const float NylethAvatarFps = 14f;
    private const int NylethAvatarFrameCount = 6;
    private const float KhannAvatarFps = 20f;
    private const int KhannAvatarFrameCount = 8;
    private const float CoralSpearFps = 20f;
    private const int CoralSpearFrameCount = 5;
    private const float BladeDiveSpinFps = 24f;
    private const float BladeDiveImpactFps = 18f;
    private const int CoralSpearRushSectionCount = 7;
    private static readonly int[] CoralSpearRushSetOrder = [0, 1, 2, 1, 2, 1, 2];
    private static readonly float[] CoralSpearRushScales = [0.95f, 1.02f, 1.10f, 1.16f, 1.22f, 1.26f, 1.30f];
    private static readonly float[] CoralSpearRushYOffsets = [0f, -14f, 10f, -12f, 16f, -10f, 6f];
    private static readonly Func<int, string> PollenShotFrames = idx =>
        idx < PollenShotFrameCount ? SilksongAssetPaths.BossVfxFrame("pollen_shriek", "pollen_shot", idx) : string.Empty;
    private static readonly Func<int, string> NylethAvatarFrames = idx =>
        idx < NylethAvatarFrameCount ? SilksongAssetPaths.BossVfxFrame("pollen_shriek", "nyleth", idx) : string.Empty;
    private static readonly Func<int, string> KhannAvatarFrames = idx =>
        idx < KhannAvatarFrameCount ? SilksongAssetPaths.BossVfxFrame("coral_impact", "khann", idx) : string.Empty;
    private static readonly Func<int, string>[] CoralSpearFrameSets =
    [
        idx => idx < CoralSpearFrameCount ? SilksongAssetPaths.BossVfxFrame("coral_impact", "spear1", idx) : string.Empty,
        idx => idx < CoralSpearFrameCount ? SilksongAssetPaths.BossVfxFrame("coral_impact", "spear2", idx) : string.Empty,
        idx => idx < CoralSpearFrameCount ? SilksongAssetPaths.BossVfxFrame("coral_impact", "spear3", idx) : string.Empty,
    ];
    private static readonly Func<int, string> BladeDiveSpinFrames = idx =>
        idx < 11 ? SilksongAssetPaths.BossVfxFrame("blade_dive", "spin", idx) : string.Empty;
    private static readonly Func<int, string> BladeDiveImpactFrames = idx =>
        idx < 4 ? SilksongAssetPaths.BossVfxFrame("blade_dive", "impact", idx) : string.Empty;

    // ---- 技能牌扩容：7 大角色 / Boss 武魂真身与招式特效（全部 CacheMode.Reuse 预加载）----
    private const float ShakraAvatarFps = 18f;
    private const float ShakraTeleportFps = 22f;
    private const float ShakraRingFps = 20f;
    private const float GarmondAvatarFps = 12f;
    private const float GarmondChargeFps = 18f;
    private const float TrobbioAvatarFps = 20f;
    private const float TrobbioBlastFps = 20f;
    private const float TrobbioEvadeFps = 18f;
    private const float DancersAvatarFps = 16f;
    private const float DancersHaloFps = 20f;
    private const float SilkMotherAvatarFps = 15f;
    private const float SilkMotherFlashFps = 20f;
    private const float LostLaceAvatarFps = 22f;
    private const float AbyssalDiveInFps = 20f;
    private const float AbyssalDiveOutFps = 22f;
    private const float AbyssalCounterTendrilFps = 24f;

    private static readonly Func<int, string> ShakraAvatarFrames = idx =>
        idx < 5 ? SilksongAssetPaths.BossVfxFrame("ring_step", "shakra_avatar", idx) : string.Empty;
    private static readonly Func<int, string> ShakraTeleportFrames = idx =>
        idx < 4 ? SilksongAssetPaths.BossVfxFrame("ring_step", "shakra_teleport", idx) : string.Empty;
    private static readonly Func<int, string> ShakraRingFrames = idx =>
        idx < 4 ? SilksongAssetPaths.BossVfxFrame("ring_step", "shakra_ring", idx) : string.Empty;
    private static readonly Func<int, string> GarmondAvatarFrames = idx =>
        idx < 3 ? SilksongAssetPaths.BossVfxFrame("rally_call", "garmond_avatar", idx) : string.Empty;
    private static readonly Func<int, string> GarmondChargeFrames = idx =>
        idx < 3 ? SilksongAssetPaths.BossVfxFrame("rally_call", "garmond_charge", idx) : string.Empty;
    private static readonly Func<int, string> TrobbioAvatarFrames = idx =>
        idx < 7 ? SilksongAssetPaths.BossVfxFrame("smoke_flash", "trobbio_avatar", idx) : string.Empty;
    private static readonly Func<int, string> TrobbioBlastFrames = idx =>
        idx < 7 ? SilksongAssetPaths.BossVfxFrame("smoke_flash", "trobbio_blast", idx) : string.Empty;
    private static readonly Func<int, string> TrobbioEvadeFrames = idx =>
        idx < 4 ? SilksongAssetPaths.BossVfxFrame("smoke_flash", "trobbio_evade", idx) : string.Empty;
    private static readonly Func<int, string> DancersAvatarFrames = idx =>
        idx < 8 ? SilksongAssetPaths.BossVfxFrame("twin_hearts", "dancers_avatar", idx) : string.Empty;
    private static readonly Func<int, string> DancersHaloFrames = idx =>
        idx < 8 ? SilksongAssetPaths.BossVfxFrame("twin_hearts", "dancers_halo", idx) : string.Empty;
    private static readonly Func<int, string> SilkMotherAvatarFrames = idx =>
        idx < 6 ? SilksongAssetPaths.BossVfxFrame("lend_me_your_silk", "silk_mother_avatar", idx) : string.Empty;
    private static readonly Func<int, string> SilkMotherFlashFrames = idx =>
        idx < 4 ? SilksongAssetPaths.BossVfxFrame("lend_me_your_silk", "silk_mother_flash", idx) : string.Empty;
    private static readonly Func<int, string> LostLaceTendrilFrames = idx =>
        idx < 8 ? SilksongAssetPaths.BossVfxFrame("void_tide", "lost_lace_tendril", idx) : string.Empty;
    private static readonly Func<int, string> AbyssalDiveInFrames = idx =>
        idx < 10 ? SilksongAssetPaths.BossVfxFrame("abyssal_dive", "lost_lace_dive_in", idx) : string.Empty;
    private static readonly Func<int, string> AbyssalDiveOutFrames = idx =>
        idx < 11 ? SilksongAssetPaths.BossVfxFrame("abyssal_dive", "lost_lace_dive_out", idx) : string.Empty;
    private static readonly Func<int, string> AbyssalTendrilFrames = idx =>
        idx < 8 ? SilksongAssetPaths.BossVfxFrame("abyssal_dive", "lost_lace_tendril", idx) : string.Empty;

    // ---- 深渊虚空专用原版特效（abyss_void）：尖刺黑触须 / 翻涌黑池 / 黑水花 ----
    private const float AbyssTendrilWhipFps = 26f;
    private const float AbyssPoolFps = 14f;
    private const float AbyssSplashInFps = 24f;
    private const float AbyssSplashOutFps = 22f;
    private const int AbyssTendrilWhipFrameCount = 9;
    private const int AbyssPoolFrameCount = 11;
    private const int AbyssSplashInFrameCount = 7;
    private const int AbyssSplashOutFrameCount = 8;

    /// <summary>大黄蜂脚下深渊黑池相对其 VfxSpawn 中心的固定地面偏移。</summary>
    public static readonly Vector2 AbyssPoolGroundOffset = new(0f, 96f);

    private static readonly Vector2 AbyssEnemyGroundOffset = new(0f, 104f);

    private static readonly Func<int, string> AbyssTendrilWhipAFrames = idx =>
        idx < AbyssTendrilWhipFrameCount ? SilksongAssetPaths.BossVfxFrame("abyss_void", "tendril_whip_a", idx) : string.Empty;
    private static readonly Func<int, string> AbyssTendrilWhipBFrames = idx =>
        idx < AbyssTendrilWhipFrameCount ? SilksongAssetPaths.BossVfxFrame("abyss_void", "tendril_whip_b", idx) : string.Empty;
    private static readonly Func<int, string> AbyssPoolFrames = idx =>
        idx < AbyssPoolFrameCount ? SilksongAssetPaths.BossVfxFrame("abyss_void", "abyss_pool", idx) : string.Empty;
    private static readonly Func<int, string> AbyssSplashInFrames = idx =>
        idx < AbyssSplashInFrameCount ? SilksongAssetPaths.BossVfxFrame("abyss_void", "splash_in", idx) : string.Empty;
    private static readonly Func<int, string> AbyssSplashOutFrames = idx =>
        idx < AbyssSplashOutFrameCount ? SilksongAssetPaths.BossVfxFrame("abyss_void", "splash_out", idx) : string.Empty;

    // ---- 投线器钓鱼重做：10 条衍生鱼抛射贴图（CacheMode.Reuse 预加载，Released in ReleaseCachedResources）----
    private static readonly string[] FishVfxIds =
    [
        "shell_hermit",
        "shardfin",
        "spindlefin",
        "flinnlin",
        "greenleaf",
        "plasmella",
        "spit_squittle",
        "salt_urchin",
        "grand_sea_gel",
        "ladys_veil",
    ];
    private static int _fishTossAnimCounter;

    // ---- 女巫纹章【缚丝】：原版 11 帧黑藤甩抽（20 FPS）----
    private const float WitchBindFlailFps = 20f;
    private const int WitchBindFlailFrameCount = 11;
    private const float WitchBindFlailScale = 0.84f;
    private static readonly Func<int, string> WitchBindFlailFrames = idx =>
        idx < WitchBindFlailFrameCount ? SilksongAssetPaths.WitchBindFlailFrame(idx) : string.Empty;

    private sealed class LoadedFrames
    {
        public SpriteFrames Frames = null!;
        public int FrameCount;
    }

    private sealed class GrowingFrames
    {
        public SpriteFrames Frames = null!;
        public int UniqueFrameCount;
    }

    private static readonly Dictionary<string, LoadedFrames?> FrameCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, GrowingFrames?> GrowingFrameCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, Texture2D?> SingleTextureCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, bool> PathExistsCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<(Creature Target, string Key), HornetPersistentMarkerVfx> PersistentMarkers = new();
    private static readonly Dictionary<Creature, HornetAbyssPoolVfx> AbyssPools = new();

    // ---- Phase 3A 红色工具专属 VFX 序列帧常量与《丝之歌》源码真值 FPS ----
    private const float ToolThrowEffectFps = 24f;
    private const float ToolPinFlyFps = 20f;
    private const float ToolPinThunkFps = 20f;
    private const float ToolBarbFlyFps = 15f;
    private const float ToolBarbSetFps = 15f;
    private const float ToolBarbBurstFps = 15f;
    private const float ToolBarbSplinterFps = 12f;
    private const float ToolTackFlyFps = 15f;
    private const float ToolTackSettleFps = 12f;
    private const float ToolFisherpinFlyFps = 20f;
    private const float ToolFisherpinThunkFps = 20f;
    private const float ToolCurveFlyFps = 20f;
    private const float ToolCurveStickFps = 20f;

    /// <summary>
    /// 三重镖 3 枚扇形齐发角度（源码 tool_attacks.json [TriPin Ground R]：0° / +10° / +20°，向上为正）。
    /// 工单正文写作 -8/0/+8，与源码 JSON 及 hornet_animations.md（0°/+10°/+20°）不一致，以源码真值为准。
    /// </summary>
    private static readonly float[] TriPinFanAnglesDegrees = [0f, 10f, 20f];

    /// <summary>钉刺 3 枚抛洒落点偏移（确定性固定值，不使用随机数）。</summary>
    private static readonly Vector2[] TackScatterOffsets =
    [
        new Vector2(-46f, 2f),
        new Vector2(0f, -2f),
        new Vector2(46f, 4f),
    ];

    /// <summary>钉刺 3 枚 Tack_Fly 飞行时长（15 FPS，0.27s 落地）。</summary>
    private static readonly float[] TackScatterDurations = [0.27f, 0.27f, 0.27f];

    /// <summary>蜇刺碎片爆裂 6 枚 Barb_Splinter_Fly 四散方向（确定性固定角度，不使用随机数）。</summary>
    private static readonly float[] BarbSplinterAngles = [-2.70f, -1.70f, -0.70f, 0.70f, 1.70f, 2.70f];

    private static readonly Func<int, string> ThrowEffectFrames = idx => SilksongAssetPaths.ToolVfxFrame("throw_effect", idx);
    private static readonly Func<int, string> PinFlyFrames = idx => SilksongAssetPaths.ToolVfxFrame("pin_fly", idx);
    private static readonly Func<int, string> PinThunkFrames = idx => SilksongAssetPaths.ToolVfxFrame("pin_thunk", idx);
    private static readonly Func<int, string> TriPinFlyFrames = idx => SilksongAssetPaths.ToolVfxFrame("tripin_fly", idx);
    private static readonly Func<int, string> TriPinThunkFrames = idx => SilksongAssetPaths.ToolVfxFrame("tripin_thunk", idx);
    private static readonly Func<int, string> BarbFlyFrames = idx => SilksongAssetPaths.ToolVfxFrame("barb_fly", idx);
    private static readonly Func<int, string> BarbSetFrames = idx => SilksongAssetPaths.ToolVfxFrame("barb_set", idx);
    private static readonly Func<int, string> BarbBurstFrames = idx => SilksongAssetPaths.ToolVfxFrame("barb_burst", idx);
    private static readonly Func<int, string> BarbSplinterFlyFrames = idx => SilksongAssetPaths.ToolVfxFrame("barb_splinter_fly", idx);
    private static readonly Func<int, string> TackFlyFrames = idx => SilksongAssetPaths.ToolVfxFrame("tack_fly", idx);
    private static readonly Func<int, string> TackSettleFrames = idx => SilksongAssetPaths.ToolVfxFrame("tack_settle", idx);
    private static readonly Func<int, string> FisherpinFlyFrames = idx => SilksongAssetPaths.ToolVfxFrame("fisherpin_fly", idx);
    private static readonly Func<int, string> FisherpinThunkFrames = idx => SilksongAssetPaths.ToolVfxFrame("fisherpin_thunk", idx);
    private static readonly Func<int, string> CurveClawFlyFrames = idx => SilksongAssetPaths.ToolVfxFrame("curve_claw_fly", idx);
    private static readonly Func<int, string> CurveClawStickFrames = idx => SilksongAssetPaths.ToolVfxFrame("curve_claw_stick", idx);
    private static readonly Func<int, string> CurveClawUpgFlyFrames = idx => SilksongAssetPaths.ToolVfxFrame("curve_claw_upg_fly", idx);
    private static readonly Func<int, string> CurveClawUpgStickFrames = idx => SilksongAssetPaths.ToolVfxFrame("curve_claw_upg_stick", idx);

    // ---- Phase 3B 红色工具专属 VFX 常量与源码真值帧率 ----
    private const float ToolBombLitFps = 15f;
    private const float ToolBombAnticFps = 15f;
    private const float ToolBombExplodeFps = 20f;
    private const float ToolDustBombLitFps = 12f;
    private const float ToolDustBombAnticFps = 15f;
    private const float ToolDustBombExplodeFps = 20f;
    private const float ToolConchFps = 18f;
    private const float ToolWheelUnfoldFps = 50f;
    private const float ToolWheelSpinFps = 15f;
    private const float ToolWheelSparksFps = 20f;
    private const float ToolRailgunAnticFps = 18f;
    private const float ToolRailgunBeamEndFps = 18f;

    private static readonly Func<int, string> BombLitFrames = idx => SilksongAssetPaths.ToolVfxFrame("bomb_lit", idx);
    private static readonly Func<int, string> BombExplodeAnticFrames = idx => SilksongAssetPaths.ToolVfxFrame("bomb_explode_antic", idx);
    private static readonly Func<int, string> BombExplodeFrames = idx => SilksongAssetPaths.ToolVfxFrame("bomb_explode", idx);
    private static readonly Func<int, string> DustBombLitFrames = idx => SilksongAssetPaths.ToolVfxFrame("dust_bomb_lit", idx);
    private static readonly Func<int, string> DustBombExplodeAnticFrames = idx => SilksongAssetPaths.ToolVfxFrame("dust_bomb_explode_antic", idx);
    private static readonly Func<int, string> DustBombExplodeFrames = idx => SilksongAssetPaths.ToolVfxFrame("dust_bomb_explode", idx);
    private static readonly Func<int, string> ConchShotFrames = idx => SilksongAssetPaths.ToolVfxFrame("conch_shot", idx);
    private static readonly Func<int, string> WheelUnfoldFrames = idx => SilksongAssetPaths.ToolVfxFrame("wheel_unfold", idx);
    private static readonly Func<int, string> WheelSpinFrames = idx => SilksongAssetPaths.ToolVfxFrame("wheel_spin", idx);
    private static readonly Func<int, string> WheelSparksFrames = idx => SilksongAssetPaths.ToolVfxFrame("wheel_sparks", idx);
    private static readonly Func<int, string> RailgunAnticFrames = idx => SilksongAssetPaths.ToolVfxTexture($"webshot_railgun/antic_{idx:00}.png");
    private static readonly Func<int, string> RailgunBeamEndFrames = idx => SilksongAssetPaths.ToolVfxTexture($"webshot_railgun/beam_end_{idx:00}.png");

    // ---- Phase 2C 纹章攻击专属 VFX 常量与帧率 ----
    private const float ShamanWaveFps = 30f;

    // ---- Phase 2D 纹章蓄力斩专属 VFX 常量与帧率 ----
    private const float ShamanChargeDiscFps = 30f;
    private const float ChargeHunterBurstFps = 20f;

    // ---- Phase 3C 红色工具专属 VFX 常量与帧率（《丝之歌》源码真值）----
    private const float ToolScrewImpactFps = 18f;
    private const float ToolLightningBolaFps = 20f;
    private const float ToolLightningRingFps = 15f;
    private const float ToolRosaryShotFps = 25f;
    private const float ToolRosaryBreakFps = 15f;
    private const float ToolFlintEffectFps = 15f;
    private const float ToolSnareLoopFps = 14f;
    private const float ToolSyringeAnticFps = 12f;
    private const float ToolSyringeHitFps = 15f;
    private const float ToolSyringeFlashFps = 15f;
    private const float ToolChargeUpBurstFps = 18f;

    /// <summary>流星锤落地聚电环急速收缩时长（0.18s）。</summary>
    private const float VoltAnticRingShrinkDuration = 0.18f;

    /// <summary>紫电球形核心脉冲缩放范围与淡出时长。</summary>
    private const float VoltSphereStartScale = 0.4f;
    private const float VoltSpherePeakScale = 1.45f;
    private const float VoltSpherePulseDuration = 0.12f;
    private const float VoltSphereHoldDuration = 0.06f;
    private const float VoltSphereFadeDuration = 0.28f;

    /// <summary>球面紫电弧高频闪烁时长。</summary>
    private const float VoltArcFlickerDuration = 0.30f;
    private const float VoltArcStepDuration = 0.05f;

    private static readonly Func<int, string> ScrewImpactFrames = idx => SilksongAssetPaths.ToolVfxFrame("screw_impact", idx);
    private static readonly Func<int, string> LightningBolaFrames = idx => SilksongAssetPaths.ToolVfxTexture($"lightning_bola/bola_{idx:000}.png");
    private static readonly Func<int, string> LightningRingFrames = idx => SilksongAssetPaths.ToolVfxTexture($"lightning_bola/ring_{idx:000}.png");
    private static readonly string[] VoltBurstSingleTextures =
    [
        "lightning_bola_burst/sphere.png",
        "lightning_bola_burst/arc_0.png",
        "lightning_bola_burst/arc_1.png",
    ];
    private static readonly Func<int, string> RosaryShotFrames = idx => SilksongAssetPaths.ToolVfxFrame("rosary_shot", idx);
    private static readonly Func<int, string> RosaryBreakFrames = idx => SilksongAssetPaths.ToolVfxFrame("rosary_break", idx);
    private static readonly Func<int, string> FlintPt1Frames = idx => SilksongAssetPaths.ToolVfxTexture($"flint_effect/pt1_{idx:000}.png");
    private static readonly Func<int, string> FlintPt2Frames = idx => SilksongAssetPaths.ToolVfxTexture($"flint_effect/pt2_{idx:000}.png");
    private static readonly Func<int, string> FlintEffectPt1Frames = idx => SilksongAssetPaths.ToolVfxFrame("flint_effect_pt1", idx);
    private static readonly Func<int, string> FlintEffectPt2Frames = idx => SilksongAssetPaths.ToolVfxFrame("flint_effect_pt2", idx);
    private static readonly Func<int, string> SnareLoopFrames = idx => SilksongAssetPaths.ToolVfxFrame("snare_loop", idx);
    private static readonly Func<int, string> SnareGroundSymbolFrames = idx => idx == 0 ? SilksongAssetPaths.ToolVfxTexture("snare_ground_symbol.png") : string.Empty;
    private static readonly Func<int, string> ChargeUpBurstFrames = idx => SilksongAssetPaths.ToolVfxFrame("charge_up_burst", idx);
    private static readonly Func<int, string> SyringeFlashFrames = idx => SilksongAssetPaths.ToolVfxFrame("syringe_flash", idx);
    private static readonly Func<int, string> SyringeAnticFrames = idx => SilksongAssetPaths.ToolVfxFrame("syringe_antic_g", idx);
    private static readonly Func<int, string> SyringeHitFrames = idx => SilksongAssetPaths.ToolVfxFrame("syringe_hit_g", idx);
    private static readonly Func<int, string> ShamanWaveFrames = idx => SilksongAssetPaths.HornetCombatVfxFrame("crest_shaman_wave", idx);
    private static readonly Func<int, string> ShamanChargeDiscFrames = idx => SilksongAssetPaths.HornetCombatVfxFrame("charge_shaman_disc_vfx", idx);
    private static readonly Func<int, string> ChargeHunterBurstFrames = idx => SilksongAssetPaths.HornetCombatVfxFrame("charge_hunter_burst_vfx", idx);
    private const int FlintPt1FrameCount = 6;

    /// <summary>编织者丝弹 5 层磁轨炮单张贴图清单（预热门控与释放复用 SingleTextureCache）。</summary>
    private static readonly string[] RailgunSingleTextures =
    [
        "rune_flash.png",
        "beam_trail.png",
        "impact_0.png",
        "impact_1.png",
        "impact_2.png",
    ];

    // ---- Phase 4A 蓝色工具 /【中毒】/【伏特丝】Zap 雷纹 VFX 常量 ----
    private const float ToolBellBindFps = 20f;
    private const float ToolSawtoothSlashFps = 24f;
    private const float ZapSilkSpearFps = 24f;
    private const float ZapSilkStormFps = 20f;
    private const float ZapCrossStitchFps = 20f;
    private const float ZapSilkChargeFps = 24f;
    private const float ZapRuneRageFps = 20f;
    private const float ZapPaleAppearFps = 24f;
    private const float ZapPaleIdleFps = 15f;
    private const float ZapPaleFireFps = 30f;
    private const float ZapPaleBurstFps = 20f;

    private static readonly Func<int, string> BellBindFrames = idx => SilksongAssetPaths.ToolVfxFrame("bell_bind_appear", idx);
    private static readonly Func<int, string> SawtoothSlashFrames = idx => SilksongAssetPaths.ToolVfxFrame("sawtooth_slash", idx);
    private static readonly Func<int, string> ZapSilkSpearFrames = idx => idx < 12 ? SilksongAssetPaths.ZapVfxFrame("silk_spear_zap", idx) : string.Empty;
    private static readonly Func<int, string> ZapSilkStormFrames = idx => idx < 9 ? SilksongAssetPaths.ZapVfxFrame("silk_storm_zap", idx) : string.Empty;
    private static readonly Func<int, string> ZapCrossStitchFrames = idx => idx < 6 ? SilksongAssetPaths.ZapVfxFrame("cross_stitch_zap", idx) : string.Empty;
    private static readonly Func<int, string> ZapSilkChargeFrames = idx => idx < 4 ? SilksongAssetPaths.ZapVfxFrame("silk_charge_zap", idx) : string.Empty;
    private static readonly Func<int, string> ZapRuneRageFrames = idx => idx < 8 ? SilksongAssetPaths.ZapVfxFrame("rune_rage_zap", idx) : string.Empty;
    private static readonly Func<int, string> ZapPaleAppearFrames = idx => idx < 14 ? SilksongAssetPaths.ZapVfxFile($"pale_nails_zap/appear_{idx:00}.png") : string.Empty;
    private static readonly Func<int, string> ZapPaleIdleFrames = idx => idx < 22 ? SilksongAssetPaths.ZapVfxFile($"pale_nails_zap/idle_{idx:00}.png") : string.Empty;
    private static readonly Func<int, string> ZapPaleFireFrames = idx => idx == 0 ? SilksongAssetPaths.ZapVfxFile("pale_nails_zap/fire_00.png") : string.Empty;
    private static readonly Func<int, string> ZapPaleBurstFrames = idx => idx < 5 ? SilksongAssetPaths.ZapVfxFrame("pale_nails_zap_burst", idx) : string.Empty;

    // ---- Phase 4B 蓝色工具：灵火提灯 19 帧灵火飞弹 ----
    private const float ToolWispFps = 20f;
    private const float ToolWispDefaultTravelDuration = 0.42f;
    private const int WispFlyStartIndex = 13; // 000..012 爆裂，013..018 飞行火球

    private static readonly Func<int, string> WispFlyFrames = idx =>
        idx < 19 - WispFlyStartIndex ? SilksongAssetPaths.ToolVfxFrame("wisp_fireball", WispFlyStartIndex + idx) : string.Empty;

    private static readonly Func<int, string> WispImpactFrames = idx =>
        idx < WispFlyStartIndex ? SilksongAssetPaths.ToolVfxFrame("wisp_fireball", idx) : string.Empty;

    // ---- 第零节 蓝色工具【爪镜 / 双生爪镜】：原版 Trobbio 炫光大爆裂（Additive） ----
    private const float ToolDazzleBlastFps = 16f;
    private const int DazzleBlastFrameCount = 7;
    private const float DazzleMainBlastScale = 1.8f;
    private const float DazzleFlashStartScale = 0.45f;
    private const float DazzleFlashPeakScale = 2.40f;
    private const float DazzleFlashDuration = 0.48f;
    private const float DazzleFlashSecondLayerDelay = 0.06f;
    private const float DazzleTallScale = 1.6f;
    private const float DazzleTallDuration = 0.38f;
    private const float DazzleEnemyFlashStartScale = 0.35f;
    private const float DazzleEnemyFlashPeakScale = 1.25f;
    private const float DazzleEnemyFlashDuration = 0.36f;
    private const int DazzleSparkCount = 24;
    private const float DazzleSparkLifetime = 0.50f;

    /// <summary>瑰丽玫红 #FF5E8A（爪镜 1 层主星芒环 / 受击敌人闪光）。</summary>
    private static readonly Color DazzleMagentaColor = new(1.0f, 0x5E / 255f, 0x8A / 255f, 1f);

    /// <summary>炫紫 #C864FF（≥2 层双生爪镜第二星芒环 / 受击敌人紫光）。</summary>
    private static readonly Color DazzleVioletColor = new(0xC8 / 255f, 0x64 / 255f, 1.0f, 1f);

    private static readonly Func<int, string> DazzleBlastFrames = idx =>
        idx < DazzleBlastFrameCount ? SilksongAssetPaths.ToolDazzleBindBlastFrame(idx) : string.Empty;

    /// <summary>按当前牌组中实际持有的卡牌轻预热对应场景特效（CacheMode.Reuse + 按路径去重）。</summary>
    public static void PreloadForCard(MegaCrit.Sts2.Core.Models.CardModel? card)
    {
        if (card == null)
        {
            return;
        }

        switch (card)
        {
            case SilksongMod.Cards.HornetShamanAttack:
                GetOrBuildFrames(ShamanWaveFrames, ShamanWaveFps, loop: false);
                break;
            case SilksongMod.Cards.HornetBeastAttack:
                GetOrBuildFrames(idx => SilksongAssetPaths.HornetCombatVfxFrame("crest_beast_slash_vfx", idx), 1f / 0.075f, loop: false);
                GetOrBuildFrames(idx => SilksongAssetPaths.HornetCombatVfxFrame("crest_beast_rage_slash_vfx", idx), 1f / 0.075f, loop: false);
                break;
            case SilksongMod.Cards.HornetSilkBladeDash:
                PreloadSequence("sharp_dart/burst", "burst", 25f, false);
                PreloadSequence("thread_storm/slash1", "slash1", 25f, false);
                PreloadSequence("thread_storm/slash2", "slash2", 25f, false);
                GetOrBuildFrames(ZapSilkChargeFrames, ZapSilkChargeFps, loop: false);
                break;
            case SilksongMod.Cards.HornetSilkStorm:
                PreloadSequence("thread_storm/flash", "flash", 24f, false);
                PreloadSequence("thread_storm/slash1", "slash1", 25f, false);
                PreloadSequence("thread_storm/slash2", "slash2", 25f, false);
                GetOrBuildGrowingFrames(idx => SilksongMod.Assets.SilksongAssetPaths.SpellVfxFrame("thread_storm/sphere", "sphere", idx), 22f);
                GetOrBuildFrames(ZapSilkStormFrames, ZapSilkStormFps, loop: false);
                break;
            case SilksongMod.Cards.HornetSilkSpear:
                PreloadSequence("silk_spear/burst", "burst", 24f, false);
                PreloadSequence("silk_spear/beam", "beam", 24f, false);
                PreloadSequence("silk_spear/thread", "thread", 22f, false);
                GetOrBuildFrames(idx => idx == 0 ? SilksongMod.Assets.SilksongAssetPaths.SpellVfxFrame("silk_spear/blade", "blade", 0) : string.Empty, 20f, true);
                GetOrBuildFrames(ZapSilkSpearFrames, ZapSilkSpearFps, loop: false);
                break;
            case SilksongMod.Cards.HornetCrossStitch:
                PreloadSequence("cross_stitch/stance_flash", "stance_flash", 28f, false);
                PreloadSequence("cross_stitch/parry_thread", "parry_thread", 25f, false);
                PreloadSequence("cross_stitch/clash", "clash", 28f, false);
                PreloadSequence("cross_stitch/slash_impact1", "slash_impact1", 28f, false);
                for (int i = 0; i <= 5; i++)
                {
                    GetOrLoadSingleTexture(SilksongMod.Assets.SilksongAssetPaths.SpellVfxFrame("cross_stitch/cross_slash", "cross_slash", i));
                }

                GetOrBuildFrames(ZapCrossStitchFrames, ZapCrossStitchFps, loop: false);
                break;
            case SilksongMod.Cards.HornetRuneRage:
                PreloadSequence("rune_rage/cast_thread", "cast_thread", 18f, false);
                PreloadSequence("rune_rage/glow_ring", "glow_ring", 18f, false);
                PreloadSequence("rune_rage/sonar_ring", "sonar_ring", 18f, false);
                PreloadSequence("rune_rage/focus_ring", "focus_ring", 18f, false);
                PreloadSequence("rune_rage/rune_mark", "rune_mark", 12f, true);
                PreloadSequence("rune_rage/rune_blast", "rune_blast", 20f, false);
                PreloadSequence("rune_rage/blast_ping", "blast_ping", 22f, false);
                PreloadSequence("rune_rage/blast_threads", "blast_threads", 22f, false);
                GetOrBuildFrames(ZapRuneRageFrames, ZapRuneRageFps, loop: false);
                break;
            case SilksongMod.Cards.HornetPaleNails:
                PreloadSequence("pale_nails/cast_silk", "cast_silk", 20f, false);
                PreloadSequence("pale_nails/impact", "impact", 20f, false);
                PreloadSequence("pale_nails/slash_impact2", "slash_impact2", 28f, false);
                GetOrBuildFrames(idx => idx <= 6 ? SilksongMod.Assets.SilksongAssetPaths.SpellVfxFrame("pale_nails/blade", "blade", idx) : string.Empty, 24f, false);
                GetOrBuildFrames(idx => idx < 5 ? SilksongMod.Assets.SilksongAssetPaths.SpellVfxFrame("pale_nails/blade", "blade", 7 + idx) : string.Empty, 12f, true);
                GetOrBuildFrames(idx => idx == 0 ? SilksongMod.Assets.SilksongAssetPaths.SpellVfxFrame("pale_nails/blade", "blade", 12) : string.Empty, 24f, true);
                GetOrBuildFrames(ZapPaleAppearFrames, ZapPaleAppearFps, loop: false);
                GetOrBuildFrames(ZapPaleIdleFrames, ZapPaleIdleFps, loop: true);
                GetOrBuildFrames(ZapPaleFireFrames, ZapPaleFireFps, loop: false);
                GetOrBuildFrames(ZapPaleBurstFrames, ZapPaleBurstFps, loop: false);
                break;
            // ---- Phase 6 新通用攻击与三 Boss 原版特效预热 ----
            case SilksongMod.Cards.HornetUpSlash:
                GetOrBuildFrames(idx => SilksongAssetPaths.HornetCombatVfxFrame("up_slash_effect", idx), 24f, loop: false);
                break;
            case SilksongMod.Cards.HornetDownSlash:
                GetOrBuildFrames(idx => SilksongAssetPaths.HornetCombatVfxFrame("down_slash_effect", idx), 33f, loop: false);
                break;
            case SilksongMod.Cards.HornetPollenShriek:
                GetOrBuildFrames(PollenShotFrames, PollenShotFps, loop: false);
                GetOrBuildFrames(NylethAvatarFrames, NylethAvatarFps, loop: false);
                GetOrLoadSingleTexture(SilksongAssetPaths.BossVfxTexture("pollen_shriek", "pollen_particle.png"));
                GetOrLoadSingleTexture(SilksongAssetPaths.BossVfxTexture("pollen_shriek", "pollen_particle_mid.png"));
                GetOrLoadSingleTexture(SilksongAssetPaths.BossVfxTexture("pollen_shriek", "pollen_particle_single.png"));
                break;
            case SilksongMod.Cards.HornetCoralImpact:
                GetOrBuildFrames(KhannAvatarFrames, KhannAvatarFps, loop: false);
                for (int i = 0; i < CoralSpearFrameSets.Length; i++)
                {
                    GetOrBuildFrames(CoralSpearFrameSets[i], CoralSpearFps, loop: false);
                }
                GetOrLoadSingleTexture(SilksongAssetPaths.BossVfxTexture("coral_impact", "spear_break_chunk.png"));
                GetOrLoadSingleTexture(SilksongAssetPaths.BossVfxTexture("coral_impact", "giant_chunk_particle.png"));
                break;
            case SilksongMod.Cards.HornetBladeDive:
                GetOrBuildFrames(BladeDiveSpinFrames, BladeDiveSpinFps, loop: true);
                GetOrBuildFrames(BladeDiveImpactFrames, BladeDiveImpactFps, loop: false);
                GetOrLoadSingleTexture(SilksongAssetPaths.BossVfxTexture("blade_dive", "ground_spear_00.png"));
                GetOrLoadSingleTexture(SilksongAssetPaths.BossVfxTexture("blade_dive", "ground_spear_01.png"));
                GetOrLoadSingleTexture(SilksongAssetPaths.BossVfxTexture("blade_dive", "dive_beam.png"));
                GetOrLoadSingleTexture(SilksongAssetPaths.BossVfxTexture("blade_dive", "spin_04.png"));
                break;
            // ---- 技能牌扩容：8 张通用基底技能牌武魂真身与招式特效预热 ----
            case SilksongMod.Cards.HornetRingStep:
                GetOrBuildFrames(ShakraAvatarFrames, ShakraAvatarFps, loop: false);
                GetOrBuildFrames(ShakraTeleportFrames, ShakraTeleportFps, loop: false);
                GetOrBuildFrames(ShakraRingFrames, ShakraRingFps, loop: false);
                break;
            case SilksongMod.Cards.HornetRallyCall:
                GetOrBuildFrames(GarmondAvatarFrames, GarmondAvatarFps, loop: false);
                GetOrBuildFrames(GarmondChargeFrames, GarmondChargeFps, loop: false);
                break;
            case SilksongMod.Cards.HornetSmokeFlash:
                GetOrBuildFrames(TrobbioAvatarFrames, TrobbioAvatarFps, loop: false);
                GetOrBuildFrames(TrobbioBlastFrames, TrobbioBlastFps, loop: false);
                GetOrBuildFrames(TrobbioEvadeFrames, TrobbioEvadeFps, loop: false);
                break;
            case SilksongMod.Cards.HornetTwinHearts:
                GetOrBuildFrames(DancersAvatarFrames, DancersAvatarFps, loop: false);
                GetOrBuildFrames(DancersHaloFrames, DancersHaloFps, loop: false);
                break;
            case SilksongMod.Cards.HornetLendMeYourSilk:
                GetOrBuildFrames(SilkMotherAvatarFrames, SilkMotherAvatarFps, loop: false);
                GetOrBuildFrames(SilkMotherFlashFrames, SilkMotherFlashFps, loop: false);
                break;
            case SilksongMod.Cards.HornetVoidTide:
                GetOrBuildFrames(LostLaceTendrilFrames, LostLaceAvatarFps, loop: false);
                GetOrBuildFrames(AbyssTendrilWhipAFrames, AbyssTendrilWhipFps, loop: false);
                GetOrBuildFrames(AbyssTendrilWhipBFrames, AbyssTendrilWhipFps, loop: false);
                GetOrBuildFrames(AbyssPoolFrames, AbyssPoolFps, loop: true);
                break;
            case SilksongMod.Cards.HornetAbyssalDive:
                GetOrBuildFrames(AbyssalDiveInFrames, AbyssalDiveInFps, loop: false);
                GetOrBuildFrames(AbyssalDiveOutFrames, AbyssalDiveOutFps, loop: false);
                GetOrBuildFrames(AbyssTendrilWhipAFrames, AbyssTendrilWhipFps, loop: false);
                GetOrBuildFrames(AbyssTendrilWhipBFrames, AbyssTendrilWhipFps, loop: false);
                GetOrBuildFrames(AbyssPoolFrames, AbyssPoolFps, loop: true);
                GetOrBuildFrames(AbyssSplashInFrames, AbyssSplashInFps, loop: false);
                GetOrBuildFrames(AbyssSplashOutFrames, AbyssSplashOutFps, loop: false);
                break;
            // ---- Phase 4A 蓝色工具 /【中毒】/【伏特丝】共享特效预热 ----
            case SilksongMod.Cards.HornetPollipPouch:
                GetOrBuildFrames(DustBombExplodeFrames, ToolDustBombExplodeFps, loop: false);
                break;
            case SilksongMod.Cards.HornetVoltFilament:
                foreach (string voltTexture in VoltBurstSingleTextures)
                {
                    GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture(voltTexture));
                }

                break;
            case SilksongMod.Cards.HornetWardingBell:
                GetOrBuildFrames(BellBindFrames, ToolBellBindFps, loop: false);
                break;
            case SilksongMod.Cards.HornetSawtoothCirclet:
                GetOrBuildFrames(SawtoothSlashFrames, ToolSawtoothSlashFps, loop: false);
                break;
            // ---- Phase 4B / 第零节 蓝色工具：爪镜 Trobbio 炫光 / 灵火提灯 19 帧灵火飞弹预热 ----
            case SilksongMod.Cards.HornetClawMirror:
            case SilksongMod.Cards.HornetTwinClawMirror:
                GetOrBuildFrames(DazzleBlastFrames, ToolDazzleBlastFps, loop: false);
                GetOrLoadSingleTexture(SilksongAssetPaths.ToolDazzleBindRoundTexture);
                GetOrLoadSingleTexture(SilksongAssetPaths.ToolDazzleBindTallTexture);
                break;
            case SilksongMod.Cards.HornetWispfireLantern:
                GetOrBuildFrames(WispFlyFrames, ToolWispFps, loop: true);
                GetOrBuildFrames(WispImpactFrames, ToolWispFps, loop: false);
                break;
            // ---- Phase 3A 红色工具：按牌组轻预热对应工具多段特效序列帧（全部按原版真值 FPS 缓存）----
            case SilksongMod.Cards.HornetStraightPin:
                GetOrBuildFrames(ThrowEffectFrames, ToolThrowEffectFps, loop: false);
                GetOrBuildFrames(PinFlyFrames, ToolPinFlyFps, loop: false);
                GetOrBuildFrames(PinThunkFrames, ToolPinThunkFps, loop: false);
                break;
            case SilksongMod.Cards.HornetThreefoldPin:
                GetOrBuildFrames(ThrowEffectFrames, ToolThrowEffectFps, loop: false);
                GetOrBuildFrames(TriPinFlyFrames, ToolPinFlyFps, loop: false);
                GetOrBuildFrames(TriPinThunkFrames, ToolPinThunkFps, loop: false);
                break;
            case SilksongMod.Cards.HornetStingShard:
                GetOrBuildFrames(ThrowEffectFrames, ToolThrowEffectFps, loop: false);
                GetOrBuildFrames(BarbFlyFrames, ToolBarbFlyFps, loop: false);
                GetOrBuildFrames(BarbSetFrames, ToolBarbSetFps, loop: false);
                GetOrBuildFrames(BarbBurstFrames, ToolBarbBurstFps, loop: false);
                GetOrBuildFrames(BarbSplinterFlyFrames, ToolBarbSplinterFps, loop: false);
                break;
            case SilksongMod.Cards.HornetTacks:
                GetOrBuildFrames(ThrowEffectFrames, ToolThrowEffectFps, loop: false);
                GetOrBuildFrames(TackFlyFrames, ToolTackFlyFps, loop: false);
                GetOrBuildFrames(TackSettleFrames, ToolTackSettleFps, loop: false);
                GetOrBuildFrames(PinThunkFrames, ToolPinThunkFps, loop: false);
                break;
            case SilksongMod.Cards.HornetLongpin:
                GetOrBuildFrames(ThrowEffectFrames, ToolThrowEffectFps, loop: false);
                GetOrBuildFrames(FisherpinFlyFrames, ToolFisherpinFlyFps, loop: false);
                GetOrBuildFrames(FisherpinThunkFrames, ToolFisherpinThunkFps, loop: false);
                break;
            case SilksongMod.Cards.HornetLinecaster:
                GetOrBuildFrames(PinFlyFrames, ToolPinFlyFps, loop: true);
                PreloadAllFishVfxTextures();
                break;
            case SilksongMod.Cards.HornetFishTokenCard fishCard:
                GetOrLoadSingleTexture(SilksongAssetPaths.FishVfxTexture(fishCard.FishVfxId));
                break;
            case SilksongMod.Cards.HornetCurveclaw:
                GetOrBuildFrames(ThrowEffectFrames, ToolThrowEffectFps, loop: false);
                GetOrBuildFrames(CurveClawFlyFrames, ToolCurveFlyFps, loop: true);
                GetOrBuildFrames(CurveClawStickFrames, ToolCurveStickFps, loop: false);
                break;
            case SilksongMod.Cards.HornetCurvesickle:
                GetOrBuildFrames(ThrowEffectFrames, ToolThrowEffectFps, loop: false);
                GetOrBuildFrames(CurveClawUpgFlyFrames, ToolCurveFlyFps, loop: true);
                GetOrBuildFrames(CurveClawUpgStickFrames, ToolCurveStickFps, loop: false);
                break;
            // ---- Phase 3B 红色工具：按牌组轻预热对应工具多段特效序列帧 ----
            case SilksongMod.Cards.HornetShakraRing:
                GetOrBuildFrames(ThrowEffectFrames, ToolThrowEffectFps, loop: false);
                GetOrLoadSingleTexture(SilksongAssetPaths.ToolShakraRingTexture);
                break;
            case SilksongMod.Cards.HornetPimpilo:
                GetOrBuildFrames(ThrowEffectFrames, ToolThrowEffectFps, loop: false);
                GetOrBuildFrames(BombLitFrames, ToolBombLitFps, loop: false);
                GetOrBuildFrames(BombExplodeAnticFrames, ToolBombAnticFps, loop: false);
                GetOrBuildFrames(BombExplodeFrames, ToolBombExplodeFps, loop: false);
                break;
            case SilksongMod.Cards.HornetDustpilo:
                GetOrBuildFrames(ThrowEffectFrames, ToolThrowEffectFps, loop: false);
                GetOrBuildFrames(DustBombLitFrames, ToolDustBombLitFps, loop: false);
                GetOrBuildFrames(DustBombExplodeAnticFrames, ToolDustBombAnticFps, loop: false);
                GetOrBuildFrames(DustBombExplodeFrames, ToolDustBombExplodeFps, loop: false);
                break;
            case SilksongMod.Cards.HornetConchDrill:
                GetOrBuildFrames(ThrowEffectFrames, ToolThrowEffectFps, loop: false);
                GetOrBuildFrames(ConchShotFrames, ToolConchFps, loop: false);
                GetOrBuildFrames(ConchShotFrames, ToolConchFps, loop: true);
                break;
            case SilksongMod.Cards.HornetCogworkSaw:
                GetOrBuildFrames(ThrowEffectFrames, ToolThrowEffectFps, loop: false);
                GetOrBuildFrames(WheelUnfoldFrames, ToolWheelUnfoldFps, loop: false);
                GetOrBuildFrames(WheelSpinFrames, ToolWheelSpinFps, loop: true);
                GetOrBuildFrames(WheelSparksFrames, ToolWheelSparksFps, loop: false);
                break;
            case SilksongMod.Cards.HornetWebShotWeaver:
                GetOrBuildFrames(RailgunAnticFrames, ToolRailgunAnticFps, loop: false);
                GetOrBuildFrames(RailgunBeamEndFrames, ToolRailgunBeamEndFps, loop: false);
                foreach (string railgunTexture in RailgunSingleTextures)
                {
                    GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("webshot_railgun/" + railgunTexture));
                }

                break;
            case SilksongMod.Cards.HornetWebShotForge:
                GetOrBuildFrames(BombExplodeFrames, ToolBombExplodeFps, loop: false);
                GetOrLoadSingleTexture(SilksongAssetPaths.ToolWebshotBulletForgeTexture);
                break;
            case SilksongMod.Cards.HornetWebShotArchitect:
                GetOrBuildFrames(ThrowEffectFrames, ToolThrowEffectFps, loop: false);
                GetOrLoadSingleTexture(SilksongAssetPaths.ToolWebshotBulletArchitectTexture);
                break;
            // ---- Phase 3C 红色工具：按牌组轻预热对应工具多段特效序列帧 ----
            case SilksongMod.Cards.HornetDelversDrill:
                GetOrBuildFrames(ScrewImpactFrames, ToolScrewImpactFps, loop: false);
                break;
            case SilksongMod.Cards.HornetCogworkFlier:
                SilksongMod.Mechanics.HornetCogflyManager.PreloadAssets();
                break;
            case SilksongMod.Cards.HornetVoltvessel:
                GetOrBuildFrames(LightningBolaFrames, ToolLightningBolaFps, loop: true);
                GetOrBuildFrames(LightningRingFrames, ToolLightningRingFps, loop: false);
                foreach (string voltTexture in VoltBurstSingleTextures)
                {
                    GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture(voltTexture));
                }

                break;
            case SilksongMod.Cards.HornetRosaryCannon:
                GetOrBuildFrames(RosaryShotFrames, ToolRosaryShotFps, loop: false);
                GetOrBuildFrames(RosaryBreakFrames, ToolRosaryBreakFps, loop: false);
                break;
            case SilksongMod.Cards.HornetFlintslate:
                GetOrBuildFrames(FlintEffectPt1Frames, ToolFlintEffectFps, loop: false);
                GetOrBuildFrames(FlintEffectPt2Frames, ToolFlintEffectFps, loop: false);
                GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("flint_sparks.png"));
                break;
            case SilksongMod.Cards.HornetSnareSetter:
                GetOrBuildFrames(SnareLoopFrames, ToolSnareLoopFps, loop: false);
                GetOrBuildFrames(SnareLoopFrames, ToolSnareLoopFps, loop: true);
                GetOrBuildFrames(SnareGroundSymbolFrames, 1f, loop: false);
                break;
            case SilksongMod.Cards.HornetFleaBrew:
                GetOrBuildFrames(ChargeUpBurstFrames, ToolChargeUpBurstFps, loop: false);
                GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("flea_brew_bubble.png"));
                break;
            case SilksongMod.Cards.HornetPlasmiumPhial:
                GetOrBuildFrames(SyringeFlashFrames, ToolSyringeFlashFps, loop: false);
                break;
        }
    }

    // ===== 红色工具投射物 / 场景 VFX（Phase 3A & 3B 原版节奏精修） =====

    /// <summary>通用投掷出手瞬间闪光（throw_effect，3 帧 @24 FPS）。</summary>
    public static AnimatedSprite2D? PlayToolThrowEffect(Vector2 position, float scale = 0.9f, float rotationRadians = 0f)
    {
        return PlayAtPosition(
            position,
            ThrowEffectFrames,
            fps: ToolThrowEffectFps,
            scale: scale,
            rotationRadians: rotationRadians,
            loops: 1);
    }

    /// <summary>命中 / 弹射 / 受击处的短促火花闪光（复用 throw_effect 高亮帧，按小比例播放）。</summary>
    public static AnimatedSprite2D? PlayToolHitSpark(Vector2 position, float scale = 0.55f, float rotationRadians = 0f, bool? pollipTint = null)
    {
        return PlayAtPosition(
            position,
            ThrowEffectFrames,
            fps: ToolThrowEffectFps,
            scale: scale,
            rotationRadians: rotationRadians,
            loops: 1,
            pollipTint: pollipTint);
    }

    // ---- Phase 4A 蓝色工具 /【中毒】/【伏特丝】专属场景 VFX ----

    /// <summary>护佑钟触发：在大黄蜂身上 Additive 播放金钟护盾 bell_bind_appear（4 帧 @20 FPS）。</summary>
    public static AnimatedSprite2D? PlayBellBindAppear(Vector2 position, float scale = 1.05f)
    {
        return PlayAtPosition(
            position,
            BellBindFrames,
            fps: ToolBellBindFps,
            scale: scale,
            rotationRadians: 0f,
            loops: 1,
            additive: true);
    }

    /// <summary>锯齿环触发：在目标处播放原版锯齿环斩击 sawtooth_slash（8 帧 @24 FPS）。</summary>
    public static AnimatedSprite2D? PlaySawtoothSlash(Vector2 position, float scale = 1.15f)
    {
        return PlayAtPosition(
            position,
            SawtoothSlashFrames,
            fps: ToolSawtoothSlashFps,
            scale: scale,
            rotationRadians: 0f,
            loops: 1);
    }

    /// <summary>
    /// 爪镜 / 双生爪镜缚丝触发：在大黄蜂中心播放原版 Trobbio 炫光大爆裂（Additive）：
    /// ① 十字交叉 7 帧竖向爆裂（竖向 + 旋转 90° 横向，1.8×，16 FPS = 0.44s）；
    /// ② flash_round 辐射星芒环：0.45 → 2.40 急速膨胀，持续 0.48s 淡出（玫红 #FF5E8A；
    ///    <paramref name="dualLayer"/> 为 true 时错开 0.06s 叠播第二层炫紫 #C864FF 旋转扩张）；
    /// ③ flash_tall 竖向星芒强光柱：1.6× 闪耀 0.38s 淡出；
    /// ④ 24 颗玫金/紫罗兰亮片星屑向四周飞散（0.50s）。
    /// </summary>
    public static void PlayClawMirrorBurst(Vector2 position, bool dualLayer = false)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            // 1) 十字交叉巨型红粉爆光（1.8×，16 FPS 7 帧 ≈ 0.44s）。
            PlayAtPosition(
                position,
                DazzleBlastFrames,
                fps: ToolDazzleBlastFps,
                scale: DazzleMainBlastScale,
                rotationRadians: 0f,
                loops: 1,
                additive: true,
                pollipTint: false);
            PlayAtPosition(
                position,
                DazzleBlastFrames,
                fps: ToolDazzleBlastFps,
                scale: DazzleMainBlastScale,
                rotationRadians: Mathf.Pi * 0.5f,
                loops: 1,
                additive: true,
                pollipTint: false);

            // 2) 玫瑰星芒环急速膨胀（1 层玫红；≥2 层双生爪镜叠播第二层炫紫，错开 0.06s 旋转扩张）。
            SpawnDazzleRoundFlash(
                container,
                position,
                DazzleMagentaColor,
                DazzleFlashStartScale,
                DazzleFlashPeakScale,
                DazzleFlashDuration,
                delaySeconds: 0f,
                spinRadians: 0.18f,
                name: "HornetVfxDazzleFlashRound");
            if (dualLayer)
            {
                SpawnDazzleRoundFlash(
                    container,
                    position,
                    DazzleVioletColor,
                    DazzleFlashStartScale,
                    DazzleFlashPeakScale * 1.05f,
                    DazzleFlashDuration,
                    delaySeconds: DazzleFlashSecondLayerDelay,
                    spinRadians: Mathf.Tau * 0.55f,
                    name: "HornetVfxDazzleFlashRoundViolet");
            }

            // 3) 竖向星芒强光柱：1.6× 闪耀 0.38s 后淡出。
            SpawnDazzleTallFlash(container, position);

            // 4) 24 颗玫金/紫罗兰亮片星屑向四周飞散（0.50s）。
            SpawnDazzleSparkBurst(container, position);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayClawMirrorBurst 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>
    /// 爪镜 / 双生爪镜缚丝：每名受击敌人中心爆开 1 个原版 flash_round 辐射星芒环
    /// （0.35 → 1.25，持续 0.36s，玫红/<paramref name="violet"/> 时炫紫）。
    /// </summary>
    public static void PlayClawMirrorEnemyFlash(Vector2 position, bool violet = false)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            SpawnDazzleRoundFlash(
                container,
                position,
                violet ? DazzleVioletColor : DazzleMagentaColor,
                DazzleEnemyFlashStartScale,
                DazzleEnemyFlashPeakScale,
                DazzleEnemyFlashDuration,
                delaySeconds: 0f,
                spinRadians: 0f,
                name: "HornetVfxDazzleEnemyFlash");
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayClawMirrorEnemyFlash 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>flash_round（Additive）从 startScale 膨胀到 peakScale 并淡出（可延迟并旋转扩张）。</summary>
    private static void SpawnDazzleRoundFlash(
        Control container,
        Vector2 position,
        Color color,
        float startScale,
        float peakScale,
        float duration,
        float delaySeconds,
        float spinRadians,
        string name)
    {
        if (!IsValid(container))
        {
            return;
        }

        Texture2D? texture = GetOrLoadSingleTexture(SilksongAssetPaths.ToolDazzleBindRoundTexture);
        if (texture == null)
        {
            return;
        }

        float safeDuration = Mathf.Max(0.05f, duration);
        float delay = Mathf.Max(0f, delaySeconds);
        var sprite = new Sprite2D
        {
            Name = name,
            Texture = texture,
            Centered = true,
            Scale = Vector2.One * startScale,
            Modulate = new Color(color.R, color.G, color.B, 0f),
            Material = CreateAdditiveMaterial(),
        };
        container.AddChildSafely(sprite);
        if (!IsValid(sprite) || sprite.GetParent() == null)
        {
            if (IsValid(sprite))
            {
                sprite.QueueFree();
            }

            return;
        }

        sprite.GlobalPosition = position;
        float totalDuration = delay + safeDuration;
        float startRotation = sprite.Rotation;
        Tween tween = sprite.CreateTween();
        tween.TweenMethod(
                Callable.From<float>(t =>
                {
                    if (!IsValid(sprite) || sprite.IsQueuedForDeletion())
                    {
                        return;
                    }

                    float elapsed = Mathf.Clamp(t, 0f, 1f) * totalDuration;
                    if (elapsed <= delay)
                    {
                        sprite.Modulate = new Color(color.R, color.G, color.B, 0f);
                        return;
                    }

                    float p = Mathf.Clamp((elapsed - delay) / safeDuration, 0f, 1f);
                    float expandP = Mathf.Min(1f, p / 0.80f);
                    float eased = 1f - (1f - expandP) * (1f - expandP) * (1f - expandP);
                    sprite.Scale = Vector2.One * Mathf.Lerp(startScale, peakScale, eased);
                    sprite.Rotation = startRotation + spinRadians * eased;
                    float alpha = p <= 0.78f ? 1f : Mathf.Clamp(1f - (p - 0.78f) / 0.22f, 0f, 1f);
                    sprite.Modulate = new Color(color.R, color.G, color.B, color.A * alpha);
                }),
                0f,
                1f,
                totalDuration)
            .SetTrans(Tween.TransitionType.Linear);

        tween.Finished += () =>
        {
            if (IsValid(sprite) && !sprite.IsQueuedForDeletion())
            {
                sprite.QueueFree();
            }
        };
        ScheduleSafetyFree(sprite, totalDuration + 0.8f);
    }

    /// <summary>flash_tall（Additive）：1.6× 闪耀 0.38s 后淡出。</summary>
    private static void SpawnDazzleTallFlash(Control container, Vector2 position)
    {
        if (!IsValid(container))
        {
            return;
        }

        Texture2D? texture = GetOrLoadSingleTexture(SilksongAssetPaths.ToolDazzleBindTallTexture);
        if (texture == null)
        {
            return;
        }

        var sprite = new Sprite2D
        {
            Name = "HornetVfxDazzleFlashTall",
            Texture = texture,
            Centered = true,
            Scale = Vector2.One * DazzleTallScale,
            Modulate = Colors.White,
            Material = CreateAdditiveMaterial(),
        };
        container.AddChildSafely(sprite);
        if (!IsValid(sprite) || sprite.GetParent() == null)
        {
            if (IsValid(sprite))
            {
                sprite.QueueFree();
            }

            return;
        }

        sprite.GlobalPosition = position;
        Tween tween = sprite.CreateTween();
        tween.TweenMethod(
                Callable.From<float>(t =>
                {
                    if (!IsValid(sprite) || sprite.IsQueuedForDeletion())
                    {
                        return;
                    }

                    float p = Mathf.Clamp(t, 0f, 1f);
                    float alpha = p <= 0.68f ? 1f : Mathf.Clamp(1f - (p - 0.68f) / 0.32f, 0f, 1f);
                    sprite.Modulate = new Color(1f, 1f, 1f, alpha);
                }),
                0f,
                1f,
                DazzleTallDuration)
            .SetTrans(Tween.TransitionType.Linear);

        tween.Finished += () =>
        {
            if (IsValid(sprite) && !sprite.IsQueuedForDeletion())
            {
                sprite.QueueFree();
            }
        };
        ScheduleSafetyFree(sprite, DazzleTallDuration + 0.8f);
    }

    /// <summary>24 颗玫金/紫罗兰亮片星屑向四周飞散（一次性 CpuParticles2D，固定随机种子）。</summary>
    private static void SpawnDazzleSparkBurst(Control container, Vector2 position)
    {
        if (!IsValid(container))
        {
            return;
        }

        var burst = new CpuParticles2D
        {
            Name = "HornetVfxDazzleSparkBurst",
            Texture = CreateDazzleSparkTexture(),
            Material = CreateAdditiveMaterial(),
            Amount = DazzleSparkCount,
            Lifetime = DazzleSparkLifetime,
            OneShot = true,
            Explosiveness = 0.98f,
            LocalCoords = false,
            FixedFps = 30,
            UseFixedSeed = true,
            Seed = 0xDA221Eu,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Point,
            Direction = new Vector2(0f, -1f),
            Spread = 180f,
            Gravity = new Vector2(0f, 90f),
            InitialVelocityMin = 160f,
            InitialVelocityMax = 420f,
            DampingMin = 40f,
            DampingMax = 90f,
            AngularVelocityMin = -180f,
            AngularVelocityMax = 180f,
            ScaleAmountMin = 0.35f,
            ScaleAmountMax = 0.75f,
            Color = Colors.White,
            ColorInitialRamp = CreateDazzleSparkInitialRamp(),
            ColorRamp = CreateDazzleSparkFadeRamp(),
        };
        container.AddChildSafely(burst);
        if (!IsValid(burst) || burst.GetParent() == null)
        {
            if (IsValid(burst))
            {
                burst.QueueFree();
            }

            return;
        }

        burst.GlobalPosition = position;
        burst.Emitting = true;
        ScheduleSafetyFree(burst, DazzleSparkLifetime + 0.8f);
    }

    /// <summary>亮片星屑圆形柔光点贴图（运行时径向白点，按 ColorInitialRamp 着色）。</summary>
    private static Texture2D CreateDazzleSparkTexture()
    {
        var gradient = new Gradient
        {
            Offsets = [0f, 0.45f, 1f],
            Colors =
            [
                new Color(1f, 1f, 1f, 1f),
                new Color(1f, 1f, 1f, 0.72f),
                new Color(1f, 1f, 1f, 0f),
            ],
        };
        return new GradientTexture2D
        {
            Gradient = gradient,
            Width = 32,
            Height = 32,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1f, 0.5f),
        };
    }

    /// <summary>亮片初始色：玫金 #FFD98A → 玫红 #FF5E8A → 紫罗兰 #C864FF。</summary>
    private static Gradient CreateDazzleSparkInitialRamp()
    {
        return new Gradient
        {
            Offsets = [0f, 0.5f, 1f],
            Colors =
            [
                new Color(1.0f, 0.851f, 0.541f, 1f),
                new Color(1.0f, 0.369f, 0.541f, 1f),
                new Color(0.784f, 0.392f, 1.0f, 1f),
            ],
        };
    }

    /// <summary>亮片生命周期淡出渐变（前 72% 保持不透明，末段淡至透明）。</summary>
    private static Gradient CreateDazzleSparkFadeRamp()
    {
        return new Gradient
        {
            Offsets = [0f, 0.72f, 1f],
            Colors =
            [
                new Color(1f, 1f, 1f, 1f),
                new Color(1f, 1f, 1f, 1f),
                new Color(1f, 1f, 1f, 0f),
            ],
        };
    }

    /// <summary>
    /// 灵火提灯：单团灵火飞弹（19 帧 @20 FPS，Additive）：沿弧线飞向目标（013..018 循环飞行帧），
    /// 抵达后播放 000..012 爆裂帧。返回预计飞行耗时（秒）供结算对齐。
    /// </summary>
    public static float PlayToolWispFireball(
        Vector2 startPos,
        Vector2 endPos,
        float travelDuration = ToolWispDefaultTravelDuration,
        float scale = 0.72f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            LoadedFrames? fly = GetOrBuildFrames(WispFlyFrames, ToolWispFps, loop: true);
            if (fly == null)
            {
                return 0f;
            }

            float seconds = Mathf.Max(0.05f, travelDuration);
            var root = new Node2D
            {
                Name = "HornetVfxWispFireball",
                Scale = Vector2.One * scale,
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return 0f;
            }

            root.GlobalPosition = startPos;
            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = fly.Frames,
                Material = CreateAdditiveMaterial(),
            };
            root.AddChild(sprite);
            sprite.Play(new StringName(AnimationName));

            // 向上拱起的弧线飞行（纯表现层固定几何，不使用随机数）。
            float arcHeight = Mathf.Clamp((endPos - startPos).Length() * 0.22f, 40f, 140f);
            Vector2 control = (startPos + endPos) * 0.5f + new Vector2(0f, -arcHeight);

            Tween tween = root.CreateTween();
            tween.TweenMethod(
                    Callable.From<float>(progress =>
                    {
                        if (!IsValid(root) || root.IsQueuedForDeletion())
                        {
                            return;
                        }

                        float p = Mathf.Clamp(progress, 0f, 1f);
                        float u = 1f - p;
                        Vector2 pos = startPos * (u * u) + control * (2f * u * p) + endPos * (p * p);
                        Vector2 tangent = (control - startPos) * (2f * u) + (endPos - control) * (2f * p);
                        root.GlobalPosition = pos;
                        if (tangent.LengthSquared() > 0.0001f)
                        {
                            root.Rotation = tangent.Angle();
                        }
                    }),
                    0f,
                    1f,
                    seconds)
                .SetTrans(Tween.TransitionType.Linear);

            tween.Finished += () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }

                Control? impactContainer = GetCombatVfxContainer();
                if (impactContainer != null)
                {
                    PlayAtPosition(
                        endPos,
                        WispImpactFrames,
                        fps: ToolWispFps,
                        scale: scale,
                        rotationRadians: 0f,
                        loops: 1,
                        additive: true,
                        pollipTint: false);
                }
            };

            ScheduleSafetyFree(root, seconds + 1.5f);
            return seconds;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolWispFireball 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    /// <summary>花芯囊每次施加【中毒】命中时：在目标中心迸发短促紫毒微雾闪光。</summary>
    public static AnimatedSprite2D? PlayPollipMistBurst(Vector2 position, float scale = 0.85f)
    {
        AnimatedSprite2D? mist = PlayAtPosition(
            position,
            DustBombExplodeFrames,
            fps: ToolDustBombExplodeFps,
            scale: scale,
            rotationRadians: 0f,
            loops: 1,
            additive: true,
            pollipTint: false);
        if (mist != null && IsValid(mist))
        {
            mist.Modulate = new Color(0.78f, 0.42f, 1.0f, 0.9f);
        }

        return mist;
    }

    /// <summary>
    /// 伏特丝追加雷击火花：在目标处 Additive 爆发闪电电弧（复用 lightning_bola_burst/arc_0、arc_1），
    /// 短促 0.18s 缩放 + 淡出后自动销毁。
    /// </summary>
    public static void PlayVoltArcBurst(Vector2 position, float scale = 0.85f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            Texture2D? arc0 = GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("lightning_bola_burst/arc_0.png"));
            Texture2D? arc1 = GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("lightning_bola_burst/arc_1.png"));
            if (arc0 == null && arc1 == null)
            {
                return;
            }

            var root = new Node2D
            {
                Name = "HornetVfxVoltArcBurst",
                Scale = Vector2.One * Mathf.Max(0.1f, scale * 0.55f),
                Modulate = new Color(1f, 1f, 1f, 1f),
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return;
            }

            root.GlobalPosition = position;
            float[] rotations = [0f, 2.1f, 4.2f];
            float[] scales = [0.9f, 0.78f, 0.84f];
            for (int i = 0; i < rotations.Length; i++)
            {
                Texture2D? tex = (i % 2 == 0 ? arc0 : arc1) ?? arc0 ?? arc1;
                if (tex == null)
                {
                    continue;
                }

                var arc = new Sprite2D
                {
                    Name = $"Arc{i}",
                    Texture = tex,
                    Centered = true,
                    Rotation = rotations[i],
                    Scale = Vector2.One * scales[i],
                    Material = CreateAdditiveMaterial(),
                };
                root.AddChild(arc);
            }

            const float duration = 0.18f;
            Tween tween = root.CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(root, "scale", Vector2.One * Mathf.Max(0.1f, scale * 0.95f), duration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(root, "modulate:a", 0f, duration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }
            };
            ScheduleSafetyFree(root, duration + 0.8f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayVoltArcBurst 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>对指定基础颜色叠乘当前红工具作用域的【花芯囊】紫毒染色（用于显式设置 Modulate 的节点）。</summary>
    private static Color WithPollipTint(Color baseColor, bool? tintOverride = null)
    {
        bool shouldTint = tintOverride ?? HornetRedToolCard.IsPollipVisualTintActive;
        return shouldTint
            ? new Color(
                baseColor.R * PollipProjectileTint.R,
                baseColor.G * PollipProjectileTint.G,
                baseColor.B * PollipProjectileTint.B,
                baseColor.A * PollipProjectileTint.A)
            : baseColor;
    }

    /// <summary>按当前红工具出牌作用域决定是否叠加【花芯囊】紫毒染色（幂等：同一节点只染色一次）。</summary>
    private static T? TintPollip<T>(T? node, bool? tintOverride = null) where T : CanvasItem
    {
        if (node == null || !IsValid(node))
        {
            return node;
        }

        bool shouldTint = tintOverride ?? HornetRedToolCard.IsPollipVisualTintActive;
        if (!shouldTint || node.HasMeta(PollipTintMeta))
        {
            return node;
        }

        Color current = node.Modulate;
        node.Modulate = new Color(
            current.R * PollipProjectileTint.R,
            current.G * PollipProjectileTint.G,
            current.B * PollipProjectileTint.B,
            current.A * PollipProjectileTint.A);
        node.SetMeta(PollipTintMeta, true);
        return node;
    }

    // ---- Phase 3C 红色工具专属场景 VFX ----

    /// <summary>掘洞钻：钻击命中处的螺丝冲击火花（screw_impact，4 帧 @18 FPS）。</summary>
    public static AnimatedSprite2D? PlayToolDelversDrillImpact(Vector2 position, float scale = 1.15f)
    {
        return PlayAtPosition(
            position,
            ScrewImpactFrames,
            fps: ToolScrewImpactFps,
            scale: scale,
            rotationRadians: 0f,
            loops: 1);
    }

    /// <summary>
    /// 电枢球流星锤：按高抛物线抛出高速自转的双球 lightning_bola（4 帧 @20 FPS 循环，带紫电细 Line2D 拖尾，
    /// 飞行 <paramref name="travelDuration"/> 秒），返回预计飞行耗时供结算对齐（纯表现层，确定性无随机）。
    /// </summary>
    public static float PlayToolVoltvesselBola(Vector2 startPos, Vector2 endPos, float travelDuration = 0.30f, bool boosted = false)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(LightningBolaFrames, ToolLightningBolaFps, loop: true);
            if (loaded == null)
            {
                return 0f;
            }

            var root = new Node2D { Name = "HornetVfxLightningBola" };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return 0f;
            }

            float safeScale = boosted ? 0.80f : 0.66f;
            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = loaded.Frames,
                Scale = Vector2.One * safeScale,
            };
            root.AddChild(sprite);
            sprite.Play(new StringName(AnimationName));
            root.GlobalPosition = startPos;

            TintPollip(root);
            Line2D? trail = new Line2D
            {
                Name = "HornetVfxLightningTrail",
                Width = boosted ? 3.0f : 2.2f,
                DefaultColor = boosted ? new Color(0.86f, 0.62f, 1.0f, 0.9f) : new Color(0.78f, 0.48f, 1.0f, 0.78f),
                Antialiased = true,
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
            };
            container.AddChildSafely(trail);
            if (IsValid(trail) && trail.GetParent() != null)
            {
                trail.GlobalPosition = startPos;
                ScheduleSafetyFree(trail, Mathf.Max(0.05f, travelDuration) + 1.5f);
            }
            else
            {
                trail = null;
            }

            float safeDuration = Mathf.Max(0.05f, travelDuration);
            // 高抛物线：控制点抬升至起终点中点上方。
            Vector2 arcControl = (startPos + endPos) * 0.5f + new Vector2(0f, boosted ? -170f : -150f);
            Vector2 flyDelta = endPos - startPos;
            Vector2 flyDir = flyDelta.LengthSquared() > 0.0001f ? flyDelta.Normalized() : Vector2.Right;
            Vector2 perp = new(-flyDir.Y, flyDir.X);
            Tween tween = root.CreateTween();
            Line2D? capturedTrail = trail;
            tween.TweenMethod(
                    Callable.From<float>(progress =>
                    {
                        if (!IsValid(root) || root.IsQueuedForDeletion())
                        {
                            return;
                        }

                        float p = Mathf.Clamp(progress, 0f, 1f);
                        Vector2 pos = QuadraticBezier(startPos, arcControl, endPos, p);
                        root.GlobalPosition = pos;
                        // 高速自转的紫电双球（确定性角度，不使用随机数）
                        root.Rotation = p * Mathf.Tau * 3f;
                        if (capturedTrail != null && IsValid(capturedTrail))
                        {
                            Vector2 tail = pos - flyDir * Mathf.Lerp(18f, 52f, p);
                            capturedTrail.ClearPoints();
                            const int segmentCount = 5;
                            for (int i = 0; i <= segmentCount; i++)
                            {
                                float t = (float)i / segmentCount;
                                Vector2 point = tail.Lerp(pos, t);
                                if (i > 0 && i < segmentCount)
                                {
                                    float offset = Mathf.Sin(p * 34f + i * 2.1f) * 5f;
                                    point += perp * offset;
                                }

                                capturedTrail.AddPoint(point - startPos);
                            }
                        }
                    }),
                    0f,
                    1f,
                    safeDuration)
                .SetTrans(Tween.TransitionType.Linear);

            tween.Finished += () =>
            {
                if (capturedTrail != null && IsValid(capturedTrail) && !capturedTrail.IsQueuedForDeletion())
                {
                    capturedTrail.QueueFree();
                }

                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }
            };

            ScheduleSafetyFree(root, safeDuration + 1.5f);
            return safeDuration;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolVoltvesselBola 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    /// <summary>
    /// 电枢球流星锤落地：Additive 聚电环 lightning_antic_ring（3 帧 @15 FPS）在 0.18s 内急速收缩。
    /// </summary>
    public static AnimatedSprite2D? PlayToolVoltvesselAnticRing(Vector2 targetPosition, bool boosted)
    {
        float startScale = boosted ? 1.5f : 1.25f;
        float endScale = boosted ? 0.42f : 0.35f;
        AnimatedSprite2D? ring = PlayAtPosition(
            targetPosition,
            LightningRingFrames,
            fps: ToolLightningRingFps,
            scale: startScale,
            rotationRadians: 0f,
            loops: 1,
            additive: true);
        if (ring != null && IsValid(ring))
        {
            if (boosted)
            {
                ring.Modulate = WithPollipTint(new Color(0.86f, 0.94f, 1.0f, 1f));
            }
            else if (HornetRedToolCard.IsPollipVisualTintActive)
            {
                ring.Modulate = WithPollipTint(Colors.White);
            }

            Tween tween = ring.CreateTween();
            tween.TweenProperty(ring, "scale", Vector2.One * endScale, VoltAnticRingShrinkDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
        }

        return ring;
    }

    /// <summary>
    /// 电枢球紫电风暴引爆（Additive）：
    /// 球形紫电核心 sphere.png 缩放 0.4 → 1.45 脉冲后 0.28s 淡出，
    /// 叠加多角度旋转闪烁的 arc_0.png / arc_1.png 电弧（高频闪烁 0.30s）。
    /// </summary>
    public static void PlayToolVoltvesselBurst(Vector2 targetPosition, bool boosted)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            float sizeFactor = boosted ? 1.12f : 1f;

            // 1) 球形紫电核心（Additive）：0.4 → 1.45 脉冲，随后 0.28s 淡出。
            Texture2D? sphereTex = GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("lightning_bola_burst/sphere.png"));
            if (sphereTex != null)
            {
                var sphere = new Sprite2D
                {
                    Name = "HornetVfxVoltSphere",
                    Texture = sphereTex,
                    Centered = true,
                    Scale = Vector2.One * (VoltSphereStartScale * sizeFactor),
                    Material = CreateAdditiveMaterial(),
                    Modulate = WithPollipTint(boosted ? new Color(0.9f, 0.96f, 1.0f, 1f) : Colors.White),
                };

                container.AddChildSafely(sphere);
                if (IsValid(sphere) && sphere.GetParent() != null)
                {
                    sphere.GlobalPosition = targetPosition;
                    Tween tween = sphere.CreateTween();
                    tween.TweenProperty(sphere, "scale", Vector2.One * (VoltSpherePeakScale * sizeFactor), VoltSpherePulseDuration)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.Out);
                    tween.TweenInterval(VoltSphereHoldDuration);
                    tween.TweenProperty(sphere, "modulate:a", 0f, VoltSphereFadeDuration)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.In);
                    tween.Finished += () =>
                    {
                        if (IsValid(sphere) && !sphere.IsQueuedForDeletion())
                        {
                            sphere.QueueFree();
                        }
                    };
                    ScheduleSafetyFree(sphere, VoltSpherePulseDuration + VoltSphereHoldDuration + VoltSphereFadeDuration + 1.0f);
                }
            }

            // 2) 叠播多角度旋转闪烁电弧 arc_0 / arc_1（Additive，高频闪烁 0.30s）。
            Texture2D? arc0 = GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("lightning_bola_burst/arc_0.png"));
            Texture2D? arc1 = GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("lightning_bola_burst/arc_1.png"));
            if (arc0 == null && arc1 == null)
            {
                return;
            }

            var arcRoot = new Node2D { Name = "HornetVfxVoltArcs" };
            container.AddChildSafely(arcRoot);
            if (!IsValid(arcRoot) || arcRoot.GetParent() == null)
            {
                if (IsValid(arcRoot))
                {
                    arcRoot.QueueFree();
                }

                return;
            }

            TintPollip(arcRoot);
            arcRoot.GlobalPosition = targetPosition;
            float[] arcRotations = [0f, 1.05f, 2.1f, 3.14f, 4.2f, 5.24f];
            float[] arcScales = [0.88f, 1.02f, 0.94f, 1.08f, 0.9f, 0.98f];
            const int ArcCount = 6;
            Sprite2D?[] arcs = new Sprite2D?[ArcCount];
            for (int i = 0; i < ArcCount; i++)
            {
                Texture2D? tex = (i % 2 == 0 ? arc0 : arc1) ?? arc0 ?? arc1;
                if (tex == null)
                {
                    continue;
                }

                var arc = new Sprite2D
                {
                    Name = $"Arc{i}",
                    Texture = tex,
                    Centered = true,
                    Rotation = arcRotations[i],
                    Scale = Vector2.One * (arcScales[i] * sizeFactor),
                    Material = CreateAdditiveMaterial(),
                };
                arcRoot.AddChild(arc);
                arcs[i] = arc;
            }

            Tween flicker = arcRoot.CreateTween();
            int stepCount = Mathf.Max(1, Mathf.RoundToInt(VoltArcFlickerDuration / VoltArcStepDuration));
            for (int step = 0; step < stepCount; step++)
            {
                int capturedStep = step;
                flicker.TweenCallback(Callable.From(() =>
                {
                    if (!IsValid(arcRoot) || arcRoot.IsQueuedForDeletion())
                    {
                        return;
                    }

                    arcRoot.Rotation += 0.35f;
                    for (int k = 0; k < arcs.Length; k++)
                    {
                        Sprite2D? arc = arcs[k];
                        if (arc == null || !IsValid(arc))
                        {
                            continue;
                        }

                        int phase = (k + capturedStep) % 3;
                        arc.Visible = phase != 2;
                        arc.Modulate = new Color(1f, 1f, 1f, phase == 0 ? 1f : 0.55f);
                    }
                }));
                flicker.TweenInterval(VoltArcStepDuration);
            }

            flicker.TweenCallback(Callable.From(() =>
            {
                if (IsValid(arcRoot) && !arcRoot.IsQueuedForDeletion())
                {
                    arcRoot.QueueFree();
                }
            }));
            ScheduleSafetyFree(arcRoot, VoltArcFlickerDuration + 1.2f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolVoltvesselBurst 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>
    /// 念珠炮：单发红金念珠弹（rosary_shot，3 帧 @25 FPS，原图珠头朝左，水平翻转朝右，1.30×）高速飞向目标，
    /// 带淡淡暖红金 Line2D 弹道微拖尾，命中处播放 rosary_break 碎裂火花（2 帧 @15 FPS）。
    /// 返回飞行预计耗时供结算对齐。
    /// </summary>
    public static float PlayToolRosaryShot(Vector2 startPos, Vector2 endPos, float travelDuration = 0.18f, float scale = 1.30f)
    {
        return PlayProjectile(
            startPos,
            endPos,
            appearFrames: null,
            flyFrames: RosaryShotFrames,
            impactFrames: RosaryBreakFrames,
            hoverDuration: 0f,
            travelDuration: Mathf.Max(0.03f, travelDuration),
            fps: ToolRosaryShotFps,
            scale: scale,
            spriteFacesLeft: true,
            alignImpactRotation: false,
            impactFps: ToolRosaryBreakFps,
            trailColor: new Color(1.0f, 0.58f, 0.28f, 0.62f),
            trailWidth: 2.4f,
            trailLength: 30f);
    }

    /// <summary>燧石板：大黄蜂身上 Additive 叠播 Flint_Strike_Effect_Pt1 / Pt2（各 6 帧 @15 FPS）。</summary>
    public static AnimatedSprite2D? PlayToolFlintEffect(Vector2 position, bool pt2, float scale = 0.46f)
    {
        return PlayAtPosition(
            position,
            pt2 ? FlintEffectPt2Frames : FlintEffectPt1Frames,
            fps: ToolFlintEffectFps,
            scale: scale,
            rotationRadians: 0f,
            loops: 1,
            additive: true);
    }

    /// <summary>跳蚤秘酿：大黄蜂身上 Additive 叠播 Charge_Up_Burst（10 帧 @18 FPS）。</summary>
    public static AnimatedSprite2D? PlayToolChargeUpBurst(Vector2 position, float scale = 1.15f)
    {
        return PlayAtPosition(
            position,
            ChargeUpBurstFrames,
            fps: ToolChargeUpBurstFps,
            scale: scale,
            rotationRadians: 0f,
            loops: 1,
            additive: true);
    }

    /// <summary>陷阱设置器：大黄蜂前方地面展开 snare_ground_symbol.png 发光符文（停顿后淡出）。</summary>
    public static AnimatedSprite2D? PlayToolSnareGroundSymbol(
        Vector2 groundPosition,
        float scale = 0.9f,
        float holdSeconds = 1.4f,
        float fadeSeconds = 0.25f)
    {
        return PlayAtPositionHoldFade(
            groundPosition,
            SnareGroundSymbolFrames,
            fps: 1f,
            scale: scale,
            rotationRadians: 0f,
            holdSeconds: holdSeconds,
            fadeSeconds: fadeSeconds);
    }

    /// <summary>生质液瓶：大黄蜂身上 Additive 叠播淡蓝色 syringe_flash（3 帧 @15 FPS）。</summary>
    public static AnimatedSprite2D? PlayToolSyringeFlash(Vector2 position, float scale = 1.1f)
    {
        AnimatedSprite2D? flash = PlayAtPosition(
            position,
            SyringeFlashFrames,
            fps: ToolSyringeFlashFps,
            scale: scale,
            rotationRadians: 0f,
            loops: 1,
            additive: true);
        if (flash != null && IsValid(flash))
        {
            flash.Modulate = WithPollipTint(new Color(0.62f, 0.84f, 1.0f, 1f));
        }

        return flash;
    }

    /// <summary>燧石板：位置处先播 Flint_Strike_Effect_Pt1（6 帧 @15 FPS），随后紧接 Pt2（6 帧 @15 FPS）。</summary>
    public static void PlayToolFlintStrike(Vector2 position, float scale = 0.46f)
    {
        bool pollipTint = HornetRedToolCard.IsPollipVisualTintActive;
        PlayAtPosition(
            position,
            FlintPt1Frames,
            fps: ToolFlintEffectFps,
            scale: scale,
            rotationRadians: 0f,
            loops: 1,
            pollipTint: pollipTint);
        ScheduleVfxEvent(
            position,
            FlintPt1FrameCount / ToolFlintEffectFps,
            () => PlayAtPosition(
                position,
                FlintPt2Frames,
                fps: ToolFlintEffectFps,
                scale: scale,
                rotationRadians: 0f,
                loops: 1,
                pollipTint: pollipTint),
            lifetimeSeconds: 2.2f);
    }

    /// <summary>陷阱设置器 / 陷阱爆发：snare_loop（4 帧 @14 FPS）按 loops 次数循环播放。</summary>
    public static AnimatedSprite2D? PlayToolSnareEffect(Vector2 position, float scale = 1f, int loops = 1)
    {
        return PlayAtPosition(
            position,
            SnareLoopFrames,
            fps: ToolSnareLoopFps,
            scale: scale,
            rotationRadians: 0f,
            loops: Mathf.Max(1, loops));
    }

    /// <summary>
    /// 生质液瓶：目标位置先播注射器蓄力 Syringe_Antic_G（5 帧 @12 FPS），结束后紧接 Syringe_Hit_G（4 帧 @15 FPS）
    /// 与针管闪光 Syringe_Flash（3 帧 @15 FPS）。
    /// </summary>
    public static void PlayToolSyringeInject(Vector2 position, float scale = 0.46f)
    {
        bool pollipTint = HornetRedToolCard.IsPollipVisualTintActive;
        PlayAtPosition(
            position,
            SyringeAnticFrames,
            fps: ToolSyringeAnticFps,
            scale: scale,
            rotationRadians: 0f,
            loops: 1,
            pollipTint: pollipTint);
        ScheduleVfxEvent(
            position,
            5f / ToolSyringeAnticFps,
            () =>
            {
                PlayAtPosition(
                    position,
                    SyringeHitFrames,
                    fps: ToolSyringeHitFps,
                    scale: scale,
                    rotationRadians: 0f,
                    loops: 1,
                    pollipTint: pollipTint);
                PlayAtPosition(
                    position,
                    SyringeFlashFrames,
                    fps: ToolSyringeFlashFps,
                    scale: 0.85f,
                    rotationRadians: 0f,
                    loops: 1,
                    pollipTint: pollipTint);
            },
            lifetimeSeconds: 2.2f);
    }

    /// <summary>
    /// 直针：pin_fly（针尖朝左，20 FPS，1.2×，带白色速度线拖尾）高速直线飞行 0.22s →
    /// pin_thunk（20 FPS，0.20s）+ 原地微震停顿 0.15s 后淡出。
    /// </summary>
    public static float PlayToolPinProjectile(Vector2 startPos, Vector2 endPos, float travelDuration = 0.22f, float scale = 1.2f)
    {
        return PlayProjectile(
            startPos,
            endPos,
            appearFrames: null,
            flyFrames: PinFlyFrames,
            impactFrames: PinThunkFrames,
            hoverDuration: 0f,
            travelDuration: travelDuration,
            fps: ToolPinFlyFps,
            scale: scale,
            spriteFacesLeft: true,
            alignImpactRotation: true,
            impactFps: ToolPinThunkFps,
            impactHoldSeconds: 0.15f,
            impactFadeSeconds: 0.12f,
            trailColor: new Color(1f, 1f, 1f, 0.66f),
            trailWidth: 2.4f,
            trailLength: 66f);
    }

    /// <summary>
    /// 三重镖：按源码 tool_attacks.json [TriPin Ground R] 以 0° / +10° / +20° 向上扇形同时高速齐发
    /// 3 枚 tripin_fly（20 FPS，1.2×，各带白色速度线拖尾，飞行 0.22s）→ 各自抵达播 tripin_thunk（20 FPS，0.25s）
    /// + 停顿 0.15s 后淡出。
    /// </summary>
    public static float PlayToolTriPinFan(
        Vector2 startPos,
        Vector2 endPos,
        float travelDuration = 0.22f,
        float scale = 1.2f)
    {
        Vector2 delta = endPos - startPos;
        float distance = delta.Length();
        Vector2 baseDir = distance > 0.01f ? delta / distance : Vector2.Right;
        float safeTravel = Mathf.Max(0.05f, travelDuration);

        // 源码角度 0° / +10° / +20°（向上为正）；Godot y 轴向下，向上旋转取负角度。
        foreach (float angleDeg in TriPinFanAnglesDegrees)
        {
            Vector2 dir = baseDir.Rotated(-Mathf.DegToRad(angleDeg));
            Vector2 fanTarget = startPos + dir * distance;
            PlayProjectile(
                startPos,
                fanTarget,
                appearFrames: null,
                flyFrames: TriPinFlyFrames,
                impactFrames: TriPinThunkFrames,
                hoverDuration: 0f,
                travelDuration: safeTravel,
                fps: ToolPinFlyFps,
                scale: scale,
                spriteFacesLeft: true,
                alignImpactRotation: true,
                impactFps: ToolPinThunkFps,
                impactHoldSeconds: 0.15f,
                impactFadeSeconds: 0.12f,
                trailColor: new Color(1f, 1f, 1f, 0.62f),
                trailWidth: 2.2f,
                trailLength: 58f);
        }

        return safeTravel;
    }

    /// <summary>
    /// 蜇刺碎片出牌：按 ThrowVelocity=(33,17) 斜上抛 barb_fly（15 FPS，0.60×）0.27s 至前方半空，
    /// 抵达后完整播放 barb_set（14 帧 @15 FPS = 0.93s）再柔和淡出。
    /// </summary>
    public static Node2D? PlayToolBarbThrow(Vector2 startPos, Vector2 landPos, float duration = 0.27f, float scale = 0.60f)
    {
        bool pollipTint = HornetRedToolCard.IsPollipVisualTintActive;
        return PlayToolLob(
            startPos,
            landPos,
            BarbFlyFrames,
            duration,
            arcHeight: 92f,
            fps: ToolBarbFlyFps,
            scale: scale,
            spinRadians: 0f,
            onArrive: () => PlayAtPositionHoldFade(
                landPos,
                BarbSetFrames,
                fps: ToolBarbSetFps,
                scale: scale,
                rotationRadians: 0f,
                holdSeconds: 0f,
                fadeSeconds: 0.20f,
                pollipTint: pollipTint));
    }

    /// <summary>
    /// 蜇刺碎片回合末爆裂：在目标位置播放 barb_burst（12 帧 @15 FPS = 0.80s），
    /// 并同步向 6 个固定方向径向飞散 barb_splinter_fly（12 FPS）。
    /// </summary>
    public static AnimatedSprite2D? PlayToolBarbBurst(Vector2 position, float scale = 1f)
    {
        AnimatedSprite2D? burst = PlayAtPosition(
            position,
            BarbBurstFrames,
            fps: ToolBarbBurstFps,
            scale: scale,
            rotationRadians: 0f,
            loops: 1);

        foreach (float angle in BarbSplinterAngles)
        {
            Vector2 dir = new(Mathf.Cos(angle), Mathf.Sin(angle));
            PlayProjectile(
                position + dir * (18f * scale),
                position + dir * (118f * scale),
                appearFrames: null,
                flyFrames: BarbSplinterFlyFrames,
                impactFrames: null,
                hoverDuration: 0f,
                travelDuration: 0.28f,
                fps: ToolBarbSplinterFps,
                scale: 0.55f,
                spriteFacesLeft: false);
        }

        return burst;
    }

    /// <summary>
    /// 钉刺出牌：按 [Tacks R] 抛洒 3 枚 tack_fly（15 FPS，1.25×，0.27s 落地），
    /// 每枚落地播放 tack_settle（5 帧 @12 FPS = 0.42s）+ 地面停留 0.25s 后淡出。
    /// </summary>
    public static void PlayToolTackScatter(Vector2 startPos, Vector2 groundCenter, float scale = 1.25f)
    {
        bool pollipTint = HornetRedToolCard.IsPollipVisualTintActive;
        // Tack_Fly 画布 75×136 内容中心相对画布中心偏移约 (3.5, 21.5)；Tack_Settle 约 (-1.5, 12.5)。
        int count = Math.Min(TackScatterOffsets.Length, TackScatterDurations.Length);
        for (int i = 0; i < count; i++)
        {
            int index = i;
            Vector2 landing = groundCenter + TackScatterOffsets[index] * scale;
            Vector2 endpoint = landing - new Vector2(3.5f, 18f) * scale;
            Vector2 settlePos = landing + new Vector2(1.5f, -12.5f) * scale;
            float duration = TackScatterDurations[index];
            PlayToolLob(
                startPos,
                endpoint,
                TackFlyFrames,
                duration,
                arcHeight: 76f + index * 16f,
                fps: ToolTackFlyFps,
                scale: scale,
                spinRadians: 0f,
                onArrive: () => PlayAtPositionHoldFade(
                    settlePos,
                    TackSettleFrames,
                    fps: ToolTackSettleFps,
                    scale: scale,
                    rotationRadians: 0f,
                    holdSeconds: 0.25f,
                    fadeSeconds: 0.15f,
                    pollipTint: pollipTint));
        }
    }

    /// <summary>钉刺反伤触发：在目标处播放短促命中表现（复用 pin_thunk 镜像朝向，20 FPS）。</summary>
    public static AnimatedSprite2D? PlayToolTackHit(Vector2 position, float scale = 0.85f)
    {
        return PlayAtPosition(position, PinThunkFrames, fps: ToolPinThunkFps, scale: scale, rotationRadians: Mathf.Pi, loops: 1);
    }

    /// <summary>
    /// 长针：按 [Fisherpin] Speed=35（明显重于直针 60），fisherpin_fly 朝右不翻（20 FPS，1.30×，
    /// 带银色重拖尾）穿透飞行 0.34s → fisherpin_thunk（20 FPS，0.25s）+ 停顿 0.20s 后淡出。
    /// </summary>
    public static float PlayToolLongpinProjectile(Vector2 startPos, Vector2 endPos, float travelDuration = 0.34f, float scale = 1.30f)
    {
        return PlayProjectile(
            startPos,
            endPos,
            appearFrames: null,
            flyFrames: FisherpinFlyFrames,
            impactFrames: FisherpinThunkFrames,
            hoverDuration: 0f,
            travelDuration: travelDuration,
            fps: ToolFisherpinFlyFps,
            scale: scale,
            spriteFacesLeft: false,
            alignImpactRotation: true,
            impactFps: ToolFisherpinThunkFps,
            impactHoldSeconds: 0.20f,
            impactFadeSeconds: 0.12f,
            trailColor: new Color(0.86f, 0.92f, 0.98f, 0.74f),
            trailWidth: 3.8f,
            trailLength: 108f);
    }

    /// <summary>
    /// 投线器：从大黄蜂甩出带白色细丝线（Line2D）的钩针 pin_fly（1.2×）飞向目标 0.22s
    /// → 命中拉扯停顿 0.08s → 迅速卷线拉回 0.20s；卷线开始时回调 <paramref name="onReelStart"/>（播放卷线音效）。
    /// 返回总耗时（秒）。
    /// </summary>
    public static float PlayToolCastReelHook(
        Vector2 startPos,
        Vector2 endPos,
        float outboundDuration = 0.22f,
        float holdDuration = 0.08f,
        float inboundDuration = 0.20f,
        float scale = 1.2f,
        Action? onReelStart = null)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(PinFlyFrames, ToolPinFlyFps, loop: true);
            if (loaded == null)
            {
                return 0f;
            }

            var root = new HornetToolLineHookVfx
            {
                Name = "HornetVfxToolLineHook",
                HandGlobalPosition = startPos,
                Scale = Vector2.One * Mathf.Max(0.01f, scale),
            };

            // 细丝线先挂载（位于钩针下层）：每帧连接手部（固定）与钩针（移动）。
            var line = new Line2D
            {
                Name = "ThreadLine",
                Width = 2.2f,
                DefaultColor = new Color(1f, 1f, 1f, 0.85f),
                Antialiased = true,
            };
            root.AddChild(line);
            root.Line = line;

            var sprite = new AnimatedSprite2D
            {
                Name = "Hook",
                Centered = true,
                SpriteFrames = loaded.Frames,
            };
            root.AddChild(sprite);

            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return 0f;
            }

            root.GlobalPosition = startPos;
            TintPollip(root);
            sprite.Play(new StringName(AnimationName));

            float outbound = Mathf.Max(0.05f, outboundDuration);
            float hold = Mathf.Max(0f, holdDuration);
            float inbound = Mathf.Max(0.05f, inboundDuration);
            Tween tween = root.CreateTween();
            tween.TweenProperty(root, "global_position", endPos, outbound)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            if (hold > 0.001f)
            {
                tween.TweenInterval(hold);
            }

            tween.TweenProperty(root, "global_position", startPos, inbound)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }
            };

            if (onReelStart != null)
            {
                ScheduleAfter(root, outbound + hold, onReelStart);
            }

            ScheduleSafetyFree(root, outbound + hold + inbound + 1f);
            return outbound + hold + inbound;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolCastReelHook 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    /// <summary>
    /// 弧爪 / 曲镰：严格还原 ToolBoomerang.json —— 总时长 0.80s、flySpinSpeed = -2000°/s（高速回旋），
    /// 位置按原版曲线：x(t) 0→1（t=0.5, 0.40s 抵达目标最远点）→ -0.2（t=1, 0.80s 越过大黄蜂回到身后），
    /// y(t) 持续上扬（0→1，高抛弧线回旋）；t=0.40s 与 t=0.62s 各播放一次 stick（20 FPS）并对应两段伤害。
    /// </summary>
    public static float PlayToolCurveClawBoomerang(
        Vector2 startPos,
        Vector2 endPos,
        bool upgraded,
        float curveDuration = 0.80f,
        float scale = 1f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            Func<int, string> flyFrames = upgraded ? CurveClawUpgFlyFrames : CurveClawFlyFrames;
            Func<int, string> stickFrames = upgraded ? CurveClawUpgStickFrames : CurveClawStickFrames;
            LoadedFrames? loaded = GetOrBuildFrames(flyFrames, ToolCurveFlyFps, loop: true);
            if (loaded == null)
            {
                return 0f;
            }

            var root = new Node2D
            {
                Name = "HornetVfxToolBoomerang",
                Scale = Vector2.One * Mathf.Max(0.01f, scale),
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return 0f;
            }

            root.GlobalPosition = startPos;
            TintPollip(root);

            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = loaded.Frames,
            };
            root.AddChild(sprite);
            sprite.Play(new StringName(AnimationName));

            float totalDuration = Mathf.Max(0.20f, curveDuration);
            // flyOutPosition=(10,5)：x 目标为正前方目标距离，y 抬升比例 5/10 = 0.5（限制上限防止高抛出屏）。
            float dx = endPos.X - startPos.X;
            float spanX = Mathf.Abs(dx) > 1f ? dx : 360f * (endPos.X >= startPos.X ? 1f : -1f);
            float rise = Mathf.Clamp(Mathf.Abs(spanX) * 0.5f, 80f, 240f);
            Vector2 curveTarget = new(startPos.X + spanX, startPos.Y - rise);
            // Unity -2000°/s 为顺时针；Godot y 轴向下，正角度即顺时针。
            float spinRadPerSec = Mathf.DegToRad(2000f);

            Tween tween = root.CreateTween();
            tween.TweenMethod(
                    Callable.From<float>(t =>
                    {
                        if (!IsValid(root) || root.IsQueuedForDeletion())
                        {
                            return;
                        }

                        float clamped = Mathf.Clamp(t, 0f, 1f);
                        float cx = EvaluateBoomerangCurveX(clamped);
                        float cy = EvaluateBoomerangCurveY(clamped);
                        Vector2 position = new(
                            startPos.X + (curveTarget.X - startPos.X) * cx,
                            startPos.Y + (curveTarget.Y - startPos.Y) * cy);
                        root.GlobalPosition = position;
                        root.Rotation = spinRadPerSec * (clamped * totalDuration);
                    }),
                    0f,
                    1f,
                    totalDuration)
                .SetTrans(Tween.TransitionType.Linear);

            tween.Finished += () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }
            };

            // t=0.40s 首次命中、t=0.62s 回程掠过（按默认 0.80s 曲线等比缩放）各播放一次 stick（20 FPS）。
            bool pollipTint = HornetRedToolCard.IsPollipVisualTintActive;
            float firstStickTime = totalDuration * 0.5f;
            float secondStickTime = Mathf.Min(totalDuration - 0.02f, totalDuration * (0.62f / 0.80f));
            ScheduleAfter(
                root,
                firstStickTime,
                () => PlayAtPosition(endPos, stickFrames, fps: ToolCurveStickFps, scale: scale, rotationRadians: 0f, loops: 1, pollipTint: pollipTint));
            ScheduleAfter(
                root,
                secondStickTime,
                () => PlayAtPosition(endPos, stickFrames, fps: ToolCurveStickFps, scale: scale * 0.9f, rotationRadians: Mathf.DegToRad(35f), loops: 1, pollipTint: pollipTint));
            ScheduleSafetyFree(root, totalDuration + 1f);
            return totalDuration;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolCurveClawBoomerang 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    /// <summary>ToolBoomerang.json flyOutCurveX：keys (0,0,outSlope 5.055735) → (0.5,1,slope 0) → (1,-0.2,inSlope -4.9918876)。</summary>
    private static float EvaluateBoomerangCurveX(float t)
    {
        if (t <= 0f)
        {
            return 0f;
        }

        if (t <= 0.5f)
        {
            return EvaluateHermiteCurveSegment(0f, 0f, 5.055735f, 0.5f, 1f, 0f, t);
        }

        if (t <= 1f)
        {
            return EvaluateHermiteCurveSegment(0.5f, 1f, 0f, 1f, -0.2f, -4.9918876f, t);
        }

        return -0.2f;
    }

    /// <summary>ToolBoomerang.json flyOutCurveY：keys (0,0,outSlope 0) → (1,1,inSlope 0.6993534)。</summary>
    private static float EvaluateBoomerangCurveY(float t)
    {
        if (t <= 0f)
        {
            return 0f;
        }

        if (t >= 1f)
        {
            return 1f;
        }

        return EvaluateHermiteCurveSegment(0f, 0f, 0f, 1f, 1f, 0.6993534f, t);
    }

    private static float EvaluateHermiteCurveSegment(
        float t0,
        float v0,
        float outSlope0,
        float t1,
        float v1,
        float inSlope1,
        float t)
    {
        float dt = t1 - t0;
        if (Mathf.Abs(dt) < 1e-6f)
        {
            return v0;
        }

        float u = Mathf.Clamp((t - t0) / dt, 0f, 1f);
        float u2 = u * u;
        float u3 = u2 * u;
        float h00 = 2f * u3 - 3f * u2 + 1f;
        float h10 = u3 - 2f * u2 + u;
        float h01 = -2f * u3 + 3f * u2;
        float h11 = u3 - u2;
        return h00 * v0 + h10 * dt * outSlope0 + h01 * v1 + h11 * dt * inSlope1;
    }

    /// <summary>
    /// 投掷环：按 ToolRing.json speed=50 + ptRingTrail —— shakra_ring.png（1.25×）高速自转并带亮金色
    /// Line2D 轨迹拖尾，从出手点飞向第 1 目标 0.20s，之后每次折射弹跳 0.14s；每次抵达播受击火花。
    /// </summary>
    public static float PlayToolShakraRingRicochet(
        Vector2 startPos,
        IReadOnlyList<Vector2> bouncePositions,
        float firstFlightDuration = 0.20f,
        float bounceInterval = 0.14f,
        float scale = 1.25f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null || bouncePositions == null || bouncePositions.Count == 0)
        {
            return 0f;
        }

        try
        {
            Texture2D? texture = GetOrLoadSingleTexture(SilksongAssetPaths.ToolShakraRingTexture);
            if (texture == null)
            {
                return 0f;
            }

            var root = new Node2D
            {
                Name = "HornetVfxToolShakraRing",
                Scale = Vector2.One * Mathf.Max(0.01f, scale),
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return 0f;
            }

            var sprite = new Sprite2D
            {
                Name = "Sprite",
                Centered = true,
                Texture = texture,
            };
            root.AddChild(sprite);
            root.GlobalPosition = startPos;
            TintPollip(root);

            // 金色折线拖尾（对应原版 ptRingTrail）：沿实际弹射路径保留最近 14 个采样点。
            Line2D? trailLine = new Line2D
            {
                Name = "HornetVfxRingGoldTrail",
                Width = 9f,
                DefaultColor = new Color(0.98f, 0.84f, 0.55f, 0.68f),
                Antialiased = true,
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
            };
            container.AddChildSafely(trailLine);
            if (IsValid(trailLine) && trailLine.GetParent() != null)
            {
                trailLine.GlobalPosition = startPos;
            }
            else
            {
                trailLine = null;
            }

            List<Vector2> trailHistory = [startPos];
            int count = bouncePositions.Count;
            float first = Mathf.Max(0.05f, firstFlightDuration);
            float interval = Mathf.Max(0.05f, bounceInterval);
            float totalDuration = first + Mathf.Max(0, count - 1) * interval;
            float sparkScale = Mathf.Clamp(scale * 0.5f, 0.35f, 0.75f);

            Tween tween = root.CreateTween();
            tween.TweenMethod(
                    Callable.From<float>(t =>
                    {
                        if (!IsValid(root) || root.IsQueuedForDeletion())
                        {
                            return;
                        }

                        float clamped = Mathf.Clamp(t, 0f, 1f);
                        float elapsed = clamped * totalDuration;
                        Vector2 position = startPos;
                        float timeCursor = 0f;
                        for (int i = 0; i < count; i++)
                        {
                            float duration = i == 0 ? first : interval;
                            Vector2 from = i == 0 ? startPos : bouncePositions[i - 1];
                            Vector2 to = bouncePositions[i];
                            if (elapsed <= timeCursor + duration || i == count - 1)
                            {
                                float local = duration > 0.0001f
                                    ? Mathf.Clamp((elapsed - timeCursor) / duration, 0f, 1f)
                                    : 1f;
                                position = from.Lerp(to, local);
                                break;
                            }

                            timeCursor += duration;
                        }

                        root.GlobalPosition = position;
                        root.Rotation = elapsed * Mathf.Tau * 14f;

                        if (trailLine != null && IsValid(trailLine))
                        {
                            if (trailHistory.Count == 0 || (trailHistory[^1] - position).LengthSquared() > 1f)
                            {
                                trailHistory.Add(position);
                                if (trailHistory.Count > 14)
                                {
                                    trailHistory.RemoveAt(0);
                                }

                                trailLine.ClearPoints();
                                foreach (Vector2 point in trailHistory)
                                {
                                    trailLine.AddPoint(point - startPos);
                                }
                            }
                        }
                    }),
                    0f,
                    1f,
                    totalDuration)
                .SetTrans(Tween.TransitionType.Linear);

            tween.Finished += () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }

                if (trailLine != null && IsValid(trailLine) && !trailLine.IsQueuedForDeletion())
                {
                    trailLine.QueueFree();
                }
            };

            if (trailLine != null)
            {
                ScheduleSafetyFree(trailLine, totalDuration + 1.5f);
            }

            // 每次抵达弹跳点同步播放一次短促火花闪光（独立计时节点，避免与投掷环本体销毁竞态）。
            bool pollipTint = HornetRedToolCard.IsPollipVisualTintActive;
            var sparkScheduler = new Node2D { Name = "HornetVfxShakraSparkScheduler" };
            container.AddChildSafely(sparkScheduler);
            if (IsValid(sparkScheduler) && sparkScheduler.GetParent() != null)
            {
                sparkScheduler.GlobalPosition = startPos;
                for (int i = 0; i < count; i++)
                {
                    int index = i;
                    float time = i == 0 ? first : first + i * interval;
                    Vector2 position = bouncePositions[index];
                    float rotation = index * 0.55f;
                    ScheduleAfter(sparkScheduler, time, () => PlayToolHitSpark(position, sparkScale, rotation, pollipTint));
                }

                ScheduleSafetyFree(sparkScheduler, totalDuration + 1.5f);
            }

            ScheduleSafetyFree(root, totalDuration + 1f);
            return totalDuration;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolShakraRingRicochet 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    /// <summary>
    /// 爆燃囊：按 ThrowVelocity=(14,20) 高抛物线投出 bomb_lit（15 FPS，1.30×）飞行 0.38s →
    /// 抵达后先播 bomb_explode_antic（2 帧 @15 FPS = 0.13s）→ 引爆瞬间播 bomb_explode
    /// （3 帧 @20 FPS = 0.15s，1.75×）+ 短促烟尘淡出。
    /// </summary>
    public static float PlayToolPimpiloBomb(
        Vector2 startPos,
        Vector2 landingCenter,
        float duration = 0.38f,
        float scale = 1.30f)
    {
        float anticDuration = 2f / ToolBombAnticFps;
        bool pollipTint = HornetRedToolCard.IsPollipVisualTintActive;
        Node2D? root = PlayToolLob(
            startPos,
            landingCenter,
            BombLitFrames,
            duration,
            arcHeight: 210f,
            fps: ToolBombLitFps,
            scale: scale,
            spinRadians: Mathf.Pi * 1.5f,
            onArrive: () =>
            {
                PlayAtPosition(
                    landingCenter,
                    BombExplodeAnticFrames,
                    fps: ToolBombAnticFps,
                    scale: scale,
                    rotationRadians: 0f,
                    loops: 1,
                    pollipTint: pollipTint);
                ScheduleVfxEvent(
                    landingCenter,
                    anticDuration,
                    () => PlayAtPositionHoldFade(
                        landingCenter,
                        BombExplodeFrames,
                        fps: ToolBombExplodeFps,
                        scale: 1.75f,
                        rotationRadians: 0f,
                        holdSeconds: 0f,
                        fadeSeconds: 0.10f,
                        pollipTint: pollipTint));
            });
        return root != null ? Mathf.Max(0.05f, duration) + anticDuration : 0f;
    }

    /// <summary>
    /// 盐爆弹：按 ThrowVelocity=(14,20) 高抛物线投出 dust_bomb_lit（12 FPS，1.30×）飞行 0.36s →
    /// 抵达后先播 dust_bomb_explode_antic（2 帧 @15 FPS = 0.13s）→ 引爆瞬间播 dust_bomb_explode
    /// （3 帧 @20 FPS = 0.15s，1.55×）+ 短促盐雾淡出。
    /// </summary>
    public static float PlayToolDustBombLob(
        Vector2 startPos,
        Vector2 landingCenter,
        float duration = 0.36f,
        float scale = 1.30f)
    {
        float anticDuration = 2f / ToolDustBombAnticFps;
        bool pollipTint = HornetRedToolCard.IsPollipVisualTintActive;
        Node2D? root = PlayToolLob(
            startPos,
            landingCenter,
            DustBombLitFrames,
            duration,
            arcHeight: 194f,
            fps: ToolDustBombLitFps,
            scale: scale,
            spinRadians: Mathf.Pi * 1.2f,
            onArrive: () =>
            {
                PlayAtPosition(
                    landingCenter,
                    DustBombExplodeAnticFrames,
                    fps: ToolDustBombAnticFps,
                    scale: scale,
                    rotationRadians: 0f,
                    loops: 1,
                    pollipTint: pollipTint);
                ScheduleVfxEvent(
                    landingCenter,
                    anticDuration,
                    () => PlayAtPositionHoldFade(
                        landingCenter,
                        DustBombExplodeFrames,
                        fps: ToolDustBombExplodeFps,
                        scale: 1.55f,
                        rotationRadians: 0f,
                        holdSeconds: 0f,
                        fadeSeconds: 0.10f,
                        pollipTint: pollipTint));
            });
        return root != null ? Mathf.Max(0.05f, duration) + anticDuration : 0f;
    }

    /// <summary>盐蚀回合末结算：在目标处播放 dust_bomb_explode 盐雾爆裂。</summary>
    public static AnimatedSprite2D? PlayToolDustBombExplode(Vector2 position, float scale = 1.25f)
    {
        return PlayAtPosition(
            position,
            DustBombExplodeFrames,
            fps: ToolDustBombExplodeFps,
            scale: scale,
            rotationRadians: 0f,
            loops: 1);
    }

    /// <summary>
    /// 螺切刃：conch_shot（朝右不翻，18 FPS，1.30×）高速钻向主目标 0.24s →
    /// 在主目标处钻击 0.18s，同时向每个弹射目标射出锐角弹射螺钻（每发 0.18s）；
    /// 主目标与弹射目标受击处各播放火花闪光。
    /// </summary>
    public static float PlayToolConchDrill(
        Vector2 startPos,
        Vector2 primaryTarget,
        IReadOnlyList<Vector2>? ricochetTargets,
        float mainFlightDuration = 0.24f,
        float spinDuration = 0.18f,
        float ricochetFlightDuration = 0.18f,
        float scale = 1.30f)
    {
        float safeFlight = Mathf.Max(0.06f, mainFlightDuration);
        float safeSpin = Mathf.Max(0.06f, spinDuration);
        float safeRicochetFlight = Mathf.Max(0.06f, ricochetFlightDuration);
        bool pollipTint = HornetRedToolCard.IsPollipVisualTintActive;
        List<Vector2> targets = [];
        if (ricochetTargets != null)
        {
            foreach (Vector2 target in ricochetTargets)
            {
                targets.Add(target);
            }
        }

        PlayProjectile(
            startPos,
            primaryTarget,
            appearFrames: null,
            flyFrames: ConchShotFrames,
            impactFrames: null,
            hoverDuration: 0f,
            travelDuration: safeFlight,
            fps: ToolConchFps,
            scale: scale,
            spriteFacesLeft: false,
            onArrive: () =>
            {
                PlayToolHitSpark(primaryTarget, 0.72f, rotationRadians: 0f, pollipTint: pollipTint);
                PlayToolConchSpin(primaryTarget, safeSpin, scale * 0.92f, pollipTint);
                foreach (Vector2 destination in targets)
                {
                    Vector2 targetPosition = destination;
                    PlayProjectile(
                        primaryTarget,
                        targetPosition,
                        appearFrames: null,
                        flyFrames: ConchShotFrames,
                        impactFrames: null,
                        hoverDuration: 0f,
                        travelDuration: safeRicochetFlight,
                        fps: ToolConchFps,
                        scale: scale * 0.86f,
                        spriteFacesLeft: false,
                        onArrive: () => PlayToolHitSpark(targetPosition, 0.62f, rotationRadians: 0.5f, pollipTint: pollipTint),
                        pollipTint: pollipTint);
                }
            },
            pollipTint: pollipTint);

        return safeFlight + Mathf.Max(safeSpin, targets.Count > 0 ? safeRicochetFlight : 0f);
    }

    /// <summary>螺切刃抵达主目标后的钻击表现（conch_shot 旋转约 0.18s 后销毁）。</summary>
    public static Node2D? PlayToolConchSpin(Vector2 position, float duration = 0.18f, float scale = 1.2f, bool? pollipTint = null)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(ConchShotFrames, ToolConchFps, loop: true);
            if (loaded == null)
            {
                return null;
            }

            float safeDuration = Mathf.Max(0.06f, duration);
            var root = new Node2D
            {
                Name = "HornetVfxConchSpin",
                Scale = Vector2.One * Mathf.Max(0.01f, scale),
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return null;
            }

            root.GlobalPosition = position;
            TintPollip(root, pollipTint);
            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = loaded.Frames,
            };
            root.AddChild(sprite);
            sprite.Play(new StringName(AnimationName));

            Tween tween = root.CreateTween();
            tween.TweenProperty(root, "rotation", root.Rotation + Mathf.Tau * 3.2f, safeDuration)
                .SetTrans(Tween.TransitionType.Linear);
            tween.Finished += () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }
            };

            ScheduleSafetyFree(root, safeDuration + 1f);
            return root;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolConchSpin 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    /// <summary>机轮刃出手展开：Wheel_Unfold 16 帧 @50 FPS = 0.32s（1.25×），原版真实展开速度。</summary>
    public static AnimatedSprite2D? PlayToolWheelUnfold(Vector2 position, float duration = 0.32f, float scale = 1.25f)
    {
        AnimatedSprite2D? sprite = PlayAtPositionHoldFade(
            position,
            WheelUnfoldFrames,
            fps: ToolWheelUnfoldFps,
            scale: scale,
            rotationRadians: 0f,
            holdSeconds: 0f,
            fadeSeconds: 0.05f);
        return sprite;
    }

    /// <summary>
    /// 机轮刃：wheel_spin（15 FPS，1.30×）冲入敌阵碾压 0.42s，沿途持续喷射 wheel_sparks（20 FPS）。
    /// </summary>
    public static float PlayToolCogworkWheel(Vector2 startPos, Vector2 enemyCenter, float duration = 0.42f, float scale = 1.30f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(WheelSpinFrames, ToolWheelSpinFps, loop: true);
            if (loaded == null)
            {
                return 0f;
            }

            float safeDuration = Mathf.Max(0.1f, duration);
            var root = new Node2D
            {
                Name = "HornetVfxToolCogworkWheel",
                Scale = Vector2.One * Mathf.Max(0.01f, scale),
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return 0f;
            }

            root.GlobalPosition = startPos;
            TintPollip(root);
            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = loaded.Frames,
            };
            root.AddChild(sprite);
            sprite.Play(new StringName(AnimationName));

            Tween tween = root.CreateTween();
            tween.TweenProperty(root, "global_position", enemyCenter, safeDuration)
                .SetTrans(Tween.TransitionType.Linear);
            tween.Finished += () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }
            };
            ScheduleSafetyFree(root, safeDuration + 1f);

            // 沿途持续喷射火花（确定性固定节奏与轻微上下错落，不使用随机数）。
            bool pollipTint = HornetRedToolCard.IsPollipVisualTintActive;
            float[] fractions = [0.16f, 0.36f, 0.56f, 0.76f, 0.94f];
            float[] yOffsets = [-12f, 12f, -8f, 14f, 0f];
            var sparkScheduler = new Node2D { Name = "HornetVfxWheelSparkScheduler" };
            container.AddChildSafely(sparkScheduler);
            if (IsValid(sparkScheduler) && sparkScheduler.GetParent() != null)
            {
                sparkScheduler.GlobalPosition = startPos;
                for (int i = 0; i < fractions.Length; i++)
                {
                    int index = i;
                    float fraction = fractions[index];
                    Vector2 sparkPos = startPos.Lerp(enemyCenter, fraction) + new Vector2(0f, yOffsets[index]);
                    float rotation = index % 2 == 0 ? 0f : Mathf.Pi;
                    ScheduleAfter(sparkScheduler, safeDuration * fraction, () => PlayAtPosition(
                        sparkPos,
                        WheelSparksFrames,
                        fps: ToolWheelSparksFps,
                        scale: 1.12f,
                        rotationRadians: rotation,
                        loops: 1,
                        pollipTint: pollipTint));
                }

                ScheduleSafetyFree(sparkScheduler, safeDuration + 1.5f);
            }

            return safeDuration;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolCogworkWheel 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    /// <summary>原版磁轨炮发光层统一使用的 Additive 混合材质（黑底发光叠加）。</summary>
    private static CanvasItemMaterial CreateAdditiveMaterial()
    {
        return new CanvasItemMaterial
        {
            BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
        };
    }

    /// <summary>
    /// 编织者丝弹 0.00s→0.44s 枪口聚能蓄力环（webshot_railgun/antic_00..07.png，8 帧 @18 FPS，Additive）。
    /// </summary>
    public static AnimatedSprite2D? PlayToolWebShotRailgunAntic(Vector2 muzzlePos)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(RailgunAnticFrames, ToolRailgunAnticFps, loop: false);
            if (loaded == null)
            {
                return null;
            }

            var sprite = new AnimatedSprite2D
            {
                Name = "HornetVfxRailgunAntic",
                Centered = true,
                SpriteFrames = loaded.Frames,
                Material = CreateAdditiveMaterial(),
            };
            container.AddChildSafely(sprite);
            if (!IsValid(sprite) || sprite.GetParent() == null)
            {
                if (IsValid(sprite))
                {
                    sprite.QueueFree();
                }

                return null;
            }

            TintPollip(sprite);
            sprite.GlobalPosition = muzzlePos;
            sprite.Play(new StringName(AnimationName));
            sprite.AnimationFinished += () =>
            {
                if (IsValid(sprite) && !sprite.IsQueuedForDeletion())
                {
                    sprite.QueueFree();
                }
            };
            float duration = loaded.FrameCount / ToolRailgunAnticFps;
            ScheduleSafetyFree(sprite, duration + 1f);
            return sprite;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolWebShotRailgunAntic 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 编织者丝弹 0.44s 开火瞬间 5 层原版磁轨炮演出（全发光层 Additive）：
    /// ① 枪口先古符文月牙闪光 rune_flash（0.7→1.25 / 0.24s 淡出）+ 枪口前冲冲击波 impact_0（0.18s 淡出）；
    /// ② 主磁轨光束 beam_trail（左端锚定 muzzlePos，严格水平向右拉伸到 beamEndX，
    ///    scale.y 1.5→0.9 保持 0.14s 后缩至 0 淡出）+ 细亮白核心线；
    /// ③ 沿同一水平线播 beam_end_00..04（18 FPS）丝线消散；
    /// ④ 每名存活敌人中心叠播 impact_1 / impact_2 贯穿爆裂（0.22s 淡出）。
    /// </summary>
    public static void PlayToolWebShotWeaverRailgun(Vector2 muzzlePos, float beamEndX, IReadOnlyList<Vector2>? enemyCenters)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            float spanX = Mathf.Max(60f, beamEndX - muzzlePos.X);
            SpawnRailgunRuneFlash(container, muzzlePos);
            SpawnRailgunMuzzleImpact(container, muzzlePos);
            SpawnRailgunBeamTrail(container, muzzlePos, spanX);
            SpawnRailgunCoreLine(container, muzzlePos, spanX);
            SpawnRailgunBeamEnd(container, muzzlePos);
            SpawnRailgunEnemyImpacts(container, enemyCenters);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolWebShotWeaverRailgun 失败（已忽略）: {ex.Message}");
        }
    }

    private static void SpawnRailgunRuneFlash(Control container, Vector2 muzzlePos)
    {
        Texture2D? texture = GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("webshot_railgun/rune_flash.png"));
        if (texture == null)
        {
            return;
        }

        var sprite = new Sprite2D
        {
            Name = "HornetVfxRailgunRuneFlash",
            Centered = true,
            Texture = texture,
            Scale = Vector2.One * 0.7f,
            Material = CreateAdditiveMaterial(),
        };
        container.AddChildSafely(sprite);
        if (!IsValid(sprite) || sprite.GetParent() == null)
        {
            if (IsValid(sprite))
            {
                sprite.QueueFree();
            }

            return;
        }

        TintPollip(sprite);
        sprite.GlobalPosition = muzzlePos;
        const float duration = 0.24f;
        Tween tween = sprite.CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(sprite, "scale", Vector2.One * 1.25f, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "modulate:a", 0f, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        tween.Finished += () =>
        {
            if (IsValid(sprite) && !sprite.IsQueuedForDeletion())
            {
                sprite.QueueFree();
            }
        };
        ScheduleSafetyFree(sprite, duration + 1f);
    }

    private static void SpawnRailgunMuzzleImpact(Control container, Vector2 muzzlePos)
    {
        Texture2D? texture = GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("webshot_railgun/impact_0.png"));
        if (texture == null)
        {
            return;
        }

        // 前冲冲击波左端（爆发源）锚定在枪口，右向射线沿枪口水平线前冲。
        const float scale = 0.9f;
        var sprite = new Sprite2D
        {
            Name = "HornetVfxRailgunImpact0",
            Centered = false,
            Texture = texture,
            Scale = Vector2.One * scale,
            Material = CreateAdditiveMaterial(),
        };
        container.AddChildSafely(sprite);
        if (!IsValid(sprite) || sprite.GetParent() == null)
        {
            if (IsValid(sprite))
            {
                sprite.QueueFree();
            }

            return;
        }

        TintPollip(sprite);
        sprite.GlobalPosition = muzzlePos + new Vector2(0f, -texture.GetHeight() * scale * 0.5f);
        const float duration = 0.18f;
        Tween tween = sprite.CreateTween();
        tween.TweenProperty(sprite, "modulate:a", 0f, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        tween.Finished += () =>
        {
            if (IsValid(sprite) && !sprite.IsQueuedForDeletion())
            {
                sprite.QueueFree();
            }
        };
        ScheduleSafetyFree(sprite, duration + 1f);
    }

    private static void SpawnRailgunBeamTrail(Control container, Vector2 muzzlePos, float spanX)
    {
        Texture2D? texture = GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("webshot_railgun/beam_trail.png"));
        if (texture == null)
        {
            return;
        }

        var root = new Node2D { Name = "HornetVfxRailgunBeamTrail" };
        container.AddChildSafely(root);
        if (!IsValid(root) || root.GetParent() == null)
        {
            if (IsValid(root))
            {
                root.QueueFree();
            }

            return;
        }

        root.GlobalPosition = muzzlePos;
        TintPollip(root);
        var sprite = new Sprite2D
        {
            Name = "Sprite",
            Centered = false,
            Texture = texture,
            Position = new Vector2(0f, -texture.GetHeight() * 0.5f),
            Material = CreateAdditiveMaterial(),
        };
        root.AddChild(sprite);

        float scaleX = spanX / Mathf.Max(1f, texture.GetWidth());
        root.Scale = new Vector2(scaleX, 1.5f);
        Tween tween = root.CreateTween();
        tween.TweenProperty(root, "scale", new Vector2(scaleX, 0.9f), 0.06f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenInterval(0.14f);
        tween.TweenProperty(root, "scale", new Vector2(scaleX, 0f), 0.10f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        tween.Parallel().TweenProperty(root, "modulate:a", 0f, 0.10f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        tween.Finished += () =>
        {
            if (IsValid(root) && !root.IsQueuedForDeletion())
            {
                root.QueueFree();
            }
        };
        ScheduleSafetyFree(root, 1.5f);
    }

    private static void SpawnRailgunCoreLine(Control container, Vector2 muzzlePos, float spanX)
    {
        var root = new Node2D { Name = "HornetVfxRailgunCore" };
        container.AddChildSafely(root);
        if (!IsValid(root) || root.GetParent() == null)
        {
            if (IsValid(root))
            {
                root.QueueFree();
            }

            return;
        }

        root.GlobalPosition = muzzlePos;
        TintPollip(root);
        Line2D core = CreateBeamLine("Core", 4.5f, new Color(1f, 1f, 1f, 0.92f), new Vector2(spanX, 0f));
        core.Material = CreateAdditiveMaterial();
        root.AddChild(core);

        Tween tween = root.CreateTween();
        tween.TweenInterval(0.20f);
        tween.TweenProperty(root, "modulate:a", 0f, 0.10f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        tween.Finished += () =>
        {
            if (IsValid(root) && !root.IsQueuedForDeletion())
            {
                root.QueueFree();
            }
        };
        ScheduleSafetyFree(root, 1.5f);
    }

    private static void SpawnRailgunBeamEnd(Control container, Vector2 muzzlePos)
    {
        LoadedFrames? loaded = GetOrBuildFrames(RailgunBeamEndFrames, ToolRailgunBeamEndFps, loop: false);
        if (loaded == null)
        {
            return;
        }

        Texture2D? firstFrame = loaded.Frames.GetFrameTexture(new StringName(AnimationName), 0);
        if (firstFrame == null)
        {
            return;
        }

        var root = new Node2D { Name = "HornetVfxRailgunBeamEnd" };
        container.AddChildSafely(root);
        if (!IsValid(root) || root.GetParent() == null)
        {
            if (IsValid(root))
            {
                root.QueueFree();
            }

            return;
        }

        root.GlobalPosition = muzzlePos;
        TintPollip(root);
        var sprite = new AnimatedSprite2D
        {
            Name = "Sprite",
            Centered = true,
            SpriteFrames = loaded.Frames,
            Position = new Vector2(firstFrame.GetWidth() * 0.5f, 0f),
            Material = CreateAdditiveMaterial(),
        };
        root.AddChild(sprite);
        sprite.Play(new StringName(AnimationName));
        sprite.AnimationFinished += () =>
        {
            if (IsValid(root) && !root.IsQueuedForDeletion())
            {
                root.QueueFree();
            }
        };
        float duration = loaded.FrameCount / ToolRailgunBeamEndFps;
        ScheduleSafetyFree(root, duration + 1f);
    }

    private static void SpawnRailgunEnemyImpacts(Control container, IReadOnlyList<Vector2>? enemyCenters)
    {
        if (enemyCenters == null || enemyCenters.Count == 0)
        {
            return;
        }

        Texture2D? impact1 = GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("webshot_railgun/impact_1.png"));
        Texture2D? impact2 = GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("webshot_railgun/impact_2.png"));
        for (int i = 0; i < enemyCenters.Count; i++)
        {
            Texture2D? texture = i % 2 == 0 ? impact1 : impact2;
            if (texture == null)
            {
                continue;
            }

            var sprite = new Sprite2D
            {
                Name = "HornetVfxRailgunEnemyImpact",
                Centered = true,
                Texture = texture,
                Scale = Vector2.One * 0.85f,
                Rotation = i % 2 == 0 ? 0f : 0.35f,
                Material = CreateAdditiveMaterial(),
            };
            container.AddChildSafely(sprite);
            if (!IsValid(sprite) || sprite.GetParent() == null)
            {
                if (IsValid(sprite))
                {
                    sprite.QueueFree();
                }

                continue;
            }

            sprite.GlobalPosition = enemyCenters[i];
            TintPollip(sprite);
            const float duration = 0.22f;
            Tween tween = sprite.CreateTween();
            tween.TweenProperty(sprite, "modulate:a", 0f, duration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(sprite) && !sprite.IsQueuedForDeletion())
                {
                    sprite.QueueFree();
                }
            };
            ScheduleSafetyFree(sprite, duration + 1f);
        }
    }

    private static Line2D CreateBeamLine(string name, float width, Color color, Vector2 delta)
    {
        var line = new Line2D
        {
            Name = name,
            Width = width,
            DefaultColor = color,
            Antialiased = true,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
        };
        line.AddPoint(Vector2.Zero);
        line.AddPoint(delta);
        return line;
    }

    /// <summary>
    /// 熔炉之女丝弹：webshot_bullet_forge（朝右，1.35×，速度 45）重型炮弹飞行 0.24s 轰击单体，
    /// 命中时引爆 Bomb_Explode（20 FPS，1.2×）。
    /// </summary>
    public static float PlayToolWebShotForgeBullet(
        Vector2 startPos,
        Vector2 endPos,
        float travelDuration = 0.24f,
        float scale = 1.35f,
        float impactScale = 1.2f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            Texture2D? texture = GetOrLoadSingleTexture(SilksongAssetPaths.ToolWebshotBulletForgeTexture);
            if (texture == null)
            {
                return 0f;
            }

            var root = new Node2D
            {
                Name = "HornetVfxWebShotForgeBullet",
                Scale = Vector2.One * Mathf.Max(0.01f, scale),
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return 0f;
            }

            bool pollipTint = HornetRedToolCard.IsPollipVisualTintActive;
            TintPollip(root);
            var sprite = new Sprite2D
            {
                Name = "Sprite",
                Centered = true,
                Texture = texture,
            };
            root.AddChild(sprite);
            root.GlobalPosition = startPos;
            Vector2 delta = endPos - startPos;
            if (delta.LengthSquared() > 0.0001f)
            {
                // 炮弹贴图尖端朝右，旋转直接对齐飞行方向。
                root.Rotation = delta.Angle();
            }

            float safeDuration = Mathf.Max(0.04f, travelDuration);
            Tween tween = root.CreateTween();
            tween.TweenProperty(root, "global_position", endPos, safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }

                PlayAtPosition(
                    endPos,
                    BombExplodeFrames,
                    fps: ToolBombExplodeFps,
                    scale: impactScale,
                    rotationRadians: 0f,
                    loops: 1,
                    pollipTint: pollipTint);
            };

            ScheduleSafetyFree(root, safeDuration + 1f);
            return safeDuration;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolWebShotForgeBullet 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    /// <summary>
    /// 建筑师丝弹：错开 0.08s 连续三连射 webshot_bullet_architect（朝右，1.30×，每发飞行 0.20s），
    /// 3 发依次击中目标并各触发一次受击火花；返回齐射总时长。
    /// </summary>
    public static float PlayToolWebShotArchitectVolley(
        Vector2 startPos,
        Vector2 endPos,
        int count = 3,
        float travelDuration = 0.20f,
        float scale = 1.30f,
        float stagger = 0.08f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            Texture2D? texture = GetOrLoadSingleTexture(SilksongAssetPaths.ToolWebshotBulletArchitectTexture);
            if (texture == null)
            {
                return 0f;
            }

            int shots = Mathf.Max(1, count);
            float safeStagger = Mathf.Max(0.01f, stagger);
            float safeTravel = Mathf.Max(0.03f, travelDuration);
            Vector2 delta = endPos - startPos;
            float rotation = delta.LengthSquared() > 0.0001f ? delta.Angle() : 0f;
            float[] offsets = [-10f, 0f, 10f];

            var holder = new Node2D { Name = "HornetVfxWebShotArchitectVolley" };
            container.AddChildSafely(holder);
            if (!IsValid(holder) || holder.GetParent() == null)
            {
                if (IsValid(holder))
                {
                    holder.QueueFree();
                }

                return 0f;
            }

            holder.GlobalPosition = startPos;
            bool pollipTint = HornetRedToolCard.IsPollipVisualTintActive;
            TintPollip(holder, pollipTint);
            for (int i = 0; i < shots; i++)
            {
                int index = i;
                Vector2 offset = new(0f, offsets[index % offsets.Length]);
                Vector2 hitPosition = endPos + offset;
                float hitRotation = index * 0.6f;
                float delay = index * safeStagger;
                ScheduleAfter(holder, delay, () => SpawnSingleTextureProjectile(
                    container,
                    texture,
                    startPos + offset,
                    hitPosition,
                    rotation,
                    safeTravel,
                    scale,
                    () => PlayToolHitSpark(hitPosition, 0.58f, hitRotation, pollipTint),
                    pollipTint));
            }

            float total = (shots - 1) * safeStagger + safeTravel;
            ScheduleSafetyFree(holder, total + 1f);
            return total;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolWebShotArchitectVolley 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    private static void SpawnSingleTextureProjectile(
        Control container,
        Texture2D texture,
        Vector2 start,
        Vector2 end,
        float rotationRadians,
        float travelDuration,
        float scale,
        Action? onHit = null,
        bool? pollipTint = null)
    {
        if (!IsValid(container))
        {
            return;
        }

        try
        {
            var root = new Node2D
            {
                Name = "HornetVfxWebShotBullet",
                Scale = Vector2.One * Mathf.Max(0.01f, scale),
                Rotation = rotationRadians,
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return;
            }

            TintPollip(root, pollipTint);
            var sprite = new Sprite2D
            {
                Name = "Sprite",
                Centered = true,
                Texture = texture,
            };
            root.AddChild(sprite);
            root.GlobalPosition = start;

            float safeDuration = Mathf.Max(0.03f, travelDuration);
            Tween tween = root.CreateTween();
            tween.TweenProperty(root, "global_position", end, safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.Finished += () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }

                onHit?.Invoke();
            };

            ScheduleSafetyFree(root, safeDuration + 1f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnSingleTextureProjectile 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>通用抛物线 VFX：从 startPos 沿上凸抛物线飞至 endPos，抵达时回调 onArrive，结束后自动销毁。</summary>
    private static Node2D? PlayToolLob(
        Vector2 startPos,
        Vector2 endPos,
        Func<int, string> frames,
        float duration,
        float arcHeight,
        float fps,
        float scale,
        float spinRadians,
        Action? onArrive)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(frames, fps, loop: false);
            if (loaded == null)
            {
                return null;
            }

            var root = new Node2D
            {
                Name = "HornetVfxToolLob",
                Scale = Vector2.One * Mathf.Max(0.01f, scale),
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return null;
            }

            root.GlobalPosition = startPos;
            TintPollip(root);
            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = loaded.Frames,
            };
            root.AddChild(sprite);
            sprite.Play(new StringName(AnimationName));

            float safeDuration = Mathf.Max(0.05f, duration);
            Tween tween = root.CreateTween();
            tween.TweenMethod(
                    Callable.From<float>(t =>
                    {
                        if (!IsValid(root) || root.IsQueuedForDeletion())
                        {
                            return;
                        }

                        float clamped = Mathf.Clamp(t, 0f, 1f);
                        Vector2 position = startPos + (endPos - startPos) * clamped;
                        position.Y -= arcHeight * 4f * clamped * (1f - clamped);
                        root.GlobalPosition = position;
                        if (spinRadians != 0f)
                        {
                            root.Rotation = spinRadians * clamped;
                        }
                    }),
                    0f,
                    1f,
                    safeDuration)
                .SetTrans(Tween.TransitionType.Linear);
            tween.Finished += () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }

                onArrive?.Invoke();
            };

            ScheduleSafetyFree(root, safeDuration + 1f);
            return root;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolLob 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    private static Vector2 QuadraticBezier(Vector2 p0, Vector2 p1, Vector2 p2, float t)
    {
        float u = 1f - t;
        return u * u * p0 + 2f * u * t * p1 + t * t * p2;
    }

    /// <summary>轻预热女巫缚丝原版黑藤甩抽序列帧（11 帧 @20 FPS，CacheMode.Reuse）。</summary>
    public static void PreloadWitchBindVfx()
    {
        GetOrBuildFrames(WitchBindFlailFrames, WitchBindFlailFps, loop: false);
    }

    /// <summary>
    /// 女巫纹章【缚丝】黑藤甩抽：仅在突进到位后的实际世界坐标 <paramref name="burstOrigin"/>
    /// 干净利落地播放 1 份原版 11 帧 flail_00..10（20 FPS，总长 0.55s，紧凑缩放 0.84f），
    /// 播完自动销毁；不额外生成触须、光晕、冲击环或敌人叠层特效。
    /// </summary>
    public static AnimatedSprite2D? PlayWitchBindVineBurst(Vector2 burstOrigin)
    {
        return PlayAtPosition(
            burstOrigin,
            WitchBindFlailFrames,
            fps: WitchBindFlailFps,
            scale: WitchBindFlailScale);
    }

    /// <summary>轻预热纹章攻击敌人刀光序列帧（按 <see cref="PlayCrestSlashOnTarget"/> 的每帧停留时长缓存）。</summary>
    public static void PreloadCrestSlashVfx(string? vfxName, float frameDuration = 0.075f)
    {
        if (string.IsNullOrWhiteSpace(vfxName))
        {
            return;
        }

        float fps = 1f / Mathf.Max(0.01f, frameDuration);
        GetOrBuildFrames(
            idx => SilksongAssetPaths.HornetCombatVfxFrame(vfxName, idx),
            fps,
            loop: false);
    }

    /// <summary>
    /// 纹章攻击专属刀光在敌人身上高清爆发：全部原版刀光均朝左，固定 FlipH=true 朝右；
    /// 挂载至 CombatVfxContainer 且 ZIndex=20，按 frameDuration 每帧清晰停留并让最后一帧淡出，
    /// 播完自动 QueueFree 并带安全自毁兜底。
    /// </summary>
    public static void PlayCrestSlashOnTarget(
        Vector2 targetCenter,
        string vfxName,
        float scale = 1.25f,
        float frameDuration = 0.075f,
        float fadeOutDuration = 0.08f,
        Vector2? offset = null,
        float rotationDeg = 0f,
        Color? tint = null)
    {
        if (string.IsNullOrWhiteSpace(vfxName))
        {
            return;
        }

        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            float safeFrameDuration = Mathf.Max(0.01f, frameDuration);
            float safeFadeDuration = Mathf.Max(0.01f, fadeOutDuration);
            float fps = 1f / safeFrameDuration;
            LoadedFrames? loaded = GetOrBuildFrames(
                idx => SilksongAssetPaths.HornetCombatVfxFrame(vfxName, idx),
                fps,
                loop: false);
            if (loaded == null || loaded.FrameCount <= 0)
            {
                return;
            }

            var root = new Node2D
            {
                Name = "HornetVfxCrestSlash",
                ZIndex = 20,
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return;
            }

            root.GlobalPosition = targetCenter + (offset ?? Vector2.Zero);
            root.Rotation = Mathf.DegToRad(rotationDeg);
            root.Scale = Vector2.One * Mathf.Max(0.01f, scale);

            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                FlipH = true,
                SpriteFrames = loaded.Frames,
                Modulate = tint ?? Colors.White,
            };
            root.AddChild(sprite);
            sprite.Play(new StringName(AnimationName));

            float visibleDuration = loaded.FrameCount * safeFrameDuration;
            Tween tween = root.CreateTween();
            tween.TweenInterval(visibleDuration);
            tween.TweenProperty(sprite, "modulate:a", 0f, safeFadeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }
            };

            ScheduleSafetyFree(root, visibleDuration + safeFadeDuration + 0.5f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayCrestSlashOnTarget 失败（已忽略） {vfxName}: {ex.Message}");
        }
    }

    /// <summary>
    /// 萨满纹章攻击远程墨蓝月牙剑气：8 帧 crest_shaman_wave（30 FPS，FlipH=true 朝右），
    /// 从大黄蜂前方疾飞至目标中心并轻微放大，到达后淡出；返回飞行耗时（秒）。
    /// </summary>
    public static float PlayShamanSlashWave(
        Vector2 origin,
        Vector2 targetCenter,
        float scale = 1.35f,
        float travelDuration = 0.26f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(ShamanWaveFrames, ShamanWaveFps, loop: false);
            if (loaded == null)
            {
                return 0f;
            }

            Vector2 delta = targetCenter - origin;
            if (delta.LengthSquared() <= 0.0001f)
            {
                return 0f;
            }

            float safeScale = Mathf.Max(0.1f, scale);
            float safeTravel = Mathf.Max(0.05f, travelDuration);

            var root = new Node2D { Name = "HornetVfxShamanSlashWave" };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return 0f;
            }

            root.GlobalPosition = origin;
            root.Rotation = delta.Angle();
            root.Scale = Vector2.One * safeScale;

            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = loaded.Frames,
                FlipH = true,
            };
            root.AddChild(sprite);
            sprite.Play(new StringName(AnimationName));

            Tween tween = root.CreateTween().SetParallel(true);
            tween.TweenProperty(root, "global_position", targetCenter, safeTravel)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(root, "scale", Vector2.One * (safeScale * 1.12f), safeTravel)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(sprite, "modulate:a", 0f, 0.12f)
                .SetDelay(safeTravel)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);

            ScheduleSafetyFree(root, safeTravel + 0.35f);
            return safeTravel;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayShamanSlashWave 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    /// <summary>
    /// 萨满纹章蓄力斩原地发射的超大墨蓝水平圆盘剑气波：9 帧 charge_shaman_disc_vfx（30 FPS，FlipH=true 朝右），
    /// 从大黄蜂前方沿目标方向疾飞 0.26s 贯穿敌人后淡出并自动销毁；返回飞行耗时（秒）。
    /// </summary>
    public static float PlayShamanChargeDisc(Vector2 origin, Vector2 targetCenter)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(ShamanChargeDiscFrames, ShamanChargeDiscFps, loop: false);
            if (loaded == null)
            {
                return 0f;
            }

            Vector2 delta = targetCenter - origin;
            if (delta.LengthSquared() <= 0.0001f)
            {
                return 0f;
            }

            const float discScale = 1.50f;
            const float travelDuration = 0.26f;

            var root = new Node2D
            {
                Name = "HornetVfxShamanChargeDisc",
                ZIndex = 20,
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return 0f;
            }

            root.GlobalPosition = origin;
            root.Rotation = delta.Angle();
            root.Scale = Vector2.One * discScale;

            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = loaded.Frames,
                FlipH = true,
            };
            root.AddChild(sprite);
            sprite.Play(new StringName(AnimationName));

            Tween tween = root.CreateTween().SetParallel(true);
            tween.TweenProperty(root, "global_position", targetCenter, travelDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(root, "scale", Vector2.One * (discScale * 1.10f), travelDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(sprite, "modulate:a", 0f, 0.12f)
                .SetDelay(travelDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);

            ScheduleSafetyFree(root, travelDuration + 0.35f);
            return travelDuration;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayShamanChargeDisc 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    /// <summary>猎手蓄力斩到位瞬间在角色身前爆发的 10 帧能量环（20 FPS，播完自动销毁）。</summary>
    public static AnimatedSprite2D? PlayChargeHunterBurst(Vector2 position, float scale = 1.15f)
    {
        return PlayAtPosition(position, ChargeHunterBurstFrames, fps: ChargeHunterBurstFps, scale: scale);
    }

    // ===== Phase 6：三 Boss 原版技能特效播放（全部使用 BossVfxFrame / BossVfxTexture，CacheMode.Reuse 缓存）=====

    private static Vector2[] BuildCirclePoints(float radius, int segments)
    {
        int safeSegments = Mathf.Max(3, segments);
        Vector2[] points = new Vector2[safeSegments];
        for (int i = 0; i < safeSegments; i++)
        {
            float angle = Mathf.Tau * i / safeSegments;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        return points;
    }

    private static Line2D CreateClosedCircleLine(string name, float width, Color color, float radius, int segments)
    {
        var line = new Line2D
        {
            Name = name,
            Width = width,
            DefaultColor = color,
            Antialiased = true,
            Closed = true,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
        };
        Vector2[] points = BuildCirclePoints(radius, segments);
        for (int i = 0; i < points.Length; i++)
        {
            line.AddPoint(points[i]);
        }

        return line;
    }

    private static void SetCircleLineRadius(Line2D line, float radius, int segments)
    {
        line.Points = BuildCirclePoints(radius, segments);
    }

    private static void SpawnPollenRadiusRing(
        Vector2 center,
        string name,
        float startRadius,
        float endRadius,
        float startWidth,
        float endWidth,
        float duration,
        Color color,
        int segments = 36)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            Line2D ring = CreateClosedCircleLine(name, startWidth, color, startRadius, segments);
            container.AddChildSafely(ring);
            if (!IsValid(ring) || ring.GetParent() == null)
            {
                if (IsValid(ring))
                {
                    ring.QueueFree();
                }

                return;
            }

            ring.GlobalPosition = center;
            float safeDuration = Mathf.Max(0.05f, duration);
            Tween tween = ring.CreateTween();
            tween.SetParallel(true);
            tween.TweenMethod(
                Callable.From<float>(progress =>
                {
                    if (!IsValid(ring) || ring.IsQueuedForDeletion())
                    {
                        return;
                    }

                    float p = Mathf.Clamp(progress, 0f, 1f);
                    float eased = 1f - (1f - p) * (1f - p);
                    float radius = Mathf.Lerp(startRadius, endRadius, eased);
                    float width = Mathf.Lerp(startWidth, endWidth, p);
                    SetCircleLineRadius(ring, radius, segments);
                    ring.Width = width;
                }),
                0f,
                1f,
                safeDuration);
            tween.TweenProperty(ring, "modulate:a", 0f, safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(ring) && !ring.IsQueuedForDeletion())
                {
                    ring.QueueFree();
                }
            };
            ScheduleSafetyFree(ring, safeDuration + 0.8f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnPollenRadiusRing 失败（已忽略）: {ex.Message}");
        }
    }

    private static Node2D? SpawnPollenFogCluster(Vector2 center, float radius, Color baseColor, float opacityScale = 1f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            var root = new Node2D { Name = "HornetPollenFogCluster" };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return null;
            }

            root.GlobalPosition = center;
            float[] ratios = [1.00f, 0.90f, 0.80f, 0.70f, 0.60f, 0.50f, 0.40f, 0.30f];
            float[] alphas = [0.030f, 0.045f, 0.060f, 0.075f, 0.085f, 0.090f, 0.095f, 0.100f];
            Vector2[] offsets =
            [
                new(0f, 0f),
                new(-0.04f, 0.03f),
                new(0.05f, -0.02f),
                new(-0.02f, -0.04f),
                new(0.03f, 0.04f),
                new(-0.05f, -0.01f),
                new(0.02f, -0.05f),
                new(0f, 0.02f),
            ];
            for (int i = 0; i < ratios.Length; i++)
            {
                var layer = new Polygon2D
                {
                    Name = $"FogLayer{i}",
                    Polygon = BuildCirclePoints(radius * ratios[i], 48),
                    Color = new Color(baseColor.R, baseColor.G, baseColor.B, alphas[i] * opacityScale),
                    Antialiased = true,
                };
                root.AddChild(layer);
                layer.Position = offsets[i] * radius;
            }

            return root;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnPollenFogCluster 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    /// <summary>尼莱斯武魂真身：花瓣绽开仰头尖啸实色灵体，淡入 0.10s 后停留峰值帧，引爆后 0.24s 淡出销毁。</summary>
    public static void PlayNylethAvatar(Vector2 position, float holdSeconds = 0.42f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(NylethAvatarFrames, NylethAvatarFps, loop: false);
            if (loaded == null)
            {
                return;
            }

            var avatar = new AnimatedSprite2D
            {
                Name = "HornetNylethAvatar",
                Centered = true,
                SpriteFrames = loaded.Frames,
                FlipH = true,
                Scale = Vector2.One * 0.56f,
                Modulate = new Color(1.06f, 1.02f, 0.88f, 0f),
            };
            container.AddChildSafely(avatar);
            if (!IsValid(avatar) || avatar.GetParent() == null)
            {
                if (IsValid(avatar))
                {
                    avatar.QueueFree();
                }

                return;
            }

            avatar.GlobalPosition = position;
            avatar.Play(new StringName(AnimationName));
            Tween fadeIn = avatar.CreateTween();
            fadeIn.TweenProperty(avatar, "modulate:a", 0.92f, 0.10f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);

            bool outStarted = false;
            Action startFadeOut = () =>
            {
                if (outStarted || !IsValid(avatar) || avatar.IsQueuedForDeletion())
                {
                    return;
                }

                outStarted = true;
                Tween fadeOut = avatar.CreateTween();
                fadeOut.TweenProperty(avatar, "modulate:a", 0f, 0.24f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                fadeOut.Finished += () =>
                {
                    if (IsValid(avatar) && !avatar.IsQueuedForDeletion())
                    {
                        avatar.QueueFree();
                    }
                };
            };

            ScheduleAfter(avatar, Mathf.Max(0.05f, holdSeconds), startFadeOut);
            ScheduleSafetyFree(avatar, Mathf.Max(0.05f, holdSeconds) + 0.24f + 1.0f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayNylethAvatar 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>尼莱斯花粉预警：尼莱斯武魂真身 + 多层柔和金白花粉云雾预警区 + 28 枚旋聚花粉。</summary>
    public static void PlayPollenShriekAntic(Vector2 casterPos, Vector2 enemyCenter, float duration)
    {
        _ = casterPos;
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            float safeDuration = Mathf.Max(0.15f, duration);
            Color fogColor = new(1f, 0.941f, 0.659f);
            Node2D? fog = SpawnPollenFogCluster(enemyCenter, 290f, fogColor, opacityScale: 1f);
            if (fog != null)
            {
                Line2D haloSoft = CreateClosedCircleLine(
                    "HornetPollenCloudHaloSoft",
                    24f,
                    new Color(1f, 0.941f, 0.659f, 0.10f),
                    290f,
                    48);
                haloSoft.Material = CreateAdditiveMaterial();
                fog.AddChild(haloSoft);
                Line2D haloCore = CreateClosedCircleLine(
                    "HornetPollenCloudHaloCore",
                    9f,
                    new Color(1f, 0.95f, 0.72f, 0.30f),
                    290f,
                    48);
                haloCore.Material = CreateAdditiveMaterial();
                fog.AddChild(haloCore);

                fog.Scale = Vector2.One * 0.92f;
                float breath = Mathf.Max(0.06f, safeDuration - 0.06f);
                Tween tween = fog.CreateTween();
                tween.TweenProperty(fog, "scale", Vector2.One * 1.04f, breath * 0.5f)
                    .SetTrans(Tween.TransitionType.Sine)
                    .SetEase(Tween.EaseType.InOut);
                tween.TweenProperty(fog, "scale", Vector2.One * 0.97f, breath * 0.5f)
                    .SetTrans(Tween.TransitionType.Sine)
                    .SetEase(Tween.EaseType.InOut);
                tween.TweenProperty(fog, "scale", Vector2.One * 0.10f, 0.06f)
                    .SetTrans(Tween.TransitionType.Cubic)
                    .SetEase(Tween.EaseType.In);
                tween.TweenProperty(fog, "modulate:a", 0f, 0.06f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                tween.Finished += () =>
                {
                    if (IsValid(fog) && !fog.IsQueuedForDeletion())
                    {
                        fog.QueueFree();
                    }
                };
                ScheduleSafetyFree(fog, safeDuration + 0.80f);
            }

            // 雾区内部及四周 28 枚金白花粉孢子：螺旋向内聚拢 + 明暗闪烁
            const int pollenCount = 28;
            for (int i = 0; i < pollenCount; i++)
            {
                int idx = i;
                float angle = Mathf.Tau * i / pollenCount + ((i % 3) - 1) * 0.14f;
                float startRadius = 55f + i * 53 % 290;
                Vector2 startPosition = enemyCenter + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * startRadius;
                int kind = i % 3;
                string texture = SilksongAssetPaths.BossVfxTexture(
                    "pollen_shriek",
                    kind == 0
                        ? "pollen_particle.png"
                        : kind == 1 ? "pollen_particle_mid.png" : "pollen_particle_single.png");
                float scale = kind == 0
                    ? 0.10f + 0.06f * (i % 4) / 3f
                    : kind == 1 ? 0.34f + 0.24f * (i % 4) / 3f : 1.15f + 0.65f * (i % 4) / 3f;
                float baseAlpha = 0.78f + 0.16f * ((i * 5) % 7) / 6f;
                Color color = i % 4 < 2
                    ? new Color(1f, 0.95f, 0.68f, baseAlpha)
                    : new Color(1f, 0.99f, 0.86f, baseAlpha);
                Sprite2D? particle = SpawnBossSprite(
                    startPosition,
                    texture,
                    scale,
                    color,
                    additive: true,
                    lifetime: safeDuration + 0.22f);
                if (particle == null)
                {
                    continue;
                }

                float startAngle = angle;
                float spinDirection = i % 2 == 0 ? 1f : -1f;
                Tween tween = particle.CreateTween();
                tween.TweenMethod(
                    Callable.From<float>(progress =>
                    {
                        if (!IsValid(particle) || particle.IsQueuedForDeletion())
                        {
                            return;
                        }

                        float p = Mathf.Clamp(progress, 0f, 1f);
                        float eased = p * p;
                        float radius = Mathf.Lerp(startRadius, 16f, eased);
                        float spiralAngle = startAngle + eased * 1.25f * spinDirection;
                        particle.GlobalPosition = enemyCenter
                            + new Vector2(Mathf.Cos(spiralAngle), Mathf.Sin(spiralAngle)) * radius;
                        float twinkle = 0.68f + 0.32f * Mathf.Sin(p * Mathf.Tau * 3f + idx * 0.7f);
                        float tailFade = p > 0.86f ? Mathf.Clamp((1f - p) / 0.14f, 0f, 1f) : 1f;
                        float alpha = Mathf.Clamp(baseAlpha * twinkle * tailFade, 0f, 1f);
                        particle.Modulate = new Color(color.R, color.G, color.B, alpha);
                    }),
                    0f,
                    1f,
                    safeDuration);
                tween.Finished += () =>
                {
                    if (IsValid(particle) && !particle.IsQueuedForDeletion())
                    {
                        particle.QueueFree();
                    }
                };
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayPollenShriekAntic 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>尼莱斯花粉引爆：过曝闪白 + 多重金白花粉雾浪 + 柔和冲击波 + 7 帧星爆 + 32 枚孢子四散。</summary>
    public static void PlayPollenShriekBurst(Vector2 enemyCenter, IReadOnlyList<Vector2> enemyPositions, int burstCount)
    {
        _ = burstCount;
        NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            // 瞬间过曝闪白
            var flash = new Polygon2D
            {
                Name = "HornetPollenFlash",
                Polygon = BuildCirclePoints(285f, 48),
                Color = new Color(1f, 0.985f, 0.90f, 0.92f),
                Antialiased = true,
            };
            container.AddChildSafely(flash);
            if (IsValid(flash) && flash.GetParent() != null)
            {
                flash.GlobalPosition = enemyCenter;
                Tween flashTween = flash.CreateTween();
                flashTween.SetParallel(true);
                flashTween.TweenProperty(flash, "scale", Vector2.One * 1.18f, 0.12f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                flashTween.TweenProperty(flash, "color:a", 0f, 0.12f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                flashTween.Finished += () =>
                {
                    if (IsValid(flash) && !flash.IsQueuedForDeletion())
                    {
                        flash.QueueFree();
                    }
                };
                ScheduleSafetyFree(flash, 0.90f);
            }

            // 浓密金白花粉冲击雾浪：多重柔和雾团由内向外放大淡出
            Vector2[] fogOffsets = [new(0f, 0f), new(-20f, -8f), new(22f, 10f)];
            float[] fogRadii = [470f, 390f, 330f];
            Color burstFogColor = new(1f, 0.965f, 0.78f);
            for (int i = 0; i < fogOffsets.Length; i++)
            {
                Node2D? wave = SpawnPollenFogCluster(enemyCenter + fogOffsets[i], fogRadii[i], burstFogColor, opacityScale: 1f);
                if (wave == null)
                {
                    continue;
                }

                wave.Scale = Vector2.One * 0.24f;
                Tween waveTween = wave.CreateTween();
                waveTween.SetParallel(true);
                waveTween.TweenProperty(wave, "scale", Vector2.One, 0.38f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                waveTween.TweenProperty(wave, "modulate:a", 0f, 0.38f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                waveTween.Finished += () =>
                {
                    if (IsValid(wave) && !wave.IsQueuedForDeletion())
                    {
                        wave.QueueFree();
                    }
                };
                ScheduleSafetyFree(wave, 1.15f);
            }

            // 柔和冲击波环（120px -> 480px，0.38s）
            SpawnPollenRadiusRing(
                enemyCenter,
                "HornetPollenSoftRingOuter",
                120f,
                480f,
                22f,
                6f,
                0.38f,
                new Color(1f, 0.95f, 0.72f, 0.62f),
                48);
            SpawnPollenRadiusRing(
                enemyCenter,
                "HornetPollenSoftRingInner",
                120f,
                470f,
                12f,
                4f,
                0.38f,
                new Color(1f, 0.99f, 0.86f, 0.78f),
                48);

            // 中心 7 帧原版星爆
            PlayAtPosition(
                enemyCenter,
                PollenShotFrames,
                fps: PollenShotFps,
                scale: 2.2f,
                loops: 1,
                additive: true);

            // 每名存活敌人叠加 7 帧星爆（微错开 0.04s）
            if (enemyPositions != null && enemyPositions.Count > 0)
            {
                var enemyBurstTimer = new Node2D { Name = "HornetPollenEnemyBurstTimer" };
                container.AddChildSafely(enemyBurstTimer);
                if (IsValid(enemyBurstTimer) && enemyBurstTimer.GetParent() != null)
                {
                    for (int i = 0; i < enemyPositions.Count; i++)
                    {
                        Vector2 position = enemyPositions[i];
                        float delay = i * 0.04f;
                        Action spawn = () => PlayAtPosition(
                            position,
                            PollenShotFrames,
                            fps: PollenShotFps,
                            scale: 1.45f,
                            loops: 1,
                            additive: true);
                        if (delay <= 0.001f)
                        {
                            spawn();
                        }
                        else
                        {
                            ScheduleAfter(enemyBurstTimer, delay, spawn);
                        }
                    }

                    ScheduleSafetyFree(enemyBurstTimer, enemyPositions.Count * 0.04f + 0.90f);
                }
            }

            // 32 枚金黄 / 淡绿孢子高速四散飘飞，缓速飘落淡出 0.55s
            const int burstParticleCount = 32;
            for (int i = 0; i < burstParticleCount; i++)
            {
                float angle = Mathf.Tau * i / burstParticleCount + (i % 2 == 0 ? 0.06f : -0.05f);
                Vector2 dir = new(Mathf.Cos(angle), Mathf.Sin(angle));
                int kind = i % 3;
                string texture = SilksongAssetPaths.BossVfxTexture(
                    "pollen_shriek",
                    kind == 0
                        ? "pollen_particle.png"
                        : kind == 1 ? "pollen_particle_mid.png" : "pollen_particle_single.png");
                float scale = kind == 0
                    ? 0.10f + 0.06f * ((i / 3) % 3) / 2f
                    : kind == 1 ? 0.35f + 0.22f * ((i / 3) % 3) / 2f : 1.25f + 0.60f * ((i / 3) % 3) / 2f;
                Color color = i % 4 < 2
                    ? new Color(1f, 0.95f, 0.58f, 0.90f)
                    : new Color(0.62f, 0.96f, 0.45f, 0.88f);
                Sprite2D? particle = SpawnBossSprite(
                    enemyCenter + dir * 18f,
                    texture,
                    scale: scale,
                    modulate: color,
                    additive: true,
                    lifetime: 0.78f);
                if (particle == null)
                {
                    continue;
                }

                float distance = 210f + (i % 6) * 42f;
                float fall = 44f + (i * 7 % 5) * 12f;
                Vector2 destination = enemyCenter + dir * distance + new Vector2(0f, fall);
                Tween tween = particle.CreateTween();
                tween.SetParallel(true);
                tween.TweenProperty(particle, "global_position", destination, 0.55f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                tween.TweenProperty(particle, "rotation", particle.Rotation + (i % 2 == 0 ? 1f : -1f) * 1.2f, 0.55f);
                tween.TweenProperty(particle, "scale", particle.Scale * 0.82f, 0.55f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                tween.TweenProperty(particle, "modulate:a", 0f, 0.55f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayPollenShriekBurst 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>壳王卡汗武魂真身：非 Additive 实色灵体，0.12s 淡入，蓄力张爪切挥臂横斩，末帧停留 0.26s 后微退淡出。</summary>
    public static void PlayKhannAvatar(Vector2 position)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(KhannAvatarFrames, KhannAvatarFps, loop: false);
            if (loaded == null)
            {
                return;
            }

            var avatar = new AnimatedSprite2D
            {
                Name = "HornetKhannAvatar",
                Centered = true,
                SpriteFrames = loaded.Frames,
                Scale = Vector2.One * 0.62f,
                Modulate = new Color(1.06f, 0.88f, 0.90f, 0f),
            };
            container.AddChildSafely(avatar);
            if (!IsValid(avatar) || avatar.GetParent() == null)
            {
                if (IsValid(avatar))
                {
                    avatar.QueueFree();
                }

                return;
            }

            avatar.GlobalPosition = position;
            avatar.Play(new StringName(AnimationName));
            Tween fadeIn = avatar.CreateTween();
            fadeIn.TweenProperty(avatar, "modulate:a", 0.92f, 0.12f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);

            float animDuration = loaded.FrameCount / Mathf.Max(1f, KhannAvatarFps);
            bool outStarted = false;
            Action startRetreatFade = () =>
            {
                if (outStarted || !IsValid(avatar) || avatar.IsQueuedForDeletion())
                {
                    return;
                }

                outStarted = true;
                Tween fadeOut = avatar.CreateTween();
                fadeOut.TweenInterval(0.26f);
                fadeOut.TweenProperty(avatar, "modulate:a", 0f, 0.20f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                fadeOut.Finished += () =>
                {
                    if (IsValid(avatar) && !avatar.IsQueuedForDeletion())
                    {
                        avatar.QueueFree();
                    }
                };

                Tween retreat = avatar.CreateTween();
                retreat.TweenInterval(0.26f);
                retreat.TweenProperty(avatar, "global_position", position + new Vector2(-28f, -4f), 0.20f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
            };

            if (loaded.FrameCount <= 1)
            {
                avatar.Animation = new StringName(AnimationName);
                avatar.Frame = 0;
                startRetreatFade();
            }
            else
            {
                avatar.AnimationFinished += startRetreatFade;
                ScheduleAfter(avatar, animDuration + 0.02f, startRetreatFade);
            }

            ScheduleSafetyFree(avatar, animDuration + 0.26f + 0.20f + 1.20f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayKhannAvatar 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>卡汗珊瑚矛前摇：贯穿敌阵的双层发光赤红预警束，脉动闪烁后迅速向起点收束。</summary>
    public static void PlayCoralSpearAntic(Vector2 startPos, Vector2 endPos, float duration)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            float safeDuration = Mathf.Max(0.10f, duration);
            Vector2 delta = endPos - startPos;
            SpawnCoralAnticLine(
                container,
                "HornetCoralSpearAnticOuter",
                26f,
                new Color(1f, 0.16f, 0.28f, 0.55f),
                startPos,
                delta,
                safeDuration);
            SpawnCoralAnticLine(
                container,
                "HornetCoralSpearAnticCore",
                7f,
                new Color(1f, 0.85f, 0.88f, 0.95f),
                startPos,
                delta,
                safeDuration);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayCoralSpearAntic 失败（已忽略）: {ex.Message}");
        }
    }

    private static void SpawnCoralAnticLine(
        Control container,
        string name,
        float width,
        Color color,
        Vector2 startPos,
        Vector2 delta,
        float safeDuration)
    {
        try
        {
            Line2D line = CreateBeamLine(name, width, color, delta);
            line.Material = CreateAdditiveMaterial();
            line.Modulate = new Color(1f, 1f, 1f, 0.58f);
            container.AddChildSafely(line);
            if (!IsValid(line) || line.GetParent() == null)
            {
                if (IsValid(line))
                {
                    line.QueueFree();
                }

                return;
            }

            line.GlobalPosition = startPos;
            Tween pulse = line.CreateTween();
            pulse.TweenProperty(line, "modulate:a", 1f, safeDuration * 0.18f)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);
            pulse.TweenProperty(line, "modulate:a", 0.48f, safeDuration * 0.17f)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);
            pulse.TweenProperty(line, "modulate:a", 1f, safeDuration * 0.17f)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);
            pulse.TweenProperty(line, "modulate:a", 0f, safeDuration * 0.48f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            pulse.Finished += () =>
            {
                if (IsValid(line) && !line.IsQueuedForDeletion())
                {
                    line.QueueFree();
                }
            };

            Tween shrink = line.CreateTween();
            shrink.TweenInterval(safeDuration * 0.58f);
            shrink.TweenProperty(line, "scale:x", 0.05f, safeDuration * 0.42f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
            ScheduleSafetyFree(line, safeDuration + 0.60f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnCoralAnticLine 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>卡汗横向珊瑚巨柱贯穿：7 节大尺寸紧密咬合依次刺出，完全形态停留震颤 0.26s 后淡出。</summary>
    public static void PlayCoralSpearRush(Vector2 startPos, Vector2 endPos)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            var timerRoot = new Node2D { Name = "HornetCoralSpearRushTimer" };
            container.AddChildSafely(timerRoot);
            if (!IsValid(timerRoot) || timerRoot.GetParent() == null)
            {
                if (IsValid(timerRoot))
                {
                    timerRoot.QueueFree();
                }

                return;
            }

            int sectionCount = CoralSpearRushSectionCount;
            for (int i = 0; i < sectionCount; i++)
            {
                int index = i;
                float delay = i * 0.026f;
                float fraction = 0.06f + i * (0.98f - 0.06f) / (sectionCount - 1);
                Vector2 position = startPos.Lerp(endPos, fraction) + new Vector2(0f, CoralSpearRushYOffsets[i]);
                int set = CoralSpearRushSetOrder[i];
                float scale = CoralSpearRushScales[i];
                Action spawn = () => SpawnCoralSpearSection(
                    position,
                    CoralSpearFrameSets[set],
                    scale,
                    Mathf.Pi * 0.5f);
                if (delay <= 0.001f)
                {
                    spawn();
                }
                else
                {
                    ScheduleAfter(timerRoot, delay, spawn);
                }
            }

            ScheduleSafetyFree(timerRoot, 1.80f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayCoralSpearRush 失败（已忽略）: {ex.Message}");
        }
    }

    private static void SpawnCoralSpearSection(Vector2 position, Func<int, string> frames, float scale, float rotationRadians)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(frames, CoralSpearFps, loop: false);
            if (loaded == null)
            {
                return;
            }

            var sprite = new AnimatedSprite2D
            {
                Name = "HornetCoralSpearSection",
                Centered = true,
                SpriteFrames = loaded.Frames,
                Rotation = rotationRadians,
                Scale = Vector2.One * scale,
            };
            container.AddChildSafely(sprite);
            if (!IsValid(sprite) || sprite.GetParent() == null)
            {
                if (IsValid(sprite))
                {
                    sprite.QueueFree();
                }

                return;
            }

            sprite.GlobalPosition = position;
            CanvasItem? khannAvatar = container.GetNodeOrNull<CanvasItem>("HornetKhannAvatar");
            if (khannAvatar != null && IsValid(khannAvatar))
            {
                khannAvatar.MoveToFront();
            }

            float animDuration = loaded.FrameCount / Mathf.Max(1f, CoralSpearFps);
            bool holdStarted = false;
            Action startHoldFade = () =>
            {
                if (holdStarted || !IsValid(sprite) || sprite.IsQueuedForDeletion())
                {
                    return;
                }

                holdStarted = true;
                const float holdSeconds = 0.26f;
                const float fadeSeconds = 0.10f;
                const float shakeAmplitude = 5f;
                const int shakeSteps = 8;
                Vector2 basePosition = position;
                float stepSeconds = holdSeconds / (shakeSteps + 1);
                Tween tween = sprite.CreateTween();
                for (int k = 0; k < shakeSteps; k++)
                {
                    float sign = k % 2 == 0 ? 1f : -1f;
                    float amplitude = shakeAmplitude * (0.65f + 0.35f * ((k % 3) / 2f));
                    Vector2 offset = new(sign * amplitude, (k % 2 == 0 ? -1f : 1f) * shakeAmplitude * 0.45f);
                    tween.TweenProperty(sprite, "global_position", basePosition + offset, stepSeconds)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.InOut);
                }

                tween.TweenProperty(sprite, "global_position", basePosition, stepSeconds)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                tween.TweenProperty(sprite, "modulate:a", 0f, fadeSeconds)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                tween.Finished += () =>
                {
                    if (IsValid(sprite) && !sprite.IsQueuedForDeletion())
                    {
                        sprite.QueueFree();
                    }
                };
            };

            if (loaded.FrameCount <= 1)
            {
                sprite.Animation = new StringName(AnimationName);
                sprite.Frame = 0;
                startHoldFade();
            }
            else
            {
                sprite.AnimationFinished += startHoldFade;
                sprite.Play(new StringName(AnimationName));
                ScheduleAfter(sprite, animDuration + 0.02f, startHoldFade);
            }

            ScheduleSafetyFree(sprite, animDuration + 0.26f + 0.10f + 1.20f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnCoralSpearSection 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>卡汗珊瑚柱碎裂：沿贯穿线 30% / 60% / 90% 三处共 12 枚碎块旋转抛射、重力回落并淡出。</summary>
    public static void PlayCoralSpearBreak(Vector2 startPos, Vector2 endPos)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            string chunkPath = SilksongAssetPaths.BossVfxTexture("coral_impact", "spear_break_chunk.png");
            string giantPath = SilksongAssetPaths.BossVfxTexture("coral_impact", "giant_chunk_particle.png");
            float[] fractions = [0.30f, 0.60f, 0.90f];
            int emitted = 0;
            for (int node = 0; node < fractions.Length; node++)
            {
                Vector2 basePos = startPos.Lerp(endPos, fractions[node]);
                for (int k = 0; k < 4; k++)
                {
                    int idx = emitted++;
                    float angleDeg = -152f + k * 39f + (node - 1) * 9f;
                    float angle = Mathf.DegToRad(angleDeg);
                    Vector2 dir = new(Mathf.Cos(angle), Mathf.Sin(angle));
                    float distance = 170f + (idx * 7 % 5) * 18f;
                    float scale = 0.45f + (idx * 5 % 12) / 11f * 0.33f;
                    string texture = idx % 2 == 0 ? chunkPath : giantPath;
                    Vector2 startPoint = basePos + new Vector2((k - 1.5f) * 8f, (node - 1) * 4f);
                    Sprite2D? sprite = SpawnBossSprite(
                        startPoint,
                        texture,
                        scale: scale,
                        modulate: new Color(1f, 1f, 1f, 1f),
                        additive: false,
                        lifetime: 0.85f);
                    if (sprite == null)
                    {
                        continue;
                    }

                    sprite.Rotation = angle + Mathf.Pi * 0.5f;
                    float spin = (idx % 2 == 0 ? 1f : -1f) * (2.0f + 0.25f * (idx % 3));
                    Vector2 apex = startPoint + dir * (distance * 0.62f) + new Vector2(0f, -18f);
                    Vector2 endPoint = startPoint + new Vector2(dir.X * distance, dir.Y * distance + 88f);

                    Tween outTween = sprite.CreateTween();
                    outTween.TweenProperty(sprite, "global_position", apex, 0.20f)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.Out);

                    Tween fallTween = sprite.CreateTween();
                    fallTween.TweenInterval(0.20f);
                    fallTween.TweenProperty(sprite, "global_position", endPoint, 0.25f)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.In);

                    Tween spinTween = sprite.CreateTween();
                    spinTween.TweenProperty(sprite, "rotation", sprite.Rotation + spin, 0.45f);

                    Tween fadeTween = sprite.CreateTween();
                    fadeTween.TweenProperty(sprite, "modulate:a", 0f, 0.45f)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.In);
                    fadeTween.Finished += () =>
                    {
                        if (IsValid(sprite) && !sprite.IsQueuedForDeletion())
                        {
                            sprite.QueueFree();
                        }
                    };
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayCoralSpearBreak 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>刃舞俯冲锯轮：11 帧实色高对比度循环旋转的猩红锯轮节点（非 Additive，由卡牌控制位移与释放）。</summary>
    public static AnimatedSprite2D? SpawnBladeDiveWheel(Vector2 position)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(BladeDiveSpinFrames, BladeDiveSpinFps, loop: true);
            if (loaded == null)
            {
                return null;
            }

            var wheel = new AnimatedSprite2D
            {
                Name = "HornetBladeDiveWheel",
                Centered = true,
                SpriteFrames = loaded.Frames,
                Scale = Vector2.One * 0.98f,
            };
            container.AddChildSafely(wheel);
            if (!IsValid(wheel) || wheel.GetParent() == null)
            {
                if (IsValid(wheel))
                {
                    wheel.QueueFree();
                }

                return null;
            }

            wheel.GlobalPosition = position;
            wheel.Play(new StringName(AnimationName));
            ScheduleSafetyFree(wheel, 3.0f);
            return wheel;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnBladeDiveWheel 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    /// <summary>卡梅莉塔斜向俯冲：dive_beam 沿俯冲线拉长覆盖全程（绯红 + 纯白内核 Additive），并沿 25%/55%/80% 生成 3 枚实色渐隐锯轮残影。</summary>
    public static void PlayBladeDiveTrail(Vector2 startPos, Vector2 endPos)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            Texture2D? beamTexture = GetOrLoadSingleTexture(SilksongAssetPaths.BossVfxTexture("blade_dive", "dive_beam.png"));
            Vector2 delta = endPos - startPos;
            float distance = Mathf.Max(1f, delta.Length());
            Vector2 mid = (startPos + endPos) * 0.5f;
            float rotation = delta.Angle() - Mathf.Pi * 0.5f;
            float lengthScale = Mathf.Clamp((distance + 40f) / 327f, 0.80f, 2.40f);
            if (beamTexture != null)
            {
                SpawnBladeDiveBeam(
                    container,
                    beamTexture,
                    mid,
                    rotation,
                    lengthScale,
                    3.2f,
                    new Color(1f, 0.35f, 0.42f, 0.95f));
                SpawnBladeDiveBeam(
                    container,
                    beamTexture,
                    mid,
                    rotation,
                    lengthScale * 0.98f,
                    1.25f,
                    new Color(1f, 1f, 1f, 1f));
            }

            string afterimagePath = SilksongAssetPaths.BossVfxTexture("blade_dive", "spin_04.png");
            float[] fractions = [0.25f, 0.55f, 0.80f];
            float diveAngle = delta.Angle();
            for (int i = 0; i < fractions.Length; i++)
            {
                Vector2 position = startPos.Lerp(endPos, fractions[i]);
                Sprite2D? afterimage = SpawnBossSprite(
                    position,
                    afterimagePath,
                    scale: 0.32f,
                    modulate: new Color(1f, 0.78f, 0.82f, 0.65f),
                    additive: false,
                    lifetime: 0.32f);
                if (afterimage == null)
                {
                    continue;
                }

                afterimage.Rotation = diveAngle + i * 0.55f;
                Tween tween = afterimage.CreateTween();
                tween.SetParallel(true);
                tween.TweenProperty(afterimage, "modulate:a", 0f, 0.18f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                tween.TweenProperty(afterimage, "scale", afterimage.Scale * 1.06f, 0.18f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                tween.Finished += () =>
                {
                    if (IsValid(afterimage) && !afterimage.IsQueuedForDeletion())
                    {
                        afterimage.QueueFree();
                    }
                };
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayBladeDiveTrail 失败（已忽略）: {ex.Message}");
        }
    }

    private static void SpawnBladeDiveBeam(
        Control container,
        Texture2D texture,
        Vector2 center,
        float rotation,
        float lengthScale,
        float widthScale,
        Color color)
    {
        try
        {
            var beam = new Sprite2D
            {
                Name = "HornetBladeDiveBeam",
                Texture = texture,
                Centered = true,
                Rotation = rotation,
                Scale = new Vector2(widthScale, lengthScale),
                Modulate = color,
                Material = CreateAdditiveMaterial(),
            };
            container.AddChildSafely(beam);
            if (!IsValid(beam) || beam.GetParent() == null)
            {
                if (IsValid(beam))
                {
                    beam.QueueFree();
                }

                return;
            }

            beam.GlobalPosition = center;
            Tween tween = beam.CreateTween();
            tween.TweenInterval(0.10f);
            tween.TweenProperty(beam, "modulate:a", 0f, 0.20f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(beam) && !beam.IsQueuedForDeletion())
                {
                    beam.QueueFree();
                }
            };
            ScheduleSafetyFree(beam, 1.10f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnBladeDiveBeam 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>卡梅莉塔重砸落地：impact 4 帧（1.35× @18 FPS）+ 两侧 0.95× 地刺从 y+60 顶出至 y+18，停留 0.24s 后淡出。</summary>
    public static void PlayBladeDiveImpact(Vector2 center)
    {
        PlayAtPosition(
            center,
            BladeDiveImpactFrames,
            fps: BladeDiveImpactFps,
            scale: 1.35f,
            loops: 1,
            additive: true);

        SpawnBladeDiveGroundSpear(
            center,
            SilksongAssetPaths.BossVfxTexture("blade_dive", "ground_spear_00.png"),
            offsetX: -94f,
            rotationDegrees: -8f);
        SpawnBladeDiveGroundSpear(
            center,
            SilksongAssetPaths.BossVfxTexture("blade_dive", "ground_spear_01.png"),
            offsetX: 94f,
            rotationDegrees: 8f);
    }

    private static void SpawnBladeDiveGroundSpear(Vector2 center, string texturePath, float offsetX, float rotationDegrees)
    {
        Sprite2D? spear = SpawnBossSprite(
            center + new Vector2(offsetX, 60f),
            texturePath,
            scale: 0.95f,
            modulate: new Color(1f, 1f, 1f, 1f),
            additive: false,
            lifetime: 0.62f);
        if (spear == null)
        {
            return;
        }

        spear.Rotation = Mathf.DegToRad(rotationDegrees);
        Tween tween = spear.CreateTween();
        tween.TweenProperty(spear, "global_position", center + new Vector2(offsetX, 18f), 0.08f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenInterval(0.24f);
        tween.TweenProperty(spear, "modulate:a", 0f, 0.16f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        tween.Finished += () =>
        {
            if (IsValid(spear) && !spear.IsQueuedForDeletion())
            {
                spear.QueueFree();
            }
        };
    }

    private static Sprite2D? SpawnBossSprite(
        Vector2 position,
        string texturePath,
        float scale,
        Color modulate,
        bool additive,
        float lifetime)
    {
        Control? container = GetCombatVfxContainer();
        Texture2D? texture = GetOrLoadSingleTexture(texturePath);
        if (container == null || texture == null)
        {
            return null;
        }

        try
        {
            var sprite = new Sprite2D
            {
                Name = "HornetBossVfxSprite",
                Texture = texture,
                Centered = true,
                Scale = Vector2.One * scale,
                Modulate = modulate,
            };
            if (additive)
            {
                sprite.Material = CreateAdditiveMaterial();
            }

            container.AddChildSafely(sprite);
            if (!IsValid(sprite) || sprite.GetParent() == null)
            {
                if (IsValid(sprite))
                {
                    sprite.QueueFree();
                }

                return null;
            }

            sprite.GlobalPosition = position;
            ScheduleSafetyFree(sprite, Mathf.Max(0.1f, lifetime) + 0.35f);
            return sprite;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnBossSprite 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    // ===== 技能牌扩容：7 大角色 / Boss 武魂真身与招式特效 =====

    /// <summary>
    /// 统一武魂真身生成器：实色高对比度（非 Additive）、0.09~0.12s 快速淡入至 0.94、
    /// 播放至招牌峰值帧后停顿 <paramref name="holdSeconds"/>（0.22~0.28s），再于 <paramref name="fadeOutSeconds"/>
    /// 内平滑淡出销毁；全部使用节点自身 Tween 调度，不残留全局计时器。
    /// </summary>
    private static AnimatedSprite2D? SpawnBossAvatarSprite(
        Control container,
        Vector2 position,
        LoadedFrames loaded,
        float fps,
        float scale,
        bool flipH,
        Color tint,
        float holdSeconds,
        float fadeOutSeconds,
        int peakFrameIndex = -1,
        float fadeInSeconds = 0.10f,
        string name = "HornetBossAvatar")
    {
        try
        {
            if (!IsValid(container) || !IsValid(container.GetTree().Root))
            {
                return null;
            }

            int lastFrame = Mathf.Max(0, loaded.FrameCount - 1);
            int peak = peakFrameIndex >= 0 && peakFrameIndex <= lastFrame ? peakFrameIndex : lastFrame;
            float playDuration = Mathf.Max(0.01f, peak / Mathf.Max(1f, fps));
            float safeHold = Mathf.Max(0f, holdSeconds);
            float safeFadeOut = Mathf.Max(0.05f, fadeOutSeconds);
            float safeFadeIn = Mathf.Max(0.02f, fadeInSeconds);

            var avatar = new AnimatedSprite2D
            {
                Name = name,
                Centered = true,
                SpriteFrames = loaded.Frames,
                FlipH = flipH,
                Scale = Vector2.One * scale,
                Modulate = new Color(tint.R, tint.G, tint.B, 0f),
            };
            container.AddChildSafely(avatar);
            if (!IsValid(avatar) || avatar.GetParent() == null)
            {
                if (IsValid(avatar))
                {
                    avatar.QueueFree();
                }

                return null;
            }

            avatar.GlobalPosition = position;
            avatar.Play(new StringName(AnimationName));
            Tween fadeIn = avatar.CreateTween();
            fadeIn.TweenProperty(avatar, "modulate:a", 0.94f, safeFadeIn)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);

            Action holdAtPeak = () =>
            {
                if (!IsValid(avatar) || avatar.IsQueuedForDeletion())
                {
                    return;
                }

                avatar.Stop();
                avatar.Frame = peak;
                avatar.FrameProgress = 0f;
            };

            bool outStarted = false;
            Action startFadeOut = () =>
            {
                if (outStarted || !IsValid(avatar) || avatar.IsQueuedForDeletion())
                {
                    return;
                }

                outStarted = true;
                Tween fadeOut = avatar.CreateTween();
                fadeOut.TweenProperty(avatar, "modulate:a", 0f, safeFadeOut)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                fadeOut.Finished += () =>
                {
                    if (IsValid(avatar) && !avatar.IsQueuedForDeletion())
                    {
                        avatar.QueueFree();
                    }
                };
            };

            if (peak <= 0)
            {
                holdAtPeak();
            }
            else
            {
                ScheduleAfter(avatar, playDuration, holdAtPeak);
            }

            ScheduleAfter(avatar, playDuration + safeHold, startFadeOut);
            ScheduleSafetyFree(avatar, playDuration + safeHold + safeFadeOut + 1.2f);
            return avatar;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnBossAvatarSprite 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    /// <summary>向外扩散的 Boss 技能光/声波环（Line2D 逐帧重算半径，Additive 发光，播放完自毁）。</summary>
    private static void SpawnBossRingWave(
        Vector2 center,
        float startRadius,
        float endRadius,
        float startWidth,
        float endWidth,
        float duration,
        Color color,
        bool additive = true,
        string name = "HornetBossRingWave",
        int segments = 48)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            float safeDuration = Mathf.Max(0.05f, duration);
            Line2D ring = CreateClosedCircleLine(name, startWidth, color, Mathf.Max(1f, startRadius), segments);
            if (additive)
            {
                ring.Material = CreateAdditiveMaterial();
            }

            container.AddChildSafely(ring);
            if (!IsValid(ring) || ring.GetParent() == null)
            {
                if (IsValid(ring))
                {
                    ring.QueueFree();
                }

                return;
            }

            ring.GlobalPosition = center;
            Tween tween = ring.CreateTween();
            tween.SetParallel(true);
            tween.TweenMethod(
                Callable.From<float>(progress =>
                {
                    if (!IsValid(ring) || ring.IsQueuedForDeletion())
                    {
                        return;
                    }

                    float p = Mathf.Clamp(progress, 0f, 1f);
                    float eased = 1f - (1f - p) * (1f - p);
                    float radius = Mathf.Lerp(startRadius, endRadius, eased);
                    float width = Mathf.Lerp(startWidth, endWidth, p);
                    SetCircleLineRadius(ring, radius, segments);
                    ring.Width = width;
                }),
                0f,
                1f,
                safeDuration);
            tween.TweenProperty(ring, "modulate:a", 0f, safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(ring) && !ring.IsQueuedForDeletion())
                {
                    ring.QueueFree();
                }
            };
            ScheduleSafetyFree(ring, safeDuration + 0.8f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnBossRingWave 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>柔和圆形灵光（Additive 多边形圆，轻微膨胀并淡出）。</summary>
    private static void SpawnBossGlowAura(
        Vector2 center,
        float radius,
        Color color,
        float duration,
        string name = "HornetBossGlowAura")
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            float safeDuration = Mathf.Max(0.05f, duration);
            var aura = new Polygon2D
            {
                Name = name,
                Polygon = BuildCirclePoints(Mathf.Max(1f, radius), 48),
                Color = color,
                Antialiased = true,
                Material = CreateAdditiveMaterial(),
            };
            container.AddChildSafely(aura);
            if (!IsValid(aura) || aura.GetParent() == null)
            {
                if (IsValid(aura))
                {
                    aura.QueueFree();
                }

                return;
            }

            aura.GlobalPosition = center;
            aura.Scale = Vector2.One * 0.62f;
            Tween tween = aura.CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(aura, "scale", Vector2.One * 1.12f, safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(aura, "modulate:a", 0f, safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(aura) && !aura.IsQueuedForDeletion())
                {
                    aura.QueueFree();
                }
            };
            ScheduleSafetyFree(aura, safeDuration + 0.7f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnBossGlowAura 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>金色轨迹弧线（Additive Line2D 圆弧，自转 + 淡出）。</summary>
    private static void SpawnBossArcTrail(
        Vector2 center,
        float radius,
        float startAngle,
        float sweep,
        float width,
        Color color,
        float duration,
        float spinRadians,
        string name = "HornetBossArcTrail")
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            float safeDuration = Mathf.Max(0.05f, duration);
            const int pointCount = 28;
            var line = new Line2D
            {
                Name = name,
                Width = width,
                DefaultColor = color,
                Antialiased = true,
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Material = CreateAdditiveMaterial(),
            };
            for (int i = 0; i <= pointCount; i++)
            {
                float t = i / (float)pointCount;
                float angle = startAngle + sweep * t;
                line.AddPoint(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
            }

            container.AddChildSafely(line);
            if (!IsValid(line) || line.GetParent() == null)
            {
                if (IsValid(line))
                {
                    line.QueueFree();
                }

                return;
            }

            line.GlobalPosition = center;
            Tween tween = line.CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(line, "rotation", spinRadians, safeDuration)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(line, "modulate:a", 0f, safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(line) && !line.IsQueuedForDeletion())
                {
                    line.QueueFree();
                }
            };
            ScheduleSafetyFree(line, safeDuration + 0.6f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnBossArcTrail 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>舞台十字强光束（Additive Line2D 双向光束，迅速拉开并淡出）。</summary>
    private static void SpawnBossBeam(
        Vector2 center,
        float halfLength,
        float rotationRadians,
        float duration,
        Color color,
        float width = 26f,
        string name = "HornetBossBeam")
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            float safeDuration = Mathf.Max(0.05f, duration);
            var beam = new Line2D
            {
                Name = name,
                Width = width,
                DefaultColor = color,
                Antialiased = true,
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Material = CreateAdditiveMaterial(),
            };
            beam.AddPoint(new Vector2(-halfLength, 0f));
            beam.AddPoint(new Vector2(halfLength, 0f));
            container.AddChildSafely(beam);
            if (!IsValid(beam) || beam.GetParent() == null)
            {
                if (IsValid(beam))
                {
                    beam.QueueFree();
                }

                return;
            }

            beam.GlobalPosition = center;
            beam.Rotation = rotationRadians;
            beam.Scale = new Vector2(0.25f, 1f);
            Tween tween = beam.CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(beam, "scale", new Vector2(1.08f, 0.25f), safeDuration)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(beam, "modulate:a", 0f, safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(beam) && !beam.IsQueuedForDeletion())
                {
                    beam.QueueFree();
                }
            };
            ScheduleSafetyFree(beam, safeDuration + 0.6f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnBossBeam 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>虚空浪潮紫黑波浪光带（Additive 正弦折线，横向铺开并上涌淡出）。</summary>
    private static void SpawnBossWaveBand(
        Vector2 center,
        float halfWidth,
        float amplitude,
        float cycles,
        float phase,
        float width,
        Color color,
        float duration,
        string name = "HornetBossWaveBand")
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            float safeDuration = Mathf.Max(0.05f, duration);
            const int pointCount = 56;
            var line = new Line2D
            {
                Name = name,
                Width = width,
                DefaultColor = color,
                Antialiased = true,
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Material = CreateAdditiveMaterial(),
            };
            for (int i = 0; i <= pointCount; i++)
            {
                float t = i / (float)pointCount;
                float x = Mathf.Lerp(-halfWidth, halfWidth, t);
                float y = Mathf.Sin(t * Mathf.Tau * cycles + phase) * amplitude;
                line.AddPoint(new Vector2(x, y));
            }

            container.AddChildSafely(line);
            if (!IsValid(line) || line.GetParent() == null)
            {
                if (IsValid(line))
                {
                    line.QueueFree();
                }

                return;
            }

            line.GlobalPosition = center;
            line.Scale = new Vector2(0.82f, 0.35f);
            Tween tween = line.CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(line, "scale", new Vector2(1.04f, 1.18f), safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(line, "global_position", center + new Vector2(0f, -28f), safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(line, "modulate:a", 0f, safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(line) && !line.IsQueuedForDeletion())
                {
                    line.QueueFree();
                }
            };
            ScheduleSafetyFree(line, safeDuration + 0.7f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnBossWaveBand 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>金环瞬步：沙克拉武魂真身亮相（停留 0.22s）→ 金环瞬步残影掠过 + 两枚旋转金环 + 淡青光晕。</summary>
    public static void PlayShakraAvatarAndRings(Creature owner, ICombatState? combatState)
    {
        if (owner == null)
        {
            return;
        }

        Control? container = GetCombatVfxContainer();
        Vector2? ownerCenterOpt = GetCreatureCenter(owner);
        if (container == null || !ownerCenterOpt.HasValue)
        {
            return;
        }

        try
        {
            Vector2 ownerCenter = ownerCenterOpt.Value;
            Vector2 enemyCenter = GetEnemySideCenter(combatState) ?? ownerCenter + new Vector2(520f, -20f);
            LoadedFrames? avatarFrames = GetOrBuildFrames(ShakraAvatarFrames, ShakraAvatarFps, loop: false);
            if (avatarFrames != null)
            {
                SpawnBossAvatarSprite(
                    container,
                    ownerCenter + new Vector2(92f, -48f),
                    avatarFrames,
                    ShakraAvatarFps,
                    0.68f,
                    flipH: false,
                    tint: new Color(1.06f, 1.02f, 0.92f, 1f),
                    holdSeconds: 0.22f,
                    fadeOutSeconds: 0.20f,
                    peakFrameIndex: 2,
                    fadeInSeconds: 0.10f,
                    name: "HornetShakraAvatar");
            }

            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ShakraThrowSfx);
            var timer = new Node2D { Name = "HornetShakraStepTimer" };
            container.AddChildSafely(timer);
            if (!IsValid(timer) || timer.GetParent() == null)
            {
                if (IsValid(timer))
                {
                    timer.QueueFree();
                }

                return;
            }

            ScheduleAfter(timer, 0.15f, () =>
            {
                if (!IsValid(timer) || timer.IsQueuedForDeletion())
                {
                    return;
                }

                HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ShakraDashSfx);
                SpawnShakraTeleportDash(ownerCenter + new Vector2(60f, -64f), enemyCenter + new Vector2(-86f, -12f), 0.72f, 0.62f);
                SpawnShakraTeleportDash(ownerCenter + new Vector2(24f, -88f), enemyCenter + new Vector2(-150f, -34f), 0.60f, 0.36f);

                PlayShakraShineRing(ownerCenter + new Vector2(150f, -148f), 0.68f, 0f);
                PlayShakraShineRing(enemyCenter + new Vector2(18f, -74f), 0.82f, Mathf.Pi * 0.5f);
                HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ShakraRingSfx);
                SpawnBossRingWave(
                    ownerCenter + new Vector2(92f, -40f),
                    36f,
                    185f,
                    8f,
                    2f,
                    0.36f,
                    new Color(0.62f, 1f, 0.96f, 0.52f),
                    additive: true,
                    name: "HornetShakraCyanHalo");
            });
            ScheduleSafetyFree(timer, 1.25f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayShakraAvatarAndRings 失败（已忽略）: {ex.Message}");
        }
    }

    private static void SpawnShakraTeleportDash(Vector2 start, Vector2 end, float scale, float alpha)
    {
        Control? container = GetCombatVfxContainer();
        LoadedFrames? loaded = GetOrBuildFrames(ShakraTeleportFrames, ShakraTeleportFps, loop: false);
        if (container == null || loaded == null)
        {
            return;
        }

        try
        {
            var sprite = new AnimatedSprite2D
            {
                Name = "HornetShakraTeleportDash",
                Centered = true,
                SpriteFrames = loaded.Frames,
                Scale = Vector2.One * scale,
                Modulate = new Color(0.66f, 1f, 0.96f, alpha),
            };
            container.AddChildSafely(sprite);
            if (!IsValid(sprite) || sprite.GetParent() == null)
            {
                if (IsValid(sprite))
                {
                    sprite.QueueFree();
                }

                return;
            }

            sprite.GlobalPosition = start;
            sprite.Play(new StringName(AnimationName));
            Tween tween = sprite.CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(sprite, "global_position", end, 0.22f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(sprite, "modulate:a", 0f, 0.26f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(sprite) && !sprite.IsQueuedForDeletion())
                {
                    sprite.QueueFree();
                }
            };
            ScheduleSafetyFree(sprite, 0.9f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnShakraTeleportDash 失败（已忽略）: {ex.Message}");
        }
    }

    private static void PlayShakraShineRing(Vector2 position, float scale, float startRotation)
    {
        AnimatedSprite2D? ring = PlayAtPosition(
            position,
            ShakraRingFrames,
            fps: ShakraRingFps,
            scale: scale,
            rotationRadians: startRotation,
            loops: 3,
            additive: true,
            pollipTint: false);
        if (ring == null || !IsValid(ring))
        {
            return;
        }

        ring.Modulate = new Color(1f, 0.84f, 0.38f, 0.92f);
        Tween tween = ring.CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ring, "rotation", startRotation + Mathf.Pi * 1.6f, 0.46f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ring, "scale", Vector2.One * (scale * 1.16f), 0.46f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    /// <summary>征骑号令：加蒙德与扎扎武魂真身战吼（停留 0.26s）+ 2 道暖金声波环 + 护盾金光。</summary>
    public static void PlayGarmondRallyAvatar(Creature owner, ICombatState? combatState)
    {
        if (owner == null)
        {
            return;
        }

        Control? container = GetCombatVfxContainer();
        Vector2? ownerCenterOpt = GetCreatureCenter(owner);
        if (container == null || !ownerCenterOpt.HasValue)
        {
            return;
        }

        try
        {
            Vector2 ownerCenter = ownerCenterOpt.Value;
            LoadedFrames? avatarFrames = GetOrBuildFrames(GarmondAvatarFrames, GarmondAvatarFps, loop: false);
            if (avatarFrames != null)
            {
                AnimatedSprite2D? avatar = SpawnBossAvatarSprite(
                    container,
                    ownerCenter + new Vector2(96f, -88f),
                    avatarFrames,
                    GarmondAvatarFps,
                    0.70f,
                    flipH: true,
                    tint: new Color(1.05f, 0.96f, 0.82f, 1f),
                    holdSeconds: 0.26f,
                    fadeOutSeconds: 0.20f,
                    peakFrameIndex: 1,
                    fadeInSeconds: 0.11f,
                    name: "HornetGarmondAvatar");
                _ = avatar;
            }

            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.GarmondChargeSfx);
            LoadedFrames? chargeFrames = GetOrBuildFrames(GarmondChargeFrames, GarmondChargeFps, loop: false);
            if (chargeFrames != null)
            {
                AnimatedSprite2D? charge = PlayAtPosition(
                    ownerCenter + new Vector2(60f, -40f),
                    GarmondChargeFrames,
                    fps: GarmondChargeFps,
                    scale: 0.72f,
                    loops: 1,
                    additive: true,
                    pollipTint: false);
                if (charge != null && IsValid(charge))
                {
                    charge.Modulate = new Color(1f, 0.82f, 0.42f, 0.72f);
                }
            }

            var timer = new Node2D { Name = "HornetGarmondRoarTimer" };
            container.AddChildSafely(timer);
            if (!IsValid(timer) || timer.GetParent() == null)
            {
                if (IsValid(timer))
                {
                    timer.QueueFree();
                }

                return;
            }

            ScheduleAfter(timer, 0.18f, () =>
            {
                if (!IsValid(timer) || timer.IsQueuedForDeletion())
                {
                    return;
                }

                HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.GarmondRoarSfx);
                Vector2 roarCenter = ownerCenter + new Vector2(26f, -34f);
                SpawnBossRingWave(
                    roarCenter,
                    54f,
                    255f,
                    13f,
                    3f,
                    0.42f,
                    new Color(1f, 0.78f, 0.34f, 0.68f),
                    additive: true,
                    name: "HornetGarmondRoarWaveOuter");
                SpawnBossRingWave(
                    roarCenter,
                    30f,
                    188f,
                    9f,
                    2f,
                    0.34f,
                    new Color(1f, 0.90f, 0.58f, 0.76f),
                    additive: true,
                    name: "HornetGarmondRoarWaveInner");
                SpawnBossGlowAura(
                    ownerCenter + new Vector2(0f, 16f),
                    115f,
                    new Color(1f, 0.80f, 0.36f, 0.38f),
                    0.52f,
                    "HornetGarmondShieldGlow");
                SpawnBossGlowAura(
                    roarCenter,
                    90f,
                    new Color(1f, 0.92f, 0.64f, 0.30f),
                    0.42f,
                    "HornetGarmondRallyGlow");
            });
            ScheduleSafetyFree(timer, 1.4f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayGarmondRallyAvatar 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>烟闪：特罗比奥展翼武魂真身 → 十字绯红强光 + 18 枚粉红/绯红闪光烟雾粒子铺满敌阵后遁隐。</summary>
    public static void PlayTrobbioSmokeFlashAvatar(Creature owner, ICombatState? combatState)
    {
        if (owner == null)
        {
            return;
        }

        Control? container = GetCombatVfxContainer();
        Vector2? ownerCenterOpt = GetCreatureCenter(owner);
        if (container == null || !ownerCenterOpt.HasValue)
        {
            return;
        }

        try
        {
            Vector2 ownerCenter = ownerCenterOpt.Value;
            Vector2 enemyCenter = GetEnemySideCenter(combatState) ?? ownerCenter + new Vector2(520f, -26f);
            LoadedFrames? avatarFrames = GetOrBuildFrames(TrobbioAvatarFrames, TrobbioAvatarFps, loop: false);
            if (avatarFrames != null)
            {
                SpawnBossAvatarSprite(
                    container,
                    enemyCenter + new Vector2(0f, -76f),
                    avatarFrames,
                    TrobbioAvatarFps,
                    0.72f,
                    flipH: false,
                    tint: new Color(1.06f, 0.95f, 1.0f, 1f),
                    holdSeconds: 0.24f,
                    fadeOutSeconds: 0.20f,
                    peakFrameIndex: 3,
                    fadeInSeconds: 0.09f,
                    name: "HornetTrobbioAvatar");
            }

            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.TrobbioBurstSfx);
            var timer = new Node2D { Name = "HornetTrobbioBurstTimer" };
            container.AddChildSafely(timer);
            if (!IsValid(timer) || timer.GetParent() == null)
            {
                if (IsValid(timer))
                {
                    timer.QueueFree();
                }

                return;
            }

            ScheduleAfter(timer, 0.13f, () =>
            {
                if (!IsValid(timer) || timer.IsQueuedForDeletion())
                {
                    return;
                }

                HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.TrobbioExplodeSfx);
                PlayAtPosition(
                    enemyCenter,
                    TrobbioBlastFrames,
                    fps: TrobbioBlastFps,
                    scale: 1.28f,
                    rotationRadians: 0f,
                    loops: 1,
                    additive: true,
                    pollipTint: false);
                PlayAtPosition(
                    enemyCenter,
                    TrobbioBlastFrames,
                    fps: TrobbioBlastFps,
                    scale: 1.28f,
                    rotationRadians: Mathf.Pi * 0.5f,
                    loops: 1,
                    additive: true,
                    pollipTint: false);
                SpawnBossBeam(enemyCenter, 310f, 0f, 0.30f, new Color(1f, 0.26f, 0.44f, 0.62f), 28f, "HornetTrobbioHorizontalBeam");
                SpawnBossBeam(enemyCenter, 250f, Mathf.Pi * 0.5f, 0.30f, new Color(1f, 0.50f, 0.66f, 0.52f), 22f, "HornetTrobbioVerticalBeam");
                SpawnBossGlowAura(enemyCenter, 185f, new Color(1f, 0.30f, 0.48f, 0.32f), 0.38f, "HornetTrobbioCrimsonGlow");

                // 18 枚粉红 / 绯红闪光烟雾粒子铺满敌阵（全部固定角度与偏移，不使用任何随机数）。
                string particlePath = SilksongAssetPaths.BossVfxFrame("smoke_flash", "trobbio_blast", 3);
                const int particleCount = 18;
                for (int i = 0; i < particleCount; i++)
                {
                    int idx = i;
                    float angle = Mathf.Tau * i / particleCount + ((i % 2 == 0) ? 0.08f : -0.08f);
                    float startRadius = 36f + (i * 37 % 150);
                    Vector2 start = enemyCenter + new Vector2(
                        Mathf.Cos(angle) * startRadius * 0.55f,
                        -34f + Mathf.Sin(angle) * startRadius * 0.42f);
                    float travel = 150f + (i * 29 % 130);
                    Vector2 destination = enemyCenter + new Vector2(
                        Mathf.Cos(angle) * travel,
                        34f + Mathf.Sin(angle) * (travel * 0.62f));
                    Color particleColor = i % 2 == 0
                        ? new Color(1f, 0.44f, 0.66f, 0.90f)
                        : new Color(0.96f, 0.20f, 0.34f, 0.90f);
                    Sprite2D? particle = SpawnBossSprite(
                        start,
                        particlePath,
                        scale: 0.16f + (i % 4) * 0.045f,
                        modulate: particleColor,
                        additive: true,
                        lifetime: 0.86f);
                    if (particle == null)
                    {
                        continue;
                    }

                    particle.FlipH = idx % 2 == 0;
                    particle.Rotation = angle;
                    Tween tween = particle.CreateTween();
                    tween.SetParallel(true);
                    tween.TweenProperty(particle, "global_position", destination, 0.46f)
                        .SetTrans(Tween.TransitionType.Cubic)
                        .SetEase(Tween.EaseType.Out);
                    tween.TweenProperty(particle, "rotation", angle + (idx % 2 == 0 ? 1.25f : -1.25f), 0.46f)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.Out);
                    tween.TweenProperty(particle, "modulate:a", 0f, 0.34f)
                        .SetDelay(0.12f)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.In);
                }

                // 遁隐残影消散。
                LoadedFrames? evadeFrames = GetOrBuildFrames(TrobbioEvadeFrames, TrobbioEvadeFps, loop: false);
                if (evadeFrames != null)
                {
                    AnimatedSprite2D? evade = SpawnBossAvatarSprite(
                        container,
                        enemyCenter + new Vector2(34f, -28f),
                        evadeFrames,
                        TrobbioEvadeFps,
                        0.62f,
                        flipH: true,
                        tint: new Color(1f, 0.88f, 0.94f, 1f),
                        holdSeconds: 0.10f,
                        fadeOutSeconds: 0.18f,
                        peakFrameIndex: 2,
                        fadeInSeconds: 0.07f,
                        name: "HornetTrobbioEvade");
                    if (evade != null && IsValid(evade))
                    {
                        Tween move = evade.CreateTween();
                        move.SetParallel(true);
                        move.TweenProperty(evade, "global_position", enemyCenter + new Vector2(158f, -64f), 0.38f)
                            .SetTrans(Tween.TransitionType.Quad)
                            .SetEase(Tween.EaseType.Out);
                        move.TweenProperty(evade, "modulate:a", 0f, 0.30f)
                            .SetDelay(0.06f)
                            .SetTrans(Tween.TransitionType.Quad)
                            .SetEase(Tween.EaseType.In);
                    }
                }
            });
            ScheduleSafetyFree(timer, 1.7f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayTrobbioSmokeFlashAvatar 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>双生之心：机枢舞者双人武魂真身相拥旋舞 + 双层暖金共鸣光环 + 交错金色轨迹线。</summary>
    public static void PlayDancersTwinHeartsAvatar(Creature owner, ICombatState? combatState)
    {
        if (owner == null)
        {
            return;
        }

        Control? container = GetCombatVfxContainer();
        Vector2? ownerCenterOpt = GetCreatureCenter(owner);
        if (container == null || !ownerCenterOpt.HasValue)
        {
            return;
        }

        try
        {
            Vector2 ownerCenter = ownerCenterOpt.Value;
            Vector2 enemyCenter = GetEnemySideCenter(combatState) ?? ownerCenter + new Vector2(520f, -24f);
            Vector2 avatarPos = new(
                Mathf.Lerp(ownerCenter.X, enemyCenter.X, 0.34f),
                Mathf.Lerp(ownerCenter.Y, enemyCenter.Y, 0.32f) - 36f);
            LoadedFrames? avatarFrames = GetOrBuildFrames(DancersAvatarFrames, DancersAvatarFps, loop: false);
            if (avatarFrames != null)
            {
                AnimatedSprite2D? avatar = SpawnBossAvatarSprite(
                    container,
                    avatarPos,
                    avatarFrames,
                    DancersAvatarFps,
                    0.60f,
                    flipH: false,
                    tint: new Color(1.05f, 0.98f, 0.84f, 1f),
                    holdSeconds: 0.26f,
                    fadeOutSeconds: 0.21f,
                    peakFrameIndex: 2,
                    fadeInSeconds: 0.10f,
                    name: "HornetDancersAvatar");
                if (avatar != null && IsValid(avatar))
                {
                    Tween sway = avatar.CreateTween();
                    sway.TweenProperty(avatar, "rotation", 0.055f, 0.24f)
                        .SetTrans(Tween.TransitionType.Sine)
                        .SetEase(Tween.EaseType.InOut);
                    sway.TweenProperty(avatar, "rotation", -0.045f, 0.30f)
                        .SetTrans(Tween.TransitionType.Sine)
                        .SetEase(Tween.EaseType.InOut);
                    sway.TweenProperty(avatar, "rotation", 0f, 0.24f)
                        .SetTrans(Tween.TransitionType.Sine)
                        .SetEase(Tween.EaseType.InOut);
                }
            }

            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.DancersHaloSfx);
            // 双层暖金共鸣光环（Additive，反向旋转交错）。
            SpawnDancersHalo(avatarPos + new Vector2(-18f, -8f), 1.05f, 0f, 1.55f, new Color(1f, 0.878f, 0.51f, 0.88f));
            SpawnDancersHalo(avatarPos + new Vector2(18f, 12f), 0.82f, Mathf.Pi * 0.5f, -1.45f, new Color(1f, 0.93f, 0.66f, 0.78f));
            SpawnBossArcTrail(
                avatarPos,
                138f,
                -0.35f,
                2.1f,
                5.5f,
                new Color(1f, 0.86f, 0.42f, 0.78f),
                0.62f,
                1.45f,
                "HornetDancersGoldTrailA");
            SpawnBossArcTrail(
                avatarPos,
                118f,
                2.0f,
                1.8f,
                4.5f,
                new Color(1f, 0.93f, 0.64f, 0.66f),
                0.58f,
                -1.55f,
                "HornetDancersGoldTrailB");
            SpawnBossGlowAura(avatarPos, 128f, new Color(1f, 0.84f, 0.46f, 0.28f), 0.55f, "HornetDancersWarmGlow");

            var timer = new Node2D { Name = "HornetDancersClashTimer" };
            container.AddChildSafely(timer);
            if (IsValid(timer) && timer.GetParent() != null)
            {
                ScheduleAfter(timer, 0.14f, () =>
                {
                    HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.DancersClashSfx);
                    SpawnBossRingWave(
                        avatarPos,
                        40f,
                        205f,
                        7f,
                        2f,
                        0.44f,
                        new Color(1f, 0.88f, 0.52f, 0.62f),
                        additive: true,
                        name: "HornetDancersResonanceRing");
                });
                ScheduleSafetyFree(timer, 1.25f);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayDancersTwinHeartsAvatar 失败（已忽略）: {ex.Message}");
        }
    }

    private static void SpawnDancersHalo(Vector2 position, float scale, float startRotation, float spinRadians, Color tint)
    {
        Control? container = GetCombatVfxContainer();
        LoadedFrames? loaded = GetOrBuildFrames(DancersHaloFrames, DancersHaloFps, loop: true);
        if (container == null || loaded == null)
        {
            return;
        }

        try
        {
            var halo = new AnimatedSprite2D
            {
                Name = "HornetDancersHalo",
                Centered = true,
                SpriteFrames = loaded.Frames,
                Scale = Vector2.One * scale,
                Rotation = startRotation,
                Modulate = tint,
                Material = CreateAdditiveMaterial(),
            };
            container.AddChildSafely(halo);
            if (!IsValid(halo) || halo.GetParent() == null)
            {
                if (IsValid(halo))
                {
                    halo.QueueFree();
                }

                return;
            }

            halo.GlobalPosition = position;
            halo.Play(new StringName(AnimationName));
            Tween tween = halo.CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(halo, "rotation", startRotation + spinRadians, 0.66f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(halo, "scale", Vector2.One * (scale * 1.18f), 0.66f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(halo, "modulate:a", 0f, 0.62f)
                .SetDelay(0.06f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(halo) && !halo.IsQueuedForDeletion())
                {
                    halo.QueueFree();
                }
            };
            ScheduleSafetyFree(halo, 1.3f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnDancersHalo 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>借我点丝：苍白之母高大圣洁武魂真身 + 米字纯白丝网强光 + 24 条白色涌丝粒子流向大黄蜂与灵丝计数器。</summary>
    public static void PlaySilkMotherAvatar(Creature owner, ICombatState? combatState)
    {
        if (owner == null)
        {
            return;
        }

        Control? container = GetCombatVfxContainer();
        Vector2? ownerCenterOpt = GetCreatureCenter(owner);
        if (container == null || !ownerCenterOpt.HasValue)
        {
            return;
        }

        try
        {
            Vector2 ownerCenter = ownerCenterOpt.Value;
            Vector2 enemyCenter = GetEnemySideCenter(combatState) ?? ownerCenter + new Vector2(520f, -30f);
            Vector2 avatarPos = ownerCenter + new Vector2(34f, -170f);
            LoadedFrames? avatarFrames = GetOrBuildFrames(SilkMotherAvatarFrames, SilkMotherAvatarFps, loop: false);
            if (avatarFrames != null)
            {
                SpawnBossAvatarSprite(
                    container,
                    avatarPos,
                    avatarFrames,
                    SilkMotherAvatarFps,
                    0.50f,
                    flipH: true,
                    tint: new Color(1.02f, 1.04f, 1.06f, 1f),
                    holdSeconds: 0.25f,
                    fadeOutSeconds: 0.22f,
                    peakFrameIndex: 2,
                    fadeInSeconds: 0.12f,
                    name: "HornetSilkMotherAvatar");
            }

            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.SilkMotherBuildupSfx);
            var timer = new Node2D { Name = "HornetSilkMotherBurstTimer" };
            container.AddChildSafely(timer);
            if (!IsValid(timer) || timer.GetParent() == null)
            {
                if (IsValid(timer))
                {
                    timer.QueueFree();
                }

                return;
            }

            ScheduleAfter(timer, 0.22f, () =>
            {
                if (!IsValid(timer) || timer.IsQueuedForDeletion())
                {
                    return;
                }

                HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.SilkMotherBurstSfx);
                Vector2 netCenter = ownerCenter.Lerp(enemyCenter, 0.55f);
                // 米字交错全屏纯白发光丝网：silkboss_flash_effect 4 个角度叠播（Additive）。
                for (int i = 0; i < 4; i++)
                {
                    PlayAtPosition(
                        netCenter,
                        SilkMotherFlashFrames,
                        fps: SilkMotherFlashFps,
                        scale: 1.65f,
                        rotationRadians: i * Mathf.Pi * 0.25f,
                        loops: 1,
                        additive: true,
                        pollipTint: false);
                }

                SpawnBossGlowAura(netCenter, 230f, new Color(1f, 1f, 1f, 0.26f), 0.38f, "HornetSilkMotherWebGlow");
                SpawnBossRingWave(
                    avatarPos,
                    44f,
                    260f,
                    9f,
                    2f,
                    0.42f,
                    new Color(1f, 1f, 1f, 0.50f),
                    additive: true,
                    name: "HornetSilkMotherHaloWave");

                // 24 条白色涌丝粒子流向大黄蜂与左下灵丝计数器。
                Vector2? counterCenter = SilksongMod.Characters.HornetSilkCounter.TryGetCounterGlobalCenter();
                Vector2 ownerTarget = ownerCenter + new Vector2(0f, -32f);
                const int silkCount = 24;
                for (int i = 0; i < silkCount; i++)
                {
                    int idx = i;
                    float angle = Mathf.Tau * i / silkCount + (i % 3) * 0.11f;
                    float radiusX = 240f + (i * 43 % 170);
                    float radiusY = 130f + (i * 31 % 120);
                    Vector2 start = ownerCenter + new Vector2(
                        Mathf.Cos(angle) * radiusX,
                        -50f + Mathf.Sin(angle) * radiusY);
                    bool toCounter = i % 3 == 0 && counterCenter.HasValue;
                    Vector2 target = toCounter ? counterCenter!.Value : ownerTarget;
                    Sprite2D? thread = SpawnBossSprite(
                        start,
                        SilksongAssetPaths.BossVfxFrame("lend_me_your_silk", "silk_mother_flash", i % 4),
                        scale: 0.34f + (i % 3) * 0.08f,
                        modulate: new Color(1f, 1f, 1f, 0.90f),
                        additive: true,
                        lifetime: 0.95f);
                    if (thread == null)
                    {
                        continue;
                    }

                    thread.FlipH = idx % 2 == 0;
                    thread.Rotation = angle;
                    float delay = (i % 6) * 0.025f;
                    Tween stream = thread.CreateTween();
                    stream.SetParallel(true);
                    stream.TweenProperty(thread, "global_position", target, 0.44f)
                        .SetDelay(delay)
                        .SetTrans(Tween.TransitionType.Cubic)
                        .SetEase(Tween.EaseType.In);
                    stream.TweenProperty(thread, "scale", Vector2.One * 0.14f, 0.44f)
                        .SetDelay(delay)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.In);
                    stream.TweenProperty(thread, "modulate:a", 0f, 0.20f)
                        .SetDelay(delay + 0.28f)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.In);
                }
            });
            ScheduleSafetyFree(timer, 1.8f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlaySilkMotherAvatar 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>大黄蜂脚下深渊黑池地面坐标（供深潜入水/破土水花对齐）。</summary>
    public static Vector2? GetAbyssPoolGroundPoint(Creature? owner)
    {
        Vector2? center = GetCreatureCenter(owner);
        return center.HasValue ? center.Value + AbyssPoolGroundOffset : null;
    }

    /// <summary>
    /// 地面锚定序列帧生成器：所有帧按「底部中心」贴在 groundPosition 上（无 Additive，实色），
    /// 逐帧自动重算 Offset，避免源帧画布尺寸不一致造成上下抖动。
    /// </summary>
    private static HornetGroundedSequenceSprite? SpawnGroundedSequenceSprite(
        Vector2 groundPosition,
        LoadedFrames loaded,
        float scale,
        float rotationRadians,
        Color modulate,
        string name,
        bool loop)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            var sprite = new HornetGroundedSequenceSprite
            {
                Name = name,
                Centered = false,
                SpriteFrames = loaded.Frames,
                Scale = Vector2.One * Mathf.Max(0.05f, scale),
                Rotation = rotationRadians,
                Modulate = modulate,
            };
            container.AddChildSafely(sprite);
            if (!IsValid(sprite) || sprite.GetParent() == null)
            {
                if (IsValid(sprite))
                {
                    sprite.QueueFree();
                }

                return null;
            }

            sprite.GlobalPosition = groundPosition;
            sprite.PlayGrounded(AnimationName, loop);
            return sprite;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnGroundedSequenceSprite 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    /// <summary>临时翻涌深渊黑池（循环 abyss_pool，停留后淡出销毁；用于虚空浪潮敌阵场地）。</summary>
    private static void SpawnTemporaryAbyssPool(Vector2 groundPosition, float scale, float lifetimeSeconds)
    {
        LoadedFrames? loaded = GetOrBuildFrames(AbyssPoolFrames, AbyssPoolFps, loop: true);
        if (loaded == null)
        {
            return;
        }

        try
        {
            HornetGroundedSequenceSprite? pool = SpawnGroundedSequenceSprite(
                groundPosition,
                loaded,
                scale,
                rotationRadians: 0f,
                modulate: new Color(0.94f, 0.86f, 1f, 1f),
                name: "HornetAbyssTempPool",
                loop: true);
            if (pool == null || !IsValid(pool))
            {
                return;
            }

            float safeLifetime = Mathf.Max(0.25f, lifetimeSeconds);
            float hold = safeLifetime * 0.62f;
            float fade = Mathf.Max(0.10f, safeLifetime * 0.38f);
            Tween fadeTween = pool.CreateTween();
            fadeTween.TweenInterval(hold);
            fadeTween.TweenProperty(pool, "modulate:a", 0f, fade)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            fadeTween.Finished += () =>
            {
                if (IsValid(pool) && !pool.IsQueuedForDeletion())
                {
                    pool.QueueFree();
                }
            };
            ScheduleSafetyFree(pool, safeLifetime + 0.7f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnTemporaryAbyssPool 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>
    /// 黑水水花（地面锚定）：<paramref name="outward"/> = false 使用 splash_in（深潜入水向两侧炸开），
    /// true 使用 splash_out（破土冲天炸裂）。源图白色水珠染为深紫黑 / 黑水高亮边（非 Additive）。
    /// </summary>
    public static void PlayAbyssSplash(Vector2 groundCenter, bool outward, float scale = 1.9f)
    {
        if (!IsValid(GetCombatVfxContainer()))
        {
            return;
        }

        try
        {
            Func<int, string> frames = outward ? AbyssSplashOutFrames : AbyssSplashInFrames;
            float fps = outward ? AbyssSplashOutFps : AbyssSplashInFps;
            Color tint = outward
                ? new Color(0.55f, 0.32f, 0.88f, 1f)
                : new Color(0.42f, 0.20f, 0.68f, 1f);
            LoadedFrames? loaded = GetOrBuildFrames(frames, fps, loop: false);
            if (loaded != null)
            {
                HornetGroundedSequenceSprite? splash = SpawnGroundedSequenceSprite(
                    groundCenter,
                    loaded,
                    scale,
                    rotationRadians: 0f,
                    modulate: tint,
                    name: outward ? "HornetAbyssSplashOut" : "HornetAbyssSplashIn",
                    loop: false);
                if (splash != null && IsValid(splash))
                {
                    float duration = loaded.FrameCount / Mathf.Max(1f, fps);
                    Tween fade = splash.CreateTween();
                    fade.TweenInterval(Mathf.Max(0.06f, duration - 0.05f));
                    fade.TweenProperty(splash, "modulate:a", 0f, 0.12f)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.In);
                    fade.Finished += () =>
                    {
                        if (IsValid(splash) && !splash.IsQueuedForDeletion())
                        {
                            splash.QueueFree();
                        }
                    };
                    ScheduleSafetyFree(splash, duration + 0.7f);
                }
            }

            float glowRadius = outward ? 175f : 112f;
            Color glowColor = outward
                ? new Color(0.44f, 0.16f, 0.78f, 0.52f)
                : new Color(0.34f, 0.12f, 0.58f, 0.48f);
            SpawnBossGlowAura(groundCenter + new Vector2(0f, -18f), glowRadius, glowColor, outward ? 0.42f : 0.32f, "HornetAbyssSplashGlow");
            SpawnBossRingWave(
                groundCenter + new Vector2(0f, -4f),
                outward ? 28f : 20f,
                outward ? 235f : 125f,
                outward ? 12f : 7f,
                outward ? 2.5f : 1.5f,
                outward ? 0.42f : 0.28f,
                new Color(0.62f, 0.34f, 1f, 0.68f),
                additive: true,
                name: outward ? "HornetAbyssSplashOutRing" : "HornetAbyssSplashInRing");
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayAbyssSplash 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>
    /// 目标敌人身上/脚下斜向抽出 2 根漆黑尖刺虚空触须（tendril_whip_a 倾角 -22°、tendril_whip_b 倾角 +26°），
    /// 实色漆黑非 Additive（底部锚定于地面），外围叠一层短促暗紫冲击闪光 new Color(0.55, 0.20, 0.90, 0.85)。
    /// 绝不播放失心蕾丝人物本体。每次抽击只负责表现，不触碰战斗数值。
    /// </summary>
    private static void PlayAbyssTendrilPairCore(Vector2 targetCenter, bool counterMode)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            Vector2 groundPoint = targetCenter + AbyssEnemyGroundOffset;
            LoadedFrames? loadedA = GetOrBuildFrames(AbyssTendrilWhipAFrames, AbyssTendrilWhipFps, loop: false);
            LoadedFrames? loadedB = GetOrBuildFrames(AbyssTendrilWhipBFrames, AbyssTendrilWhipFps, loop: false);
            Color blackTint = new(0.88f, 0.78f, 1f, 1f);
            float scaleA = counterMode ? 0.95f : 0.88f;
            float scaleB = counterMode ? 1.04f : 1.00f;

            SpawnTendrilWhipSprite(groundPoint, loadedA, -22f, scaleA, blackTint, "HornetAbyssTendrilWhipA");
            SpawnTendrilWhipSprite(groundPoint, loadedB, 26f, scaleB, blackTint, "HornetAbyssTendrilWhipB");

            // 短促暗紫冲击闪光 + 暗紫地面冲击环。
            Vector2 flashCenter = targetCenter + new Vector2(0f, 34f);
            SpawnBossGlowAura(
                flashCenter,
                counterMode ? 128f : 112f,
                new Color(0.55f, 0.20f, 0.90f, 0.85f),
                0.26f,
                "HornetAbyssTendrilPurpleFlash");
            SpawnBossRingWave(
                groundPoint + new Vector2(0f, -6f),
                24f,
                counterMode ? 188f : 158f,
                counterMode ? 8f : 6f,
                1.5f,
                0.28f,
                new Color(0.55f, 0.20f, 0.90f, 0.55f),
                additive: true,
                name: "HornetAbyssTendrilImpactRing");
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayAbyssTendrilPairCore 失败（已忽略）: {ex.Message}");
        }
    }

    private static void SpawnTendrilWhipSprite(
        Vector2 groundPoint,
        LoadedFrames? loaded,
        float rotationDegrees,
        float scale,
        Color tint,
        string name)
    {
        if (loaded == null)
        {
            return;
        }

        HornetGroundedSequenceSprite? tendril = SpawnGroundedSequenceSprite(
            groundPoint,
            loaded,
            scale,
            Mathf.DegToRad(rotationDegrees),
            tint,
            name,
            loop: false);
        if (tendril == null || !IsValid(tendril))
        {
            return;
        }

        float animDuration = loaded.FrameCount / AbyssTendrilWhipFps;
        Tween fade = tendril.CreateTween();
        fade.TweenInterval(Mathf.Max(0.08f, animDuration * 0.86f));
        fade.TweenProperty(tendril, "modulate:a", 0f, 0.12f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        fade.Finished += () =>
        {
            if (IsValid(tendril) && !tendril.IsQueuedForDeletion())
            {
                tendril.QueueFree();
            }
        };
        ScheduleSafetyFree(tendril, animDuration + 0.7f);
    }

    /// <summary>暗紫黑横向浪光带：从敌阵左侧扫向右侧，横扫整个敌阵。</summary>
    private static void SpawnAbyssSweepWave(Vector2 center, float halfSpan, float duration)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            float safeDuration = Mathf.Max(0.16f, duration);
            const float waveWidth = 360f;
            var root = new Node2D { Name = "HornetAbyssSweepWave" };
            (float offsetY, float amplitude, float cycles, float phase, float width, Color color, bool additive)[] layers =
            [
                ( 0f, 26f, 1.45f, 0.20f, 28f, new Color(0.18f, 0.06f, 0.30f, 0.78f), false),
                (-8f, 20f, 1.90f, 1.10f, 13f, new Color(0.48f, 0.20f, 0.82f, 0.66f), true),
                (-16f, 13f, 2.40f, 2.20f, 5f, new Color(0.82f, 0.58f, 1f, 0.58f), true),
            ];
            for (int layer = 0; layer < layers.Length; layer++)
            {
                var spec = layers[layer];
                var line = new Line2D
                {
                    Name = $"HornetAbyssSweepLayer{layer}",
                    Width = spec.width,
                    DefaultColor = spec.color,
                    Antialiased = true,
                    JointMode = Line2D.LineJointMode.Round,
                    BeginCapMode = Line2D.LineCapMode.Round,
                    EndCapMode = Line2D.LineCapMode.Round,
                };
                if (spec.additive)
                {
                    line.Material = CreateAdditiveMaterial();
                }

                const int pointCount = 42;
                for (int i = 0; i <= pointCount; i++)
                {
                    float t = i / (float)pointCount;
                    float x = Mathf.Lerp(-waveWidth * 0.5f, waveWidth * 0.5f, t);
                    float y = spec.offsetY + Mathf.Sin(t * Mathf.Tau * spec.cycles + spec.phase) * spec.amplitude;
                    line.AddPoint(new Vector2(x, y));
                }

                root.AddChild(line);
            }

            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return;
            }

            root.GlobalPosition = center + new Vector2(-halfSpan, 26f);
            Tween sweep = root.CreateTween();
            sweep.SetParallel(true);
            sweep.TweenProperty(root, "global_position", center + new Vector2(halfSpan, 10f), safeDuration)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            sweep.TweenProperty(root, "modulate:a", 0f, safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            sweep.Finished += () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }
            };
            ScheduleSafetyFree(root, safeDuration + 0.7f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnAbyssSweepWave 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>
    /// 虚空浪潮施放：失心蕾丝武魂真身（实色非 Additive、面向右侧、峰值停留 0.24s）浮现于大黄蜂身前，
    /// 同时在敌方阵地脚下横向铺开 2~3 团翻涌的 abyss_pool 黑潮 + 一道从左向右横扫敌阵的暗紫黑浪光带。
    /// </summary>
    public static void PlayLostLaceVoidTideAvatar(Vector2? casterCenter, ICombatState? combatState)
    {
        if (!casterCenter.HasValue)
        {
            return;
        }

        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            Vector2 selfPos = casterCenter.Value;
            Vector2? sideCenter = GetEnemySideCenter(combatState);
            Vector2 fieldCenter = sideCenter ?? selfPos + new Vector2(520f, -24f);

            // 1) 大黄蜂身前失心蕾丝武魂真身（LL_attack_tendrils_ground）。
            Vector2 avatarPos = selfPos + new Vector2(172f, -42f);
            LoadedFrames? loaded = GetOrBuildFrames(LostLaceTendrilFrames, LostLaceAvatarFps, loop: false);
            if (loaded != null)
            {
                SpawnBossAvatarSprite(
                    container,
                    avatarPos,
                    loaded,
                    LostLaceAvatarFps,
                    0.70f,
                    flipH: true,
                    tint: new Color(0.94f, 0.86f, 1f, 1f),
                    holdSeconds: 0.24f,
                    fadeOutSeconds: 0.20f,
                    peakFrameIndex: 4,
                    fadeInSeconds: 0.10f,
                    name: "HornetLostLaceVoidTideAvatar");
            }

            // 2) 敌方阵地脚下横向铺开 2~3 团 abyss_pool。
            List<Vector2> enemyGrounds = [];
            IReadOnlyList<Creature>? hittable = combatState?.HittableEnemies;
            if (hittable != null)
            {
                for (int i = 0; i < hittable.Count; i++)
                {
                    Creature? enemy = hittable[i];
                    if (enemy == null || enemy.IsDead)
                    {
                        continue;
                    }

                    Vector2? center = GetCreatureCenter(enemy);
                    if (center.HasValue)
                    {
                        enemyGrounds.Add(center.Value + AbyssEnemyGroundOffset);
                    }
                }
            }

            List<Vector2> poolPoints = [];
            if (enemyGrounds.Count == 0)
            {
                Vector2 baseGround = fieldCenter + AbyssEnemyGroundOffset;
                poolPoints.Add(baseGround + new Vector2(-185f, 0f));
                poolPoints.Add(baseGround + new Vector2(0f, 4f));
                poolPoints.Add(baseGround + new Vector2(188f, -2f));
            }
            else if (enemyGrounds.Count == 1)
            {
                Vector2 only = enemyGrounds[0];
                poolPoints.Add(only + new Vector2(-142f, 0f));
                poolPoints.Add(only);
                poolPoints.Add(only + new Vector2(142f, -4f));
            }
            else if (enemyGrounds.Count == 2)
            {
                Vector2 a = enemyGrounds[0];
                Vector2 b = enemyGrounds[1];
                if (a.X > b.X)
                {
                    (a, b) = (b, a);
                }

                poolPoints.Add(a);
                poolPoints.Add((a + b) * 0.5f + new Vector2(0f, 8f));
                poolPoints.Add(b);
            }
            else
            {
                enemyGrounds.Sort((a, b) => a.X.CompareTo(b.X));
                poolPoints.Add(enemyGrounds[0]);
                poolPoints.Add(enemyGrounds[enemyGrounds.Count / 2]);
                poolPoints.Add(enemyGrounds[^1]);
            }

            for (int i = 0; i < poolPoints.Count && i < 3; i++)
            {
                float poolScale = i == 1 ? 0.60f : 0.54f;
                SpawnTemporaryAbyssPool(poolPoints[i], poolScale, lifetimeSeconds: 0.86f);
            }

            // 3) 一道从左向右横扫整个敌阵的暗紫黑浪光带。
            SpawnAbyssSweepWave(fieldCenter, halfSpan: 430f, duration: 0.60f);
            SpawnBossGlowAura(fieldCenter + new Vector2(0f, 26f), 230f, new Color(0.34f, 0.10f, 0.58f, 0.30f), 0.55f, "HornetVoidTideFieldGlow");
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayLostLaceVoidTideAvatar 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>
    /// 虚空浪潮每次出牌触发：在随机目标敌人身上斜向抽出 2 根漆黑尖刺虚空触须 + 暗紫闪光 + 轻微屏震。
    /// 绝不播放失心蕾丝人物本体。
    /// </summary>
    public static void PlayLostLaceTendrilStrike(Vector2 targetCenter)
    {
        PlayAbyssTendrilPairCore(targetCenter, counterMode: false);
        NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);
    }

    /// <summary>
    /// 深潜突袭 Phase 1 演出：在大黄蜂脚下生成常驻翻涌深渊黑池（abyss_pool 循环，含上升暗紫微粒），
    /// 并在大黄蜂身前播放失心蕾丝 LL_dive_in_grounded 武魂真身向下扎入黑池。
    /// 大黄蜂本体下沉与 splash_in 水花由卡牌通过 HornetCreatureVisuals.PlayAbyssalSubmerge / PlayAbyssSplash 触发。
    /// </summary>
    public static void PlayLostLaceAbyssalDiveAvatar(Vector2 selfCenter, Vector2? enemyCenter)
    {
        _ = enemyCenter;
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(AbyssalDiveInFrames, AbyssalDiveInFps, loop: false);
            if (loaded != null)
            {
                SpawnBossAvatarSprite(
                    container,
                    selfCenter + new Vector2(108f, -20f),
                    loaded,
                    AbyssalDiveInFps,
                    0.74f,
                    flipH: true,
                    tint: new Color(0.93f, 0.85f, 1f, 1f),
                    holdSeconds: 0.22f,
                    fadeOutSeconds: 0.20f,
                    peakFrameIndex: 5,
                    fadeInSeconds: 0.09f,
                    name: "HornetLostLaceDiveInAvatar");
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayLostLaceAbyssalDiveAvatar 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>深潜突袭 Phase 2：每个存活敌人脚下破土抽出 2 根尖刺黑虚空触须 + 暗紫闪光（不放蕾丝本体）。</summary>
    public static void PlayLostLaceAbyssalCounter(Vector2 enemyCenter)
    {
        PlayAbyssTendrilPairCore(enemyCenter, counterMode: true);
    }

    /// <summary>
    /// 深潜突袭 Phase 3：破土而出——脚下黑池炸开 splash_out 冲天黑水花 + 失心蕾丝 LL_dive_out_grounded 武魂破土 +
    /// 暗紫冲击波环 + ShakeStrength.Medium 屏震；大黄蜂本体弹射与黑池销毁由 Power 协调。
    /// </summary>
    public static void PlayLostLaceAbyssalEmerge(Vector2 ownerCenter, Vector2? enemyCenter)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            Vector2 groundPoint = ownerCenter + AbyssPoolGroundOffset;
            PlayAbyssSplash(groundPoint, outward: true, scale: 2.15f);

            LoadedFrames? loaded = GetOrBuildFrames(AbyssalDiveOutFrames, AbyssalDiveOutFps, loop: false);
            if (loaded != null)
            {
                SpawnBossAvatarSprite(
                    container,
                    ownerCenter + new Vector2(26f, -18f),
                    loaded,
                    AbyssalDiveOutFps,
                    0.76f,
                    flipH: true,
                    tint: new Color(0.94f, 0.86f, 1f, 1f),
                    holdSeconds: 0.22f,
                    fadeOutSeconds: 0.18f,
                    peakFrameIndex: 8,
                    fadeInSeconds: 0.07f,
                    name: "HornetLostLaceDiveOutAvatar");
            }

            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
            SpawnBossGlowAura(groundPoint + new Vector2(0f, -34f), 190f, new Color(0.46f, 0.18f, 0.76f, 0.48f), 0.48f, "HornetAbyssalEmergeGlow");
            SpawnBossRingWave(
                groundPoint + new Vector2(0f, -12f),
                42f,
                340f,
                17f,
                3f,
                0.46f,
                new Color(0.68f, 0.34f, 1f, 0.82f),
                additive: true,
                name: "HornetAbyssalEmergeShockwave");
            SpawnBossRingWave(
                groundPoint + new Vector2(0f, -12f),
                24f,
                235f,
                9f,
                2f,
                0.36f,
                new Color(0.88f, 0.66f, 1f, 0.68f),
                additive: true,
                name: "HornetAbyssalEmergeShockwaveInner");
            _ = enemyCenter;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayLostLaceAbyssalEmerge 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>生成/替换指定大黄蜂脚下的常驻深渊黑池（深潜潜伏期间留场；目标死亡或战斗结束自动销毁）。</summary>
    public static HornetAbyssPoolVfx? SpawnAbyssDivePool(Creature owner, float scale = 0.85f)
    {
        if (owner == null || owner.IsDead || TestMode.IsOn)
        {
            return null;
        }

        Control? container = GetCombatVfxContainer();
        Vector2? groundPoint = GetAbyssPoolGroundPoint(owner);
        if (container == null || !groundPoint.HasValue)
        {
            return null;
        }

        try
        {
            RemoveAbyssDivePool(owner);
            LoadedFrames? loaded = GetOrBuildFrames(AbyssPoolFrames, AbyssPoolFps, loop: true);
            if (loaded == null)
            {
                return null;
            }

            var pool = new HornetAbyssPoolVfx
            {
                Name = "HornetAbyssPoolVfx",
                TargetCreature = owner,
                GroundOffset = AbyssPoolGroundOffset,
            };
            container.AddChildSafely(pool);
            if (!IsValid(pool) || pool.GetParent() == null)
            {
                if (IsValid(pool))
                {
                    pool.QueueFree();
                }

                return null;
            }

            pool.GlobalPosition = groundPoint.Value;
            pool.Configure(loaded.Frames, scale);
            AbyssPools[owner] = pool;
            return pool;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnAbyssDivePool 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    /// <summary>无条件销毁指定大黄蜂脚下的深渊黑池节点（破土 / 死亡 / Power 移除 / 战斗结束时调用）。</summary>
    public static void RemoveAbyssDivePool(Creature? owner)
    {
        if (owner == null)
        {
            return;
        }

        if (AbyssPools.TryGetValue(owner, out HornetAbyssPoolVfx? pool))
        {
            AbyssPools.Remove(owner);
            if (IsValid(pool) && !pool.IsQueuedForDeletion())
            {
                pool.QueueFree();
            }
        }
    }

    internal static void OnAbyssPoolCleaned(Creature? owner, HornetAbyssPoolVfx node)
    {
        if (owner != null
            && AbyssPools.TryGetValue(owner, out HornetAbyssPoolVfx? existing)
            && ReferenceEquals(existing, node))
        {
            AbyssPools.Remove(owner);
        }
    }

    // ===== 投线器钓鱼重做：把对应的鱼旋转抛射扔出去 + 对应元素火花/灵光 =====

    private static void PreloadAllFishVfxTextures()
    {
        for (int i = 0; i < FishVfxIds.Length; i++)
        {
            GetOrLoadSingleTexture(SilksongAssetPaths.FishVfxTexture(FishVfxIds[i]));
        }
    }

    private static string NextFishTossThrowAnimName()
    {
        int count = ++_fishTossAnimCounter;
        return (count % 2 == 0) ? "tool_throw_alt" : "tool_throw";
    }

    /// <summary>
    /// 衍生鱼牌统一抛鱼演出：大黄蜂播放 ToolThrow Q / Alt Q + fish_toss.ogg；
    /// 敌方鱼（碎甲鳍 / 酸涎飞蚋幼虫 / 盐海胆）高弧抛物线（中点抬高 140px）高速自转 720° 砸向目标/敌阵中央（0.24s），
    /// 命中播 fish_splat.ogg + 元素爆发火花 + 微屏震；
    /// 自身鱼（壳隐士 / 纺鳍 / 飞鳞 / 绿叶虫 / 生质埃拉 / 巨型海凝胶 / 贵妇纱虫）从手部向上高抛旋转划弧（0.24s）并在头顶/身前绽放对应灵光。
    /// 返回动作时长（0.24s），供卡牌等待落点后结算效果。全程纯表现层，不使用随机数。
    /// </summary>
    public static float PlayFishToss(string fishId, bool targetEnemy, Creature owner, Vector2? targetCenter)
    {
        const float duration = 0.24f;
        if (owner == null || string.IsNullOrWhiteSpace(fishId))
        {
            return duration;
        }

        Control? container = GetCombatVfxContainer();
        Vector2? ownerCenterOpt = GetCreatureCenter(owner);
        if (container == null || !ownerCenterOpt.HasValue)
        {
            return duration;
        }

        try
        {
            Vector2 ownerCenter = ownerCenterOpt.Value;
            HornetCreatureVisuals.TryPlayForCreature(
                owner,
                NextFishTossThrowAnimName(),
                vfxName: null,
                sfxPath: null,
                fps: HornetCreatureVisuals.ToolThrowFps);
            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.FishTossSfx);

            Texture2D? texture = GetOrLoadSingleTexture(SilksongAssetPaths.FishVfxTexture(fishId));
            Vector2 start = ownerCenter + (targetEnemy ? new Vector2(58f, -34f) : new Vector2(42f, -48f));
            Vector2 dest = targetEnemy
                ? (targetCenter ?? GetEnemySideCenter(owner.CombatState) ?? ownerCenter + new Vector2(470f, -20f))
                : ownerCenter + new Vector2(72f, -86f);

            if (texture == null)
            {
                // 贴图缺失时仍按时序播放命中/绽放反馈，不阻塞战斗结算。
                Vector2 fallbackCenter = targetEnemy ? dest : ownerCenter + new Vector2(30f, -110f);
                ScheduleFishImpactBurst(owner, fishId, fallbackCenter, targetEnemy, ownerCenter, duration);
                return duration;
            }

            float baseScale = targetEnemy ? 0.95f : 0.92f;
            float arcHeight = targetEnemy ? 140f : 172f;
            Vector2 control = ownerCenter + new Vector2(48f, -246f);
            var sprite = new Sprite2D
            {
                Name = "HornetFishTossSprite",
                Texture = texture,
                Centered = true,
                Scale = Vector2.One * (baseScale * 0.88f),
                Modulate = new Color(1f, 1f, 1f, 0f),
            };
            container.AddChildSafely(sprite);
            if (!IsValid(sprite) || sprite.GetParent() == null)
            {
                if (IsValid(sprite))
                {
                    sprite.QueueFree();
                }

                return duration;
            }

            sprite.GlobalPosition = start;
            Tween tween = sprite.CreateTween();
            tween.TweenMethod(
                Callable.From<float>(progress =>
                {
                    if (!IsValid(sprite) || sprite.IsQueuedForDeletion())
                    {
                        return;
                    }

                    float p = Mathf.Clamp(progress, 0f, 1f);
                    Vector2 position;
                    if (targetEnemy)
                    {
                        position = start.Lerp(dest, p) + new Vector2(0f, -arcHeight * 4f * p * (1f - p));
                    }
                    else
                    {
                        float inv = 1f - p;
                        position = inv * inv * start + 2f * inv * p * control + p * p * dest;
                    }

                    sprite.GlobalPosition = position;
                    sprite.Rotation = Mathf.Tau * 2f * p;
                    float pulse = 0.92f + 0.14f * Mathf.Sin(p * Mathf.Pi);
                    sprite.Scale = Vector2.One * (baseScale * pulse);
                    float alpha = p > 0.86f ? Mathf.Clamp((1f - p) / 0.14f, 0f, 1f) : 1f;
                    sprite.Modulate = new Color(1f, 1f, 1f, alpha);
                }),
                0f,
                1f,
                duration);
            tween.Finished += () =>
            {
                if (IsValid(sprite) && !sprite.IsQueuedForDeletion())
                {
                    sprite.QueueFree();
                }

                if (targetEnemy)
                {
                    HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.FishSplatSfx);
                    NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);
                }

                Vector2 burstCenter = targetEnemy ? dest : ownerCenter + new Vector2(30f, -112f);
                SpawnFishImpactBurst(fishId, burstCenter, targetEnemy, ownerCenter);
            };
            ScheduleSafetyFree(sprite, duration + 0.9f);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayFishToss 失败（已忽略）: {ex.Message}");
        }

        return duration;
    }

    private static void ScheduleFishImpactBurst(Creature owner, string fishId, Vector2 center, bool targetEnemy, Vector2 ownerCenter, float delay)
    {
        try
        {
            var timer = new Node2D { Name = "HornetFishImpactTimer" };
            GetCombatVfxContainer()?.AddChildSafely(timer);
            if (!IsValid(timer) || timer.GetParent() == null)
            {
                if (IsValid(timer))
                {
                    timer.QueueFree();
                }

                return;
            }

            ScheduleAfter(timer, delay, () =>
            {
                if (!IsValid(timer) || timer.IsQueuedForDeletion())
                {
                    return;
                }

                if (targetEnemy)
                {
                    HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.FishSplatSfx);
                    NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);
                }

                SpawnFishImpactBurst(fishId, center, targetEnemy, ownerCenter);
            });
            ScheduleSafetyFree(timer, delay + 0.9f);
        }
        catch (Exception)
        {
            // 表现层失败忽略。
        }
    }

    private static void SpawnFishImpactBurst(string fishId, Vector2 center, bool targetEnemy, Vector2 ownerCenter)
    {
        switch (fishId)
        {
            case "shell_hermit":
                SpawnShellHermitShieldFlash(ownerCenter);
                break;
            case "shardfin":
                SpawnShardfinBurst(center);
                break;
            case "spindlefin":
                SpawnSpindlefinBurst(center);
                break;
            case "flinnlin":
                SpawnFlinnlinBurst(center);
                break;
            case "greenleaf":
                SpawnGreenleafBurst(center);
                break;
            case "plasmella":
                SpawnPlasmellaBurst(center);
                break;
            case "spit_squittle":
                SpawnSpitSquittleBurst(center);
                break;
            case "salt_urchin":
                SpawnSaltUrchinBurst(center);
                break;
            case "grand_sea_gel":
                SpawnGrandSeaGelBurst(center);
                break;
            case "ladys_veil":
                SpawnLadysVeilBurst(center);
                break;
            default:
                SpawnFishElementBurst(center, new Color(0.70f, 0.50f, 1f, 0.80f), new Color(0.95f, 0.88f, 1f, 0.75f), 12, 70f, 150f, false);
                break;
        }
    }

    private static void SpawnShellHermitShieldFlash(Vector2 ownerCenter)
    {
        Vector2 center = ownerCenter + new Vector2(0f, -18f);
        Color blueWhite = new(0.58f, 0.82f, 1f, 0.86f);
        SpawnBossGlowAura(center, 118f, new Color(0.48f, 0.74f, 1f, 0.46f), 0.42f, "HornetFishShellHermitGlow");
        SpawnBossRingWave(center, 28f, 152f, 10f, 2.5f, 0.42f, blueWhite, additive: true, name: "HornetFishShellHermitShieldRing");
        SpawnBossRingWave(center, 20f, 108f, 8f, 2f, 0.34f, new Color(0.88f, 0.96f, 1f, 0.86f), additive: true, name: "HornetFishShellHermitInnerRing");
        SpawnFishSparkParticles(center, blueWhite, new Color(0.90f, 0.96f, 1f, 0.80f), 12, 52f, 125f, false);
    }

    private static void SpawnShardfinBurst(Vector2 center)
    {
        Color icy = new(0.62f, 0.88f, 1f, 0.88f);
        Color iceWhite = new(0.92f, 0.97f, 1f, 0.82f);
        SpawnBossGlowAura(center, 108f, new Color(0.42f, 0.72f, 1f, 0.44f), 0.34f, "HornetFishShardfinGlow");
        SpawnBossRingWave(center, 24f, 142f, 8f, 2f, 0.32f, icy, additive: true, name: "HornetFishShardfinRing");
        SpawnFishSparkParticles(center, icy, iceWhite, 14, 56f, 145f, true);
        SpawnFishSparkParticles(center, iceWhite, icy, 6, 32f, 88f, true);
    }

    private static void SpawnSpindlefinBurst(Vector2 center)
    {
        Color white = new(0.97f, 0.98f, 1f, 0.90f);
        SpawnBossGlowAura(center, 125f, new Color(0.95f, 0.96f, 1f, 0.42f), 0.44f, "HornetFishSpindlefinGlow");
        SpawnBossRingWave(center, 24f, 150f, 8f, 2f, 0.42f, white, additive: true, name: "HornetFishSpindlefinRing");
        SpawnBossArcTrail(center, 78f, -0.4f, 4.4f, 5.5f, white, 0.62f, 2.4f, "HornetFishSpindlefinSilkA");
        SpawnBossArcTrail(center, 52f, 2.4f, 3.4f, 4f, new Color(0.95f, 0.95f, 1f, 0.82f), 0.54f, -2.2f, "HornetFishSpindlefinSilkB");
        SpawnFishSparkParticles(center, white, new Color(0.84f, 0.84f, 1f, 0.78f), 10, 46f, 118f, false);
    }

    private static void SpawnFlinnlinBurst(Vector2 center)
    {
        Color cyan = new(0.54f, 0.93f, 0.96f, 0.82f);
        Color pale = new(0.82f, 0.98f, 1f, 0.72f);
        SpawnBossGlowAura(center, 122f, new Color(0.42f, 0.82f, 0.90f, 0.38f), 0.40f, "HornetFishFlinnlinGlow");
        SpawnBossRingWave(center, 22f, 150f, 7f, 2f, 0.38f, cyan, additive: true, name: "HornetFishFlinnlinRing");
        SpawnBossArcTrail(center, 86f, -2.5f, 1.5f, 5f, cyan, 0.44f, 1.2f, "HornetFishFlinnlinWindA");
        SpawnBossArcTrail(center, 64f, -0.6f, 1.4f, 4f, pale, 0.40f, 1.4f, "HornetFishFlinnlinWindB");
        SpawnFishSparkParticles(center, cyan, pale, 12, 50f, 130f, false);
    }

    private static void SpawnGreenleafBurst(Vector2 center)
    {
        Color leaf = new(0.48f, 0.92f, 0.48f, 0.86f);
        Color paleLeaf = new(0.82f, 1f, 0.64f, 0.80f);
        SpawnBossGlowAura(center, 132f, new Color(0.32f, 0.80f, 0.38f, 0.44f), 0.46f, "HornetFishGreenleafGlow");
        SpawnBossRingWave(center, 24f, 162f, 9f, 2f, 0.44f, leaf, additive: true, name: "HornetFishGreenleafRing");
        SpawnBossRingWave(center, 16f, 112f, 7f, 1.5f, 0.36f, paleLeaf, additive: true, name: "HornetFishGreenleafRingInner");
        SpawnBossArcTrail(center, 80f, 0.1f, 2.6f, 4.5f, leaf, 0.54f, 2.0f, "HornetFishGreenleafArcA");
        SpawnBossArcTrail(center, 58f, 2.6f, 2.0f, 3.5f, paleLeaf, 0.48f, -1.9f, "HornetFishGreenleafArcB");
        SpawnFishSparkParticles(center, leaf, paleLeaf, 14, 44f, 118f, false);
    }

    private static void SpawnPlasmellaBurst(Vector2 center)
    {
        Color blue = new(0.42f, 0.78f, 1f, 0.88f);
        Color whiteBlue = new(0.86f, 0.95f, 1f, 0.82f);
        SpawnBossGlowAura(center, 120f, new Color(0.28f, 0.64f, 1f, 0.44f), 0.40f, "HornetFishPlasmellaGlow");
        SpawnBossRingWave(center, 22f, 148f, 8f, 2f, 0.38f, blue, additive: true, name: "HornetFishPlasmellaRing");
        SpawnFishSparkParticles(center, blue, whiteBlue, 12, 36f, 96f, false);
        SpawnFishSparkParticles(center, whiteBlue, blue, 8, 24f, 70f, false);
    }

    private static void SpawnSpitSquittleBurst(Vector2 center)
    {
        Color toxin = new(0.44f, 0.90f, 0.34f, 0.90f);
        Color acid = new(0.78f, 1f, 0.42f, 0.82f);
        SpawnBossGlowAura(center, 112f, new Color(0.30f, 0.72f, 0.24f, 0.44f), 0.34f, "HornetFishSpitSquittleGlow");
        SpawnBossRingWave(center, 22f, 136f, 7f, 2f, 0.32f, toxin, additive: true, name: "HornetFishSpitSquittleRing");
        SpawnFishSparkParticles(center, toxin, acid, 14, 42f, 112f, false, upBias: 0.25f);
    }

    private static void SpawnSaltUrchinBurst(Vector2 center)
    {
        Color salt = new(0.82f, 0.86f, 0.88f, 0.82f);
        Color pale = new(0.94f, 0.95f, 0.96f, 0.72f);
        SpawnBossGlowAura(center, 118f, new Color(0.74f, 0.78f, 0.82f, 0.36f), 0.38f, "HornetFishSaltUrchinGlow");
        SpawnBossRingWave(center, 22f, 140f, 8f, 2f, 0.36f, salt, additive: true, name: "HornetFishSaltUrchinRing");
        SpawnFishSparkParticles(center, salt, pale, 16, 40f, 126f, false, upBias: 0.2f);
        SpawnBossGlowAura(center + new Vector2(-18f, 6f), 72f, new Color(0.86f, 0.88f, 0.90f, 0.26f), 0.45f, "HornetFishSaltUrchinMistA");
        SpawnBossGlowAura(center + new Vector2(24f, -8f), 58f, new Color(0.86f, 0.88f, 0.90f, 0.24f), 0.42f, "HornetFishSaltUrchinMistB");
    }

    private static void SpawnGrandSeaGelBurst(Vector2 center)
    {
        Color gold = new(1f, 0.84f, 0.42f, 0.90f);
        Color violet = new(0.72f, 0.46f, 1f, 0.82f);
        SpawnBossGlowAura(center, 185f, new Color(1f, 0.76f, 0.34f, 0.42f), 0.55f, "HornetFishGrandSeaGelGlowGold");
        SpawnBossGlowAura(center, 138f, new Color(0.62f, 0.34f, 1f, 0.38f), 0.48f, "HornetFishGrandSeaGelGlowViolet");
        SpawnBossRingWave(center, 30f, 238f, 14f, 2.5f, 0.52f, gold, additive: true, name: "HornetFishGrandSeaGelRingGold");
        SpawnBossRingWave(center, 24f, 190f, 10f, 2f, 0.44f, violet, additive: true, name: "HornetFishGrandSeaGelRingViolet");
        SpawnBossArcTrail(center, 106f, 0f, 2.2f, 6f, gold, 0.62f, 2.6f, "HornetFishGrandSeaGelArcGold");
        SpawnBossArcTrail(center, 84f, 2.2f, 2.0f, 5f, violet, 0.58f, -2.4f, "HornetFishGrandSeaGelArcViolet");
        SpawnFishSparkParticles(center, gold, violet, 16, 60f, 168f, true);
    }

    private static void SpawnLadysVeilBurst(Vector2 center)
    {
        Color paleCyan = new(0.64f, 0.94f, 0.98f, 0.82f);
        Color whiteCyan = new(0.88f, 0.98f, 1f, 0.74f);
        SpawnBossGlowAura(center, 140f, new Color(0.50f, 0.86f, 0.92f, 0.40f), 0.52f, "HornetFishLadysVeilGlow");
        SpawnBossRingWave(center, 24f, 168f, 9f, 2f, 0.48f, paleCyan, additive: true, name: "HornetFishLadysVeilRingA");
        SpawnBossRingWave(center, 16f, 124f, 7f, 1.5f, 0.40f, whiteCyan, additive: true, name: "HornetFishLadysVeilRingB");
        SpawnBossArcTrail(center, 92f, 0.4f, 2.8f, 4f, paleCyan, 0.55f, 1.8f, "HornetFishLadysVeilArcA");
        SpawnBossArcTrail(center, 66f, 2.8f, 2.2f, 3f, whiteCyan, 0.50f, -1.9f, "HornetFishLadysVeilArcB");
        SpawnFishSparkParticles(center, paleCyan, whiteCyan, 12, 48f, 128f, false);
    }

    private static void SpawnFishElementBurst(Vector2 center, Color colorA, Color colorB, int count, float minDist, float maxDist, bool diamonds)
    {
        SpawnBossGlowAura(center, maxDist * 0.92f, colorA, 0.36f, "HornetFishElementGlow");
        SpawnBossRingWave(center, 22f, maxDist, 8f, 2f, 0.34f, colorA, additive: true, name: "HornetFishElementRing");
        SpawnFishSparkParticles(center, colorA, colorB, count, minDist, maxDist, diamonds);
    }

    /// <summary>已渲染抛鱼落点/绽放：对应元素火花 / 灵光粒子向四周飞散（确定性角度，无随机）。</summary>
    private static void SpawnFishSparkParticles(
        Vector2 center,
        Color colorA,
        Color colorB,
        int count,
        float minDistance,
        float maxDistance,
        bool diamonds,
        float upBias = 0f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null || count <= 0)
        {
            return;
        }

        try
        {
            for (int i = 0; i < count; i++)
            {
                float angle = Mathf.Tau * i / count + (i % 3) * 0.19f;
                Vector2 dir = new(Mathf.Cos(angle), Mathf.Sin(angle) - upBias);
                if (dir.LengthSquared() < 0.001f)
                {
                    dir = Vector2.Up;
                }

                dir = dir.Normalized();
                float distance = Mathf.Lerp(minDistance, maxDistance, (i % 5) / 4f);
                float radius = 3.6f + (i % 3) * 1.7f;
                Color color = i % 2 == 0 ? colorA : colorB;
                Polygon2D particle;
                if (diamonds)
                {
                    particle = new Polygon2D
                    {
                        Name = "HornetFishCrystalShard",
                        Polygon = new Vector2[]
                        {
                            new(0f, -radius * 2.1f),
                            new(radius * 0.82f, 0f),
                            new(0f, radius * 2.1f),
                            new(-radius * 0.82f, 0f),
                        },
                        Color = color,
                        Antialiased = true,
                        Rotation = angle,
                        Scale = Vector2.One * 0.66f,
                        Material = CreateAdditiveMaterial(),
                    };
                }
                else
                {
                    particle = new Polygon2D
                    {
                        Name = "HornetFishSpark",
                        Polygon = BuildCirclePoints(radius, 8),
                        Color = color,
                        Antialiased = true,
                        Scale = Vector2.One * 0.68f,
                        Material = CreateAdditiveMaterial(),
                    };
                }

                container.AddChildSafely(particle);
                if (!IsValid(particle) || particle.GetParent() == null)
                {
                    if (IsValid(particle))
                    {
                        particle.QueueFree();
                    }

                    continue;
                }

                particle.GlobalPosition = center;
                Vector2 dest = center + dir * distance;
                float duration = 0.36f + (i % 4) * 0.045f;
                Tween tween = particle.CreateTween();
                tween.SetParallel(true);
                tween.TweenProperty(particle, "global_position", dest, duration)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                tween.TweenProperty(particle, "scale", Vector2.One * (diamonds ? 0.94f : 1.08f), duration)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                tween.TweenProperty(particle, "modulate:a", 0f, duration * 0.78f)
                    .SetDelay(duration * 0.22f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                if (diamonds)
                {
                    tween.TweenProperty(particle, "rotation", particle.Rotation + ((i % 2 == 0) ? 1.1f : -1.1f), duration)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.Out);
                }

                tween.Finished += () =>
                {
                    if (IsValid(particle) && !particle.IsQueuedForDeletion())
                    {
                        particle.QueueFree();
                    }
                };
                ScheduleSafetyFree(particle, duration + 0.6f);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnFishSparkParticles 失败（已忽略）: {ex.Message}");
        }
    }

    private static void SpawnFishEmbers(Vector2 center, Color colorA, Color colorB, int count)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null || count <= 0)
        {
            return;
        }

        try
        {
            for (int i = 0; i < count; i++)
            {
                float x = ((i * 47 % 180) - 90f);
                float y = 20f + (i * 31 % 40);
                float r = 4f + (i % 3) * 1.8f;
                var ember = new Polygon2D
                {
                    Name = "HornetFishLavaEmber",
                    Polygon = BuildCirclePoints(r, 8),
                    Color = i % 2 == 0 ? colorA : colorB,
                    Antialiased = true,
                    Scale = Vector2.One * 0.8f,
                    Material = CreateAdditiveMaterial(),
                };
                container.AddChildSafely(ember);
                if (!IsValid(ember) || ember.GetParent() == null)
                {
                    continue;
                }

                ember.GlobalPosition = center + new Vector2(x, y);
                Vector2 dest = ember.GlobalPosition + new Vector2(x * 0.34f, -(110f + (i % 4) * 24f));
                float duration = 0.48f + (i % 3) * 0.06f;
                Tween tween = ember.CreateTween();
                tween.SetParallel(true);
                tween.TweenProperty(ember, "global_position", dest, duration)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                tween.TweenProperty(ember, "scale", Vector2.One * 0.25f, duration)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                tween.TweenProperty(ember, "modulate:a", 0f, duration * 0.7f)
                    .SetDelay(duration * 0.3f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                tween.Finished += () =>
                {
                    if (IsValid(ember) && !ember.IsQueuedForDeletion())
                    {
                        ember.QueueFree();
                    }
                };
                ScheduleSafetyFree(ember, duration + 0.6f);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnFishEmbers 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>投线器珍稀档（6%）钓出鱼牌时的额外金色星芒闪光反馈。</summary>
    public static void PlayFishingRareCatchFlash(Creature? owner)
    {
        Control? container = GetCombatVfxContainer();
        Vector2? centerOpt = GetCreatureCenter(owner);
        if (container == null || !centerOpt.HasValue)
        {
            return;
        }

        try
        {
            Vector2 center = centerOpt.Value + new Vector2(6f, -10f);
            Color gold = new(1f, 0.84f, 0.36f, 0.92f);
            Color paleGold = new(1f, 0.96f, 0.72f, 0.86f);
            SpawnBossGlowAura(center, 126f, new Color(1f, 0.78f, 0.28f, 0.46f), 0.44f, "HornetFishingRareCatchGlow");
            SpawnBossRingWave(center, 24f, 178f, 9f, 2f, 0.46f, gold, additive: true, name: "HornetFishingRareCatchRing");
            SpawnBossArcTrail(center, 82f, 0f, 2.2f, 4.5f, paleGold, 0.52f, 2.2f, "HornetFishingRareCatchArcA");
            SpawnBossArcTrail(center, 62f, 2.5f, 1.8f, 3.5f, gold, 0.48f, -2.1f, "HornetFishingRareCatchArcB");
            SpawnFishSparkParticles(center, gold, paleGold, 12, 44f, 118f, true);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayFishingRareCatchFlash 失败（已忽略）: {ex.Message}");
        }
    }

    private static void PreloadSequence(string dir, string prefix, float fps, bool loop)
    {
        GetOrBuildFrames(idx => SilksongMod.Assets.SilksongAssetPaths.SpellVfxFrame(dir, prefix, idx), fps, loop);
    }

    /// <summary>释放全部静态 VFX 资源强引用与常驻标记（战斗结束与退出时调用，防止 Texture RID 泄漏）。</summary>
    public static void ReleaseCachedResources()
    {
        ClearAllPersistentMarkers();
        FrameCache.Clear();
        GrowingFrameCache.Clear();
        SingleTextureCache.Clear();
    }

    private static bool CheckPathExistsCached(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        if (!PathExistsCache.TryGetValue(path, out bool exists))
        {
            exists = ResourceLoader.Exists(path);
            PathExistsCache[path] = exists;
        }

        return exists;
    }

    private static Texture2D? GetOrLoadSingleTexture(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        if (SingleTextureCache.TryGetValue(path, out Texture2D? cached))
        {
            if (cached == null || IsValid(cached))
            {
                return cached;
            }
        }

        if (!CheckPathExistsCached(path))
        {
            SingleTextureCache[path] = null;
            return null;
        }

        Texture2D? tex = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
        SingleTextureCache[path] = tex;
        return tex;
    }

    // ===== 公共基础设施 =====

    /// <summary>战斗前景 VFX 容器（TestMode 或未进入战斗房间时返回 null）。</summary>
    public static Control? GetCombatVfxContainer()
    {
        if (TestMode.IsOn)
        {
            return null;
        }

        NCombatRoom? room = NCombatRoom.Instance;
        if (room == null || !GodotObject.IsInstanceValid(room))
        {
            return null;
        }

        Control? container = room.CombatVfxContainer;
        return container != null && GodotObject.IsInstanceValid(container) ? container : null;
    }

    /// <summary>战斗后景 VFX 容器（用于 backLayer 效果）。</summary>
    public static Control? GetBackCombatVfxContainer()
    {
        if (TestMode.IsOn)
        {
            return null;
        }

        NCombatRoom? room = NCombatRoom.Instance;
        if (room == null || !GodotObject.IsInstanceValid(room))
        {
            return null;
        }

        Control? container = room.BackCombatVfxContainer;
        return container != null && GodotObject.IsInstanceValid(container) ? container : null;
    }

    /// <summary>单个生物的中心 / 受击点世界坐标（<c>NCreature.VfxSpawnPosition</c>）。</summary>
    public static Vector2? GetCreatureCenter(Creature? creature)
    {
        if (creature == null || TestMode.IsOn)
        {
            return null;
        }

        NCreature? node = creature.GetCreatureNode();
        if (node == null || !GodotObject.IsInstanceValid(node))
        {
            return null;
        }

        return node.VfxSpawnPosition;
    }

    /// <summary>敌群几何中心世界坐标（<c>VfxCmd.GetSideCenter(CombatSide.Enemy, combatState)</c>）。</summary>
    public static Vector2? GetEnemySideCenter(ICombatState? combatState)
    {
        if (combatState == null || TestMode.IsOn)
        {
            return null;
        }

        Vector2? center = VfxCmd.GetSideCenter(CombatSide.Enemy, combatState);
        if (!center.HasValue)
        {
            return null;
        }

        Vector2 value = center.Value;
        return float.IsFinite(value.X) && float.IsFinite(value.Y) ? value : null;
    }

    /// <summary>指定序列帧是否存在（仅检测首帧 _00.png 并缓存结果，零重复扫盘）。</summary>
    public static bool HasFrames(Func<int, string> framePathFactory)
    {
        try
        {
            string firstPath = framePathFactory(0);
            return CheckPathExistsCached(firstPath);
        }
        catch (Exception)
        {
            return false;
        }
    }

    // ===== 模式 1：弹道飞行 =====

    /// <summary>
    /// 弹道飞行模式：在 startPos 生成 → 播 appearFrames 并转向 endPos →（可选 hoverFrames 循环悬停）
    /// hoverDuration → 切 flyFrames 经 Tween 高频飞至 endPos → 抵达后在 endPos 生成 impactFrames 并销毁本体。
    /// <paramref name="spriteFacesLeft"/> 表示源图尖端默认朝左（此时旋转 = 方向角 + π，使尖端严格指向目标）。
    /// 返回从调用到命中爆发的预计耗时（秒），供调用方用 <c>Cmd.CustomScaledWait</c> 对齐伤害结算。
    /// </summary>
    public static float PlayProjectile(
        Vector2 startPos,
        Vector2 endPos,
        Func<int, string>? appearFrames = null,
        Func<int, string>? flyFrames = null,
        Func<int, string>? impactFrames = null,
        float hoverDuration = 0f,
        float travelDuration = 0.13f,
        float fps = 16f,
        float scale = 1f,
        bool spriteFacesLeft = true,
        Func<int, string>? hoverFrames = null,
        bool alignImpactRotation = false,
        float? impactFps = null,
        float impactHoldSeconds = 0f,
        float impactFadeSeconds = 0f,
        Action? onArrive = null,
        Color? trailColor = null,
        float trailWidth = 2.4f,
        float trailLength = 0f,
        bool? pollipTint = null)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            bool tintPollip = pollipTint ?? HornetRedToolCard.IsPollipVisualTintActive;
            float effectiveImpactFps = impactFps ?? fps;
            LoadedFrames? appear = appearFrames != null ? GetOrBuildFrames(appearFrames, fps, loop: false) : null;
            LoadedFrames? hover = hoverFrames != null ? GetOrBuildFrames(hoverFrames, fps, loop: true) : null;
            LoadedFrames? fly = flyFrames != null ? GetOrBuildFrames(flyFrames, fps, loop: false) : null;
            LoadedFrames? impact = impactFrames != null ? GetOrBuildFrames(impactFrames, effectiveImpactFps, loop: false) : null;
            if (appear == null && fly == null)
            {
                return 0f;
            }

            var root = new Node2D { Name = "HornetVfxProjectile" };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return 0f;
            }

            TintPollip(root, tintPollip);
            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
            };
            root.AddChild(sprite);
            root.GlobalPosition = startPos;

            Vector2 delta = endPos - startPos;
            if (delta.LengthSquared() > 0.0001f)
            {
                // 源图尖端朝左（方向角 π）时，旋转 = 方向角 + π；朝右时旋转 = 方向角。
                root.Rotation = delta.Angle() + (spriteFacesLeft ? Mathf.Pi : 0f);
            }

            root.Scale = Vector2.One * scale;

            float appearDuration = appear != null ? appear.FrameCount / Mathf.Max(1f, fps) : 0f;
            float hoverSeconds = Mathf.Max(0f, hoverDuration);
            float travelSeconds = Mathf.Max(0.01f, travelDuration);
            float totalDelay = appearDuration + hoverSeconds + (fly != null ? travelSeconds : 0f);

            if (appear != null)
            {
                sprite.SpriteFrames = appear.Frames;
                sprite.Play(new StringName(AnimationName));
            }

            ScheduleSafetyFree(root, totalDelay + 1.5f);

            Action beginHover = () =>
            {
                if (!IsValid(root) || !IsValid(sprite) || root.IsQueuedForDeletion() || hover == null || hoverSeconds <= 0f)
                {
                    return;
                }

                sprite.SpriteFrames = hover.Frames;
                sprite.Play(new StringName(AnimationName));
            };

            Action startFly = () =>
            {
                if (!IsValid(root) || !IsValid(sprite) || root.IsQueuedForDeletion())
                {
                    return;
                }

                if (fly == null)
                {
                    root.QueueFree();
                    return;
                }

                sprite.SpriteFrames = fly.Frames;
                sprite.Play(new StringName(AnimationName));

                // 可选速度线拖尾（还原 ToolPin.ptSpeedLines 等高速飞行物的细长运动拖尾）。
                Line2D? trailLine = null;
                if (trailColor.HasValue && trailLength > 0.001f)
                {
                    trailLine = new Line2D
                    {
                        Name = "HornetVfxSpeedTrail",
                        Width = Mathf.Max(1f, trailWidth),
                        DefaultColor = trailColor.Value,
                        Antialiased = true,
                        JointMode = Line2D.LineJointMode.Round,
                        BeginCapMode = Line2D.LineCapMode.Round,
                        EndCapMode = Line2D.LineCapMode.Round,
                    };
                    container.AddChildSafely(trailLine);
                    if (IsValid(trailLine) && trailLine.GetParent() != null)
                    {
                        trailLine.GlobalPosition = startPos;
                        ScheduleSafetyFree(trailLine, travelSeconds + 1.5f);
                    }
                    else
                    {
                        trailLine = null;
                    }
                }

                Vector2 flyStart = root.GlobalPosition;
                Vector2 flyDelta = endPos - flyStart;
                Vector2 flyDir = flyDelta.LengthSquared() > 0.0001f ? flyDelta.Normalized() : Vector2.Right;
                Tween tween = root.CreateTween();
                if (trailLine != null)
                {
                    Line2D capturedTrail = trailLine;
                    tween.TweenMethod(
                            Callable.From<float>(progress =>
                            {
                                if (!IsValid(root) || root.IsQueuedForDeletion())
                                {
                                    return;
                                }

                                float p = Mathf.Clamp(progress, 0f, 1f);
                                float eased = p * p; // 与 Quad/EaseIn 一致
                                Vector2 pos = flyStart.Lerp(endPos, eased);
                                root.GlobalPosition = pos;
                                if (IsValid(capturedTrail))
                                {
                                    float length = trailLength * Mathf.Lerp(0.35f, 1f, p);
                                    Vector2 tail = pos - flyDir * length;
                                    capturedTrail.ClearPoints();
                                    capturedTrail.AddPoint(tail - startPos);
                                    capturedTrail.AddPoint(pos - startPos);
                                }
                            }),
                            0f,
                            1f,
                            travelSeconds)
                        .SetTrans(Tween.TransitionType.Linear);
                }
                else
                {
                    tween.TweenProperty(root, "global_position", endPos, travelSeconds)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.In);
                }

                tween.Finished += () =>
                {
                    if (!IsValid(root))
                    {
                        if (trailLine != null && IsValid(trailLine) && !trailLine.IsQueuedForDeletion())
                        {
                            trailLine.QueueFree();
                        }

                        return;
                    }

                    if (trailLine != null && IsValid(trailLine) && !trailLine.IsQueuedForDeletion())
                    {
                        trailLine.QueueFree();
                    }

                    root.QueueFree();
                    if (impact != null)
                    {
                        Control? impactContainer = GetCombatVfxContainer();
                        if (impactContainer != null)
                        {
                            float impactRotation = alignImpactRotation
                                ? delta.Angle() + (spriteFacesLeft ? Mathf.Pi : 0f)
                                : 0f;
                            if (impactHoldSeconds > 0.001f || impactFadeSeconds > 0.001f)
                            {
                                SpawnSpriteHoldFade(
                                    impactContainer,
                                    endPos,
                                    impact,
                                    effectiveImpactFps,
                                    scale,
                                    impactRotation,
                                    Mathf.Max(0f, impactHoldSeconds),
                                    Mathf.Max(0f, impactFadeSeconds),
                                    tintPollip);
                            }
                            else
                            {
                                SpawnSprite(impactContainer, endPos, impact, effectiveImpactFps, scale, impactRotation, loops: 1, pollipTint: tintPollip);
                            }
                        }
                    }

                    onArrive?.Invoke();
                };
            };

            if (appearDuration > 0.001f)
            {
                ScheduleAfter(root, appearDuration, beginHover);
                ScheduleAfter(root, appearDuration + hoverSeconds, startFly);
            }
            else
            {
                beginHover();
                if (hoverSeconds > 0.001f)
                {
                    ScheduleAfter(root, hoverSeconds, startFly);
                }
                else
                {
                    startFly();
                }
            }

            return totalDelay;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayProjectile 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    // ===== 模式 2：贯穿 / 冲刺 =====

    /// <summary>
    /// 贯穿 / 冲刺模式：沿 startPos → endPos 连线中点自动旋转对准并播放贯穿序列帧，播完 AnimationFinished 自动销毁；
    /// <paramref name="fitLength"/> 为 true 时按连线距离自动缩放；可选叠加沿同路线高速飞出的飞刃序列帧。
    /// </summary>
    public static bool PlayBeam(
        Vector2 startPos,
        Vector2 endPos,
        Func<int, string> beamFrames,
        float fps = 20f,
        float scale = 1f,
        bool spriteFacesLeft = true,
        bool fitLength = false,
        Func<int, string>? bladeFrames = null,
        float bladeTravelDuration = 0.12f,
        bool bladeFacesLeft = false,
        float bladeScale = 1f,
        bool additive = false,
        bool? pollipTint = null)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return false;
        }

        try
        {
            bool tintPollip = pollipTint ?? HornetRedToolCard.IsPollipVisualTintActive;
            Vector2 delta = endPos - startPos;
            float distance = delta.Length();
            if (distance <= 0.01f)
            {
                return false;
            }

            bool beamPlayed = false;
            LoadedFrames? beam = GetOrBuildFrames(beamFrames, fps, loop: false);
            if (beam != null)
            {
                float useScale = fitLength ? Mathf.Clamp(distance / 520f, 0.8f, 2.6f) : scale;
                var root = new Node2D { Name = "HornetVfxBeam" };
                container.AddChildSafely(root);
                if (IsValid(root) && root.GetParent() != null)
                {
                    TintPollip(root, tintPollip);
                    root.GlobalPosition = (startPos + endPos) * 0.5f;
                    root.Rotation = delta.Angle() + (spriteFacesLeft ? Mathf.Pi : 0f);
                    root.Scale = Vector2.One * useScale;

                    var sprite = new AnimatedSprite2D
                    {
                        Name = "Sprite",
                        Centered = true,
                        SpriteFrames = beam.Frames,
                    };
                    if (additive)
                    {
                        sprite.Material = CreateAdditiveMaterial();
                    }

                    root.AddChild(sprite);
                    sprite.Position = Vector2.Zero;
                    sprite.Play(new StringName(AnimationName));

                    Node2D capturedRoot = root;
                    AnimatedSprite2D capturedSprite = sprite;
                    sprite.AnimationFinished += () =>
                    {
                        if (IsValid(capturedRoot) && !capturedRoot.IsQueuedForDeletion())
                        {
                            capturedRoot.QueueFree();
                        }
                    };
                    ScheduleSafetyFree(root, beam.FrameCount / Mathf.Max(1f, fps) + 1.0f);
                    beamPlayed = true;
                }
            }

            if (bladeFrames != null)
            {
                PlayProjectile(
                    startPos,
                    endPos,
                    appearFrames: null,
                    flyFrames: bladeFrames,
                    impactFrames: null,
                    hoverDuration: 0f,
                    travelDuration: Mathf.Max(0.02f, bladeTravelDuration),
                    fps: fps,
                    scale: bladeScale,
                    spriteFacesLeft: bladeFacesLeft,
                    pollipTint: tintPollip);
            }

            return beamPlayed;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayBeam 失败（已忽略）: {ex.Message}");
            return false;
        }
    }

    // ===== 扩散光环（Tween 缩放扩散 + 透明度淡出） =====

    /// <summary>
    /// 扩散光环模式：在 <paramref name="position"/> 生成单帧或序列帧节点，Tween 并行执行缩放扩散
    /// （startScale → endScale，Quad/Out）与透明度淡出（modulate:a: startAlpha → 0f），
    /// Tween.Finished 自动 QueueFree 并附带安全超时兜底（供符文之怒声纳扩散光环使用）。
    /// </summary>
    public static Node2D? PlayExpandingRing(
        Vector2 position,
        Func<int, string> frames,
        float startScale = 0.35f,
        float endScale = 1.95f,
        float duration = 0.38f,
        float startAlpha = 1f,
        float fps = 18f,
        float rotationRadians = 0f,
        bool backLayer = false)
    {
        Control? container = backLayer ? GetBackCombatVfxContainer() : GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(frames, fps, loop: false);
            if (loaded == null)
            {
                return null;
            }

            var root = new Node2D
            {
                Name = "HornetVfxExpandingRing",
                Scale = Vector2.One * startScale,
                Rotation = rotationRadians,
                Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(startAlpha, 0f, 1f)),
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                return null;
            }

            root.GlobalPosition = position;
            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = loaded.Frames,
            };
            root.AddChild(sprite);
            sprite.Play(new StringName(AnimationName));

            float safeDuration = Mathf.Max(0.01f, duration);
            Tween tween = root.CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(root, "scale", Vector2.One * endScale, safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(root, "modulate:a", 0f, safeDuration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.Finished += () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }
            };

            ScheduleSafetyFree(root, safeDuration + 1.0f);
            return root;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayExpandingRing 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    // ===== 弹性膨胀循环球（原版 Sphere Ball/Grow：0.8→1.7 膨胀 + 0001..0008 循环 + 缩回 1.2 淡出） =====

    /// <summary>
    /// 在 <paramref name="position"/> 生成序列帧节点：先播首帧（第 0 帧）一次，随后循环第 1 帧至末帧；
    /// 同时以 Quad/Out 在 <paramref name="growDuration"/> 内从 <paramref name="startScale"/> 弹性膨胀到
    /// <paramref name="targetScale"/>，保持 <paramref name="holdDuration"/> 后在 <paramref name="endDuration"/>
    /// 内缩回 <paramref name="endScale"/> 并淡出至透明，随后 QueueFree（附带安全超时自毁）。
    /// </summary>
    public static Node2D? PlayGrowingLoop(
        Vector2 position,
        Func<int, string> frames,
        float startScale = 0.8f,
        float targetScale = 1.7f,
        float growDuration = 0.25f,
        float holdDuration = 0.55f,
        float endScale = 1.2f,
        float fps = 20f,
        float endDuration = 0.08f,
        bool backLayer = false,
        bool additive = false,
        bool? pollipTint = null)
    {
        Control? container = backLayer ? GetBackCombatVfxContainer() : GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            float safeFps = Mathf.Max(1f, fps);
            GrowingFrames? loaded = GetOrBuildGrowingFrames(frames, safeFps);
            if (loaded == null)
            {
                return null;
            }

            var root = new Node2D
            {
                Name = "HornetVfxGrowingLoop",
                Scale = Vector2.One * Mathf.Max(0.01f, startScale),
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                if (IsValid(root))
                {
                    root.QueueFree();
                }

                return null;
            }

            TintPollip(root, pollipTint);
            root.GlobalPosition = position;
            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = loaded.Frames,
            };
            if (additive)
            {
                sprite.Material = CreateAdditiveMaterial();
            }

            root.AddChild(sprite);

            StringName introKey = new(GrowingIntroAnimationName);
            StringName loopKey = new(GrowingLoopAnimationName);
            Node2D capturedRoot = root;
            AnimatedSprite2D capturedSprite = sprite;

            // 先完整播放单帧 intro（0000），随后切入循环 loop（0001..末帧）。
            Action startLoopIfIntroDone = () =>
            {
                if (!IsValid(capturedRoot) || capturedRoot.IsQueuedForDeletion()
                    || !IsValid(capturedSprite) || capturedSprite.IsQueuedForDeletion())
                {
                    return;
                }

                if (capturedSprite.Animation == introKey)
                {
                    capturedSprite.Play(loopKey);
                }
            };
            sprite.AnimationFinished += startLoopIfIntroDone;
            sprite.Play(introKey);
            // 单帧动画兼容兜底：即使未触发 AnimationFinished，也在 1/fps 后切循环。
            ScheduleAfter(root, 1f / safeFps, startLoopIfIntroDone);

            float safeGrow = Mathf.Max(0.01f, growDuration);
            float safeHold = Mathf.Max(0f, holdDuration);
            float safeEnd = Mathf.Max(0.01f, endDuration);
            Tween tween = root.CreateTween();
            tween.TweenProperty(root, "scale", Vector2.One * Mathf.Max(0.01f, targetScale), safeGrow)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            if (safeHold > 0.001f)
            {
                tween.TweenInterval(safeHold);
            }

            tween.TweenProperty(root, "scale", Vector2.One * Mathf.Max(0.01f, endScale), safeEnd)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Parallel().TweenProperty(root, "modulate:a", 0f, safeEnd)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                if (IsValid(capturedRoot) && !capturedRoot.IsQueuedForDeletion())
                {
                    capturedRoot.QueueFree();
                }
            };

            ScheduleSafetyFree(root, safeGrow + safeHold + safeEnd + 1.0f);
            return root;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayGrowingLoop 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    // ===== 模式 3：目标 / 区域挂载 =====

    public static AnimatedSprite2D? PlayAtPosition(
        Vector2 position,
        Func<int, string> frames,
        float fps = 16f,
        float scale = 1f,
        float rotationRadians = 0f,
        int loops = 1,
        bool backLayer = false,
        Vector2? scaleVector = null,
        bool additive = false,
        bool? pollipTint = null)
    {
        Control? container = backLayer ? GetBackCombatVfxContainer() : GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            int safeLoops = Mathf.Max(1, loops);
            LoadedFrames? loaded = GetOrBuildFrames(frames, fps, loop: safeLoops > 1);
            if (loaded == null)
            {
                return null;
            }

            AnimatedSprite2D? sprite = SpawnSprite(container, position, loaded, fps, scale, rotationRadians, safeLoops, pollipTint);
            if (sprite != null && IsValid(sprite))
            {
                if (scaleVector.HasValue)
                {
                    sprite.Scale = scaleVector.Value;
                }

                if (additive)
                {
                    sprite.Material = CreateAdditiveMaterial();
                }
            }

            return sprite;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayAtPosition 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    public static AnimatedSprite2D? PlayOnTarget(
        Creature? target,
        Func<int, string> frames,
        float fps = 16f,
        float scale = 1f,
        float rotationRadians = 0f,
        int loops = 1,
        bool backLayer = false)
    {
        Vector2? position = GetCreatureCenter(target);
        return position.HasValue
            ? PlayAtPosition(position.Value, frames, fps, scale, rotationRadians, loops, backLayer)
            : null;
    }

    public static AnimatedSprite2D? PlayOnEnemySide(
        ICombatState? combatState,
        Func<int, string> frames,
        float fps = 16f,
        float scale = 1f,
        float rotationRadians = 0f,
        int loops = 1,
        bool backLayer = false)
    {
        Vector2? position = GetEnemySideCenter(combatState);
        return position.HasValue
            ? PlayAtPosition(position.Value, frames, fps, scale, rotationRadians, loops, backLayer)
            : null;
    }

    /// <summary>
    /// 在指定位置播放一次性序列帧：动画播完后原地停顿 <paramref name="holdSeconds"/>，
    /// 再以 <paramref name="fadeSeconds"/> 淡出并自动销毁（供钉入 / 展开 / 落地 / 爆裂残留等清晰停顿表现）。
    /// </summary>
    public static AnimatedSprite2D? PlayAtPositionHoldFade(
        Vector2 position,
        Func<int, string> frames,
        float fps = 16f,
        float scale = 1f,
        float rotationRadians = 0f,
        float holdSeconds = 0f,
        float fadeSeconds = 0.15f,
        bool backLayer = false,
        bool? pollipTint = null)
    {
        Control? container = backLayer ? GetBackCombatVfxContainer() : GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            LoadedFrames? loaded = GetOrBuildFrames(frames, fps, loop: false);
            if (loaded == null)
            {
                return null;
            }

            return SpawnSpriteHoldFade(
                container,
                position,
                loaded,
                fps,
                scale,
                rotationRadians,
                Mathf.Max(0f, holdSeconds),
                Mathf.Max(0f, fadeSeconds),
                pollipTint);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayAtPositionHoldFade 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 苍白之爪专用弹道模式（还原原版 Hornet Finger Blade：浮现 → 扇形角度悬停 → 转向目标并短暂后坐蓄力 → 发射回调 → 高速飞向目标 → 命中回调）。
    /// 返回从调用起到命中目标的预计总耗时（秒）。
    /// </summary>
    public static float PlayRecoilProjectile(
        Vector2 startPos,
        Vector2 endPos,
        Func<int, string>? appearFrames,
        Func<int, string>? hoverFrames,
        Func<int, string> flyFrames,
        Func<int, string>? impactFrames = null,
        float idleAngleRadians = 0f,
        float hoverDuration = 0.18f,
        float recoilDistance = 32f,
        float recoilDuration = 0.16f,
        float travelDuration = 0.18f,
        float fps = 20f,
        float scale = 1f,
        bool spriteFacesLeft = true,
        Action? onLaunch = null,
        Action? onImpact = null,
        float hoverFps = 12f,
        float flyFps = -1f,
        float impactFps = 20f,
        bool additive = false,
        bool? pollipTint = null)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            bool tintPollip = pollipTint ?? HornetRedToolCard.IsPollipVisualTintActive;
            float safeFps = Mathf.Max(1f, fps);
            float safeHoverFps = Mathf.Max(1f, hoverFps);
            float safeFlyFps = Mathf.Max(1f, flyFps > 0f ? flyFps : safeFps);
            float safeImpactFps = Mathf.Max(1f, impactFps);
            LoadedFrames? appear = appearFrames != null ? GetOrBuildFrames(appearFrames, safeFps, loop: false) : null;
            LoadedFrames? hover = hoverFrames != null ? GetOrBuildFrames(hoverFrames, safeHoverFps, loop: true) : null;
            LoadedFrames? fly = GetOrBuildFrames(flyFrames, safeFlyFps, loop: true);
            LoadedFrames? impact = impactFrames != null ? GetOrBuildFrames(impactFrames, safeImpactFps, loop: false) : null;

            if (appear == null && fly == null)
            {
                return 0f;
            }

            Vector2 delta = endPos - startPos;
            Vector2 dir = delta.LengthSquared() > 0.01f ? delta.Normalized() : Vector2.Right;
            float aimAngle = dir.Angle() + (spriteFacesLeft ? Mathf.Pi : 0f);
            float appearSeconds = appear != null ? appear.FrameCount / safeFps : 0f;
            float hoverSeconds = Mathf.Max(0f, hoverDuration);
            float recoilSeconds = Mathf.Max(0.02f, recoilDuration);
            float travelSeconds = Mathf.Max(0.04f, travelDuration);
            float totalDelay = appearSeconds + hoverSeconds + recoilSeconds + travelSeconds;

            var root = new Node2D
            {
                Name = "HornetVfxRecoilProjectile",
                Scale = Vector2.One * scale,
                Rotation = idleAngleRadians,
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                return 0f;
            }

            TintPollip(root, tintPollip);
            root.GlobalPosition = startPos;

            LoadedFrames initial = appear ?? hover ?? fly!;
            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = initial.Frames,
            };
            if (additive)
            {
                sprite.Material = CreateAdditiveMaterial();
            }

            root.AddChild(sprite);
            sprite.Play(new StringName(AnimationName));

            ScheduleSafetyFree(root, totalDelay + 1.5f);

            Action beginHover = () =>
            {
                if (!IsValid(root) || !IsValid(sprite) || root.IsQueuedForDeletion())
                {
                    return;
                }

                if (hover != null)
                {
                    sprite.SpriteFrames = hover.Frames;
                    sprite.Play(new StringName(AnimationName));
                }
            };

            Action beginRecoilAndFly = () =>
            {
                if (!IsValid(root) || !IsValid(sprite) || root.IsQueuedForDeletion())
                {
                    return;
                }

                Vector2 recoilPos = startPos - dir * Mathf.Max(0f, recoilDistance);
                Tween recoilTween = root.CreateTween();
                recoilTween.SetParallel(true);
                recoilTween.TweenProperty(root, "rotation", aimAngle, recoilSeconds)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                recoilTween.TweenProperty(root, "global_position", recoilPos, recoilSeconds)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                recoilTween.Finished += () =>
                {
                    if (!IsValid(root) || !IsValid(sprite) || root.IsQueuedForDeletion())
                    {
                        return;
                    }

                    onLaunch?.Invoke();

                    if (fly != null)
                    {
                        sprite.SpriteFrames = fly.Frames;
                        sprite.Play(new StringName(AnimationName));
                    }

                    Tween flyTween = root.CreateTween();
                    flyTween.TweenProperty(root, "global_position", endPos, travelSeconds)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.In);
                    flyTween.Finished += () =>
                    {
                        if (!IsValid(root))
                        {
                            return;
                        }

                        root.QueueFree();
                        onImpact?.Invoke();
                        if (impact != null)
                        {
                            Control? impactContainer = GetCombatVfxContainer();
                            if (impactContainer != null)
                            {
                                SpawnSprite(impactContainer, endPos, impact, safeImpactFps, scale, 0f, loops: 1, pollipTint: tintPollip);
                            }
                        }
                    };
                };
            };

            if (appearSeconds > 0.001f)
            {
                ScheduleAfter(root, appearSeconds, beginHover);
            }
            else
            {
                beginHover();
            }

            ScheduleAfter(root, appearSeconds + hoverSeconds, beginRecoilAndFly);
            return totalDelay;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayRecoilProjectile 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    /// <summary>
    /// 十字绣原版连斩（还原 Hornet_cross_slash_extra 3 轨叠合）：
    /// 在 <paramref name="center"/> 播放首帧角色蓄斩姿势（0000）以及双层交错十字斩击帧（0001→0002→0004→0005），
    /// 总时长约 0.58s（乘以 <paramref name="durationScale"/>），播完自动销毁。
    /// </summary>
    public static float PlayCrossSlashStyle(
        Vector2 center,
        Func<int, string> crossSlashFrames,
        float scale = 0.85f,
        float durationScale = 1.15f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return 0f;
        }

        try
        {
            float safeScale = Mathf.Max(0.5f, durationScale);
            Dictionary<int, Texture2D> texCache = [];
            for (int i = 0; i <= 5; i++)
            {
                Texture2D? tex = GetOrLoadSingleTexture(crossSlashFrames(i));
                if (tex != null)
                {
                    texCache[i] = tex;
                }
            }

            if (texCache.Count == 0)
            {
                return 0f;
            }

            var root = new Node2D
            {
                Name = "HornetVfxCrossSlashStyle",
                Scale = Vector2.One * scale,
            };
            container.AddChildSafely(root);
            if (!IsValid(root) || root.GetParent() == null)
            {
                return 0f;
            }

            root.GlobalPosition = center;

            var charLayer = new Sprite2D { Name = "HornetCharacter", Centered = true, Visible = false };
            var art1Layer = new Sprite2D { Name = "HornetArt1", Centered = true, Visible = false };
            var art2Layer = new Sprite2D { Name = "HornetArt2", Centered = true, Visible = false };
            root.AddChild(charLayer);
            root.AddChild(art1Layer);
            root.AddChild(art2Layer);

            void ScheduleLayer(Sprite2D layer, float timeSec, int frameIdx, Vector2 offset, float rotDeg)
            {
                Action apply = () =>
                {
                    if (!IsValid(root) || root.IsQueuedForDeletion() || !IsValid(layer))
                    {
                        return;
                    }

                    if (frameIdx < 0 || !texCache.TryGetValue(frameIdx, out Texture2D? tex))
                    {
                        layer.Visible = false;
                        return;
                    }

                    layer.Texture = tex;
                    layer.Position = offset;
                    layer.Rotation = Mathf.DegToRad(rotDeg);
                    layer.Visible = true;
                };

                if (timeSec <= 0.001f)
                {
                    apply();
                }
                else
                {
                    ScheduleAfter(root, timeSec * safeScale, apply);
                }
            }

            // 轨道 1：Hornet_character（首帧 0000 闪现）
            ScheduleLayer(charLayer, 0.000f, 0, Vector2.Zero, 0f);
            ScheduleLayer(charLayer, 0.055f, -1, Vector2.Zero, 0f);

            // 轨道 2：Hornet_art（原版 0001→0002→空→0004→0005→空→0001→0002→0004→0005→空）
            ScheduleLayer(art1Layer, 0.036f, 1, new Vector2(-18f, -10f), -6f);
            ScheduleLayer(art1Layer, 0.078f, 2, new Vector2(-8f, -6f), -4f);
            ScheduleLayer(art1Layer, 0.125f, -1, Vector2.Zero, 0f);
            ScheduleLayer(art1Layer, 0.179f, 4, new Vector2(18f, 6f), 5f);
            ScheduleLayer(art1Layer, 0.222f, 5, new Vector2(24f, 10f), 7f);
            ScheduleLayer(art1Layer, 0.268f, -1, Vector2.Zero, 0f);
            ScheduleLayer(art1Layer, 0.321f, 1, new Vector2(8f, -14f), -10f);
            ScheduleLayer(art1Layer, 0.365f, 2, new Vector2(16f, -8f), -6f);
            ScheduleLayer(art1Layer, 0.405f, 4, new Vector2(28f, 4f), 6f);
            ScheduleLayer(art1Layer, 0.450f, 5, new Vector2(36f, 8f), 8f);
            ScheduleLayer(art1Layer, 0.520f, -1, Vector2.Zero, 0f);

            // 轨道 3：Hornet_art2（交错叠加，制造高速十字连斩的残影密度）
            ScheduleLayer(art2Layer, 0.107f, 1, new Vector2(14f, 12f), 14f);
            ScheduleLayer(art2Layer, 0.150f, 2, new Vector2(8f, 8f), 10f);
            ScheduleLayer(art2Layer, 0.195f, -1, Vector2.Zero, 0f);
            ScheduleLayer(art2Layer, 0.225f, 4, new Vector2(-14f, 14f), -14f);
            ScheduleLayer(art2Layer, 0.268f, 5, new Vector2(-18f, 16f), -12f);
            ScheduleLayer(art2Layer, 0.310f, -1, Vector2.Zero, 0f);

            float totalDuration = 0.54f * safeScale;
            ScheduleAfter(root, totalDuration + 0.05f, () =>
            {
                if (IsValid(root) && !root.IsQueuedForDeletion())
                {
                    root.QueueFree();
                }
            });
            ScheduleSafetyFree(root, totalDuration + 1.0f);
            return totalDuration;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayCrossSlashStyle 失败（已忽略）: {ex.Message}");
            return 0f;
        }
    }

    // ===== 模式 4：常驻标记 =====

    /// <summary>
    /// 为指定目标挂载常驻循环微标（例如燃烧符文）。同一 (target, markerKey) 重复挂载会先移除旧标记；
    /// 目标死亡或节点失效时由标记节点自动清理。
    /// </summary>
    public static HornetPersistentMarkerVfx? AttachPersistentMarker(
        Creature? target,
        string markerKey,
        Func<int, string> frames,
        float fps = 12f,
        float scale = 1f,
        Vector2? offset = null)
    {
        if (target == null || target.IsDead || string.IsNullOrWhiteSpace(markerKey) || TestMode.IsOn)
        {
            return null;
        }

        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return null;
        }

        try
        {
            RemovePersistentMarker(target, markerKey);
            Vector2? center = GetCreatureCenter(target);
            if (!center.HasValue)
            {
                return null;
            }

            LoadedFrames? loaded = GetOrBuildFrames(frames, fps, loop: true);
            if (loaded == null)
            {
                return null;
            }

            Vector2 useOffset = offset ?? Vector2.Zero;
            var marker = new HornetPersistentMarkerVfx
            {
                Name = "HornetPersistentMarker",
                TargetCreature = target,
                MarkerKey = markerKey,
                Offset = useOffset,
            };
            var sprite = new AnimatedSprite2D
            {
                Name = "Sprite",
                Centered = true,
                SpriteFrames = loaded.Frames,
                Scale = Vector2.One * scale,
            };
            marker.AddChild(sprite);
            container.AddChildSafely(marker);
            if (!IsValid(marker) || marker.GetParent() == null)
            {
                return null;
            }

            marker.GlobalPosition = center.Value + useOffset;
            sprite.Play(new StringName(AnimationName));
            PersistentMarkers[(target, markerKey)] = marker;
            return marker;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] AttachPersistentMarker 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    public static void RemovePersistentMarker(Creature? target, string markerKey)
    {
        if (target == null || string.IsNullOrWhiteSpace(markerKey))
        {
            return;
        }

        (Creature Target, string Key) key = (target, markerKey);
        if (!PersistentMarkers.TryGetValue(key, out HornetPersistentMarkerVfx? marker))
        {
            return;
        }

        PersistentMarkers.Remove(key);
        if (IsValid(marker) && !marker.IsQueuedForDeletion())
        {
            marker.QueueFree();
        }
    }

    public static void ClearAllPersistentMarkers()
    {
        foreach (HornetPersistentMarkerVfx marker in PersistentMarkers.Values)
        {
            if (IsValid(marker) && !marker.IsQueuedForDeletion())
            {
                marker.QueueFree();
            }
        }

        PersistentMarkers.Clear();

        // 同步销毁全部深潜突袭常驻深渊黑池节点，零残留。
        foreach (HornetAbyssPoolVfx pool in AbyssPools.Values)
        {
            if (pool != null && IsValid(pool) && !pool.IsQueuedForDeletion())
            {
                pool.QueueFree();
            }
        }

        AbyssPools.Clear();

        // 同步彻底销毁全部工具持续粒子光环（火刀火星 / 跳蚤秘酿气泡），零残留。
        foreach (HornetToolParticleHaloVfx halo in ParticleHalos.Values)
        {
            if (halo == null)
            {
                continue;
            }

            if (halo.Emitter != null && IsValid(halo.Emitter))
            {
                halo.Emitter.Emitting = false;
            }

            if (IsValid(halo) && !halo.IsQueuedForDeletion())
            {
                halo.QueueFree();
            }
        }

        ParticleHalos.Clear();
    }

    // ===== 模式 5：工具持续粒子光环（燧石板火刀火星 / 跳蚤秘酿金色气泡） =====

    /// <summary>燧石板【火刀】持续火星光环常驻键名。</summary>
    public const string FlintSparkHaloKey = "hornet_flint_sparks_halo";

    /// <summary>跳蚤秘酿持续金色气泡光环常驻键名。</summary>
    public const string FleaBrewBubbleHaloKey = "hornet_flea_brew_bubble_halo";

    private static readonly Dictionary<(Creature Target, string Key), HornetToolParticleHaloVfx> ParticleHalos = new();

    /// <summary>
    /// 燧石板 Pt2 点燃瞬间：大黄蜂身前 Additive 播 1 次 flint_sparks.png（缩放 0.7 → 1.25，0.28s 淡出）
    /// + 短促炽橙爆发粒子。
    /// </summary>
    public static void PlayToolFlintIgnitionBurst(Vector2 position)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            Texture2D? sparksTex = GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("flint_sparks.png"));
            if (sparksTex == null)
            {
                return;
            }

            // 1) 原版炽白金橙火星束（Additive）：缩放 0.7 → 1.25，0.28s 淡出。
            var sprite = new Sprite2D
            {
                Name = "HornetVfxFlintSparks",
                Texture = sparksTex,
                Centered = true,
                Scale = Vector2.One * 0.7f,
                Material = CreateAdditiveMaterial(),
            };
            container.AddChildSafely(sprite);
            if (IsValid(sprite) && sprite.GetParent() != null)
            {
                sprite.GlobalPosition = position;
                Tween tween = sprite.CreateTween();
                tween.SetParallel(true);
                tween.TweenProperty(sprite, "scale", Vector2.One * 1.25f, 0.28f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                tween.TweenProperty(sprite, "modulate:a", 0f, 0.28f)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                tween.Finished += () =>
                {
                    if (IsValid(sprite) && !sprite.IsQueuedForDeletion())
                    {
                        sprite.QueueFree();
                    }
                };
                ScheduleSafetyFree(sprite, 0.28f + 1.0f);
            }

            // 2) 短促炽橙爆发粒子（一次性 surged 火星）。
            var burst = new CpuParticles2D
            {
                Name = "HornetVfxFlintIgnitionParticles",
                Texture = sparksTex,
                Material = CreateAdditiveMaterial(),
                Amount = 18,
                Lifetime = 0.42f,
                OneShot = true,
                Explosiveness = 0.95f,
                LocalCoords = false,
                FixedFps = 30,
                UseFixedSeed = true,
                Seed = 0x51A7u,
                EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
                EmissionRectExtents = new Vector2(26f, 14f),
                Direction = new Vector2(0f, -1f),
                Spread = 70f,
                Gravity = new Vector2(0f, -20f),
                InitialVelocityMin = 45f,
                InitialVelocityMax = 120f,
                DampingMin = 10f,
                DampingMax = 26f,
                ScaleAmountMin = 0.05f,
                ScaleAmountMax = 0.12f,
                AngularVelocityMin = -120f,
                AngularVelocityMax = 120f,
                Color = Colors.White,
                ColorRamp = CreateFlintSparkGradient(),
            };
            container.AddChildSafely(burst);
            if (IsValid(burst) && burst.GetParent() != null)
            {
                burst.GlobalPosition = position;
                burst.Emitting = true;
                ScheduleSafetyFree(burst, 0.42f + 0.8f);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolFlintIgnitionBurst 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>
    /// 跳蚤秘酿第 3 帧喝下瞬间：向上喷涌一波 10～14 颗大小不一的金色气泡（一次性爆发）。
    /// </summary>
    public static void PlayToolFleaBrewBubbleBurst(Vector2 position)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return;
        }

        try
        {
            Texture2D? bubbleTex = GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("flea_brew_bubble.png"));
            if (bubbleTex == null)
            {
                return;
            }

            var burst = new CpuParticles2D
            {
                Name = "HornetVfxFleaBrewBubblesBurst",
                Texture = bubbleTex,
                Amount = 12,
                Lifetime = 0.9f,
                OneShot = true,
                Explosiveness = 0.9f,
                LocalCoords = false,
                FixedFps = 30,
                UseFixedSeed = true,
                Seed = 0xB0BB1Eu,
                EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
                EmissionRectExtents = new Vector2(38f, 12f),
                Direction = new Vector2(0f, -1f),
                Spread = 32f,
                Gravity = new Vector2(0f, -18f),
                InitialVelocityMin = 55f,
                InitialVelocityMax = 118f,
                DampingMin = 6f,
                DampingMax = 14f,
                TangentialAccelMin = -22f,
                TangentialAccelMax = 22f,
                AngularVelocityMin = -60f,
                AngularVelocityMax = 60f,
                ScaleAmountMin = 0.20f,
                ScaleAmountMax = 0.45f,
                Color = Colors.White,
                ColorRamp = CreateFleaBubbleGoldGradient(),
            };
            container.AddChildSafely(burst);
            if (IsValid(burst) && burst.GetParent() != null)
            {
                burst.GlobalPosition = position;
                burst.Emitting = true;
                ScheduleSafetyFree(burst, 0.9f + 0.8f);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] PlayToolFleaBrewBubbleBurst 失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>开启燧石板【火刀】持续火星环绕光环（绑定 <c>HornetFlintstonePower</c> 生命周期）。</summary>
    public static bool StartFlintSparkHalo(Creature? target)
    {
        return AttachToolParticleHalo(target, FlintSparkHaloKey, CreateFlintSparkHaloParticles);
    }

    /// <summary>停止并销毁燧石板【火刀】持续火星环绕光环。</summary>
    public static void StopFlintSparkHalo(Creature? target)
    {
        RemoveToolParticleHalo(target, FlintSparkHaloKey);
    }

    /// <summary>开启跳蚤秘酿持续金色气泡环绕光环（绑定 <c>HornetFleaBrewPower</c> 生命周期）。</summary>
    public static bool StartFleaBrewBubbleHalo(Creature? target)
    {
        return AttachToolParticleHalo(target, FleaBrewBubbleHaloKey, CreateFleaBrewBubbleHaloParticles);
    }

    /// <summary>停止并销毁跳蚤秘酿持续金色气泡环绕光环。</summary>
    public static void StopFleaBrewBubbleHalo(Creature? target)
    {
        RemoveToolParticleHalo(target, FleaBrewBubbleHaloKey);
    }

    /// <summary>按 (目标, 光环键名) 移除对应持续粒子光环（幂等安全）。</summary>
    public static void RemoveToolParticleHalo(Creature? target, string haloKey)
    {
        if (target == null || string.IsNullOrWhiteSpace(haloKey))
        {
            return;
        }

        (Creature Target, string Key) key = (target, haloKey);
        if (!ParticleHalos.TryGetValue(key, out HornetToolParticleHaloVfx? halo))
        {
            return;
        }

        ParticleHalos.Remove(key);
        if (IsValid(halo) && !halo.IsQueuedForDeletion())
        {
            halo.QueueFree();
        }
    }

    internal static void OnToolParticleHaloCleaned(Creature? target, string haloKey, HornetToolParticleHaloVfx node)
    {
        if (target == null || string.IsNullOrWhiteSpace(haloKey))
        {
            return;
        }

        (Creature Target, string Key) key = (target, haloKey);
        if (ParticleHalos.TryGetValue(key, out HornetToolParticleHaloVfx? existing) && ReferenceEquals(existing, node))
        {
            ParticleHalos.Remove(key);
        }
    }

    private static bool AttachToolParticleHalo(Creature? target, string haloKey, Func<CpuParticles2D?> createParticles)
    {
        if (target == null || target.IsDead || string.IsNullOrWhiteSpace(haloKey) || TestMode.IsOn)
        {
            return false;
        }

        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            return false;
        }

        try
        {
            RemoveToolParticleHalo(target, haloKey);
            Vector2? center = GetCreatureCenter(target);
            if (!center.HasValue)
            {
                return false;
            }

            CpuParticles2D? particles = createParticles();
            if (particles == null)
            {
                return false;
            }

            var halo = new HornetToolParticleHaloVfx
            {
                Name = "HornetToolParticleHalo",
                TargetCreature = target,
                HaloKey = haloKey,
                Emitter = particles,
            };
            halo.AddChild(particles);
            container.AddChildSafely(halo);
            if (!IsValid(halo) || halo.GetParent() == null)
            {
                if (IsValid(halo))
                {
                    halo.QueueFree();
                }

                return false;
            }

            halo.GlobalPosition = center.Value;
            particles.Emitting = true;
            ParticleHalos[(target, haloKey)] = halo;
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] AttachToolParticleHalo 失败（已忽略） {haloKey}: {ex.Message}");
            return false;
        }
    }

    /// <summary>《丝之歌》FlintUseEffects.json 真值火星渐变：#FFE580 → #FF8930 → #CC330000。</summary>
    private static Gradient CreateFlintSparkGradient()
    {
        return new Gradient
        {
            Offsets = [0f, 0.45f, 1f],
            Colors =
            [
                new Color(1.0f, 0.898f, 0.502f, 1.0f),
                new Color(1.0f, 0.537f, 0.188f, 0.95f),
                new Color(0.8f, 0.2f, 0.0f, 0.0f),
            ],
        };
    }

    /// <summary>跳蚤秘酿秘酿金黄渐变：#FFE066(0.85) → #FFC933 → #FFC933(0.0)。</summary>
    private static Gradient CreateFleaBubbleGoldGradient()
    {
        return new Gradient
        {
            Offsets = [0f, 0.55f, 1f],
            Colors =
            [
                new Color(1.0f, 0.878f, 0.4f, 0.85f),
                new Color(1.0f, 0.788f, 0.2f, 0.78f),
                new Color(1.0f, 0.788f, 0.2f, 0.0f),
            ],
        };
    }

    /// <summary>燧石板持续火星环绕粒子：Additive，发射盒 110×140，18~24/s，细小炽热火星微上浮飘摆。</summary>
    private static CpuParticles2D? CreateFlintSparkHaloParticles()
    {
        Texture2D? sparksTex = GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("flint_sparks.png"));
        if (sparksTex == null)
        {
            return null;
        }

        return new CpuParticles2D
        {
            Name = "FlintSparkHaloParticles",
            Texture = sparksTex,
            Material = CreateAdditiveMaterial(),
            Amount = 24,
            Lifetime = 1.1f,
            Preprocess = 1.0f,
            Emitting = false,
            LocalCoords = false,
            FixedFps = 30,
            UseFixedSeed = true,
            Seed = 0xF11A7u,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
            EmissionRectExtents = new Vector2(55f, 70f),
            Direction = new Vector2(0f, -1f),
            Spread = 50f,
            Gravity = new Vector2(0f, -24f),
            InitialVelocityMin = 16f,
            InitialVelocityMax = 42f,
            DampingMin = 6f,
            DampingMax = 16f,
            TangentialAccelMin = -18f,
            TangentialAccelMax = 18f,
            AngularVelocityMin = -120f,
            AngularVelocityMax = 120f,
            ScaleAmountMin = 0.018f,
            ScaleAmountMax = 0.036f,
            Color = Colors.White,
            ColorRamp = CreateFlintSparkGradient(),
        };
    }

    /// <summary>跳蚤秘酿持续金色气泡粒子：发射盒 130×150，12~16/s，向上咕嘟冒泡并轻微左右摇摆。</summary>
    private static CpuParticles2D? CreateFleaBrewBubbleHaloParticles()
    {
        Texture2D? bubbleTex = GetOrLoadSingleTexture(SilksongAssetPaths.ToolVfxTexture("flea_brew_bubble.png"));
        if (bubbleTex == null)
        {
            return null;
        }

        return new CpuParticles2D
        {
            Name = "FleaBrewBubbleHaloParticles",
            Texture = bubbleTex,
            Amount = 20,
            Lifetime = 1.5f,
            Preprocess = 1.0f,
            Emitting = false,
            LocalCoords = false,
            FixedFps = 30,
            UseFixedSeed = true,
            Seed = 0xB0BB1Eu,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
            EmissionRectExtents = new Vector2(65f, 75f),
            Direction = new Vector2(0f, -1f),
            Spread = 24f,
            Gravity = new Vector2(0f, -14f),
            InitialVelocityMin = 24f,
            InitialVelocityMax = 52f,
            DampingMin = 6f,
            DampingMax = 14f,
            TangentialAccelMin = -22f,
            TangentialAccelMax = 22f,
            AngularVelocityMin = -45f,
            AngularVelocityMax = 45f,
            ScaleAmountMin = 0.18f,
            ScaleAmountMax = 0.42f,
            Color = Colors.White,
            ColorRamp = CreateFleaBubbleGoldGradient(),
        };
    }

    internal static void OnPersistentMarkerCleaned(Creature? target, string markerKey, HornetPersistentMarkerVfx node)
    {
        if (target == null || string.IsNullOrWhiteSpace(markerKey))
        {
            return;
        }

        (Creature Target, string Key) key = (target, markerKey);
        if (PersistentMarkers.TryGetValue(key, out HornetPersistentMarkerVfx? existing) && ReferenceEquals(existing, node))
        {
            PersistentMarkers.Remove(key);
        }
    }

    // ===== 内部辅助 =====

    private static LoadedFrames? GetOrBuildFrames(Func<int, string> framePathFactory, float fps, bool loop)
    {
        string firstPath;
        try
        {
            firstPath = framePathFactory(0);
        }
        catch (Exception)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(firstPath))
        {
            return null;
        }

        // 先用首帧路径 + 第二帧特征 + fps + loop 查缓存，O(1) 命中直接返回，绝不先循环扫盘。
        string secondPath = string.Empty;
        try
        {
            secondPath = framePathFactory(1);
        }
        catch (Exception)
        {
            secondPath = string.Empty;
        }

        float safeFps = Mathf.Max(1f, fps);
        string cacheKey = $"{firstPath}|{secondPath}@{safeFps:F2}:{(loop ? "L" : "O")}";
        if (FrameCache.TryGetValue(cacheKey, out LoadedFrames? cached))
        {
            if (cached == null || IsValid(cached.Frames))
            {
                return cached;
            }
        }

        List<string> paths = [];
        for (int i = 0; i < MaxSequenceFrames; i++)
        {
            string path;
            try
            {
                path = i == 0 ? firstPath : framePathFactory(i);
            }
            catch (Exception)
            {
                break;
            }

            if (!CheckPathExistsCached(path))
            {
                break;
            }

            paths.Add(path);
        }

        if (paths.Count == 0)
        {
            FrameCache[cacheKey] = null;
            return null;
        }

        SpriteFrames frames = new();
        StringName animKey = new(AnimationName);
        frames.AddAnimation(animKey);
        frames.SetAnimationSpeed(animKey, safeFps);
        frames.SetAnimationLoop(animKey, loop);

        int frameCount = 0;
        foreach (string path in paths)
        {
            // 按路径去重复用同一份 Texture2D（CacheMode.Reuse），不因 FPS 不同重复解码。
            Texture2D? texture = GetOrLoadSingleTexture(path);
            if (texture == null)
            {
                continue;
            }

            frames.AddFrame(animKey, texture, 1.0f);
            frameCount++;
        }

        if (frameCount == 0)
        {
            FrameCache[cacheKey] = null;
            return null;
        }

        var loaded = new LoadedFrames
        {
            Frames = frames,
            FrameCount = frameCount,
        };
        FrameCache[cacheKey] = loaded;
        return loaded;
    }

    private static GrowingFrames? GetOrBuildGrowingFrames(Func<int, string> framePathFactory, float fps)
    {
        string firstPath;
        try
        {
            firstPath = framePathFactory(0);
        }
        catch (Exception)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(firstPath))
        {
            return null;
        }

        float safeFps = Mathf.Max(1f, fps);
        string cacheKey = $"grow#{firstPath}@{safeFps:F2}";
        if (GrowingFrameCache.TryGetValue(cacheKey, out GrowingFrames? cached))
        {
            if (cached == null || IsValid(cached.Frames))
            {
                return cached;
            }
        }

        List<string> paths = [];
        for (int i = 0; i < MaxSequenceFrames; i++)
        {
            string path;
            try
            {
                path = i == 0 ? firstPath : framePathFactory(i);
            }
            catch (Exception)
            {
                break;
            }

            if (!CheckPathExistsCached(path))
            {
                break;
            }

            paths.Add(path);
        }

        if (paths.Count < 2)
        {
            GrowingFrameCache[cacheKey] = null;
            return null;
        }

        SpriteFrames frames = new();
        StringName introKey = new(GrowingIntroAnimationName);
        StringName loopKey = new(GrowingLoopAnimationName);
        frames.AddAnimation(introKey);
        frames.SetAnimationSpeed(introKey, safeFps);
        frames.SetAnimationLoop(introKey, false);
        frames.AddAnimation(loopKey);
        frames.SetAnimationSpeed(loopKey, safeFps);
        frames.SetAnimationLoop(loopKey, true);

        int loopFrameCount = 0;
        for (int i = 0; i < paths.Count; i++)
        {
            Texture2D? texture = GetOrLoadSingleTexture(paths[i]);
            if (texture == null)
            {
                if (i == 0)
                {
                    GrowingFrameCache[cacheKey] = null;
                    return null;
                }

                continue;
            }

            if (i == 0)
            {
                frames.AddFrame(introKey, texture, 1.0f);
            }
            else
            {
                frames.AddFrame(loopKey, texture, 1.0f);
                loopFrameCount++;
            }
        }

        if (frames.GetFrameCount(introKey) == 0 || loopFrameCount == 0)
        {
            GrowingFrameCache[cacheKey] = null;
            return null;
        }

        var loaded = new GrowingFrames
        {
            Frames = frames,
            UniqueFrameCount = paths.Count,
        };
        GrowingFrameCache[cacheKey] = loaded;
        return loaded;
    }

    /// <summary>
    /// 生成一次性序列帧节点：播完动画后原地停顿再淡出销毁（单帧素材直接进入停顿 / 淡出流程）。
    /// </summary>
    private static AnimatedSprite2D? SpawnSpriteHoldFade(
        Control container,
        Vector2 position,
        LoadedFrames loaded,
        float fps,
        float scale,
        float rotationRadians,
        float holdSeconds,
        float fadeSeconds,
        bool? pollipTint = null)
    {
        if (!IsValid(container))
        {
            return null;
        }

        try
        {
            var sprite = new AnimatedSprite2D
            {
                Name = "HornetVfxHoldFade",
                Centered = true,
                SpriteFrames = loaded.Frames,
                Rotation = rotationRadians,
                Scale = Vector2.One * Mathf.Max(0.01f, scale),
            };
            TintPollip(sprite, pollipTint);
            container.AddChildSafely(sprite);
            if (!IsValid(sprite) || sprite.GetParent() == null)
            {
                if (IsValid(sprite))
                {
                    sprite.QueueFree();
                }

                return null;
            }

            sprite.GlobalPosition = position;
            float safeFps = Mathf.Max(1f, fps);
            float animDuration = loaded.FrameCount / safeFps;
            bool fadeStarted = false;

            Action startFade = () =>
            {
                if (fadeStarted || !IsValid(sprite) || sprite.IsQueuedForDeletion())
                {
                    return;
                }

                fadeStarted = true;
                Tween tween = sprite.CreateTween();
                if (holdSeconds > 0.001f)
                {
                    tween.TweenInterval(holdSeconds);
                }

                if (fadeSeconds > 0.001f)
                {
                    tween.TweenProperty(sprite, "modulate:a", 0f, fadeSeconds)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.In);
                }

                tween.Finished += () =>
                {
                    if (IsValid(sprite) && !sprite.IsQueuedForDeletion())
                    {
                        sprite.QueueFree();
                    }
                };
            };

            if (loaded.FrameCount <= 1)
            {
                sprite.Animation = new StringName(AnimationName);
                sprite.Frame = 0;
                startFade();
            }
            else
            {
                sprite.AnimationFinished += startFade;
                sprite.Play(new StringName(AnimationName));
                ScheduleAfter(sprite, animDuration + 0.02f, startFade);
            }

            ScheduleSafetyFree(sprite, animDuration + Mathf.Max(0f, holdSeconds) + Mathf.Max(0f, fadeSeconds) + 1.5f);
            return sprite;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] SpawnSpriteHoldFade 失败（已忽略）: {ex.Message}");
            return null;
        }
    }

    private static AnimatedSprite2D? SpawnSprite(
        Control container,
        Vector2 position,
        LoadedFrames loaded,
        float fps,
        float scale,
        float rotationRadians,
        int loops,
        bool? pollipTint = null)
    {
        if (!IsValid(container))
        {
            return null;
        }

        var sprite = new AnimatedSprite2D
        {
            Name = "HornetSpellVfx",
            Centered = true,
            SpriteFrames = loaded.Frames,
            Rotation = rotationRadians,
            Scale = Vector2.One * scale,
        };
        TintPollip(sprite, pollipTint);
        container.AddChildSafely(sprite);
        if (!IsValid(sprite) || sprite.GetParent() == null)
        {
            return null;
        }

        sprite.GlobalPosition = position;
        sprite.Play(new StringName(AnimationName));

        float duration = loaded.FrameCount / Mathf.Max(1f, fps);
        if (loops <= 1)
        {
            if (loaded.FrameCount <= 1)
            {
                ScheduleSafetyFree(sprite, Mathf.Max(0.05f, duration) + 0.05f);
            }
            else
            {
                AnimatedSprite2D captured = sprite;
                sprite.AnimationFinished += () =>
                {
                    if (IsValid(captured) && !captured.IsQueuedForDeletion())
                    {
                        captured.QueueFree();
                    }
                };
                ScheduleSafetyFree(sprite, duration + 1.0f);
            }
        }
        else
        {
            ScheduleSafetyFree(sprite, duration * Mathf.Max(1, loops) + 0.15f);
        }

        return sprite;
    }

    private static void ScheduleSafetyFree(Node node, float timeoutSeconds)
    {
        if (!IsValid(node))
        {
            return;
        }

        if (!node.IsInsideTree())
        {
            if (!node.IsQueuedForDeletion())
            {
                node.QueueFree();
            }

            return;
        }

        // 绑定到目标节点自身 Tween：节点提前 QueueFree 或切房销毁时自动清理，不留全局 SceneTreeTimer。
        Tween tween = node.CreateTween();
        tween.TweenInterval(Math.Max(0.05f, timeoutSeconds));
        tween.Finished += () =>
        {
            if (IsValid(node) && !node.IsQueuedForDeletion())
            {
                node.QueueFree();
            }
        };
    }

    private static void ScheduleAfter(Node owner, float delaySeconds, Action action)
    {
        if (!IsValid(owner))
        {
            return;
        }

        if (delaySeconds <= 0.001f)
        {
            action();
            return;
        }

        if (!owner.IsInsideTree())
        {
            return;
        }

        // 绑定到 owner 自身 Tween：owner 销毁时自动取消回调，避免悬空定时器与闭包泄漏。
        Tween tween = owner.CreateTween();
        tween.TweenInterval(delaySeconds);
        tween.Finished += () =>
        {
            if (IsValid(owner) && !owner.IsQueuedForDeletion())
            {
                action();
            }
        };
    }

    /// <summary>
    /// 在战斗 VFX 容器中挂载一个仅作计时器的临时节点，延迟 <paramref name="delaySeconds"/> 后执行动作，
    /// 到期后自动销毁（用于炸弹蓄力前摇 → 引爆等分段延迟表现，绑定目标节点 Tween 不留全局定时器）。
    /// </summary>
    private static void ScheduleVfxEvent(Vector2 position, float delaySeconds, Action action, float lifetimeSeconds = 1.5f)
    {
        Control? container = GetCombatVfxContainer();
        if (container == null)
        {
            if (delaySeconds <= 0.001f)
            {
                action();
            }

            return;
        }

        var holder = new Node2D { Name = "HornetVfxDelayScheduler" };
        container.AddChildSafely(holder);
        if (!IsValid(holder) || holder.GetParent() == null)
        {
            if (IsValid(holder))
            {
                holder.QueueFree();
            }

            if (delaySeconds <= 0.001f)
            {
                action();
            }

            return;
        }

        holder.GlobalPosition = position;
        ScheduleAfter(holder, delaySeconds, action);
        ScheduleSafetyFree(holder, delaySeconds + Mathf.Max(0.5f, lifetimeSeconds));
    }

    private static bool IsValid(GodotObject? obj)
    {
        return obj != null && GodotObject.IsInstanceValid(obj);
    }
}

/// <summary>
/// 常驻标记节点：持续跟随目标生物中心，目标死亡或节点失效时自动清理并通知 <see cref="HornetCombatVfx"/>。
/// </summary>
public partial class HornetPersistentMarkerVfx : Node2D
{
    public Creature? TargetCreature { get; set; }

    public string MarkerKey { get; set; } = string.Empty;

    public Vector2 Offset { get; set; }

    private bool _cleaned;

    public override void _Process(double delta)
    {
        if (TargetCreature == null || TargetCreature.IsDead)
        {
            Cleanup();
            return;
        }

        bool combatInProgress;
        try
        {
            combatInProgress = CombatManager.Instance.IsInProgress;
        }
        catch (Exception)
        {
            combatInProgress = true;
        }

        if (!combatInProgress)
        {
            Cleanup();
            return;
        }

        Vector2? center = HornetCombatVfx.GetCreatureCenter(TargetCreature);
        if (!center.HasValue)
        {
            Cleanup();
            return;
        }

        GlobalPosition = center.Value + Offset;
    }

    public override void _ExitTree()
    {
        HornetCombatVfx.OnPersistentMarkerCleaned(TargetCreature, MarkerKey, this);
    }

    private void Cleanup()
    {
        if (_cleaned)
        {
            return;
        }

        _cleaned = true;
        HornetCombatVfx.OnPersistentMarkerCleaned(TargetCreature, MarkerKey, this);
        if (GodotObject.IsInstanceValid(this) && !IsQueuedForDeletion())
        {
            QueueFree();
        }
    }
}

/// <summary>
/// 工具持续粒子光环节点（燧石板【火刀】持续火星 / 跳蚤秘酿持续金色气泡）：
/// 每帧跟随目标生物中心；目标死亡、战斗结束（<c>CombatManager.IsInProgress == false</c>）或节点失效时
/// 立即停止发射、通知 <see cref="HornetCombatVfx"/> 并 QueueFree，零残留。
/// </summary>
public partial class HornetToolParticleHaloVfx : Node2D
{
    public Creature? TargetCreature { get; set; }

    public string HaloKey { get; set; } = string.Empty;

    public CpuParticles2D? Emitter { get; set; }

    private bool _cleaned;

    public override void _Process(double delta)
    {
        if (TargetCreature == null || TargetCreature.IsDead)
        {
            Cleanup();
            return;
        }

        bool combatInProgress;
        try
        {
            combatInProgress = CombatManager.Instance.IsInProgress;
        }
        catch (Exception)
        {
            combatInProgress = true;
        }

        if (!combatInProgress)
        {
            Cleanup();
            return;
        }

        Vector2? center = HornetCombatVfx.GetCreatureCenter(TargetCreature);
        if (!center.HasValue)
        {
            Cleanup();
            return;
        }

        GlobalPosition = center.Value;
    }

    public override void _ExitTree()
    {
        HornetCombatVfx.OnToolParticleHaloCleaned(TargetCreature, HaloKey, this);
    }

    private void Cleanup()
    {
        if (_cleaned)
        {
            return;
        }

        _cleaned = true;
        if (Emitter != null && GodotObject.IsInstanceValid(Emitter))
        {
            Emitter.Emitting = false;
        }

        HornetCombatVfx.OnToolParticleHaloCleaned(TargetCreature, HaloKey, this);
        if (GodotObject.IsInstanceValid(this) && !IsQueuedForDeletion())
        {
            QueueFree();
        }
    }
}

/// <summary>
/// 投线器拉线节点：根节点位置即钩针位置（由 Tween 驱动甩出/拉回），
/// 子节点 Line2D 每帧连接固定的手部世界坐标与移动中的钩针世界坐标，形成白色细丝线视觉。
/// </summary>
public partial class HornetToolLineHookVfx : Node2D
{
    /// <summary>出手点（手部）固定世界坐标。</summary>
    public Vector2 HandGlobalPosition { get; set; }

    /// <summary>白色细丝线节点（作为本节点子节点，随钩针移动实时更新两端点）。</summary>
    public Line2D? Line { get; set; }

    public override void _Process(double delta)
    {
        Line2D? line = Line;
        if (line == null || !GodotObject.IsInstanceValid(line))
        {
            return;
        }

        Vector2 diff = HandGlobalPosition - GlobalPosition;
        Vector2 scale = Scale;
        if (Mathf.Abs(scale.X) > 0.0001f && Mathf.Abs(scale.Y) > 0.0001f)
        {
            diff = new Vector2(diff.X / scale.X, diff.Y / scale.Y);
        }

        line.ClearPoints();
        line.AddPoint(diff);
        line.AddPoint(Vector2.Zero);
    }
}

/// <summary>
/// 底部中心锚定序列帧精灵：Centered=false 时逐帧根据当前帧纹理尺寸重算 Offset，
/// 使所有画布规格不一的源帧（触须 / 黑池 / 水花）底部中心始终钉在节点原点上，无上下抖动。
/// </summary>
public partial class HornetGroundedSequenceSprite : AnimatedSprite2D
{
    private int _lastSyncedFrame = -1;
    private StringName _lastSyncedAnimation = new();

    public void PlayGrounded(string animationName = "play", bool loop = false)
    {
        if (SpriteFrames == null)
        {
            return;
        }

        StringName anim = new(animationName);
        if (!SpriteFrames.HasAnimation(anim))
        {
            return;
        }

        Centered = false;
        SpriteFrames.SetAnimationLoop(anim, loop);
        Play(anim);
        Frame = 0;
        FrameProgress = 0f;
        SyncGroundAnchor(force: true);
    }

    public override void _Process(double delta)
    {
        SyncGroundAnchor(force: false);
    }

    public void SyncGroundAnchor(bool force = false)
    {
        SpriteFrames? frames = SpriteFrames;
        if (frames == null || !frames.HasAnimation(Animation))
        {
            return;
        }

        int frame = Frame;
        if (!force && frame == _lastSyncedFrame && Animation == _lastSyncedAnimation)
        {
            return;
        }

        Texture2D? texture;
        try
        {
            texture = frames.GetFrameTexture(Animation, frame);
        }
        catch (Exception)
        {
            return;
        }

        if (texture == null || !GodotObject.IsInstanceValid(texture))
        {
            return;
        }

        _lastSyncedFrame = frame;
        _lastSyncedAnimation = Animation;
        Vector2 targetOffset = new(-texture.GetWidth() * 0.5f, -texture.GetHeight());
        if (Offset != targetOffset)
        {
            Offset = targetOffset;
        }
    }
}

/// <summary>
/// 深潜突袭常驻深渊黑池节点：跟随目标生物脚下地面，循环播放 abyss_pool（双层黑池）+ 持续上升的暗紫虚空微粒；
/// 目标死亡、战斗结束、节点失效时自动销毁并通知 HornetCombatVfx 清理注册表。
/// </summary>
public partial class HornetAbyssPoolVfx : Node2D
{
    public Creature? TargetCreature { get; set; }

    public Vector2 GroundOffset { get; set; }

    private bool _configured;
    private bool _cleaned;
    private float _moteAccum;
    private int _moteCounter;

    public void Configure(SpriteFrames frames, float scale)
    {
        if (_configured || frames == null || !GodotObject.IsInstanceValid(frames))
        {
            return;
        }

        _configured = true;
        float safeScale = Mathf.Max(0.2f, scale);

        var mainPool = new HornetGroundedSequenceSprite
        {
            Name = "AbyssPoolMain",
            Centered = false,
            SpriteFrames = frames,
            Scale = Vector2.One * safeScale,
            Position = Vector2.Zero,
            Modulate = new Color(0.95f, 0.88f, 1f, 1f),
        };
        AddChild(mainPool);
        mainPool.PlayGrounded("play", loop: true);

        var sidePool = new HornetGroundedSequenceSprite
        {
            Name = "AbyssPoolSide",
            Centered = false,
            SpriteFrames = frames,
            Scale = Vector2.One * (safeScale * 0.68f),
            Position = new Vector2(-54f, 8f),
            Modulate = new Color(0.88f, 0.78f, 1f, 0.95f),
        };
        AddChild(sidePool);
        sidePool.PlayGrounded("play", loop: true);
    }

    public override void _Process(double delta)
    {
        if (TargetCreature == null || TargetCreature.IsDead)
        {
            Cleanup();
            return;
        }

        bool combatInProgress;
        try
        {
            combatInProgress = CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding;
        }
        catch (Exception)
        {
            combatInProgress = true;
        }

        if (!combatInProgress)
        {
            Cleanup();
            return;
        }

        Vector2? center = HornetCombatVfx.GetCreatureCenter(TargetCreature);
        if (!center.HasValue)
        {
            Cleanup();
            return;
        }

        GlobalPosition = center.Value + GroundOffset;
        if (!_configured)
        {
            return;
        }

        _moteAccum += (float)delta;
        int guard = 0;
        while (_moteAccum >= 0.16f && guard < 3)
        {
            _moteAccum -= 0.16f;
            guard++;
            SpawnRisingMote();
        }
    }

    private void SpawnRisingMote()
    {
        int index = _moteCounter++;
        float angle = index * 2.399963f;
        float radius = 26f + (index * 19 % 64);
        float x = Mathf.Cos(angle) * radius;
        float y = -6f - (index % 3) * 5f;
        float dotRadius = 4.5f + (index % 3) * 1.4f;
        Color color = index % 2 == 0
            ? new Color(0.64f, 0.34f, 1f, 0.82f)
            : new Color(0.47f, 0.20f, 0.86f, 0.76f);

        var mote = new Polygon2D
        {
            Name = "HornetAbyssMote",
            Polygon = BuildMotePolygon(dotRadius, 8),
            Color = color,
            Position = new Vector2(x, y),
            Scale = Vector2.One * 0.70f,
        };
        AddChild(mote);

        float drift = Mathf.Sin(angle) * 22f;
        Vector2 dest = new(x + drift, y - 92f - (index % 4) * 18f);
        Tween tween = mote.CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(mote, "position", dest, 1.15f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(mote, "scale", Vector2.One * 1.15f, 1.15f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(mote, "modulate:a", 0f, 0.55f)
            .SetDelay(0.60f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        tween.Finished += () =>
        {
            if (GodotObject.IsInstanceValid(mote) && !mote.IsQueuedForDeletion())
            {
                mote.QueueFree();
            }
        };
    }

    private static Vector2[] BuildMotePolygon(float radius, int segments)
    {
        int safeSegments = Mathf.Max(3, segments);
        Vector2[] points = new Vector2[safeSegments];
        for (int i = 0; i < safeSegments; i++)
        {
            float angle = Mathf.Tau * i / safeSegments;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        return points;
    }

    public override void _ExitTree()
    {
        HornetCombatVfx.OnAbyssPoolCleaned(TargetCreature, this);
    }

    private void Cleanup()
    {
        if (_cleaned)
        {
            return;
        }

        _cleaned = true;
        HornetCombatVfx.OnAbyssPoolCleaned(TargetCreature, this);
        if (GodotObject.IsInstanceValid(this) && !IsQueuedForDeletion())
        {
            QueueFree();
        }
    }
}

