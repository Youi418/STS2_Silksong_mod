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
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Powers;
using SilksongMod.Relics;

namespace SilksongMod.Mechanics;

/// <summary>
/// 【缚丝】出牌级联动监听接口（每次打出 1 张 `[纹章]缚丝` 或 `储备缚丝` 固定只触发 1 次）：
/// 由 <see cref="HornetBindRules.NotifyBindCardPlayedAsync"/> 统一分发给持有者身上的监听 Power
/// （护佑钟 / 注丝套针等），无论本次出牌执行多少段（远航者 3 连 / 多重缚丝器 +1）均只结算一次。
/// </summary>
public interface IHornetBindCardPlayedListener
{
    /// <summary>一张缚丝牌被完整打出后调用（出牌级，固定 1 次）。</summary>
    Task OnHornetBindCardPlayedAsync(PlayerChoiceContext choiceContext, Player owner, CardModel? bindCard);
}

/// <summary>
/// 【缚丝】执行级联动监听接口（按 <see cref="HornetBindRules.GetTotalBindExecutionCount"/> 循环执行）：
/// 每执行 1 段【缚丝】，由 <see cref="HornetBindRules.NotifyBindExecutedAsync"/> 统一分发给持有者身上的
/// 监听 Power（爪镜 / 锯齿环等），零耦合且保持联机确定性顺序。
/// </summary>
public interface IHornetBindExecutedListener
{
    /// <summary>单段【缚丝】核心效果结算完毕后调用（执行级，每段 1 次）。</summary>
    Task OnHornetBindExecutedAsync(PlayerChoiceContext choiceContext, Player owner, CardModel? bindCard);
}

/// <summary>
/// 大黄蜂（Hornet）标准【缚丝】规则底座：
/// - 基础效果：获得 <see cref="StandardBindBaseBlock"/>（升级 +<see cref="StandardBindUpgradeBlock"/>）点格挡，
///   并回复 <see cref="StandardBindBaseHeal"/>（升级 +<see cref="StandardBindUpgradeHeal"/>）点生命；
/// - 常规消耗：0 费 + <see cref="StandardBindSilkCost"/> 点灵丝（灵丝费用由 RitsuLib SecondaryCosts 自动校验并扣除）；
/// - 每战回血配额：普通/事件战 1 次、精英战 2 次、首领战 4 次（<see cref="GetBindHealQuota"/>），按打出缚丝牌次数计；
/// - 配额用尽后仍可正常打出：基础格挡照常获得，原回血量转化为等量额外格挡；
/// - 两层结算：出牌级固定 1 次（含一次回血配额快照、护佑钟 / 注丝套针），执行级按总次数循环（格挡/回血/纹章特效/爪镜/锯齿环）。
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

    /// <summary>标准缚丝消耗的灵丝数量（野兽纹章子类仍重写为 4，远航者为 6）。</summary>
    public const int StandardBindSilkCost = 5;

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
    /// 计算一次缚丝出牌的【执行级】总次数：
    /// <c>max(1, crestBaseBindCount) + (持有生效中的多重缚丝器 ? 1 : 0)</c>。
    /// 多重缚丝器至多 +1，多张不叠加（远航者基础 3 次时带多重缚丝器固定 4 次，绝不变成 6 或 5 次）。
    /// </summary>
    public static int GetTotalBindExecutionCount(Player? owner, int crestBaseBindCount)
    {
        int multiBonus = (owner?.Creature?.GetPower<HornetMultibinderPower>() is { Amount: > 0 }) ? 1 : 0;
        return Math.Max(1, crestBaseBindCount) + multiBonus;
    }

    /// <summary>
    /// 在进入缚丝执行循环之前，对一次出牌做一次性的回血配额快照：
    /// - 若剩余配额 &gt; 0：扣减 1 次配额并返回 true（本次出牌的全部执行段均正常回血）；
    /// - 若配额已为 0：返回 false（本次出牌的全部执行段均将回血转为等量额外格挡）。
    /// 每张缚丝牌出牌只调用此方法一次，严禁在执行循环内部逐段扣减配额。
    /// </summary>
    public static bool TryConsumeBindHealQuotaForPlay(Player? player)
    {
        if (player?.Creature == null)
        {
            return false;
        }

        int quota = GetBindHealQuota(player.Creature.CombatState);
        int used = GetBindHealsUsed(player);
        if (used >= quota)
        {
            return false;
        }

        BindHealsUsedByPlayer[player.NetId] = used + 1;
        return true;
    }

    /// <summary>
    /// 【缚丝】出牌级联动总线：按确定性顺序遍历持有者当前全部 Power 中实现
    /// <see cref="IHornetBindCardPlayedListener"/> 的实例并依次等待其结算完毕。
    /// 每次打出 `[纹章]缚丝` 或 `储备缚丝` 固定只调用一次（含多重缚丝器追加执行次数时）。
    /// </summary>
    public static async Task NotifyBindCardPlayedAsync(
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
        List<IHornetBindCardPlayedListener> listeners = [];
        IReadOnlyList<PowerModel> powers = owner.Powers;
        if (powers != null)
        {
            for (int i = 0; i < powers.Count; i++)
            {
                PowerModel? power = powers[i];
                if (power is IHornetBindCardPlayedListener listener && power.Amount > 0)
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

            await listeners[i].OnHornetBindCardPlayedAsync(choiceContext, player!, bindCard);
        }
    }

    /// <summary>
    /// 【缚丝】执行级联动总线：按确定性顺序遍历持有者当前全部 Power 中实现
    /// <see cref="IHornetBindExecutedListener"/> 的实例并依次等待其结算完毕。
    /// 每执行 1 段【缚丝】调用一次（常规 1 次、远航者 3 次、携带多重缚丝器再 +1 次）。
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

        // 【远航者纹章 · 潮汐铸力】：每触发 1 次缚丝执行级，永久获得 1 点原版力量。
        if (!owner.IsDead
            && SilksongModSettings.HighCeilingMode
            && HornetCrestRules.GetActiveCrest(player) is HornetSeafarerCrest)
        {
            await PowerCmd.Apply<StrengthPower>(choiceContext, owner, 1m, owner, bindCard);
        }
    }

    /// <summary>
    /// 执行单段标准缚丝结算（回血配额已由调用方在循环前通过
    /// <see cref="TryConsumeBindHealQuotaForPlay"/> 快照）：
    /// 1. 始终获得基础格挡（<see cref="ValueProp.Move"/>）；
    /// 2. <paramref name="canHealThisPlay"/> 为 true：回复 <paramref name="baseHeal"/> 点生命并返回 true；
    ///    为 false：将 <paramref name="baseHeal"/> 转化为等量额外格挡（<see cref="ValueProp.Unpowered"/>）并返回 false。
    /// </summary>
    public static async Task<bool> ExecuteStandardBindAsync(
        PlayerChoiceContext choiceContext,
        Player player,
        decimal baseBlock,
        decimal baseHeal,
        CardPlay? cardPlay,
        bool canHealThisPlay)
    {
        if (player?.Creature == null)
        {
            return false;
        }

        await CreatureCmd.GainBlock(player.Creature, baseBlock, ValueProp.Move, cardPlay);

        if (canHealThisPlay)
        {
            await CreatureCmd.Heal(player.Creature, baseHeal);
            return true;
        }

        await CreatureCmd.GainBlock(player.Creature, baseHeal, ValueProp.Unpowered, cardPlay);
        return false;
    }
}
