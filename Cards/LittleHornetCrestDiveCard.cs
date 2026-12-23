using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 纹章专属下劈牌抽象基类：
/// - 统一 1 费（递增）、【织针攻击】【滞空】【限空】【佩戴】、空中限打、蓄力禁用与基础伤害 6；
/// - 统一结算骨架：先造成伤害（含回丝 / 专注 / 射程空挥）→ 纹章命中扩展点 → 身位变化 1
///   → 纹章位移后扩展点 → 费用 +1；
/// - 落地时由 <see cref="LittleHornetRules.ResetDiveCosts"/> 统一将全部 <see cref="LittleHornetCrestDiveCard"/> 重置回 1 费。
/// </summary>
public abstract class LittleHornetCrestDiveCard : LittleHornetInitialCardTemplate
{
    protected LittleHornetCrestDiveCard()
        : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy, true)
    {
    }

    protected abstract string AssetEntry { get; }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<CardKeyword> InitialKeywords =>
    [
        SilkKeywords.NeedleAttackKeyword,
        SilkKeywords.StayAirborneKeyword,
        SilkKeywords.AirborneOnlyKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected virtual decimal BaseDamage => LittleHornetCrestAttackCard.DefaultBaseDamage;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move)
    ];

    /// <summary>蓄力期间禁用下劈；是否处于空中由基类的【限空】检查统一处理。</summary>
    protected override bool IsPlayableInCurrentState()
    {
        return base.Owner == null || !LittleHornetRules.IsCharging(base.Owner);
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");

        // 1) 先造成伤害（含回丝 / 专注 / 射程空挥）。
        int landedHits = await LittleHornetRules.ExecuteNeedleAttackAsync(
            choiceContext,
            base.Owner,
            this,
            cardPlay,
            cardPlay.Target,
            base.DynamicVars.Damage.BaseValue);

        await OnCrestDiveHitResolvedAsync(choiceContext, cardPlay, landedHits);

        // 2) 再执行身位变化 1（具体纹章可通过 ShouldChangePositionAfterDive 跳过或锁定）。
        if (base.Owner?.Creature != null && !base.Owner.Creature.IsDead)
        {
            if (ShouldChangePositionAfterDive(landedHits))
            {
                await LittleHornetSpatialRules.MoveLittleHornetStepsAsync(base.Owner, 1);
            }

            await OnCrestDivePositionResolvedAsync(choiceContext, cardPlay, landedHits);
        }

        // 3) 每次打出费用 +1（落地时由 AirbornePower.AfterRemoved → LittleHornetRules.ResetDiveCosts 重置回 1 费）。
        int nextBaseCost = base.EnergyCost.GetWithModifiers(CostModifiers.None) + 1;
        base.EnergyCost.SetCustomBaseCost(nextBaseCost);
    }

    /// <summary>伤害结算后的纹章专属扩展点（如拼刀）。</summary>
    protected virtual Task OnCrestDiveHitResolvedAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        int landedHits)
    {
        return Task.CompletedTask;
    }

    /// <summary>本次下劈是否触发身位变化 1（默认触发；具体纹章可覆写锁定）。</summary>
    protected virtual bool ShouldChangePositionAfterDive(int landedHits)
    {
        return true;
    }

    /// <summary>身位变化结算后的纹章专属扩展点（无论是否实际位移都会调用）。</summary>
    protected virtual Task OnCrestDivePositionResolvedAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        int landedHits)
    {
        return Task.CompletedTask;
    }
}
