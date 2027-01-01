using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Mechanics;
using SilksongMod.Characters;
using SilksongMod.Powers;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 白卡「灵丝风暴」（Thread Storm）：稀有 2 费 / 4 灵丝，攻击，对单个敌人造成 6(8) 点【强制真实伤害】 4 次；
/// 伏特丝追加 3 次雷击伤害（单体目标）。
/// 多段攻击仅播放一次角色动作（OnlyPlayAnimOnce）。
/// 源码级三段式场景演出（全程 try...finally 必归位）：
/// - 段 1：原地低伏蓄力 silk_storm_antic（6 帧 / 30 fps，0001..0006）同时平滑位移至目标敌人中心微滞空（-28px）；
/// - 段 2：滞空发力 silk_storm_attack（16 帧乒乓 / 20 fps）+ silk_storm.ogg + 24 fps flash（原版 1.3849×1.05 非等比）
///   + PlayGrowingLoop 风暴球（20 fps，0000 起手后循环 0001..0008，0.8→1.7 0.25s 膨胀并缩回 1.2 淡出）
///   + 每段对所有当前存活敌人中心播确定性 slash1 / slash2 命中斩击（25 fps）；
/// - 段 3：finally 中若战斗进行中播放收招 silk_storm_end（3 帧 / 15 fps）并平滑归位，否则立即归位。
/// </summary>
public sealed class HornetSilkStorm : HornetSilkSkillCard
{
    public const string AnimName = "silk_storm";
    private const string AnticAnimName = "silk_storm_antic";
    private const string AttackAnimName = "silk_storm_attack";
    private const string EndAnimName = "silk_storm_end";
    private const string HitsVarName = "Hits";

    private const float AnticFps = 24f;
    private const float AttackFps = 22f;
    private const float EndFps = 20f;
    private const float FlashFps = 24f;
    private const float SphereFps = 22f;
    private const float SlashFps = 25f;
    private const float SphereStartScale = 0.8f;
    private const float SphereTargetScale = 1.7f;
    private const float SphereGrowDuration = 0.24f;
    private const float SphereHoldDuration = 0.52f;
    private const float SphereEndScale = 1.2f;
    private const float SphereEndDuration = 0.12f;
    private const float FlashScaleX = 1.3849f;
    private const float FlashScaleY = 1.05f;
    private const float DashVisualDuration = 0.20f;
    private const float EndVisualDuration = 0.18f;
    private const float HoverOffsetY = -28f;

    /// <summary>每段命中的确定性固定角度表（度）。</summary>
    private static readonly float[] SlashAnglesDegrees = [-25f, 20f, -12f, 32f];

    /// <summary>每段命中的确定性固定缩放表（对应原版 RandomScale 1.1~1.6 的确定性替代）。</summary>
    private static readonly float[] SlashScales = [1.15f, 1.35f, 1.5f, 1.25f];

    /// <summary>每段命中的确定性固定位置偏移（对应原版 RandomTranslation ±1 unit 的确定性替代）。</summary>
    private static readonly Vector2[] SlashOffsets =
    [
        new Vector2(-24f, -14f),
        new Vector2(20f, 10f),
        new Vector2(-12f, 18f),
        new Vector2(26f, -8f),
    ];

    public HornetSilkStorm()
        : base(2, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy, "silksong_mod_card_hornet_silk_storm")
    {
    }

    protected override bool ModeDependentForcedTrueDamageKeyword => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        SilksongModSettings.HighCeilingMode
            ? [SilkKeywords.ForcedTrueDamageKeyword]
            : [];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new ModeAwareSilkSkillDamageVar(6m, 8m),
        new RepeatVar(HitsVarName, 4)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ICombatState? combatState = base.CombatState;
        Creature? target = cardPlay.Target;
        if (base.Owner == null || combatState == null || target == null)
        {
            return;
        }

        int hits = base.DynamicVars[HitsVarName].IntValue;
        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(base.Owner.Creature);
        Vector2? targetCenter = HornetCombatVfx.GetCreatureCenter(target)
                                ?? HornetCombatVfx.GetEnemySideCenter(combatState);
        bool voltActive = HornetVoltFilamentPower.IsActiveFor(base.Owner.Creature);

