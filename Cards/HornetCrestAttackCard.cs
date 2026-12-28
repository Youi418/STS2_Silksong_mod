using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂（Hornet）纹章专属 `[纹章]攻击` 抽象基类：
/// - 1 费、攻击、基础稀有度、带【织针】关键词（每打出 1 张获得 1 点灵丝，由织者纺锤统一结算）；
/// - 基础伤害 6(9)（标准可升级）；
/// - 按当前纹章覆写 <see cref="SlashAnimName"/> / <see cref="SlashVfxName"/> / <see cref="SlashBodyFps"/> /
///   <see cref="SlashVfxScale"/> / <see cref="SlashSfxPath"/>：
///   先 0.08s 极快前冲到目标面前 → 到位瞬间本体挥砍 + 敌人身上 <see cref="HornetCombatVfx.PlayCrestSlashOnTarget"/>
///   高清刀光 + 专属音效 → 结算伤害（保持 <c>.WithNoAttackerAnim()</c>）→ 等待刀光完整展示后归位；
/// - 前冲位移在 try...finally 中必归位；自定义刀光序列帧缺失时自动回退原版 vfx/vfx_attack_slash。
/// </summary>
public abstract class HornetCrestAttackCard : ModCardTemplate
{
    /// <summary>旧版兼容动作名（蓄力斩 / 飞针冲刺等仍复用该动作）。</summary>
    public const string AttackAnimName = "hunter_attack";

    /// <summary>旧版兼容刀光名（蓄力斩 / 飞针冲刺等仍复用该刀光）。</summary>
    public const string AttackVfxName = "hunter_attack_vfx";

    private const float LegacyAttackFps = 24f;
    internal const float LungeDuration = 0.11f;
    internal const float LungeOffsetFromTargetX = 150f;
    internal const float MinLungeAdvance = 80f;
    internal const float MaxLungeAdvance = 260f;
    internal const float RestoreDuration = 0.14f;

    private readonly string _assetEntry;

    protected HornetCrestAttackCard(string assetEntry, TargetType targetType = TargetType.AnyEnemy)
        : base(1, CardType.Attack, CardRarity.Basic, targetType, true)
    {
        _assetEntry = assetEntry;
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(_assetEntry);

    protected override HashSet<CardTag> CanonicalTags => [CardTag.Strike];

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        SilkKeywords.NeedleKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    // ===== 纹章专属挥砍演出参数（子类按各自原版《丝之歌》真值覆写；默认指向猎手纹章）=====

    protected virtual string SlashAnimName => "crest_hunter_slash";

    protected virtual string? SlashVfxName => "crest_hunter_slash_vfx";

    protected virtual float SlashBodyFps => 20f;

    /// <summary>兼容保留的刀光帧率参数；新版刀光由 <see cref="SlashVfxFrameDuration"/> 控制每帧清晰停留时长。</summary>
    protected virtual float SlashVfxFps => 20f;

    protected virtual float SlashVfxScale => 1.25f;

    protected virtual float SlashVfxFrameDuration => 0.075f;

    protected virtual float SlashVfxFadeOutDuration => 0.08f;

    protected virtual float SlashVfxRotationDeg => 0f;

    protected virtual Color? SlashVfxTint => null;

    protected virtual string SlashSfxPath => SilksongAssetPaths.CrestHunterSlashSfx;

    protected virtual bool ShouldLungeToTarget => true;

    protected virtual float HitImpactDelayFast => 0.06f;

    protected virtual float HitImpactDelayNormal => 0.09f;

    /// <summary>基础单段伤害（各纹章可重写，默认 6）。</summary>
    protected virtual decimal BaseDamage => 6m;

    /// <summary>升级增加的伤害（默认 +3）。</summary>
    protected virtual decimal UpgradeDamage => 3m;

    /// <summary>攻击段数（默认 1；漫游者为 2，建筑师为 3）。</summary>
    protected virtual int HitCount => 1;

    protected override IEnumerable<DynamicVar> CanonicalVars
    {
        get
        {
            yield return new DamageVar(BaseDamage, ValueProp.Move);
            if (HitCount > 1)
            {
                yield return new WandererBonusHitVar(HitCount);
            }
        }
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        int effectiveHitCount = Math.Max(1, HitCount + HornetWandererCrest.GetBonusHitCount(base.Owner));
        await PerformCrestAttackAsync(choiceContext, cardPlay, base.DynamicVars.Damage.BaseValue, effectiveHitCount);
    }

    /// <summary>执行当前纹章的攻击演出与伤害结算（默认走基类前冲到位后挥砍流程；特色纹章可覆写）。</summary>
    protected virtual Task PerformCrestAttackAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        decimal damage,
        int hitCount)
    {
        return ExecuteCrestSlashAsync(this, choiceContext, cardPlay, damage, hitCount);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(UpgradeDamage);
    }

