using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Powers;
using SilksongMod.Relics;

namespace SilksongMod.Mechanics;

/// <summary>
/// 大黄蜂（Hornet）猎手纹章【专注】与缚丝双倍专注状态统一入口：
/// - 每打出 1 张带【织针】词条的攻击牌或【蓄力斩】，专注 +1（0～8，跨战斗保留在 <see cref="HornetHunterCrest.FocusHits"/>）；
/// - 每层使所有【织针】攻击与【蓄力斩】伤害 +6%（独立乘区，满 8 层 +48%）；
///   猎手缚丝赋予的“下张【织针】攻击或【蓄力斩】双倍专注倍率”跨回合保留，增伤部分翻倍（每层 +12%，满层 +96%）；
/// - 受到任意来源生命伤害（实际掉血 &gt; 0）时专注层数减半（向下取整）；
/// - 可见 Power 层数同步累计专注值。
/// </summary>
public static class HornetHunterFocusRules
{
    public const int MaxFocusHits = 8;

    /// <summary>每层【专注】独立乘区增伤（+6%）。</summary>
    public const decimal FocusBonusPerStack = 0.06m;

    /// <summary>双倍专注状态下每层增伤（+12%，即正常每层 +6% 翻倍）。</summary>
    public const decimal DoubleFocusBonusPerStack = 0.12m;

    /// <summary>玩家 NetId → 猎手缚丝赋予的“下张【织针】攻击或【蓄力斩】双倍专注倍率”（跨回合保留直至消费）。</summary>
    private static readonly Dictionary<ulong, bool> DoubleFocusPendingByPlayer = new();

    /// <summary>激活“下张【织针】攻击或【蓄力斩】触发双倍专注倍率”（猎手缚丝打出时调用）。</summary>
    public static void ActivateDoubleFocus(Player? player)
    {
        if (player == null)
        {
            return;
        }

        DoubleFocusPendingByPlayer[player.NetId] = true;
    }

    /// <summary>查询指定玩家是否处于“下张【织针】攻击或【蓄力斩】双倍专注倍率”状态。</summary>
    public static bool IsDoubleFocusPending(Player? player)
    {
        return player != null
               && DoubleFocusPendingByPlayer.TryGetValue(player.NetId, out bool pending)
               && pending;
    }

    /// <summary>消耗（关闭）双倍专注状态（打出【织针】攻击或【蓄力斩】完整结算后调用）。</summary>
    public static void ConsumeDoubleFocus(Player? player)
    {
        if (player != null)
        {
            DoubleFocusPendingByPlayer.Remove(player.NetId);
        }
    }

    /// <summary>清理双倍专注状态（战斗开始 / 战斗结束时调用；不在回合结束时清理，跨回合保留）。</summary>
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

    /// <summary>读取跨战斗累计专注层数（0～8；未激活猎手纹章时返回 0）。</summary>
    public static int GetFocusHits(Player? player)
    {
        return GetActiveHunterCrest(player)?.FocusHits ?? 0;
    }

    /// <summary>
    /// 专注线性独立增伤倍率：1 + 0.06 × hits；双倍专注状态下 1 + 0.12 × hits
    /// （满 8 层分别为 ×1.48 / ×1.96）。
    /// </summary>
    public static decimal GetFocusMultiplier(int hits, bool doubleFocus)
    {
        int clampedHits = Math.Clamp(hits, 0, MaxFocusHits);
        decimal perStack = doubleFocus ? DoubleFocusBonusPerStack : FocusBonusPerStack;
        return 1m + perStack * clampedHits;
    }

    /// <summary>专注倍率展示文本（保留两位小数，如 1.06 / 1.48 / 1.96）。</summary>
    public static string GetFocusMultiplierText(int hits, bool doubleFocus = false)
    {
        decimal multiplier = GetFocusMultiplier(hits, doubleFocus);
        return multiplier.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 战斗内同步可见专注 Power：仅猎手纹章激活且专注 &gt; 0 且战斗进行中时存在；
    /// Power 层数等于累计专注层数，描述动态显示当前倍率。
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

    /// <summary>打出一张带【织针】词条的攻击牌或【蓄力斩】：专注 +1（上限 8）并同步可见 Power。</summary>
    public static Task AddFocusHitAsync(Player? player, CardModel? source = null)
    {
        return AddFocusHitsAsync(player, 1, source);
    }

    /// <summary>获得指定层数【专注】（上限 8）并同步可见 Power（猎手缚丝 +2 层等）。</summary>
    public static async Task AddFocusHitsAsync(Player? player, int amount, CardModel? source = null)
    {
        if (amount <= 0)
        {
            return;
        }

        HornetHunterCrest? crest = GetActiveHunterCrest(player);
        if (crest == null)
        {
            return;
        }

        int next = Math.Min(MaxFocusHits, crest.FocusHits + amount);
        if (next != crest.FocusHits)
        {
            crest.FocusHits = next;
        }

        await SyncFocusPowerAsync(player, source);
    }

    /// <summary>
    /// 受到任意来源生命伤害（实际掉血 &gt; 0）：专注层数减半（向下取整）；
    /// 仅当降为 0 时移除可见 Power，否则刷新层数。
    /// </summary>
    public static async Task HalveFocusAsync(Player? player, CardModel? source = null)
    {
        HornetHunterCrest? crest = GetActiveHunterCrest(player);
        if (crest == null)
        {
            return;
        }

        int halved = crest.FocusHits / 2;
        if (halved != crest.FocusHits)
        {
            crest.FocusHits = halved;
        }

        await SyncFocusPowerAsync(player, source);
    }
}
