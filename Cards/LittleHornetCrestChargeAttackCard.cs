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
/// 纹章专属蓄力攻击牌抽象基类（由通用「蓄力」原地替换为当前激活纹章的蓄力攻击）：
/// - Token 稀有度且不进随机池，不显示于卡牌图鉴，与「蓄力」共用【佩戴】逻辑槽位；
/// - 默认 1 费，【织针攻击】【滞空】【佩戴】，空中可打；
/// - 统一按当前普通攻击牌伤害 × <see cref="DamageMultiplier"/> 向下截断计算每段伤害并调用
///   <see cref="LittleHornetRules.ExecuteNeedleAttackAsync"/> 结算 <see cref="HitCount"/> 段；
/// - 打出后统一变回通用「蓄力」并解除蓄力状态（具体纹章通过覆写倍率/段数/扩展点实现差异）。
/// </summary>
public abstract class LittleHornetCrestChargeAttackCard : LittleHornetInitialCardTemplate
{
    protected LittleHornetCrestChargeAttackCard()
        : base(1, CardType.Attack, CardRarity.Token, TargetType.AnyEnemy, false)
    {
    }

    protected abstract string AssetEntry { get; }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override bool CanBeGeneratedInCombat => false;

    public override bool CanBeGeneratedByModifiers => false;

    protected override IEnumerable<CardKeyword> InitialKeywords =>
    [
        SilkKeywords.NeedleAttackKeyword,
        SilkKeywords.StayAirborneKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    /// <summary>每段伤害相对当前普通攻击牌伤害的倍率（默认 1.0）。</summary>
    protected virtual decimal DamageMultiplier => 1m;

    /// <summary>伤害段数（默认 1 段）。</summary>
    protected virtual int HitCount => 1;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(
            decimal.Truncate(LittleHornetCrestAttackCard.DefaultBaseDamage * DamageMultiplier),
            ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");

        // 按 STS2 原版伤害结算口径：小数部分直接截断（如 6 × 1.4 = 8.4 → 8）。
        decimal perHitDamage = Math.Max(
            0m,
            decimal.Truncate(LittleHornetRules.GetCurrentAttackDamage(base.Owner) * DamageMultiplier));
        await LittleHornetRules.ExecuteNeedleAttackAsync(
            choiceContext,
            base.Owner,
            this,
            cardPlay,
            cardPlay.Target,
            perHitDamage,
            HitCount);

        // 打出后解除蓄力状态并变回通用「蓄力」（由 OnPlayWrapper 在结算后执行 Transform 并强制回手）。
        await LittleHornetChargeRules.EndChargeAsync(base.Owner);
        base.TransformIntoAfterPlay = base.CombatState?.CreateCard<LittleHornetCharge>(base.Owner);
    }
}
