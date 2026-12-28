using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using SilksongMod.Assets;
using SilksongMod.Audio;

namespace SilksongMod.Characters;

/// <summary>
/// 大黄蜂战斗视觉根节点脚本（非 Spine 路线）。
/// %Visuals/SpriteRoot 作为本体 AnimatedSprite2D 与 %WeaponVfx 的共用容器统一做水平镜像：
/// 《丝之歌》原始序列帧默认朝左，因此 facingRight=true 时容器 scale.x = -1 实现默认朝右；
/// %Bounds、%CenterPos、%IntentPos 均位于该容器之外，不受镜像影响。
/// 另提供运行时动态序列帧播放：首次播放某个动作/特效名时按 _00、_01… 扫描磁盘帧并动态注册到
/// AnimatedSprite2D / %WeaponVfx 的 SpriteFrames（loop=false），播完自动切回 Idle / 隐藏；
/// 素材缺失时静默回退 Idle，零报错。
/// </summary>
public partial class HornetCreatureVisuals : NCreatureVisuals
{
    // ---- 红色工具本体动作《丝之歌》源码真值帧率（ToolThrow Q / ToolThrowAlt Q 40 FPS，第 2 帧 0.05s 出手）----
    /// <summary>tool_throw：ToolThrow Q 8 帧（含双拍停帧）@40 FPS = 0.200s，第 2 帧 0.050s 出手。</summary>
    public const float ToolThrowFps = 40f;

    /// <summary>tool_throw_alt：ToolThrowAlt Q 8 帧 @40 FPS = 0.200s，第 2 帧 0.050s 出手。</summary>
    public const float ToolThrowAltFps = 40f;

    /// <summary>linecaster_throw：9 帧 @12 FPS = 0.75s，第 3 帧 0.25s 甩出丝线与钩针。</summary>
    public const float LinecasterThrowFps = 12f;

    /// <summary>webshot_fire_weaver：9 帧 @15 FPS = 0.60s（前 7 帧蓄力，0.44s 开火），仅编织者丝弹使用。</summary>
    public const float WebShotWeaverFps = 15f;

    /// <summary>webshot_fire_quick：3 帧 @12 FPS = 0.25s（1 帧速射，0.08s 开火），熔炉之女 / 建筑师丝弹使用。</summary>
    public const float WebShotQuickFps = 12f;

    // ---- Phase 3C 红色工具《丝之歌》原版专属本体动作帧率 ----
    /// <summary>screw_attack（掘洞钻）：8 帧 @16 FPS = 0.50s。</summary>
    public const float ScrewAttackFps = 16f;

    /// <summary>rosary_cannon_charge / rosary_cannon_shoot（念珠炮）：6 帧 / 5 帧 @18 FPS。</summary>
    public const float RosaryCannonFps = 18f;

    /// <summary>flint_strike（燧石板）：Pt1 6 帧 + Pt2 8 帧 @15 FPS = 0.93s，0.40s 进入 Pt2。</summary>
    public const float FlintStrikeFps = 15f;

    /// <summary>snare_set（陷阱设置器）：Start 4 + Land 5 + End 2 帧 @12 FPS ≈ 0.92s，0.33s 落地。</summary>
    public const float SnareSetFps = 12f;

    /// <summary>flea_brew（跳蚤秘酿）：10 帧 @18 FPS ≈ 0.56s，第 3 帧 0.17s 触发。</summary>
    public const float FleaBrewFps = 18f;

    /// <summary>syringe_inject（生质液瓶）：Syringe_Antic 5 + Hit 3 + End 1 帧 @13 FPS ≈ 0.69s，0.38s 扎入。</summary>
    public const float SyringeInjectFps = 13f;

    /// <summary>女巫纹章缚丝蓄力本体动作：bind_charge_witch（原版 BindCharge_Witch，10 帧 @18 FPS ≈ 0.556s）。</summary>
    public const string BindChargeWitchAnimName = "bind_charge_witch";

    /// <summary>女巫缚丝蓄力本体动作帧率（10 帧 @18 FPS）。</summary>
    public const float BindChargeWitchFps = 18f;

    /// <summary>大黄蜂受击动作（原版 Recoil）：9 帧 @24.24 FPS ≈0.37s，播完自动回 Idle。</summary>
    public const string HurtAnimName = "hornet_hurt";

    /// <summary>大黄蜂受击动作帧率（原版 Recoil 24.24 FPS）。</summary>
    public const float HurtAnimFps = 24.24f;

    private const string SpriteRootPath = "Visuals/SpriteRoot";
    private const string BodySpritePath = SpriteRootPath + "/AnimatedSprite2D";
    private const string IdleAnimation = "Idle";
    private const int MaxSequenceFrames = 240;
    private const ulong HurtSfxThrottleIntervalMs = 80;
    private static ulong _lastHurtSfxPlayTicksMs;

    /// <summary>当前战斗动作帧缓存（采用 CacheMode.Reuse，战斗结束与退出时统一释放强引用）。</summary>
    private static readonly Dictionary<string, List<Texture2D>> SharedBodyFrameCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, List<Texture2D>> SharedVfxFrameCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, bool> PathExistsCache = new(StringComparer.Ordinal);

    private bool _facingRight = true;
    private Node2D? _spriteRoot;
    private bool _bodyFinishedConnected;
    private bool _vfxFinishedConnected;
    private Tween? _visualMoveTween;
    private Tween? _bodyFlashTween;
    private Tween? _visualAlphaTween;
    private Tween? _abyssalTween;
    private bool _hasAbyssalBaseline;
    private Vector2 _abyssalBaselinePosition = Vector2.Zero;
    private Vector2 _abyssalBaselineScale = Vector2.One;
    private Color _abyssalBaselineModulate = Colors.White;

    /// <summary>本体序列帧节点（节点名固定为 AnimatedSprite2D，便于 RitsuLib 后端自动发现）。</summary>
    public AnimatedSprite2D? BodySprite => GetNodeOrNull<AnimatedSprite2D>(BodySpritePath);

    /// <summary>独立的武器/刀光特效层，与本体同处 %SpriteRoot 下，会随朝向同步翻转。</summary>
    public AnimatedSprite2D? WeaponVfx => GetNodeOrNull<AnimatedSprite2D>("%WeaponVfx");

    /// <summary>当前是否朝右（默认 true，面向战场右侧敌人）。</summary>
    public bool FacingRight => _facingRight;

    public override void _Ready()
    {
        base._Ready();
        SetFacingRight(true);
        EnsureVfxDefaults();
    }

    public override void _ExitTree()
    {
        KillVisualMoveTween();
        KillBodyFlashTween();
        KillVisualAlphaTween();
        KillAbyssalTween();
        base._ExitTree();
    }

