using System;
using System.Collections.Generic;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂（Hornet）白卡池「灵丝技能」统一抽象基类：
/// - 实现 <see cref="IHornetSlotCard"/> 且 <see cref="SlotColor"/> 固定为白色，天然可织入白槽；
///   织入白槽后由本基类自身钩子直接生效（不依赖 <see cref="Relics.WeaverSpindle"/> 是否被禁用）：
///   灵丝消耗 4→3、能量消耗 -1（最低 0）；
/// - 统一挂载灵丝副资源费用（RitsuLib SecondaryCosts，接入卡面角标 / 可打出判定 / 实际扣丝；
///   默认 4 点，丝之矛为 3 点，白槽织入后各 -1 最低 1）；
/// - 默认附加【灵丝】副资源悬停提示；
/// - <see cref="HornetCrestRules.IsSilkSkillCard"/> 为后续萨满 +40%、伏特丝、蚤母卵、符文之怒引爆提供统一判定入口。
/// </summary>
public abstract class HornetSilkSkillCard : ModCardTemplate, IHornetSlotCard, ISecondaryResourceHookListener
{
    /// <summary>多数灵丝技能的基础灵丝消耗（白槽织入后 -1；丝之矛单独为 3）。</summary>
    public const int BaseSilkCost = 4;

    private readonly string _assetEntry;

    protected HornetSilkSkillCard(
        int cost,
        CardType type,
        CardRarity rarity,
        TargetType target,
        string assetEntry,
        int silkCost = BaseSilkCost)
        : base(cost, type, rarity, target, true)
    {
        _assetEntry = assetEntry;
        // 附加卡牌第二费用（灵丝）：由 RitsuLib 统一接入 CanPlay / SpendResources / 卡面角标 / 联机历史
        this.SecondaryCosts().Set(SilkResource.Id, silkCost);
    }

    /// <summary>白卡池灵丝技能固定属于白槽（后续可由 WeaverSpindle 按白槽【织入】减费）。</summary>
    public HornetSlotColor SlotColor => HornetSlotColor.White;

    /// <summary>为 true 时该白卡的【强制真实伤害】关键词随 HighCeilingMode 动态启停（标准普通伤害无关键词，高上限强制真伤）。</summary>
    protected virtual bool ModeDependentForcedTrueDamageKeyword => false;

    public override bool TryModifyKeywordsInCombat(CardModel card, ISet<CardKeyword> keywords)
    {
        if (!ReferenceEquals(card, this) || !ModeDependentForcedTrueDamageKeyword)
        {
            return false;
        }

        if (SilksongModSettings.HighCeilingMode)
        {
            return keywords.Add(SilkKeywords.ForcedTrueDamageKeyword);
        }

        return keywords.Remove(SilkKeywords.ForcedTrueDamageKeyword);
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(_assetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    /// <summary>
    /// 白槽【织入】能量消耗 -1（最低 0）：
    /// 卡牌自身进入战斗监听器列表后直接参与费用计算，不依赖织者纺锤遗物是否被禁用。
    /// </summary>
    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (!base.IsMutable
            || base.Owner == null
            || originalCost <= 0m
            || !ReferenceEquals(card, this)
            || card.Owner != base.Owner
            || !HornetCrestRules.IsCardWovenInColor(base.Owner, this, HornetSlotColor.White))
        {
            return false;
        }

        decimal reduced = Math.Max(0m, originalCost - 1m);
        if (reduced == originalCost)
        {
            return false;
        }

        modifiedCost = reduced;
        return true;
    }

    /// <summary>
    /// 白槽【织入】灵丝消耗 -1（最低 1）：
    /// 通过 RitsuLib <see cref="ISecondaryResourceHookListener.ModifySecondaryResourceCost"/> 接入费用计算，
    /// 卡面角标、可打出判定与实际扣丝三者一致，且不依赖织者纺锤遗物是否被禁用。
    /// </summary>
    public decimal ModifySecondaryResourceCost(SecondaryResourceCostContext context, decimal cost)
    {
        if (!base.IsMutable
            || base.Owner == null
            || context.Card == null
            || !ReferenceEquals(context.Card, this)
            || context.Player != base.Owner
            || context.Definition == null
            || !string.Equals(context.Definition.Id, SilkResource.Id, StringComparison.Ordinal)
            || cost <= 1m
            || !HornetCrestRules.IsCardWovenInColor(base.Owner, this, HornetSlotColor.White))
        {
            return cost;
        }

        return Math.Max(1m, cost - 1m);
    }
}

/// <summary>
/// 白卡【强制真实伤害】统一动态伤害变量：
/// 卡面预览按「基础值 × 当前灵丝技能增伤（萨满法术共鸣与伏特丝加法合并）」四舍五入，
/// 再乘入收割者【灵魂挥霍】独立乘区并四舍五入，与实际强制真实伤害结算完全一致。
/// </summary>
internal sealed class SilkSkillTrueDamageVar : DamageVar
{
    public SilkSkillTrueDamageVar(decimal damage)
        : base(damage, HornetTrueDamageRules.ForcedTrueDamageProps)
    {
    }

    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
    {
        Player? owner = card.IsMutable ? card.Owner : null;
        decimal boosted = Math.Round(
            BaseValue * HornetVoltFilamentPower.GetSilkSkillDamageMultiplier(owner),
            MidpointRounding.AwayFromZero);
        PreviewValue = Math.Round(
            boosted * HornetSoulSpendPower.GetDamageMultiplier(owner),
            MidpointRounding.AwayFromZero);
    }
}

/// <summary>
/// 双模式攻击白卡伤害变量：
/// - 高上限模式：按强制真实伤害结算，预览乘入灵丝技能增伤与灵魂挥霍；
/// - 标准模式：普通伤害，预览仅乘入灵丝技能增伤（不乘灵魂挥霍）。
/// 数值直接从当前模式与卡牌升级状态推导，支持中途切换设置。
/// </summary>
internal sealed class ModeAwareSilkSkillDamageVar : DamageVar
{
    private readonly decimal _baseDamage;
    private readonly decimal _upgradedDamage;

    public ModeAwareSilkSkillDamageVar(decimal baseDamage, decimal upgradedDamage)
        : base(baseDamage, ValueProp.Move)
    {
        _baseDamage = baseDamage;
        _upgradedDamage = upgradedDamage;
    }

    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
    {
        bool high = SilksongModSettings.HighCeilingMode;
        bool actualUp = card.IsUpgraded;
        bool previewUp = previewMode == CardPreviewMode.Upgrade;
        decimal actual = actualUp ? _upgradedDamage : _baseDamage;
        decimal shown = previewUp ? _upgradedDamage : actual;
        BaseValue = actual;
        EnchantedValue = actual;
        Player? owner = card.IsMutable ? card.Owner : null;
        decimal boosted = Math.Round(
            shown * HornetVoltFilamentPower.GetSilkSkillDamageMultiplier(owner),
            MidpointRounding.AwayFromZero);
        PreviewValue = high
            ? Math.Round(boosted * HornetSoulSpendPower.GetDamageMultiplier(owner), MidpointRounding.AwayFromZero)
            : boosted;
    }
}
