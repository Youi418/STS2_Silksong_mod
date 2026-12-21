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
/// 蓄力期间禁用。造成 6 点伤害（实际命中结算 1 段含被格挡时回复 1 点灵丝并 +1 专注）。
/// 结算顺序严格为：先造成伤害（含回丝/专注/拼刀）→ 再执行身位变化 1。
/// 猎手纹章：仅 2～5 号位可命中（1/6 空挥 0 伤、不回丝、不叠专注/拼刀，但正常身位变化 1 且不锁定）；
/// 在 2～5 号位实际命中敌人一次（含被格挡）后，本次滞空期间锁定后续下劈位移；落地时重置 1 费与位移锁定。
/// 空中下劈跨越 3↔4 免 10 点碰撞伤害并正常触发绕背 +2 费。
/// 命中时（不区分敌人正反面、含被格挡）3% 概率触发拼刀（本回合降低该敌人 1 点临时力量，可叠加）。
/// 每次打出后本牌能量费用 +1，落地时由 AirbornePower.AfterRemoved 重置回 1 费。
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
        bool hunterActive = HornetRules.IsHunterCrestActive(base.Owner);

        // 1) 先造成伤害（含回丝 / 专注 / 拼刀）。
        int landedHits = await HornetRules.ExecuteNeedleAttackAsync(
            choiceContext,
            base.Owner,
            this,
            cardPlay,
            cardPlay.Target,
            base.DynamicVars.Damage.BaseValue);

        // 下劈不区分敌人正反面，实际命中（含被格挡；1/6 空挥 landedHits=0）即可 3% 拼刀。
        await HunterFocusRules.TryTriggerParryAsync(
            choiceContext,
            base.Owner,
            cardPlay.Target,
            this,
            requireEnemyFront: false,
            landedHits);

        // 2) 再执行身位变化 1（若本次滞空已被先前下劈命中锁定则不位移）。
        if (base.Owner?.Creature != null && !base.Owner.Creature.IsDead)
        {
            if (!HornetRules.IsDiveMovementLocked(base.Owner))
            {
                await HornetSpatialRules.MoveHornetStepsAsync(base.Owner, 1);
            }

            // 3) 2～5 号位实际命中敌人（含被格挡）后，本次滞空期间锁定后续下劈位移；1/6 空挥不会进入此处。
            if (hunterActive && landedHits > 0)
            {
                HornetRules.LockDiveMovement(base.Owner);
            }
        }

        // 空中每打出一次「下劈」费用 +1（落地时由 AirbornePower.AfterRemoved → HornetRules.ResetDiveCosts 重置回 1 费）。
        int nextBaseCost = base.EnergyCost.GetWithModifiers(CostModifiers.None) + 1;
        base.EnergyCost.SetCustomBaseCost(nextBaseCost);
    }
}