    // ===== 纹章通用挥砍执行 =====

    /// <summary>
    /// 纹章攻击通用挥砍演出与结算：
    /// 0.08s 前冲到位 → 到位瞬间本体挥砍 + 敌人身上专属高清刀光 + 音效 → 0.06~0.09s 命中结算 →
    /// 等待 0.12~0.18s 完整展示刀光 → 平滑归位。
    /// 可选参数供子类覆写单次演出的动作/刀光/缩放/提亮（如远航者偶数次破甲撕裂波）。
    /// </summary>
    internal static Task ExecuteCrestSlashAsync(
        HornetCrestAttackCard card,
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        decimal damage,
        int hitCount = 1,
        decimal extraBonusDamage = 0m,
        bool unblockable = false,
        bool forcedTrueDamage = false,
        string? slashAnimOverride = null,
        string? slashVfxOverride = null,
        float? bodyFpsOverride = null,
        float? vfxFpsOverride = null,
        string? sfxPathOverride = null,
        bool? shouldLungeOverride = null,
        float? impactDelayFastOverride = null,
        float? impactDelayNormalOverride = null,
        float? slashVfxScaleOverride = null,
        Color? slashVfxTintOverride = null,
        float? slashVfxFrameDurationOverride = null,
        float? slashVfxFadeOutDurationOverride = null,
        float? slashVfxRotationDegOverride = null)
    {
        _ = vfxFpsOverride;
        return ExecuteSlashPerformanceAsync(
            card,
            choiceContext,
            cardPlay,
            damage,
            hitCount,
            extraBonusDamage,
            unblockable,
            forcedTrueDamage,
            slashAnimOverride ?? card.SlashAnimName,
            slashVfxOverride ?? card.SlashVfxName,
            bodyFpsOverride ?? card.SlashBodyFps,
            sfxPathOverride ?? card.SlashSfxPath,
            shouldLungeOverride ?? card.ShouldLungeToTarget,
            impactDelayFastOverride ?? card.HitImpactDelayFast,
            impactDelayNormalOverride ?? card.HitImpactDelayNormal,
            slashVfxScaleOverride ?? card.SlashVfxScale,
            slashVfxTintOverride ?? card.SlashVfxTint,
            slashVfxFrameDurationOverride ?? card.SlashVfxFrameDuration,
            slashVfxFadeOutDurationOverride ?? card.SlashVfxFadeOutDuration,
            slashVfxRotationDegOverride ?? card.SlashVfxRotationDeg);
    }

    /// <summary>
    /// 旧版共用攻击入口（蓄力斩 / 飞针冲刺等非纹章攻击牌沿用 hunter_attack 9 帧动作）；
    /// 若传入的是 <see cref="HornetCrestAttackCard"/>，会自动路由到其纹章专属挥砍演出。
    /// </summary>
    internal static async Task ExecuteHunterAttackAsync(
        CardModel card,
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        decimal damage,
        int hitCount = 1,
        decimal extraBonusDamage = 0m,
        bool unblockable = false,
        bool forcedTrueDamage = false)
    {
        if (card is HornetCrestAttackCard crestAttack)
        {
            await ExecuteCrestSlashAsync(
                crestAttack,
                choiceContext,
                cardPlay,
                damage,
                hitCount,
                extraBonusDamage,
                unblockable,
                forcedTrueDamage);
            return;
        }

        await ExecuteSlashPerformanceAsync(
            card,
            choiceContext,
            cardPlay,
            damage,
            hitCount,
            extraBonusDamage,
            unblockable,
            forcedTrueDamage,
            AttackAnimName,
            AttackVfxName,
            LegacyAttackFps,
            SilksongAssetPaths.HunterAttackSfx,
            shouldLunge: true,
            hitDelayFast: 0.06f,
            hitDelayNormal: 0.09f,
            slashVfxScale: 1.25f,
            slashVfxTint: null,
            slashVfxFrameDuration: 0.075f,
            slashVfxFadeOutDuration: 0.08f,
            slashVfxRotationDeg: 0f);
    }

