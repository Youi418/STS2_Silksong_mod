using System;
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
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;

namespace SilksongMod.Mechanics;

/// <summary>
/// 【缚丝】统一后置联动监听接口：任意纹章缚丝（含野兽 / 建筑师 / 女巫等完全替换基础效果的形态）
/// 执行完毕时，由 <see cref="HornetBindRules.NotifyBindExecutedAsync"/> 统一分发给持有者身上的监听 Power
/// （护佑钟 / 锯齿环 / 注丝套针等），零耦合且保持联机确定性顺序。
/// </summary>
public interface IHornetBindExecutedListener
{
    /// <summary>一次完整缚丝结算完毕后调用。</summary>
    Task OnHornetBindExecutedAsync(PlayerChoiceContext choiceContext, Player owner, CardModel? bindCard);
}

/// <summary>
/// 大黄蜂（Hornet）标准【缚丝】规则底座：
/// - 基础效果：获得 <see cref="StandardBindBaseBlock"/>（升级 +<see cref="StandardBindUpgradeBlock"/>）点格挡，
///   并回复 <see cref="StandardBindBaseHeal"/>（升级 +<see cref="StandardBindUpgradeHeal"/>）点生命；
/// - 常规消耗：0 费 + <see cref="StandardBindSilkCost"/> 点灵丝（灵丝费用由 RitsuLib SecondaryCosts 自动校验并扣除）；
/// - 每战回血配额：普通/事件战 1 次、精英战 2 次、首领战 4 次（<see cref="GetBindHealQuota"/>）；
/// - 配额用尽后仍可正常打出：基础格挡照常获得，原回血量转化为等量额外格挡。
/// </summary>
public static class HornetBindRules
{
    /// <summary>标准缚丝基础格挡值。</summary>
    public const decimal StandardBindBaseBlock = 8m;

    /// <summary>标准缚丝升级增加的格挡值（8 → 12）。</summary>
    public const decimal StandardBindUpgradeBlock = 4m;

    /// <summary>标准缚丝基础回复生命值。</summary>
    public const decimal StandardBindBaseHeal = 5m;

    /// <summary>标准缚丝升级增加的回复生命值（5 → 7）。</summary>
    public const decimal StandardBindUpgradeHeal = 2m;

    /// <summary>标准缚丝消耗的灵丝数量。</summary>
    public const int StandardBindSilkCost = 6;

    /// <summary>玩家 NetId → 本场战斗已使用缚丝回血次数。</summary>
    private static readonly Dictionary<ulong, int> BindHealsUsedByPlayer = new();

    /// <summary>
    /// 按当前房间类型返回本场战斗缚丝回血配额：
    /// <see cref="RoomType.Boss"/> → 4，<see cref="RoomType.Elite"/> → 2，其余（普通/事件/null）→ 1。
    /// </summary>
    public static int GetBindHealQuota(ICombatState? combatState)
    {
        return (combatState?.Encounter?.RoomType) switch
        {
            RoomType.Boss => 4,
            RoomType.Elite => 2,
            _ => 1,
        };
    }

    /// <summary>读取指定玩家本场战斗已使用的缚丝回血次数。</summary>
    public static int GetBindHealsUsed(Player? player)
    {
        return player != null && BindHealsUsedByPlayer.TryGetValue(player.NetId, out int used) ? used : 0;
    }

    /// <summary>读取指定玩家本场战斗剩余的缚丝回血次数（不低于 0）。</summary>
    public static int GetRemainingBindHeals(Player? player)
    {
        if (player == null)
        {
            return 0;
        }

        int quota = GetBindHealQuota(player.Creature?.CombatState);
        return Math.Max(0, quota - GetBindHealsUsed(player));
    }

    /// <summary>
    /// 清理指定玩家的缚丝回血配额计数（战斗开始/结束由 <see cref="HornetCombatRules.ClearCombatTracking"/> 调用）。
    /// <paramref name="player"/> 为 null 时清空全部玩家。
    /// </summary>
    public static void ClearBindHealTracking(Player? player)
    {
        if (player == null)
        {
            BindHealsUsedByPlayer.Clear();
        }
        else
        {
            BindHealsUsedByPlayer.Remove(player.NetId);
        }
    }

    /// <summary>
    /// 【缚丝】统一后置联动总线：按确定性顺序遍历持有者当前全部 Power 中实现
    /// <see cref="IHornetBindExecutedListener"/> 的实例并依次等待其结算完毕。
    /// 每次完整缚丝（含重放与经由其他途径发动的缚丝）仅应调用一次。
    /// </summary>
    public static async Task NotifyBindExecutedAsync(
        PlayerChoiceContext choiceContext,
        Player? player,
        CardModel? bindCard)
    {
        Creature? owner = player?.Creature;
        if (owner == null || owner.IsDead || owner.CombatState == null)
        {
            return;
        }

        // 先快照监听者，避免监听者在结算中移除/叠加 Power 导致遍历异常或重复触发。
        List<IHornetBindExecutedListener> listeners = [];
        IReadOnlyList<PowerModel> powers = owner.Powers;
        if (powers != null)
        {
            for (int i = 0; i < powers.Count; i++)
            {
                PowerModel? power = powers[i];
                if (power is IHornetBindExecutedListener listener && power.Amount > 0)
                {
                    listeners.Add(listener);
                }
            }
        }

        for (int i = 0; i < listeners.Count; i++)
        {
            if (owner.IsDead)
            {
                break;
            }

            await listeners[i].OnHornetBindExecutedAsync(choiceContext, player!, bindCard);
        }
    }

    /// <summary>
    /// 执行一次标准缚丝结算：
    /// 1. 始终获得基础格挡（<see cref="ValueProp.Move"/>）；
    /// 2. 若 <paramref name="countsTowardHealQuota"/> 为 true：
    ///    - 尚未用尽配额：已用次数 +1 并回复生命，返回 true；
    ///    - 已达配额：将原回血量转化为等量额外格挡（<see cref="ValueProp.Unpowered"/>），返回 false。
    /// 返回值为 true 表示本次走了回血分支，false 表示未回血（转化格挡或不计配额）。
    /// </summary>
    public static async Task<bool> ExecuteStandardBindAsync(
        PlayerChoiceContext choiceContext,
        Player player,
        decimal baseBlock,
        decimal baseHeal,
        CardModel? sourceCard,
        CardPlay? cardPlay,
        bool countsTowardHealQuota = true)
    {
        if (player?.Creature == null)
        {
            return false;
        }

        await CreatureCmd.GainBlock(player.Creature, baseBlock, ValueProp.Move, cardPlay);

        if (!countsTowardHealQuota)
        {
            return false;
        }

        int quota = GetBindHealQuota(player.Creature.CombatState);
        int used = GetBindHealsUsed(player);
        if (used < quota)
        {
            BindHealsUsedByPlayer[player.NetId] = used + 1;
            await CreatureCmd.Heal(player.Creature, baseHeal);
            return true;
        }

        await CreatureCmd.GainBlock(player.Creature, baseHeal, ValueProp.Unpowered, cardPlay);
        return false;
    }
}
