using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Powers;
using SilksongMod.Relics;

namespace SilksongMod.Mechanics;

/// <summary>
/// 野兽纹章【血债血偿 · 卖血代费】统一规则入口：
/// - 仅当野兽纹章激活、持有者处于【野兽缚丝】状态、战斗进行中时生效；
/// - 对任意类型卡牌（攻击 / 技能 / 能力）生效，仍排除 X 费牌、有星费消耗、以及由 RitsuLib 灵丝费用 / 弹药逻辑拦截的牌；
/// - 费用不足时 <c>missing = cost - currentEnergy &gt; 0</c>，且当前生命严格大于 <c>missing * 3</c>
///   （至少保留 1 点生命）才允许以生命代替能量；
/// - 打出时先消耗全部剩余能量，再直接扣除 <c>missing * 3</c> 点生命（穿盾、非力量加成、算作失去生命），
///   随后正常进入出牌结算与野兽缚丝吸血。全部判断只依赖同步的战斗状态，联机各端确定性一致。
/// </summary>
public static class HornetBloodDebtRules
{
    /// <summary>每缺少 1 点能量需要支付的生命值。</summary>
    public const decimal HpPerMissingEnergy = 3m;

    /// <summary>野兽缚丝状态是否生效中（野兽纹章激活 + 野兽缚丝 Power 存在）。</summary>
    public static bool IsBeastBindActive(Player? owner)
    {
        return owner?.Creature != null
               && !owner.Creature.IsDead
               && HornetCrestRules.GetActiveCrest(owner) is HornetBeastCrest
               && owner.Creature.GetPower<HornetBeastBindPower>() != null;
    }

    /// <summary>
    /// 判断指定卡牌在当前状态下是否满足【血债血偿】条件；满足时输出缺少的能量点数。
    /// 该判断同时供可打出高亮校验与 SpendResources 实际扣费共用，不修改任何状态。
    /// </summary>
    public static bool TryComputeMissingEnergy(Player? owner, CardModel? card, out int missingEnergy)
    {
        missingEnergy = 0;
        if (owner?.Creature == null
            || owner.Creature.IsDead
            || owner.PlayerCombatState == null
            || card == null
            || !ReferenceEquals(card.Owner, owner)
            || card.EnergyCost.CostsX)
        {
            return false;
        }

        if (!SilksongModSettings.HighCeilingMode
            || !CombatManager.Instance.IsInProgress
            || CombatManager.Instance.IsOverOrEnding)
        {
            return false;
        }

        if (!IsBeastBindActive(owner))
        {
            return false;
        }

        if (card.GetStarCostWithModifiers() > 0)
        {
            return false;
        }

        ICombatState? combatState = card.CombatState;
        if (combatState == null || Hook.ShouldPayExcessEnergyCostWithStars(combatState, owner))
        {
            return false;
        }

        int cost = Math.Max(0, card.EnergyCost.GetWithModifiers(CostModifiers.All));
        int energy = Math.Max(0, owner.PlayerCombatState.Energy);
        int missing = cost - energy;
        if (missing <= 0)
        {
            return false;
        }

        decimal hpCost = missing * HpPerMissingEnergy;
        if (owner.Creature.CurrentHp <= hpCost)
        {
            return false;
        }

        missingEnergy = missing;
        return true;
    }

    /// <summary>
    /// 执行【血债血偿】的资源支付：先消耗全部剩余能量，再按缺少能量 × 3 穿盾扣除生命值；
    /// 返回与实际支付一致的 (实际消耗能量, 星级消耗) 元组。
    /// </summary>
    public static async Task<(int, int)> SpendResourcesAsync(CardModel card)
    {
        Player owner = card.Owner;
        if (owner?.Creature == null || owner.PlayerCombatState == null || card.CombatState == null)
        {
            return (0, 0);
        }

        int energy = Math.Max(0, owner.PlayerCombatState.Energy);
        int cost = Math.Max(0, card.EnergyCost.GetWithModifiers(CostModifiers.All));
        int missing = Math.Max(1, cost - energy);
        int energyToSpend = energy;

        if (energyToSpend > 0)
        {
            CombatManager.Instance.History.EnergySpent(card.CombatState, energyToSpend, owner);
            owner.PlayerCombatState.LoseEnergy(energyToSpend);
        }

        await Hook.AfterEnergySpent(card.CombatState, card, energyToSpend);

        decimal hpCost = missing * HpPerMissingEnergy;
        if (hpCost > 0m && !owner.Creature.IsDead)
        {
            // 直接穿盾扣除生命：不算格挡、不受减伤/限伤影响，但正常触发失去生命相关钩子。
            await HornetTrueDamageRules.DealForcedTrueDamageAsync(
                new ThrowingPlayerChoiceContext(),
                owner.Creature,
                hpCost,
                owner.Creature,
                null);
        }

        return (energyToSpend, 0);
    }
}