        try
        {
            // ===== 段 1：原地前摇 silk_storm_antic，同时平滑位移至敌群中心微滞空（-28px） =====
            HornetCreatureVisuals.TryPlayForCreature(
                base.Owner.Creature,
                AnticAnimName,
                vfxName: null,
                fps: AnticFps);

            // 位移后的大黄蜂中心（目标敌人中心微滞空 -28px）；无位移时退回大黄蜂原中心。
            Vector2? stormCenter = targetCenter.HasValue
                ? targetCenter.Value + new Vector2(0f, HoverOffsetY)
                : HornetCombatVfx.GetCreatureCenter(base.Owner.Creature);

            if (visuals != null
                && GodotObject.IsInstanceValid(visuals)
                && targetCenter.HasValue
                && stormCenter.HasValue)
            {
                visuals.TweenVisualToGlobalPosition(stormCenter.Value, DashVisualDuration);
            }

            await Cmd.CustomScaledWait(0.20f, 0.25f);

            // ===== 段 2：滞空发力（16 帧乒乓 / 16 fps = 1.0s）+ 闪光 + 0.8→1.7 膨胀风暴球 + 逐敌命中斩击 =====
            HornetCreatureVisuals.TryPlayForCreature(
                base.Owner.Creature,
                AttackAnimName,
                vfxName: null,
                sfxPath: SilksongAssetPaths.SilkStormSfx,
                fps: AttackFps);

            bool hasFlashFrames = HornetCombatVfx.HasFrames(FlashFrame);
            bool hasSphereFrames = HornetCombatVfx.HasFrames(SphereFrame);
            bool hasSlash1Frames = HornetCombatVfx.HasFrames(Slash1Frame);
            bool hasSlash2Frames = HornetCombatVfx.HasFrames(Slash2Frame);
            bool hasCustomVfx = hasFlashFrames || hasSphereFrames || hasSlash1Frames || hasSlash2Frames;

            if (voltActive)
            {
                HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolVoltStormSfx);
            }

            if (stormCenter.HasValue)
            {
                if (hasFlashFrames)
                {
                    // 原版 Sphere Flash prefab localScale=(1.3849, 1.05, 1.0)，18 fps 四帧。
                    HornetCombatVfx.PlayAtPosition(
                        stormCenter.Value,
                        FlashFrame,
                        fps: FlashFps,
                        scale: 1f,
                        rotationRadians: 0f,
                        loops: 1,
                        scaleVector: new Vector2(FlashScaleX, FlashScaleY));
                }

                if (hasSphereFrames)
                {
                    // 原版 Sphere Ball/Grow：0000 起手 → 0001..0008 循环；0.28s 0.8→1.7 膨胀，保持 0.68s 后缩至 1.2 淡出。
                    HornetCombatVfx.PlayGrowingLoop(
                        stormCenter.Value,
                        SphereFrame,
                        startScale: SphereStartScale,
                        targetScale: SphereTargetScale,
                        growDuration: SphereGrowDuration,
                        holdDuration: SphereHoldDuration,
                        endScale: SphereEndScale,
                        fps: SphereFps,
                        endDuration: SphereEndDuration);
                }

                if (voltActive && HornetCombatVfx.HasFrames(ZapSphereFrame))
                {
                    // 伏特丝：在风暴球体上同步 Additive 叠播紫电风暴（silk_storm_zap，9 帧 @20 FPS）。
                    HornetCombatVfx.PlayGrowingLoop(
                        stormCenter.Value,
                        ZapSphereFrame,
                        startScale: SphereStartScale,
                        targetScale: SphereTargetScale,
                        growDuration: SphereGrowDuration,
                        holdDuration: SphereHoldDuration,
                        endScale: SphereEndScale,
                        fps: 20f,
                        endDuration: SphereEndDuration,
                        additive: true);
                }
            }

            // 等待风暴球膨胀展开后再结算多段伤害，避免伤害早于球体成型。
            await Cmd.CustomScaledWait(0.18f, 0.24f);