    /// <summary>便捷入口：按生物触发一次短暂的淡蓝色本体闪光（生质液瓶扎入瞬间使用）。</summary>
    public static void TryFlashBodyForCreature(Creature? creature, Color color, float duration = 0.30f)
    {
        if (creature == null)
        {
            return;
        }

        try
        {
            NCreature? creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
            if (creatureNode?.Visuals is HornetCreatureVisuals visuals
                && GodotObject.IsInstanceValid(visuals))
            {
                visuals.PlayBodyFlash(color, duration);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂本体闪光失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>本体帧短暂染色闪光并平滑恢复白色（纯表现层）。</summary>
    public void PlayBodyFlash(Color color, float duration = 0.30f)
    {
        AnimatedSprite2D? body = BodySprite;
        if (body == null || !GodotObject.IsInstanceValid(body))
        {
            return;
        }

        KillBodyFlashTween();
        body.Modulate = color;
        _bodyFlashTween = body.CreateTween();
        _bodyFlashTween.TweenProperty(body, "modulate", Colors.White, Mathf.Max(0.05f, duration))
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    private void KillBodyFlashTween()
    {
        try
        {
            _bodyFlashTween?.Kill();
        }
        catch (Exception)
        {
            // Tween 可能已随节点释放或自然结束，忽略。
        }

        _bodyFlashTween = null;
    }

    /// <summary>
    /// 按当前玩家牌组实际持有的卡牌轻预热本体动作、场景特效与音效（避免一次性加载未持有的 380 张图）。
    /// </summary>
    public static void PreloadForPlayerDeck(MegaCrit.Sts2.Core.Entities.Players.Player? player)
    {
        if (player == null)
        {
            return;
        }

        try
        {
            HashSet<Type> seenTypes = [];
            IEnumerable<MegaCrit.Sts2.Core.Models.CardModel>? deckCards = player.Deck?.Cards;
            if (deckCards == null)
            {
                return;
            }

            foreach (MegaCrit.Sts2.Core.Models.CardModel card in deckCards)
            {
                if (card == null || !seenTypes.Add(card.GetType()))
                {
                    continue;
                }

                PreloadForCard(card);
            }

            // 所有大黄蜂战斗固定轻预热受击动作、真实 takeHit 物理音与 7 条受击人声（零战斗卡顿）。
            GetOrLoadBodyFrames(HurtAnimName);
            HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HornetHurtSfx);
            foreach (string voicePath in SilksongAssetPaths.HornetHurtVoiceSfxPaths)
            {
                HornetCombatAudio.PreloadSfx(voicePath);
            }

            // 女巫缚丝专属素材仅在玩家持有女巫纹章时轻预热（覆盖纹章切换/储备缚丝触发的场景）。
            if (player.GetRelic<SilksongMod.Relics.HornetWitchCrest>() != null)
            {
                PreloadWitchBindAssets();
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 按牌组轻预热大黄蜂战斗素材失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>女巫缚丝专属轻预热：蓄力本体 10 帧、原版黑藤甩抽 11 帧与爆裂音效。</summary>
    private static void PreloadWitchBindAssets()
    {
        GetOrLoadBodyFrames(BindChargeWitchAnimName);
        HornetCombatAudio.PreloadSfx(SilksongAssetPaths.WitchBindVineBurstSfx);
        SilksongMod.Vfx.HornetCombatVfx.PreloadWitchBindVfx();
    }

    private static void PreloadForCard(MegaCrit.Sts2.Core.Models.CardModel card)
    {
        switch (card)
        {
            // ---- Phase 2C 八大纹章 [纹章]攻击：按牌组持有的具体纹章仅预热对应 1 套挥砍序列帧与专属音效 ----
            case SilksongMod.Cards.HornetHunterAttack:
                PreloadCrestSlash(
                    "crest_hunter_slash",
                    "crest_hunter_slash_vfx",
                    SilksongAssetPaths.CrestHunterSlashSfx);
                break;
            case SilksongMod.Cards.HornetReaperAttack:
                PreloadCrestSlash(
                    "crest_reaper_slash",
                    "crest_reaper_slash_vfx",
                    SilksongAssetPaths.CrestReaperSlashSfx);
                break;
            case SilksongMod.Cards.HornetWandererAttack:
                PreloadCrestSlash(
                    "crest_wanderer_slash",
                    "crest_wanderer_slash_vfx",
                    SilksongAssetPaths.CrestWandererSlash1Sfx,
                    SilksongAssetPaths.CrestWandererSlash2Sfx);
                break;
            case SilksongMod.Cards.HornetBeastAttack:
                PreloadCrestSlash(
                    "crest_beast_slash",
                    "crest_beast_slash_vfx",
                    SilksongAssetPaths.CrestBeastSlashSfx);
                SilksongMod.Vfx.HornetCombatVfx.PreloadCrestSlashVfx("crest_beast_rage_slash_vfx");
                break;
            case SilksongMod.Cards.HornetWitchAttack:
                PreloadCrestSlash(
                    "crest_witch_slash",
                    "crest_witch_slash_vfx",
                    SilksongAssetPaths.CrestWitchSlashSfx);
                break;
            case SilksongMod.Cards.HornetArchitectAttack:
                PreloadCrestSlash(
                    "crest_architect_slash",
                    "crest_architect_slash_vfx",
                    SilksongAssetPaths.CrestArchitectStab1Sfx,
                    SilksongAssetPaths.CrestArchitectStab2Sfx,
                    SilksongAssetPaths.CrestArchitectStab3Sfx);
                break;
            case SilksongMod.Cards.HornetShamanAttack:
                PreloadCrestSlash(
                    "crest_shaman_slash",
                    null,
                    SilksongAssetPaths.CrestShamanSlashSfx);
                break;
            case SilksongMod.Cards.HornetSeafarerAttack:
                PreloadCrestSlash(
                    "crest_seafarer_slash",
                    "crest_seafarer_slash_vfx",
                    SilksongAssetPaths.CrestSeafarerSlashSfx,
                    SilksongAssetPaths.CrestSeafarerRendSfx);
                SilksongMod.Vfx.HornetCombatVfx.PreloadCrestSlashVfx("crest_seafarer_tear_vfx");
                break;
            // ---- Phase 2D 八大纹章 [纹章]蓄力斩：按牌组持有的具体蓄力斩子类仅预热对应 1 套本体帧、特效帧与音效 ----
            case SilksongMod.Cards.HornetHunterChargeSlash:
                PreloadCrestSlash(
                    "charge_hunter_slash",
                    "crest_hunter_slash_vfx",
                    SilksongAssetPaths.ChargeHunter1Sfx,
                    SilksongAssetPaths.ChargeHunter2Sfx);
                SilksongMod.Vfx.HornetCombatVfx.PreloadCrestSlashVfx("charge_hunter_burst_vfx", 1f / 20f);
                break;
            case SilksongMod.Cards.HornetReaperChargeSlash:
                PreloadCrestSlash(
                    "charge_reaper_slash",
                    "charge_reaper_vfx",
                    0.075f,
                    SilksongAssetPaths.ChargeReaperSfx);
                break;
            case SilksongMod.Cards.HornetWandererChargeSlash:
                PreloadCrestSlash(
                    "charge_wanderer_slash",
                    "charge_wanderer_vfx",
                    0.055f,
                    SilksongAssetPaths.ChargeWandererSfx);
                break;
            case SilksongMod.Cards.HornetBeastChargeSlash:
                PreloadCrestSlash(
                    "charge_beast_slash",
                    "charge_beast_vfx",
                    0.042f,
                    SilksongAssetPaths.ChargeBeastSfx);
                SilksongMod.Vfx.HornetCombatVfx.PreloadCrestSlashVfx("charge_beast_rage_vfx", 0.042f);
                break;
            case SilksongMod.Cards.HornetWitchChargeSlash:
                PreloadCrestSlash(
                    "charge_witch_slash",
                    "charge_witch_vfx",
                    0.065f,
                    SilksongAssetPaths.ChargeWitchSfx);
                GetOrLoadBodyFrames("charge_witch_loop");
                break;
            case SilksongMod.Cards.HornetArchitectChargeSlash:
                PreloadCrestSlash(
                    "charge_architect_slash",
                    "charge_architect_vfx",
                    0.060f,
                    SilksongAssetPaths.ChargeArchitectSfx);
                break;
            case SilksongMod.Cards.HornetShamanChargeSlash:
                PreloadCrestSlash(
                    "charge_shaman_slash",
                    "charge_shaman_disc_vfx",
                    1f / 30f,
                    SilksongAssetPaths.ChargeShamanSfx,
                    SilksongAssetPaths.ChargeShamanImpactSfx);
                break;
            case SilksongMod.Cards.HornetSeafarerChargeSlash:
                PreloadCrestSlash(
                    "charge_seafarer_slash",
                    "charge_seafarer_vfx",
                    0.075f,
                    SilksongAssetPaths.ChargeSeafarerSfx);
                break;
            // 旧版 9 帧 hunter_attack：飞针冲刺等非纹章攻击仍沿用。
            case SilksongMod.Cards.HornetSwiftNeedleDash:
                GetOrLoadBodyFrames("hunter_attack");
                GetOrLoadVfxFrames("hunter_attack_vfx");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HunterAttackSfx);
                break;
            // ---- Phase 6 通用攻击牌扩容与三 Boss 技能动作/音效预热 ----
            case SilksongMod.Cards.HornetUpSlash:
                GetOrLoadBodyFrames("up_slash");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CrestHunterSlashSfx);
                break;
            case SilksongMod.Cards.HornetDownSlash:
                GetOrLoadBodyFrames("hunter_attack");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CrestHunterSlashSfx);
                break;
            case SilksongMod.Cards.HornetChallenge:
                GetOrLoadBodyFrames("challenge_taunt");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ChallengeGaramaSfx);
                break;
            case SilksongMod.Cards.HornetCancelRecovery:
            case SilksongMod.Cards.HornetSnitchPick:
                GetOrLoadBodyFrames("hunter_attack");
                GetOrLoadVfxFrames("hunter_attack_vfx");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HunterAttackSfx);
                break;
            case SilksongMod.Cards.HornetPollenShriek:
                GetOrLoadBodyFrames("challenge_taunt");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PollenShriekScreamSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PollenShriekAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PollenShriekExplodeSfx);
                break;
            case SilksongMod.Cards.HornetCoralImpact:
                GetOrLoadBodyFrames("hunter_attack");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CoralSpearAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CoralSpearEnter1Sfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CoralSpearEnter2Sfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CoralSpearDestroySfx);
                break;
            case SilksongMod.Cards.HornetBladeDive:
                GetOrLoadBodyFrames("hunter_attack");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CarmelitaJumpSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CarmelitaSpinSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CarmelitaSpinLandSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CarmelitaSpikesSfx);
                break;
            case SilksongMod.Cards.HornetDefend:
            case SilksongMod.Cards.HornetSwiftStep:
            case SilksongMod.Cards.HornetSpiderClimb:
                GetOrLoadBodyFrames("hornet_defend");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HornetDefendSfx);
                break;
            case SilksongMod.Cards.HornetWitchBind:
                // 女巫缚丝使用专属 bind_charge_witch 与漆黑藤蔓触须，不加载通用 hunter_bind 白丝；
                // 专属素材由 PreloadForPlayerDeck 在玩家持有女巫纹章时统一预热。
                break;
            case SilksongMod.Cards.HornetCrestBindCard:
                GetOrLoadBodyFrames("hunter_bind");
                GetOrLoadVfxFrames("hunter_bind_vfx");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HunterBindSfx);
                break;
            case SilksongMod.Cards.HornetSilkAscension:
            case SilksongMod.Cards.HornetMemoryNeedolin:
                GetOrLoadBodyFrames("hunter_bind");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HunterBindSfx);
                break;
            case SilksongMod.Cards.HornetSilkBladeDash:
                GetOrLoadBodyFrames("sharp_dart_antic");
                GetOrLoadBodyFrames("sharp_dart_charge");
                GetOrLoadBodyFrames("sharp_dart_recover");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SharpDartAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SilkBladeDashSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltOverlaySfx);
                break;
            case SilksongMod.Cards.HornetSilkStorm:
                GetOrLoadBodyFrames("silk_storm_antic");
                GetOrLoadBodyFrames("silk_storm_attack");
                GetOrLoadBodyFrames("silk_storm_end");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SilkStormSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltStormSfx);
                break;
            case SilksongMod.Cards.HornetSilkSpear:
                GetOrLoadBodyFrames("silk_spear_antic");
                GetOrLoadBodyFrames("silk_spear_throwing");
                GetOrLoadBodyFrames("silk_spear_catch");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SilkSpearAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SilkSpearSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.SilkSpearCatchSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltOverlaySfx);
                break;
            case SilksongMod.Cards.HornetCrossStitch:
                GetOrLoadBodyFrames("cross_stitch_stance");
                GetOrLoadBodyFrames("cross_stitch_clash");
                GetOrLoadBodyFrames("cross_stitch_skid");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CrossStitchPrepareSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CrossStitchParrySfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.CrossStitchSlashSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltOverlaySfx);
                break;
            case SilksongMod.Cards.HornetRuneRage:
                GetOrLoadBodyFrames("rune_rage");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.RuneRageSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltRuneSfx);
                break;
            case SilksongMod.Cards.HornetPaleNails:
                GetOrLoadBodyFrames("pale_nails");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsShootSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsImpactSfx(0));
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsImpactSfx(1));
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.PaleNailsImpactSfx(2));
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltOverlaySfx);
                break;
            // ---- Phase 4A 蓝色工具：轻预热对应原版音效 ----
            case SilksongMod.Cards.HornetVoltFilament:
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltOverlaySfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltStormSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltRuneSfx);
                break;
            case SilksongMod.Cards.HornetWardingBell:
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolWardingBellSfx);
                break;
            case SilksongMod.Cards.HornetSawtoothCirclet:
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolCogworkSawSfx);
                break;
            case SilksongMod.Cards.HornetInjectorBand:
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolInjectorBandSfx);
                break;
            // ---- Phase 4B 蓝色工具：轻预热对应原版音效 ----
            case SilksongMod.Cards.HornetClawMirror:
            case SilksongMod.Cards.HornetTwinClawMirror:
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolDazzleBindSfx);
                break;
            case SilksongMod.Cards.HornetWispfireLantern:
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolWispShootSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolWispExplodeSfx);
                break;
            // ---- Phase 4C 蓝色工具：储备缚丝免费发动当前纹章缚丝，需预热缚丝动作/特效/音效 ----
            case SilksongMod.Cards.HornetReserveBind:
                GetOrLoadBodyFrames("hunter_bind");
                GetOrLoadVfxFrames("hunter_bind_vfx");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.HunterBindSfx);
                break;
            // ---- Phase 3A 红色工具：常规投掷交替播放 ToolThrow Q / ToolThrowAlt Q（40 FPS 8 帧），两套本体帧均需预热 ----
            case SilksongMod.Cards.HornetStraightPin:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolStraightPinSfx);
                break;
            case SilksongMod.Cards.HornetThreefoldPin:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolTripinSfx);
                break;
            case SilksongMod.Cards.HornetStingShard:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolBarbThrowSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolBarbBurstSfx);
                break;
            case SilksongMod.Cards.HornetTacks:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolTackLandSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolTackHitSfx);
                break;
            case SilksongMod.Cards.HornetLongpin:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolLongpinSfx);
                break;
            case SilksongMod.Cards.HornetLinecaster:
                GetOrLoadBodyFrames("linecaster_throw");
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.FishingThrowSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.FishingCatchSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.FishTossSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.FishSplatSfx);
                break;
            case SilksongMod.Cards.HornetFishTokenCard:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.FishTossSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.FishSplatSfx);
                break;
            case SilksongMod.Cards.HornetCurveclaw:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolCurveclawSfx);
                break;
            case SilksongMod.Cards.HornetCurvesickle:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolCurvesickleSfx);
                break;
            // ---- Phase 3B 红色工具：本体动作按源码拆分为 tool_throw_alt / webshot_fire_weaver / webshot_fire_quick ----
            case SilksongMod.Cards.HornetShakraRing:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolShakraRingSfx);
                break;
            case SilksongMod.Cards.HornetPimpilo:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolPimpiloExplodeSfx);
                break;
            case SilksongMod.Cards.HornetDustpilo:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolSaltBurstSfx);
                break;
            case SilksongMod.Cards.HornetConchDrill:
                GetOrLoadBodyFrames("tool_throw_alt");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolConchDrillSfx);
                break;
            case SilksongMod.Cards.HornetCogworkSaw:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolCogworkSawSfx);
                break;
            case SilksongMod.Cards.HornetWebShotWeaver:
                GetOrLoadBodyFrames("webshot_fire_weaver");
                GetOrLoadBodyFrames("webshot_antic_gun_weaver");
                GetOrLoadBodyFrames("webshot_muzzle_weaver");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolWebshotWeaverAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolWebshotFireSfx);
                break;
            case SilksongMod.Cards.HornetWebShotForge:
                GetOrLoadBodyFrames("webshot_fire_quick");
                GetOrLoadBodyFrames("webshot_muzzle_forge");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolWebshotFireSfx);
                break;
            case SilksongMod.Cards.HornetWebShotArchitect:
                GetOrLoadBodyFrames("webshot_fire_quick");
                GetOrLoadBodyFrames("webshot_muzzle_architect");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolWebshotFireSfx);
                break;
            // ---- Phase 3C 红色工具（最后 8 张）：《丝之歌》原版专属本体动作 / 随从帧 / 专属音效轻预热 ----
            case SilksongMod.Cards.HornetDelversDrill:
                GetOrLoadBodyFrames("screw_attack");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolDelversDrillSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolDelversDrillLoopSfx);
                break;
            case SilksongMod.Cards.HornetCogworkFlier:
                GetOrLoadBodyFrames("tool_throw_alt");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolCogflySummonSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolCogflyDashSfx);
                SilksongMod.Mechanics.HornetCogflyManager.PreloadAssets();
                break;
            case SilksongMod.Cards.HornetVoltvessel:
                PreloadToolThrowPair();
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltvesselAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolVoltvesselSfx);
                break;
            case SilksongMod.Cards.HornetRosaryCannon:
                GetOrLoadBodyFrames("rosary_cannon_charge");
                GetOrLoadBodyFrames("rosary_cannon_shoot");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolRosaryCannonSfx);
                break;
            case SilksongMod.Cards.HornetFlintslate:
                GetOrLoadBodyFrames("flint_strike");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolFlintslateAnticSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolFlintslateSfx);
                break;
            case SilksongMod.Cards.HornetSnareSetter:
                GetOrLoadBodyFrames("snare_set");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolSnareSetSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolSnareBurstSfx);
                break;
            case SilksongMod.Cards.HornetFleaBrew:
                GetOrLoadBodyFrames("flea_brew");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolFleaBrewSfx);
                break;
            case SilksongMod.Cards.HornetPlasmiumPhial:
                GetOrLoadBodyFrames("syringe_inject");
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolPlasmiumInjectSfx);
                HornetCombatAudio.PreloadSfx(SilksongAssetPaths.ToolPlasmiumRegenSfx);
                break;
        }

        SilksongMod.Vfx.HornetCombatVfx.PreloadForCard(card);
    }

    /// <summary>轻预热单个纹章挥砍动作本体帧、敌人刀光 VFX（默认每帧 0.075s）与对应挥砍音效。</summary>
    private static void PreloadCrestSlash(string animName, string? vfxName, params string?[] sfxPaths)
    {
        PreloadCrestSlash(animName, vfxName, 0.075f, sfxPaths);
    }

    /// <summary>轻预热单个纹章动作本体帧、敌人特效序列帧（按指定每帧停留时长缓存）与对应音效。</summary>
    private static void PreloadCrestSlash(string animName, string? vfxName, float vfxFrameDuration, params string?[] sfxPaths)
    {
        GetOrLoadBodyFrames(animName);
        if (!string.IsNullOrWhiteSpace(vfxName))
        {
            SilksongMod.Vfx.HornetCombatVfx.PreloadCrestSlashVfx(vfxName, vfxFrameDuration);
        }

        foreach (string? sfxPath in sfxPaths)
        {
            HornetCombatAudio.PreloadSfx(sfxPath);
        }
    }

    /// <summary>常规投掷工具交替使用 ToolThrow Q / ToolThrowAlt Q，两套 8 帧本体动作一并预热。</summary>
    private static void PreloadToolThrowPair()
    {
        GetOrLoadBodyFrames("tool_throw");
        GetOrLoadBodyFrames("tool_throw_alt");
    }

    /// <summary>释放静态动作帧缓存强引用（战斗结束与退出时调用，配合 CacheMode.Reuse 避免纹理 RID 泄漏）。</summary>
    public static void ReleaseCachedAssets()
    {
        SharedBodyFrameCache.Clear();
        SharedVfxFrameCache.Clear();
        _lastHurtSfxPlayTicksMs = 0;
        SilksongMod.Mechanics.HornetCogflyManager.ReleaseCachedAssets();
    }

    /// <summary>
    /// 设置大黄蜂朝向：true 朝右（默认，面朝右侧敌人），false 朝左（背对右侧敌人）。
    /// 仅翻转同时承载本体与 %WeaponVfx 的容器 %SpriteRoot，不触碰 %Bounds / %CenterPos / %IntentPos；
    /// 子节点 position.x 已抵消序列帧画布中心偏移，翻转后双脚中心仍稳定落在 x = 0。
    /// </summary>
    public void SetFacingRight(bool facingRight)
    {
        _facingRight = facingRight;
        Node2D? root = ResolveSpriteRoot();
        if (root != null)
        {
            root.Scale = new Vector2(facingRight ? -1f : 1f, 1f);
        }
    }

    /// <summary>按 Creature 解析大黄蜂战斗视觉节点（非大黄蜂视觉 / 测试模式 / 失效节点返回 null）。</summary>
    public static HornetCreatureVisuals? TryGetForCreature(Creature? creature)
    {
        if (creature == null)
        {
            return null;
        }

        try
        {
            NCreature? creatureNode = creature.GetCreatureNode();
            if (creatureNode == null || !GodotObject.IsInstanceValid(creatureNode))
            {
                return null;
            }

            return creatureNode.Visuals is HornetCreatureVisuals visuals && GodotObject.IsInstanceValid(visuals)
                ? visuals
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 将 %Visuals 平滑位移，使大黄蜂身体中心到达 <paramref name="targetGlobalPos"/>（仅改 %Visuals 本地坐标，
    /// 不触碰 NCreature 逻辑坐标 / %Bounds / %CenterPos / %IntentPos 及独立挂载的场景特效）。
    /// </summary>
    public void TweenVisualToGlobalPosition(Vector2 targetGlobalPos, float duration = 0.12f)
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        KillVisualMoveTween();
        Vector2 targetLocalPosition = ResolveVisualsPositionForGlobalCenter(visuals, targetGlobalPos);
        if (duration <= 0f)
        {
            visuals.Position = targetLocalPosition;
            return;
        }

        _visualMoveTween = CreateTween();
        _visualMoveTween.TweenProperty(visuals, "position", targetLocalPosition, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    /// <summary>取消位移 Tween 并平滑将 %Visuals 移回默认本地坐标（Vector2.Zero）。</summary>
    public void RestoreVisualPosition(float duration = 0.12f)
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        KillVisualMoveTween();
        if (duration <= 0f)
        {
            visuals.Position = Vector2.Zero;
            return;
        }

        _visualMoveTween = CreateTween();
        _visualMoveTween.TweenProperty(visuals, "position", Vector2.Zero, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    /// <summary>取消位移 Tween 并立即将 %Visuals 归位（供 finally 在战斗结束/异常中断时兜底）。</summary>
    public void ResetVisualPositionImmediate()
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        KillVisualMoveTween();
        visuals.Position = Vector2.Zero;
    }

    /// <summary>
    /// 纯表现层：设置 %Visuals 整体透明度（潜伏虚空半透明 / 恢复实体）。
    /// <paramref name="duration"/> &lt;= 0 立即生效；&gt; 0 时平滑过渡。仅影响表现层，不触碰本体逻辑坐标与伤害。
    /// </summary>
    public void SetVisualAlpha(float alpha, float duration = 0f)
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        KillVisualAlphaTween();
        float clamped = Mathf.Clamp(alpha, 0f, 1f);
        Color current = visuals.Modulate;
        Color target = new(current.R, current.G, current.B, clamped);
        if (duration <= 0f || !IsInsideTree())
        {
            visuals.Modulate = target;
            return;
        }

        _visualAlphaTween = visuals.CreateTween();
        _visualAlphaTween.TweenProperty(visuals, "modulate", target, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    private void KillVisualAlphaTween()
    {
        try
        {
            _visualAlphaTween?.Kill();
        }
        catch (Exception)
        {
            // Tween 可能已随节点释放或自然结束，忽略。
        }

        _visualAlphaTween = null;
    }

    /// <summary>
    /// 【深潜突袭】Phase 1：让大黄蜂本体真正沉入深渊黑池——
    /// %Visuals 向下位移 <paramref name="sinkY"/>、Scale.Y 压扁至 0.15、Modulate.A 归 0，耗时 <paramref name="duration"/>；
    /// 沉没完成后隐藏 %Visuals，确保整个敌方回合完全不可见。
    /// </summary>
    public void PlayAbyssalSubmerge(float duration = 0.22f, float sinkY = 70f)
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        KillVisualMoveTween();
        KillVisualAlphaTween();
        KillAbyssalTween();
        if (!_hasAbyssalBaseline)
        {
            _abyssalBaselinePosition = visuals.Position;
            _abyssalBaselineScale = visuals.Scale;
            _abyssalBaselineModulate = visuals.Modulate;
            _hasAbyssalBaseline = true;
        }

        float safeDuration = Mathf.Max(0.05f, duration);
        Vector2 targetPosition = _abyssalBaselinePosition + new Vector2(0f, sinkY);
        Vector2 targetScale = new Vector2(_abyssalBaselineScale.X, _abyssalBaselineScale.Y * 0.15f);
        Color targetModulate = new(
            _abyssalBaselineModulate.R,
            _abyssalBaselineModulate.G,
            _abyssalBaselineModulate.B,
            0f);
        visuals.Visible = true;
        if (!IsInsideTree() || safeDuration <= 0.001f)
        {
            visuals.Position = targetPosition;
            visuals.Scale = targetScale;
            visuals.Modulate = targetModulate;
            visuals.Visible = false;
            return;
        }

        _abyssalTween = visuals.CreateTween();
        _abyssalTween.SetParallel(true);
        _abyssalTween.TweenProperty(visuals, "position", targetPosition, safeDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        _abyssalTween.TweenProperty(visuals, "scale", targetScale, safeDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        _abyssalTween.TweenProperty(visuals, "modulate", targetModulate, safeDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        _abyssalTween.Finished += () =>
        {
            if (GodotObject.IsInstanceValid(visuals) && !visuals.IsQueuedForDeletion() && _hasAbyssalBaseline)
            {
                visuals.Position = _abyssalBaselinePosition + new Vector2(0f, sinkY);
                visuals.Scale = new Vector2(_abyssalBaselineScale.X, _abyssalBaselineScale.Y * 0.15f);
                visuals.Modulate = new Color(
                    _abyssalBaselineModulate.R,
                    _abyssalBaselineModulate.G,
                    _abyssalBaselineModulate.B,
                    0f);
                visuals.Visible = false;
            }
        };
    }

    /// <summary>
    /// 【深潜突袭】Phase 3：大黄蜂从地下 Y+70 弹射回原位，恢复原 Scale 与 Modulate.A = 1，耗时 <paramref name="duration"/>。
    /// </summary>
    public void PlayAbyssalEmerge(float duration = 0.18f)
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            ClearAbyssalBaseline();
            return;
        }

        KillVisualMoveTween();
        KillVisualAlphaTween();
        KillAbyssalTween();
        Vector2 restorePosition = _hasAbyssalBaseline ? _abyssalBaselinePosition : Vector2.Zero;
        Vector2 restoreScale = _hasAbyssalBaseline ? _abyssalBaselineScale : Vector2.One;
        Color restoreModulate = _hasAbyssalBaseline ? _abyssalBaselineModulate : Colors.White;
        restoreModulate = new Color(restoreModulate.R, restoreModulate.G, restoreModulate.B, 1f);
        float safeDuration = Mathf.Max(0.05f, duration);

        visuals.Visible = true;
        // 若此前处于沉没态，确保从地下起点开始弹射。
        if (_hasAbyssalBaseline)
        {
            visuals.Position = restorePosition + new Vector2(0f, 70f);
            visuals.Scale = new Vector2(restoreScale.X, restoreScale.Y * 0.15f);
            visuals.Modulate = new Color(restoreModulate.R, restoreModulate.G, restoreModulate.B, 0f);
        }

        if (!IsInsideTree() || safeDuration <= 0.001f)
        {
            visuals.Position = restorePosition;
            visuals.Scale = restoreScale;
            visuals.Modulate = restoreModulate;
            visuals.Visible = true;
            ClearAbyssalBaseline();
            return;
        }

        _abyssalTween = visuals.CreateTween();
        _abyssalTween.SetParallel(true);
        _abyssalTween.TweenProperty(visuals, "position", restorePosition, safeDuration)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        _abyssalTween.TweenProperty(visuals, "scale", restoreScale, safeDuration)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        _abyssalTween.TweenProperty(visuals, "modulate", restoreModulate, safeDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        _abyssalTween.Finished += () =>
        {
            if (GodotObject.IsInstanceValid(visuals) && !visuals.IsQueuedForDeletion())
            {
                visuals.Position = restorePosition;
                visuals.Scale = restoreScale;
                visuals.Modulate = restoreModulate;
                visuals.Visible = true;
            }

            ClearAbyssalBaseline();
        };
    }

    /// <summary>
    /// 无条件立即恢复 %Visuals 的 Position / Scale / Modulate.A = 1 与 Visible = true，并清理深渊 Tween。
    /// 用于下回合兜底、死亡、Power 被移除与战斗结束，绝不留下隐身或错位。
    /// </summary>
    public void RestoreAbyssalImmediate()
    {
        KillVisualMoveTween();
        KillVisualAlphaTween();
        KillAbyssalTween();
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals != null && GodotObject.IsInstanceValid(visuals))
        {
            Vector2 restorePosition = _hasAbyssalBaseline ? _abyssalBaselinePosition : Vector2.Zero;
            Vector2 restoreScale = _hasAbyssalBaseline ? _abyssalBaselineScale : Vector2.One;
            Color restoreModulate = _hasAbyssalBaseline ? _abyssalBaselineModulate : Colors.White;
            visuals.Position = restorePosition;
            visuals.Scale = restoreScale;
            visuals.Modulate = new Color(restoreModulate.R, restoreModulate.G, restoreModulate.B, 1f);
            visuals.Visible = true;
        }

        ClearAbyssalBaseline();
    }

    private void ClearAbyssalBaseline()
    {
        _hasAbyssalBaseline = false;
        _abyssalBaselinePosition = Vector2.Zero;
        _abyssalBaselineScale = Vector2.One;
        _abyssalBaselineModulate = Colors.White;
    }

    private void KillAbyssalTween()
    {
        try
        {
            _abyssalTween?.Kill();
        }
        catch (Exception)
        {
            // Tween 可能已随节点释放或自然结束，忽略。
        }

        _abyssalTween = null;
    }

    /// <summary>仅切换 %Visuals.Visible（供丝刃冲刺隐藏/恢复本体，不影响独立 CombatVfxContainer 特效）。</summary>
    public void SetVisualBodyVisible(bool visible)
    {
        Node2D? visuals = GetNodeOrNull<Node2D>("%Visuals");
        if (visuals != null && GodotObject.IsInstanceValid(visuals))
        {
            visuals.Visible = visible;
        }
    }

    private Vector2 ResolveVisualsPositionForGlobalCenter(Node2D visuals, Vector2 targetGlobalPos)
    {
        Vector2 centerOffsetLocal = new(0f, -129f);
        Node2D? centerMarker = GetNodeOrNull<Node2D>("%CenterPos");
        if (centerMarker != null && GodotObject.IsInstanceValid(centerMarker))
        {
            centerOffsetLocal = centerMarker.Position;
        }

        Node2D? parent = visuals.GetParent() as Node2D ?? this;
        return parent.ToLocal(targetGlobalPos) - centerOffsetLocal;
    }

    private void KillVisualMoveTween()
    {
        try
        {
            _visualMoveTween?.Kill();
        }
        catch (Exception)
        {
            // Tween 可能已随节点释放或自然结束，忽略。
        }

        _visualMoveTween = null;
    }

    /// <summary>磁盘上是否存在指定战斗动作的本体序列帧（至少 _00；结果缓存避免重复查盘）。</summary>
    public static bool HasBodyFrames(string animName)
    {
        if (string.IsNullOrWhiteSpace(animName))
        {
            return false;
        }

        return CheckPathExistsCached(GetBodyFramePath(animName, 0));
    }

    /// <summary>按动作名解析本体序列帧路径（女巫缚丝蓄力使用 characters/hornet/bind_charge_witch/000.png 约定，其余沿用 combat 序列帧）。</summary>
    private static string GetBodyFramePath(string animName, int frameIndex)
    {
        return string.Equals(animName, BindChargeWitchAnimName, StringComparison.Ordinal)
            ? SilksongAssetPaths.HornetBindChargeWitchFrame(frameIndex)
            : SilksongAssetPaths.HornetCombatAnimFrame(animName, frameIndex);
    }

    /// <summary>磁盘上是否存在指定战斗特效的序列帧（至少 _00；结果缓存避免重复查盘）。</summary>
    public static bool HasVfxFrames(string vfxName)
    {
        if (string.IsNullOrWhiteSpace(vfxName))
        {
            return false;
        }

        return CheckPathExistsCached(SilksongAssetPaths.HornetCombatVfxFrame(vfxName, 0));
    }

    private static bool CheckPathExistsCached(string path)
    {
        if (!PathExistsCache.TryGetValue(path, out bool exists))
        {
            exists = ResourceLoader.Exists(path);
            PathExistsCache[path] = exists;
        }

        return exists;
    }

    /// <summary>
    /// 便捷入口：为指定生物播放大黄蜂战斗动作 / 刀光特效 / 音效（供卡牌与规则层调用）。
    /// 视觉节点不存在（如非大黄蜂视觉或测试模式）时安全跳过；音效独立通过 <see cref="HornetCombatAudio"/> 播放。
    /// </summary>
    public static void TryPlayForCreature(
        Creature? creature,
        string animName,
        string? vfxName = null,
        string? sfxPath = null,
        float fps = 12f,
        bool loop = false,
        float sfxGainOffsetDb = 0f,
        float? vfxFps = null)
    {
        if (creature != null)
        {
            try
            {
                NCreature? creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
                if (creatureNode?.Visuals is HornetCreatureVisuals visuals
                    && GodotObject.IsInstanceValid(visuals))
                {
                    visuals.PlayCombatAction(animName, vfxName, fps, loop, vfxFps);
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"[SilksongMod] 播放大黄蜂战斗动作失败（已忽略） {animName}: {ex.Message}");
            }
        }

        if (!string.IsNullOrEmpty(sfxPath))
        {
            // 受击音效 80ms 轻量节流：多段攻击连续掉血时允许受击动作重播，但不叠加同音效防破音。
            if (string.Equals(sfxPath, SilksongAssetPaths.HornetHurtSfx, StringComparison.Ordinal)
                && !TryReserveHurtSfxWindow())
            {
                return;
            }

            HornetCombatAudio.PlaySfxIfExists(sfxPath, sfxGainOffsetDb);
        }
    }

    private static bool TryReserveHurtSfxWindow()
    {
        ulong now = Time.GetTicksMsec();
        if (_lastHurtSfxPlayTicksMs != 0
            && now - _lastHurtSfxPlayTicksMs < HurtSfxThrottleIntervalMs)
        {
            return false;
        }

        _lastHurtSfxPlayTicksMs = now;
        return true;
    }

    /// <summary>
    /// 运行时动态播放战斗动作与可选刀光特效：
    /// 首次播放 animName 时扫描 .../creature_visuals/hornet/{animName}/{animName}_00.png（递增直到不存在），
    /// 找到帧则动态注册到本体 SpriteFrames 并播放，播完通过 AnimationFinished 切回 "Idle"（loop=false 时）；
    /// 找不到帧则静默保持 "Idle"。vfxName 同理扫描 .../vfx/characters/hornet/{vfxName}/ 并在 %WeaponVfx 同步播放，
    /// 播完隐藏，不存在则不显示。
    /// </summary>
    public void PlayCombatAction(
        string animName,
        string? vfxName = null,
        float fps = 12f,
        bool loop = false,
        float? vfxFps = null)
    {
        try
        {
            PlayBodyAction(animName, fps, loop);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂本体动作失败（已忽略） {animName}: {ex.Message}");
        }

        try
        {
            PlayVfxAction(vfxName, vfxFps ?? fps);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂刀光特效失败（已忽略） {vfxName}: {ex.Message}");
        }
    }

    /// <summary>
    /// 便捷入口：同时播放本体动作与以 creature_visuals 同画布序列帧为底的 WeaponVfx 枪身/枪口层。
    /// 例如 webshot_fire_weaver 本体 15 FPS + webshot_antic_gun_weaver 枪身 16 FPS，
    /// 两者同在 %SpriteRoot 下共用 position/scale，实现与本体 100% 像素锁定。
    /// </summary>
    public static void TryPlayForCreatureWithWeaponVfx(
        Creature? creature,
        string animName,
        float fps,
        string? weaponAnimName,
        float weaponFps)
    {
        if (creature == null)
        {
            return;
        }

        try
        {
            NCreature? creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
            if (creatureNode?.Visuals is HornetCreatureVisuals visuals
                && GodotObject.IsInstanceValid(visuals))
            {
                visuals.PlayBodyWithWeaponLayer(animName, fps, weaponAnimName, weaponFps);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂本体+枪身层失败（已忽略） {animName}/{weaponAnimName}: {ex.Message}");
        }
    }

    /// <summary>仅切换 WeaponVfx 枪身/枪口层（不重播本体动作），供丝弹开火瞬间从蓄力枪身切到枪口光效。</summary>
    public static void TryPlayWeaponVfxForCreature(Creature? creature, string? weaponAnimName, float fps)
    {
        if (creature == null || string.IsNullOrWhiteSpace(weaponAnimName))
        {
            return;
        }

        try
        {
            NCreature? creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
            if (creatureNode?.Visuals is HornetCreatureVisuals visuals
                && GodotObject.IsInstanceValid(visuals))
            {
                visuals.PlayWeaponLayerFromBodyFrames(weaponAnimName, fps);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂枪身层失败（已忽略） {weaponAnimName}: {ex.Message}");
        }
    }

    /// <summary>实例入口：播放本体动作 + 同画布 WeaponVfx 枪身层。</summary>
    public void PlayBodyWithWeaponLayer(string animName, float fps, string? weaponAnimName, float weaponFps)
    {
        try
        {
            PlayBodyAction(animName, fps, loop: false);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂本体动作失败（已忽略） {animName}: {ex.Message}");
        }

        PlayWeaponLayerFromBodyFrames(weaponAnimName, weaponFps);
    }

    /// <summary>实例入口：仅播放 WeaponVfx 枪身/枪口层（从 creature_visuals 同画布帧目录加载）。</summary>
    public void PlayWeaponLayerFromBodyFrames(string? weaponAnimName, float fps)
    {
        try
        {
            PlayVfxAction(weaponAnimName, fps, fromCreatureVisuals: true);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放大黄蜂枪身特效失败（已忽略） {weaponAnimName}: {ex.Message}");
        }
    }

    private void PlayBodyAction(string animName, float fps, bool loop)
    {
        AnimatedSprite2D? body = BodySprite;
        if (body == null || !GodotObject.IsInstanceValid(body))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(animName)
            || string.Equals(animName, IdleAnimation, StringComparison.Ordinal)
            || !HasBodyFrames(animName))
        {
            body.Play(new StringName(IdleAnimation));
            return;
        }

        SpriteFrames? frames = body.SpriteFrames;
        if (frames == null)
        {
            return;
        }

        StringName animKey = new(animName);
        if (!frames.HasAnimation(animKey))
        {
            List<Texture2D> textures = GetOrLoadBodyFrames(animName);
            if (textures.Count == 0)
            {
                body.Play(new StringName(IdleAnimation));
                return;
            }

            frames.AddAnimation(animKey);
            foreach (Texture2D texture in textures)
            {
                frames.AddFrame(animKey, texture, 1.0f);
            }
        }

        frames.SetAnimationSpeed(animKey, fps);
        frames.SetAnimationLoop(animKey, loop);

        if (!_bodyFinishedConnected)
        {
            body.AnimationFinished += OnBodyAnimationFinished;
            _bodyFinishedConnected = true;
        }

        body.Stop();
        body.Animation = animKey;
        body.Frame = 0;
        body.FrameProgress = 0f;
        body.Play(animKey);
    }

    private void PlayVfxAction(string? vfxName, float fps, bool fromCreatureVisuals = false)
    {
        AnimatedSprite2D? vfx = WeaponVfx;
        if (vfx == null || !GodotObject.IsInstanceValid(vfx))
        {
            return;
        }

        bool hasFrames = !string.IsNullOrWhiteSpace(vfxName)
            && (fromCreatureVisuals ? HasBodyFrames(vfxName!) : HasVfxFrames(vfxName!));
        if (!hasFrames)
        {
            vfx.Stop();
            vfx.Visible = false;
            return;
        }

        SpriteFrames? frames = vfx.SpriteFrames;
        if (frames == null)
        {
            frames = new SpriteFrames();
            vfx.SpriteFrames = frames;
        }

        string resolvedVfxName = vfxName!;
        StringName vfxKey = new(resolvedVfxName);
        if (!frames.HasAnimation(vfxKey))
        {
            List<Texture2D> textures = fromCreatureVisuals
                ? GetOrLoadBodyFrames(resolvedVfxName)
                : GetOrLoadVfxFrames(resolvedVfxName);
            if (textures.Count == 0)
            {
                vfx.Stop();
                vfx.Visible = false;
                return;
            }

            frames.AddAnimation(vfxKey);
            foreach (Texture2D texture in textures)
            {
                frames.AddFrame(vfxKey, texture, 1.0f);
            }
        }

        frames.SetAnimationSpeed(vfxKey, fps);
        frames.SetAnimationLoop(vfxKey, false);

        if (!_vfxFinishedConnected)
        {
            vfx.AnimationFinished += OnVfxAnimationFinished;
            _vfxFinishedConnected = true;
        }

        vfx.Stop();
        vfx.Animation = vfxKey;
        vfx.Frame = 0;
        vfx.FrameProgress = 0f;
        vfx.Visible = true;
        vfx.Play(vfxKey);
    }

    private void OnBodyAnimationFinished()
    {
        AnimatedSprite2D? body = BodySprite;
        if (body == null || !GodotObject.IsInstanceValid(body))
        {
            return;
        }

        if (!string.Equals(body.Animation, IdleAnimation, StringComparison.Ordinal))
        {
            body.Play(new StringName(IdleAnimation));
        }
    }

    private void OnVfxAnimationFinished()
    {
        AnimatedSprite2D? vfx = WeaponVfx;
        if (vfx == null || !GodotObject.IsInstanceValid(vfx))
        {
            return;
        }

        vfx.Stop();
        vfx.Visible = false;
    }

    private void EnsureVfxDefaults()
    {
        AnimatedSprite2D? vfx = WeaponVfx;
        if (vfx != null && GodotObject.IsInstanceValid(vfx))
        {
            vfx.Visible = false;
        }
    }

    private static List<Texture2D> GetOrLoadBodyFrames(string animName)
    {
        if (SharedBodyFrameCache.TryGetValue(animName, out List<Texture2D>? cached))
        {
            return cached;
        }

        List<Texture2D> loaded = LoadFrameSequence(
            frameIndex => GetBodyFramePath(animName, frameIndex));
        SharedBodyFrameCache[animName] = loaded;
        return loaded;
    }

    private static List<Texture2D> GetOrLoadVfxFrames(string vfxName)
    {
        if (SharedVfxFrameCache.TryGetValue(vfxName, out List<Texture2D>? cached))
        {
            return cached;
        }

        List<Texture2D> loaded = LoadFrameSequence(
            frameIndex => SilksongAssetPaths.HornetCombatVfxFrame(vfxName, frameIndex));
        SharedVfxFrameCache[vfxName] = loaded;
        return loaded;
    }

    /// <summary>
    /// 按 _00、_01… 顺序扫描并加载序列帧贴图（统一使用 CacheMode.Reuse 共享 Godot 原生资源缓存）。
    /// </summary>
    private static List<Texture2D> LoadFrameSequence(Func<int, string> pathForFrame)
    {
        List<Texture2D> textures = [];
        for (int i = 0; i < MaxSequenceFrames; i++)
        {
            string path = pathForFrame(i);
            if (!CheckPathExistsCached(path))
            {
                break;
            }

            Texture2D? texture;
            try
            {
                texture = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
            }
            catch (Exception)
            {
                break;
            }

            if (texture == null)
            {
                break;
            }

            textures.Add(texture);
        }

        return textures;
    }

    private Node2D? ResolveSpriteRoot()
    {
        if (_spriteRoot != null && GodotObject.IsInstanceValid(_spriteRoot))
        {
            return _spriteRoot;
        }

        _spriteRoot = GetNodeOrNull<Node2D>("%SpriteRoot") ?? GetNodeOrNull<Node2D>(SpriteRootPath);
        return _spriteRoot;
    }
}
