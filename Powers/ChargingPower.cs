using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 蓄力状态（专属状态 Power，非叠层：<see cref="PowerStackType.Single"/>）：
/// - 由「蓄力」打出时施加，将「蓄力」替换为「蓄力攻击」；
/// - 蓄力期间禁用「攻击」「下劈」与「冲刺攻击」（各卡 IsPlayableInCurrentState 读取）；
/// - 「蓄力攻击」在手期间，大黄蜂每打出一张可打出的牌（非「蓄力」/「蓄力攻击」本身）后，其费用变为 0；
/// - 敌方回合结束时：若期间未受到敌人伤害，蓄力状态与「蓄力攻击」保留至下回合（0 费保持、禁用延续）；
///   若受到敌人伤害，则「蓄力攻击」变回「蓄力」并解除全部禁用；
/// - 被移除时兜底修复：若不在战斗结束阶段且手牌仍残留「蓄力攻击」，则变回「蓄力」。
/// 图标：优先模组 ui/combat/powers/charging_power.png，缺失时回退原版 burst_power.png 占位。
/// </summary>
public sealed class ChargingPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>敌方回合期间大黄蜂是否受到敌人伤害（用于结束敌方回合时判断保留或打断）。</summary>
        public bool TookEnemyDamageThisEnemyTurn;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.ChargingPowerIcon(),
            SilksongAssetPaths.VanillaChargingPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.ChargingPowerIcon(),
            SilksongAssetPaths.VanillaChargingPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>敌方回合开始时清空受伤记录。</summary>
    public override Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Enemy)
        {
            GetInternalData<Data>().TookEnemyDamageThisEnemyTurn = false;
        }

        return Task.CompletedTask;
    }

    /// <summary>记录敌方回合期间大黄蜂受到的实际生命伤害（承担伤害来源为敌方生物）。</summary>
    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != base.Owner
            || result == null
            || result.UnblockedDamage <= 0
            || dealer == null
            || dealer.Side != CombatSide.Enemy)
        {
            return Task.CompletedTask;
        }

        if (base.Owner.CombatState?.CurrentSide == CombatSide.Enemy)
        {
            GetInternalData<Data>().TookEnemyDamageThisEnemyTurn = true;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 敌方回合结束：若期间受到过敌人伤害则打断蓄力（变回「蓄力」并解除禁用）；
    /// 未受伤则保留「蓄力攻击」、当前费用（含 0 费）与禁用状态进入下回合。
    /// </summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Enemy)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        bool tookDamage = data.TookEnemyDamageThisEnemyTurn;
        data.TookEnemyDamageThisEnemyTurn = false;
        if (!tookDamage)
        {
            return;
        }

        Player? player = base.Owner.Player;
        if (player == null)
        {
            return;
        }

        Flash();
        await LittleHornetChargeRules.BreakChargeAsync(player);
    }

    /// <summary>
    /// 蓄力攻击在手期间：大黄蜂每打出一张可打出的牌（排除「蓄力」/「蓄力攻击」自身）后，
    /// 将手牌中的「蓄力攻击」费用变为 0（写入基础费用使其跨回合保持）。
    /// </summary>
    public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Player != base.Owner.Player)
        {
            return Task.CompletedTask;
        }

        if (cardPlay.Card is LittleHornetCharge or LittleHornetCrestChargeAttackCard)
        {
            return Task.CompletedTask;
        }

        LittleHornetChargeRules.SetChargeAttackCostToZero(base.Owner.Player);
        return Task.CompletedTask;
    }

    /// <summary>蓄力状态被外部移除时的兜底：确保手牌中不会残留无蓄力态的「蓄力攻击」。</summary>
    public override async Task AfterRemoved(Creature oldOwner)
    {
        Player? player = oldOwner?.Player;
        if (player == null || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        await LittleHornetChargeRules.EnsureFormMatchesChargingStateAsync(player);
    }
}
