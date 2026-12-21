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
/// 初始牌「下劈」：
/// 1 费（递增），【织针攻击】【滞空】【限空】【佩戴】；仅能在空中状态打出（由 HornetInitialCardTemplate 的【限空】检查统一拦截），
/// 蓄力期间禁用。造成 6 点伤害（实际命中结算 1 段含被格挡时回复 1 点灵丝，上限 9）。
/// 每次打出后本牌能量费用 +1（写入本牌基础费用），落地时由 AirbornePower.AfterRemoved 重置回 1 费。
/// TODO（后续阶段 · 六身位/猎手纹章）：
/// - 结算顺序：先造成伤害、再身位变化 1；在 2～5 号位击中怪物一次（含被格挡）后后续下劈不再触发身位变化，
///   1/6 号位空挥正常身位变化 1 且不锁定；落地重置位移锁定；空中跨越 3↔4 免碰撞伤害并正常绕背；
/// - 命中时 3% 概率触发拼刀。
/// </summary>
public sealed class HornetDive : HornetInitialCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_dive";

    public HornetDive()
        : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<CardKeyword> InitialKeywords =>
    [
        SilkKeywords.NeedleAttackKeyword,
        SilkKeywords.StayAirborneKeyword,
        SilkKeywords.AirborneOnlyKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip()
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(6m, ValueProp.Move)
    ];

    /// <summary>蓄力期间禁用「下劈」；是否处于空中由基类的【限空】检查统一处理。</summary>
    protected override bool IsPlayableInCurrentState()
    {
        return base.Owner == null || !HornetRules.IsCharging(base.Owner);
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");
        await HornetRules.ExecuteNeedleAttackAsync(
            choiceContext,
            base.Owner,
            this,
            cardPlay,
            cardPlay.Target,
            base.DynamicVars.Damage.BaseValue);

        // 空中每打出一次「下劈」费用 +1（落地时由 AirbornePower.AfterRemoved → HornetRules.ResetDiveCosts 重置回 1 费）。
        int nextBaseCost = base.EnergyCost.GetWithModifiers(CostModifiers.None) + 1;
        base.EnergyCost.SetCustomBaseCost(nextBaseCost);
    }
}