    private static async Task ExecuteSlashPerformanceAsync(
        CardModel card,
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        decimal damage,
        int hitCount,
        decimal extraBonusDamage,
        bool unblockable,
        bool forcedTrueDamage,
        string slashAnimName,
        string? slashVfxName,
        float bodyFps,
        string sfxPath,
        bool shouldLunge,
        float hitDelayFast,
        float hitDelayNormal,
        float slashVfxScale,
        Color? slashVfxTint,
        float slashVfxFrameDuration,
        float slashVfxFadeOutDuration,
        float slashVfxRotationDeg)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");

        Creature? ownerCreature = card.Owner?.Creature;
        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(ownerCreature);
        Vector2? playerCenter = HornetCombatVfx.GetCreatureCenter(ownerCreature);
        Vector2? targetCenter = HornetCombatVfx.GetCreatureCenter(cardPlay.Target);

        try
        {
            // 阶段 1：0.08s 极快前冲到目标面前。
            if (shouldLunge)
            {
                TryLungeToTarget(visuals, playerCenter, targetCenter, duration: 0.08f);
                await Cmd.CustomScaledWait(0.06f, 0.08f);
            }

            // 阶段 2：到位瞬间播放本体挥砍 + 敌人身上高清刀光 + 专属音效。
            HornetCreatureVisuals.TryPlayForCreature(
                ownerCreature,
                slashAnimName,
                vfxName: null,
                sfxPath: sfxPath,
                fps: bodyFps);

            if (targetCenter.HasValue && !string.IsNullOrEmpty(slashVfxName))
            {
                HornetCombatVfx.PlayCrestSlashOnTarget(
                    targetCenter.Value,
                    slashVfxName!,
                    scale: slashVfxScale,
                    frameDuration: slashVfxFrameDuration,
                    fadeOutDuration: slashVfxFadeOutDuration,
                    rotationDeg: slashVfxRotationDeg,
                    tint: slashVfxTint);
            }

            // 刀光命中峰值瞬间立即结算伤害（0.06~0.09s）。
            await Cmd.CustomScaledWait(hitDelayFast, hitDelayNormal);
            await DealCrestAttackDamageAsync(
                card,
                choiceContext,
                cardPlay,
                damage,
                hitCount,
                extraBonusDamage,
                unblockable,
                forcedTrueDamage,
                slashVfxName);

            // 阶段 3：伤害结算后等待刀光完整展示与消散，再平滑归位。
            await Cmd.CustomScaledWait(0.12f, 0.18f);
        }
        finally
        {
            await RestoreVisualsAfterAttackAsync(visuals);
        }
    }

    // ===== 供特色纹章复用的演出/结算辅助 =====

    /// <summary>仅播放纹章本体挥砍动作与专属音效（不再操作 %WeaponVfx；刀光统一走 PlayCrestSlashOnTarget）。</summary>
    internal static void TryPlayCrestBody(
        HornetCrestAttackCard card,
        Creature? ownerCreature,
        string? sfxOverride = null,
        string? animOverride = null,
        float? fpsOverride = null)
    {
        HornetCreatureVisuals.TryPlayForCreature(
            ownerCreature,
            animOverride ?? card.SlashAnimName,
            vfxName: null,
            sfxPath: sfxOverride ?? card.SlashSfxPath,
            fps: fpsOverride ?? card.SlashBodyFps);
    }

    /// <summary>计算前冲目标点（纯数学，不改动任何节点；供蓄力斩计算角色身前特效位置复用）。</summary>
    internal static Vector2? ComputeLungePosition(Vector2? playerCenter, Vector2? targetCenter)
    {
        if (!playerCenter.HasValue || !targetCenter.HasValue)
        {
            return null;
        }

        Vector2 playerPos = playerCenter.Value;
        Vector2 targetPos = targetCenter.Value;
        float lungeX = Mathf.Clamp(
            targetPos.X - LungeOffsetFromTargetX,
            playerPos.X + MinLungeAdvance,
            playerPos.X + MaxLungeAdvance);
        return new Vector2(lungeX, playerPos.Y);
    }

    /// <summary>前冲到目标前方固定偏移位置（纯表现层，失败安全跳过）。</summary>
    internal static void TryLungeToTarget(
        HornetCreatureVisuals? visuals,
        Vector2? playerCenter,
        Vector2? targetCenter,
        float duration = LungeDuration)
    {
        if (visuals == null
            || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        Vector2? lungePos = ComputeLungePosition(playerCenter, targetCenter);
        if (!lungePos.HasValue)
        {
            return;
        }

        visuals.TweenVisualToGlobalPosition(lungePos.Value, duration);
    }

    /// <summary>攻击结束后的平滑归位 / 战斗结束立即归位（try...finally 必调）。</summary>
    internal static async Task RestoreVisualsAfterAttackAsync(HornetCreatureVisuals? visuals)
    {
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        bool combatStillRunning = CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding;
        if (combatStillRunning)
        {
            visuals.RestoreVisualPosition(RestoreDuration);
            await Cmd.CustomScaledWait(0.05f, 0.08f);
        }
        else
        {
            visuals.ResetVisualPositionImmediate();
        }
    }

    /// <summary>
    /// 纹章攻击统一伤害结算（所有分支均保持 <c>.WithNoAttackerAnim()</c>）：
    /// 强制真实伤害走 <see cref="HornetTrueDamageRules"/>；无视格挡走 <c>ValueProp.Unblockable</c>；
    /// 常规伤害走 <see cref="DamageCmd.Attack"/> 多段并禁用引擎默认攻击动画。
    /// </summary>
    internal static async Task DealCrestAttackDamageAsync(
        CardModel card,
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        decimal damage,
        int hitCount = 1,
        decimal extraBonusDamage = 0m,
        bool unblockable = false,
        bool forcedTrueDamage = false,
        string? slashVfxName = null,
        bool allEnemies = false)
    {
        if (allEnemies)
        {
            ICombatState? combatState = card.CombatState;
            if (combatState == null)
            {
                return;
            }

            var aoeAttack = DamageCmd.Attack(damage + extraBonusDamage)
                .FromCard(card, cardPlay)
                .WithHitCount(Math.Max(1, hitCount))
                .WithNoAttackerAnim()
                .TargetingAllOpponents(combatState);
            if (string.IsNullOrEmpty(slashVfxName) || !HornetCreatureVisuals.HasVfxFrames(slashVfxName))
            {
                aoeAttack = aoeAttack.WithHitFx("vfx/vfx_attack_slash");
            }

            await aoeAttack.Execute(choiceContext);
            return;
        }

        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");

        decimal totalDamage = damage + extraBonusDamage;
        if (forcedTrueDamage)
        {
            await HornetTrueDamageRules.DealForcedTrueDamageAsync(
                choiceContext,
                cardPlay.Target,
                totalDamage,
                card.Owner?.Creature,
                card);
            return;
        }

        if (unblockable)
        {
            await CreatureCmd.Damage(
                choiceContext,
                cardPlay.Target,
                totalDamage,
                ValueProp.Move | ValueProp.Unblockable,
                card,
                cardPlay);
            return;
        }

        var attack = DamageCmd.Attack(damage)
            .FromCard(card, cardPlay)
            .WithHitCount(Math.Max(1, hitCount))
            .WithNoAttackerAnim()
            .Targeting(cardPlay.Target);

        if (string.IsNullOrEmpty(slashVfxName) || !HornetCreatureVisuals.HasVfxFrames(slashVfxName))
        {
            // 自定义刀光特效缺失时回退原版斩击命中特效。
            attack = attack.WithHitFx("vfx/vfx_attack_slash");
        }

        await attack.Execute(choiceContext);
    }
}

/// <summary>
/// 卡面动态段数变量：基础段数 + 当前激活漫游者纹章【疾风连斩】提供的额外段数；
/// 仅用于卡面预览，实际结算在出牌时重新读取同一静态入口。
/// </summary>
internal sealed class WandererBonusHitVar : RepeatVar
{
    public WandererBonusHitVar(int baseHits)
        : base(baseHits)
    {
    }

    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
    {
        PreviewValue = BaseValue + HornetWandererCrest.GetBonusHitCount(card.IsMutable ? card.Owner : null);
    }
}
