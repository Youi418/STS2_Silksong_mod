using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 衍生形态牌「蓄力攻击」（由「蓄力」原地替换得到，共用 1 个【佩戴】逻辑槽位；
/// 令牌稀有度且不显示于卡牌库，不进入随机卡池/奖励池）：
/// 默认 1 费，【织针攻击】【滞空】【佩戴】，空中可打。
/// - 在手期间每打出一张不被禁用的牌（非自身），费用变为 0 且保持；
/// - 猎手纹章：造成 2 段伤害，每段为当前普通「攻击」牌伤害的 1.4 倍（按 STS2 原版取整口径向下截断），
///   每命中 1 段（含被完全格挡）回复 1 点灵丝；
/// - 打出后变回「蓄力」并解除蓄力状态与全部禁用；
/// - 若本回合未打出，敌方回合结束时未受到敌人伤害则保留至下回合（0 费保持、禁用延续），
///   受到敌人伤害则由 <see cref="Powers.ChargingPower"/> 打断变回「蓄力」并解除禁用。
/// 猎手纹章：2～5 号位可命中，1/6 号位空挥（0 伤、不回丝、不叠专注）；专注独立乘区由 Hook.ModifyDamage 统一应用。
/// TODO（后续阶段）：其他纹章的差异化效果；攻击牌伤害接入织针升级。
/// </summary>
public sealed class HornetChargeAttack : HornetInitialCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_charge_attack";

    public HornetChargeAttack()
        : base(1, CardType.Attack, CardRarity.Token, TargetType.AnyEnemy, false)
    {
    }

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
        SilkResource.CreateHoverTip()
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(
            decimal.Truncate(HornetAttack.BaseDamage * HornetRules.HunterChargeMultiplier),
            ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");

        bool hunterCrest = HornetRules.IsHunterCrestActive(base.Owner);
        int hits = hunterCrest ? HornetRules.HunterChargeHits : 1;
        decimal multiplier = hunterCrest ? HornetRules.HunterChargeMultiplier : 1m;

        // 按 STS2 原版伤害结算口径：小数部分直接截断（如 6 × 1.4 = 8.4 → 8）。
        decimal perHitDamage = Math.Max(0m, decimal.Truncate(HornetRules.GetCurrentAttackDamage(base.Owner) * multiplier));
        await HornetRules.ExecuteNeedleAttackAsync(
            choiceContext,
            base.Owner,
            this,
            cardPlay,
            cardPlay.Target,
            perHitDamage,
            hits);

        // 打出后解除蓄力状态并变回「蓄力」（由 OnPlayWrapper 在结算后执行 Transform 并强制回手）。
        await HornetChargeRules.EndChargeAsync(base.Owner);
        base.TransformIntoAfterPlay = base.CombatState?.CreateCard<HornetCharge>(base.Owner);
    }
}
