using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Powers;

namespace SilksongMod.Mechanics;

/// <summary>
/// 【生质护甲 / 生质过载】统一规则入口：
/// - 所有生质护甲获取均经 <see cref="GainArmorAsync"/> 施加 <see cref="HornetPlasmiumArmorPower"/>；
/// - 施加后直接检查持有者当前剩余的【生质护甲】层数，当前 Amount ≥ <see cref="OverloadThreshold"/>（15）时
///   立即赋予 <see cref="HornetPlasmiumOverloadPower"/>（已有则不再重复赋予）；
/// - 单段受击吸收追踪 <see cref="LastHitAbsorbed"/> 用于把【生质护甲】被扣除视作「失去生命」；
///   由 HornetCharacterCombatDriver.ModifyHpLostBeforeOsty 在每次真实受击前清零，HornetPlasmiumArmorPower 实际扣甲时记录；
/// - 战斗起止通过 <see cref="ClearForPlayer"/> / <see cref="ClearAll"/> 清理追踪（联机按玩家隔离）。
/// </summary>
public static class HornetPlasmiumRules
{
    public const int OverloadThreshold = 15;

    private static readonly Dictionary<Creature, decimal> LastHitAbsorbed = new();

    /// <summary>清理指定玩家本场战斗的单段受击吸收追踪。</summary>
    public static void ResetCombat(Player? player)
    {
        ClearForPlayer(player);
    }

    /// <summary>清理指定玩家的单段受击吸收追踪（双大黄蜂联机时绝不清除其他玩家数据）。</summary>
    public static void ClearForPlayer(Player? player)
    {
        if (player == null || LastHitAbsorbed.Count == 0)
        {
            return;
        }

        List<Creature>? removals = null;
        foreach (Creature creature in LastHitAbsorbed.Keys)
        {
            if (ReferenceEquals(creature, player.Creature)
                || ReferenceEquals(creature.Player, player))
            {
                removals ??= [];
                removals.Add(creature);
            }
        }

        if (removals == null)
        {
            return;
        }

        for (int i = 0; i < removals.Count; i++)
        {
            LastHitAbsorbed.Remove(removals[i]);
        }
    }

    /// <summary>清理全部玩家的单段受击吸收追踪。</summary>
    public static void ClearAll()
    {
        LastHitAbsorbed.Clear();
    }

    /// <summary>在每一段真实受击结算开始前清空该目标的上一段吸收记录，防止跨段脏数据。</summary>
    public static void ClearLastHitAbsorbed(Creature? target)
    {
        if (target != null)
        {
            LastHitAbsorbed.Remove(target);
        }
    }

    /// <summary>记录本段伤害实际由【生质护甲】吸收扣除的蓝血量。</summary>
    public static void RecordLastHitAbsorbed(Creature? target, decimal amount)
    {
        if (target == null || amount <= 0m)
        {
            return;
        }

        if (LastHitAbsorbed.TryGetValue(target, out decimal existing))
        {
            LastHitAbsorbed[target] = existing + amount;
        }
        else
        {
            LastHitAbsorbed[target] = amount;
        }
    }

    /// <summary>
    /// 是否实际失去生命：实际扣血（UnblockedDamage &gt; 0）或本段被扣除【生质护甲】均视为失去生命。
    /// 被格挡 / 【虚化】 / 【缓冲】完全抵消时不视为失去生命。
    /// </summary>
    public static bool DidLoseHpOrPlasmiumArmor(Creature? target, DamageResult? result)
    {
        if (result != null && result.UnblockedDamage > 0)
        {
            return true;
        }

        return target != null
            && LastHitAbsorbed.TryGetValue(target, out decimal absorbed)
            && absorbed > 0m;
    }

    /// <summary>
    /// 为指定生物施加生质护甲；施加后按当前持有的【生质护甲】实际层数判断是否立即赋予【生质过载】。
    /// </summary>
    public static async Task<HornetPlasmiumArmorPower?> GainArmorAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal amount,
        Creature? applier,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || amount <= 0m || !target.CanReceivePowers)
        {
            return null;
        }

        HornetPlasmiumArmorPower? armorPower = await PowerCmd.Apply<HornetPlasmiumArmorPower>(
            choiceContext,
            target,
            amount,
            applier,
            cardSource);
        if (armorPower == null)
        {
            return null;
        }

        if (armorPower.Amount >= OverloadThreshold
            && !target.IsDead
            && target.CanReceivePowers
            && target.GetPower<HornetPlasmiumOverloadPower>() == null)
        {
            await PowerCmd.Apply<HornetPlasmiumOverloadPower>(
                choiceContext,
                target,
                1m,
                applier,
                cardSource);
        }

        return armorPower;
    }
}