            decimal rawDamage = base.IsUpgraded ? 8m : 6m;
            if (SilksongModSettings.HighCeilingMode)
            {
                decimal baseDamage = System.Math.Round(
                    rawDamage * HornetVoltFilamentPower.GetSilkSkillDamageMultiplier(base.Owner),
                    System.MidpointRounding.AwayFromZero);
                bool hitAtLeastOnce = false;
                for (int segment = 0; segment < hits; segment++)
                {
                    if (target.IsDead || base.Owner.Creature.IsDead)
                    {
                        break;
                    }

                    PlayStormSlashes(target, segment, hasSlash1Frames, hasSlash2Frames);
                    DamageResult? result = await HornetTrueDamageRules.DealForcedTrueDamageAsync(
                        choiceContext,
                        target,
                        baseDamage,
                        base.Owner.Creature,
                        this,
                        hitVfx: hasCustomVfx ? null : "vfx/vfx_attack_slash");
                    if (result != null)
                    {
                        hitAtLeastOnce = true;
                    }
                }

                if (voltActive && hitAtLeastOnce && base.Owner?.Creature != null && !target.IsDead)
                {
                    await HornetVoltFilamentPower.ApplyBonusDamageAsync(
                        choiceContext,
                        base.Owner.Creature,
                        new List<Creature> { target },
                        3,
                        playSfx: false);
                }
            }
            else
            {
                int slashSegmentIndex = 0;
                var attack = DamageCmd.Attack(rawDamage)
                    .FromCard(this, cardPlay)
                    .WithNoAttackerAnim()
                    .Targeting(target)
                    .WithHitCount(hits)
                    .OnlyPlayAnimOnce()
                    .BeforeDamage(() =>
                    {
                        int segment = slashSegmentIndex++;
                        PlayStormSlashes(target, segment, hasSlash1Frames, hasSlash2Frames);
                        return Task.CompletedTask;
                    });
                if (!hasCustomVfx)
                {
                    attack = attack.WithHitFx("vfx/vfx_attack_slash");
                }

                AttackCommand command = await attack.Execute(choiceContext);
                if (voltActive && base.Owner?.Creature != null)
                {
                    List<Creature> hitTargets = HornetVoltFilamentPower.CollectSurvivingEnemyTargets(command);
                    await HornetVoltFilamentPower.ApplyBonusDamageAsync(
                        choiceContext,
                        base.Owner.Creature,
                        hitTargets,
                        3,
                        playSfx: false);
                }
            }

            // 防止快速模式下多段伤害瞬间结算完毕导致大黄蜂提前飞回，让 16 帧发力与丝球完整呈现。
            if (CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding)
            {
                await Cmd.CustomScaledWait(0.32f, 0.40f);
            }
        }
        finally
        {
            // ===== 段 3：收招与必归位守卫 =====
            bool combatStillRunning = CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding;
            if (combatStillRunning)
            {
                HornetCreatureVisuals.TryPlayForCreature(
                    base.Owner.Creature,
                    EndAnimName,
                    vfxName: null,
                    fps: EndFps);

                if (visuals != null && GodotObject.IsInstanceValid(visuals))
                {
                    visuals.RestoreVisualPosition(EndVisualDuration);
                }

                await Cmd.CustomScaledWait(0.22f, 0.28f);
            }
            else if (visuals != null && GodotObject.IsInstanceValid(visuals))
            {
                visuals.ResetVisualPositionImmediate();
            }
        }
    }

    /// <summary>
    /// 在每段命中时对目标敌人中心播确定性 slash1 / slash2（25 fps，确定性角度、缩放与小偏移）。
    /// </summary>
    private static void PlayStormSlashes(
        Creature? target,
        int segmentIndex,
        bool hasSlash1Frames,
        bool hasSlash2Frames)
    {
        if (target == null || target.IsDead || (!hasSlash1Frames && !hasSlash2Frames))
        {
            return;
        }

        Vector2? center = HornetCombatVfx.GetCreatureCenter(target);
        if (!center.HasValue)
        {
            return;
        }

        int pattern = segmentIndex;
        bool useSlash1 = pattern % 2 == 0;
        if ((useSlash1 && !hasSlash1Frames) || (!useSlash1 && !hasSlash2Frames))
        {
            useSlash1 = !useSlash1;
        }

        if ((useSlash1 && !hasSlash1Frames) || (!useSlash1 && !hasSlash2Frames))
        {
            return;
        }

        float angleDegrees = SlashAnglesDegrees[pattern % SlashAnglesDegrees.Length];
        float slashScale = SlashScales[pattern % SlashScales.Length];
        Vector2 offset = SlashOffsets[pattern % SlashOffsets.Length];
        HornetCombatVfx.PlayAtPosition(
            center.Value + offset,
            useSlash1 ? Slash1Frame : Slash2Frame,
            fps: SlashFps,
            scale: slashScale,
            rotationRadians: Mathf.DegToRad(angleDegrees),
            loops: 1);
    }

    private static string FlashFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("thread_storm/flash", "flash", index);

    private static string SphereFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("thread_storm/sphere", "sphere", index);

    private static string ZapSphereFrame(int index) =>
        index < 9 ? SilksongAssetPaths.ZapVfxFrame("silk_storm_zap", index) : string.Empty;

    private static string Slash1Frame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("thread_storm/slash1", "slash1", index);

    private static string Slash2Frame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("thread_storm/slash2", "slash2", index);

    protected override void OnUpgrade()
    {
        // 基础/升级伤害由 ModeAwareSilkSkillDamageVar 按 IsUpgraded 动态推导。
    }
}
