using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Powers;
using SilksongMod.Relics;

namespace SilksongMod.Mechanics;

/// <summary>
/// 大黄蜂（Hornet）猎手纹章【专注】与缚丝双倍专注状态统一入口（严格独立于小黄蜂 HunterFocusRules）：
/// - 每打出 1 张带【织针】词条的攻击牌，专注 +1（0～12，跨战斗保留在 <see cref="HornetHunterCrest.FocusHits"/>）；
/// - 6～11 层独立增伤倍率 ×1.3，12 层 ×1.5；猎手缚丝激活的“下张攻击牌双倍专注倍率”状态下
///   增伤部分翻倍（6～11 层 ×1.6，12 层 ×2.0）；
/// - 受到任意来源的生命伤害（实际掉血 &gt; 0，无阈值）立即清零并移除 <see cref="HornetHunterFocusPower"/>；
/// - 可见 Power 层数同步累计专注值。
/// </summary>
public static class HornetHunterFocusRules
{
    public const int MaxFocusHits = 12;
    public const int Tier1Hits = 6;
    public const int Tier2Hits = 12;

    /// <summary>6～11 层独立乘区倍率（+30%）。</summary>
    public const decimal Tier1Multiplier = 1.3m;

    /// <summary>12 层独立乘区倍率（+50%）。</summary>
    public const decimal Tier2Multiplier = 1.5m;

    /// <summary>缚丝双倍专注状态下 6～11 层独立乘区倍率（增伤部分翻倍：1 + 0.3×2 = 1.6）。</summary>
    public const decimal DoubleTier1Multiplier = 1.6m;

    /// <summary>缚丝双倍专注状态下 12 层独立乘区倍率（1 + 0.5×2 = 2.0）。</summary>
    public const decimal DoubleTier2Multiplier = 2.0m;

    /// <summary>玩家 NetId → 本回合猎手缚丝是否赋予“下张攻击牌双倍专注倍率”。</summary>
    private static readonly Dictionary<ulong, bool> DoubleFocusPendingByPlayer = new();

    /// <summary>激活本回合“下张攻击牌触发双倍专注倍率”（猎手缚丝打出时调用）。</summary>
    public static void ActivateDoubleFocus(Player? player)
    {
        if (player == null)
        {
            return;
        }

        DoubleFocusPendingByPlayer[player.NetId] = true;
    }

    /// <summary>查询指定玩家本回合是否处于“下张攻击牌双倍专注倍率”状态。</summary>
    public static bool IsDoubleFocusPending(Player? player)
    {
        return player != null
               && DoubleFocusPendingByPlayer.TryGetValue(player.NetId, out bool pending)
               && pending;
    }

    /// <summary>消耗（关闭）双倍专注状态（本回合打出攻击牌后调用）。</summary>
    public static void ConsumeDoubleFocus(Player? player)
    {
        if (player != null)
        {
            DoubleFocusPendingByPlayer.Remove(player.NetId);
        }
    }

    /// <summary>清理本回合临时状态（玩家回合结束 / 战斗开始 / 战斗结束时调用）。</summary>
    public static void ClearTurnState(Player? player)
    {
        if (player == null)
        {
            DoubleFocusPendingByPlayer.Clear();
        }
        else
        {
            DoubleFocusPendingByPlayer.Remove(player.NetId);
        }
    }

    /// <summary>读取当前激活猎手纹章；未激活或未持有返回 null。</summary>
    public static HornetHunterCrest? GetActiveHunterCrest(Player? player)
    {
        return HornetCrestRules.GetActiveCrest(player) as HornetHunterCrest;
    }

    /// <summary>读取跨战斗累计专注命中次数（0～12；未激活猎手纹章时返回 0）。</summary>
    public static int GetFocusHits(Player? player)
    {
        return GetActiveHunterCrest(player)?.FocusHits ?? 0;
    }

    /// <summary>
    /// 专注独立增伤倍率：
    /// 6～11 层 ×1.3、12 层 ×1.5；双倍专注状态下 6～11 层 ×1.6、12 层 ×2.0；其余 1.0。
    /// </summary>
    public static decimal GetFocusMultiplier(int hits, bool doubleFocus)
    {
        if (hits >= Tier2Hits)
        {
            return doubleFocus ? DoubleTier2Multiplier : Tier2Multiplier;
        }

        if (hits >= Tier1Hits)
        {
            return doubleFocus ? DoubleTier1Multiplier : Tier1Multiplier;
        }

        return 1m;
    }

    /// <summary>专注倍率展示文本（1.0 / 1.3 / 1.5 / 1.6 / 2.0）。</summary>
    public static string GetFocusMultiplierText(int hits, bool doubleFocus = false)
    {
        decimal multiplier = GetFocusMultiplier(hits, doubleFocus);
        return multiplier.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 战斗内同步可见专注 Power：仅猎手纹章激活且专注 &gt; 0 且战斗进行中时存在；
    /// Power 层数等于累计专注命中次数，描述动态显示当前倍率。
    /// </summary>
    public static async Task SyncFocusPowerAsync(Player? player, CardModel? source = null)
    {
        if (player?.Creature == null)
        {
            return;
        }

        HornetHunterFocusPower? power = player.Creature.GetPower<HornetHunterFocusPower>();
        bool active = GetActiveHunterCrest(player) != null && CombatManager.Instance.IsInProgress;
        int hits = GetFocusHits(player);
        if (!active || hits <= 0)
        {
            if (power != null)
            {
                await PowerCmd.Remove(power);
            }

            return;
        }

        if (power == null)
        {
            await PowerCmd.Apply<HornetHunterFocusPower>(
                new ThrowingPlayerChoiceContext(),
                player.Creature,
                hits,
                player.Creature,
                source,
                silent: true);
        }
        else if (power.Amount != hits)
        {
            power.SetAmount(hits);
        }
    }

    /// <summary>打出一张带【织针】词条的攻击牌：专注 +1（上限 12）并同步可见 Power。</summary>
    public static async Task AddFocusHitAsync(Player? player, CardModel? source = null)
    {
        HornetHunterCrest? crest = GetActiveHunterCrest(player);
        if (crest == null)
        {
            return;
        }

        int next = Math.Min(MaxFocusHits, crest.FocusHits + 1);
        if (next != crest.FocusHits)
        {
            crest.FocusHits = next;
        }

        await SyncFocusPowerAsync(player, source);
    }

    /// <summary>受到任意来源生命伤害（实际掉血 &gt; 0）：立即清零专注并移除可见 Power。</summary>
    public static async Task ClearFocusAsync(Player? player, CardModel? source = null)
    {
        HornetHunterCrest? crest = GetActiveHunterCrest(player);
        if (crest == null)
        {
            return;
        }

        if (crest.FocusHits != 0)
        {
            crest.FocusHits = 0;
        }

        await SyncFocusPowerAsync(player, source);
    }
}
