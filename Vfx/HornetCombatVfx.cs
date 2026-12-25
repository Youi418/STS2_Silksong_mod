using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;
using SilksongMod.Assets;
using SilksongMod.Cards;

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

    // ---- Phase 4A 蓝色工具 /【花毒】/【伏特丝】Zap 雷纹 VFX 常量 ----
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
            // ---- Phase 4A 蓝色工具 /【花毒】/【伏特丝】共享特效预热 ----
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
            case SilksongMod.Cards.HornetCastReel:
                GetOrBuildFrames(PinFlyFrames, ToolPinFlyFps, loop: true);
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

    // ---- Phase 4A 蓝色工具 /【花毒】/【伏特丝】专属场景 VFX ----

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

    /// <summary>花芯囊每次施加【花毒】命中时：在目标中心迸发短促紫毒微雾闪光。</summary>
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
