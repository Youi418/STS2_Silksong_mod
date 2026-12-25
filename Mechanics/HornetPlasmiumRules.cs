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
/// - 在静态战斗追踪中按玩家累计「本场战斗累计获得的生质护甲总量」，一旦 ≥ <see cref="OverloadThreshold"/>（15），
///   立即为持有者赋予 <see cref="HornetPlasmiumOverloadPower"/>（已有则不再重复赋予）；
/// - 追踪在 WeaverSpindle.BeforeCombatStart / AfterCombatEnd 通过 <see cref="ClearForPlayer"/> 按玩家隔离清理。
/// </summary>
public static class HornetPlasmiumRules
{
    public const int OverloadThreshold = 15;

    private static readonly Dictionary<Player, int> GainedThisCombat = new();

    /// <summary>查询指定玩家本场战斗累计获得的生质护甲总量。</summary>
    public static int GetGainedThisCombat(Player? player)
    {
        return player != null && GainedThisCombat.TryGetValue(player, out int gained) ? gained : 0;
    }

    /// <summary>清理指定玩家的本场战斗累计追踪。</summary>
    public static void ResetCombat(Player? player)
    {
        if (player != null)
        {
            GainedThisCombat.Remove(player);
        }
    }

    /// <summary>清理指定玩家的本场战斗累计追踪（双大黄蜂联机时绝不清除其他玩家数据）。</summary>
    public static void ClearForPlayer(Player? player)
    {
        if (player != null)
        {
            GainedThisCombat.Remove(player);
        }
    }

    /// <summary>清理全部玩家的本场战斗累计追踪。</summary>
    public static void ClearAll()
    {
        GainedThisCombat.Clear();
    }

    /// <summary>
    /// 为指定生物施加生质护甲并累计本场获得量；累计达到 15 点时立即赋予【生质过载】。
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

        Player? player = target.Player;
        if (player == null)
        {
            return armorPower;
        }

        int total = GetGainedThisCombat(player) + (int)amount;
        GainedThisCombat[player] = total;
        if (total >= OverloadThreshold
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
