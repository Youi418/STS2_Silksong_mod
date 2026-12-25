using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂（Hornet）纹章本体遗物基类（严格独立于小黄蜂 <c>LittleHornetCrestRelic</c>）：
/// - 不可被事件、交易或机制丢弃/替换/融化（<see cref="IHornetProtectedRelic"/>）；
/// - 统一承载白/红/蓝/黄四色【织入】插槽数据模型（按 ModelId 持久化，槽位总上限 7）；
/// - 切换纹章时不主动清空旧纹章的槽位记录（分纹章独立记忆），切回时自动恢复，
///   仅通过 <see cref="PruneMissingDeckCards"/> 剔除牌组中已无任何副本的 ModelId；
/// - 具体纹章子类重写 *SlotTotal / DefaultUnlocked* / AttackCardType / BindCardType。
/// </summary>
public abstract class HornetCrestRelic : ModRelicTemplate, IHornetProtectedRelic
{
    private const char EntrySeparator = ';';
    private const char KeySeparator = '=';

    public const string WhiteUnlockedVar = "WhiteUnlocked";
    public const string RedUnlockedVar = "RedUnlocked";
    public const string BlueUnlockedVar = "BlueUnlocked";
    public const string YellowUnlockedVar = "YellowUnlocked";

    /// <summary>
    /// 四色已解锁槽位动态变量：供遗物悬停描述实时显示当前已解锁数量；
    /// 初值取各颜色默认解锁数，运行时由 <see cref="RefreshSlotDynamicVars"/> 同步实际存档/解锁状态。
    /// </summary>
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new IntVar(WhiteUnlockedVar, DefaultUnlockedWhite),
        new IntVar(RedUnlockedVar, DefaultUnlockedRed),
        new IntVar(BlueUnlockedVar, DefaultUnlockedBlue),
        new IntVar(YellowUnlockedVar, DefaultUnlockedYellow),
    ];

    // ===== 槽位配置（子类重写）=====

    public virtual int WhiteSlotTotal => 1;

    public virtual int RedSlotTotal => 1;

    public virtual int BlueSlotTotal => 1;

    public virtual int YellowSlotTotal => 1;

    public virtual int DefaultUnlockedWhite => 1;

    public virtual int DefaultUnlockedRed => 1;

    public virtual int DefaultUnlockedBlue => 1;

    public virtual int DefaultUnlockedYellow => 1;

    /// <summary>当前纹章对应的 `[纹章]攻击` 类型。</summary>
    public abstract Type AttackCardType { get; }

    /// <summary>当前纹章对应的 `[纹章]缚丝` 类型。</summary>
    public abstract Type BindCardType { get; }

    /// <summary>当前纹章对应的 `蓄力斩` 形态类型（默认 null，后续批次接入）。</summary>
    public virtual Type? ChargeAttackCardType => null;

    /// <summary>[SavedProperty] 各颜色已解锁槽位数量（如 "1,1,1,1"，顺序 白/红/蓝/黄）。</summary>
    [SavedProperty]
    public string CrestUnlockedSlots { get; set; } = string.Empty;

    /// <summary>[SavedProperty] 各槽位已织入卡牌的 ModelId（如 "0:0=SILKSONG_MOD_CARD_XXX;1:0=..."）。</summary>
    [SavedProperty]
    public string CrestEquippedSlots { get; set; } = string.Empty;

    // ===== 槽位配置查询 =====

    public int GetTotalSlots(HornetSlotColor color)
    {
        int raw = color switch
        {
            HornetSlotColor.White => WhiteSlotTotal,
            HornetSlotColor.Red => RedSlotTotal,
            HornetSlotColor.Blue => BlueSlotTotal,
            HornetSlotColor.Yellow => YellowSlotTotal,
            _ => 0,
        };
        return Math.Clamp(raw, 0, HornetCrestRules.MaxSlotsPerCrest);
    }

    public int GetDefaultUnlockedCount(HornetSlotColor color)
    {
        int raw = color switch
        {
            HornetSlotColor.White => DefaultUnlockedWhite,
            HornetSlotColor.Red => DefaultUnlockedRed,
            HornetSlotColor.Blue => DefaultUnlockedBlue,
            HornetSlotColor.Yellow => DefaultUnlockedYellow,
            _ => 0,
        };
        return Math.Clamp(raw, 0, GetTotalSlots(color));
    }

    public int GetUnlockedCount(HornetSlotColor color)
    {
        return ReadUnlockedCounts()[(int)color];
    }

    /// <summary>指定颜色仍锁定的灰槽数量。</summary>
    public int GetLockedCount(HornetSlotColor color) =>
        Math.Max(0, GetTotalSlots(color) - GetUnlockedCount(color));

    /// <summary>四色仍锁定的灰槽总数。</summary>
    public int GetTotalLockedSlotCount() =>
        HornetCrestRules.SlotColors.Sum(GetLockedCount);

    /// <summary>是否仍有任意锁定灰槽。</summary>
    public bool HasLockedSlots() => GetTotalLockedSlotCount() > 0;

    /// <summary>相对默认解锁数，本纹章累计额外解锁的灰槽数量（用于统计忆境纪念盒/伊娃等解锁数）。</summary>
    public int GetExtraUnlockedSlotCount() =>
        HornetCrestRules.SlotColors.Sum(color => Math.Max(0, GetUnlockedCount(color) - GetDefaultUnlockedCount(color)));

    /// <summary>
    /// 解锁本纹章四色剩余全部灰槽（总解锁数不超过 <see cref="HornetCrestRules.MaxSlotsPerCrest"/>），
    /// 返回本次实际新解锁的灰槽数。
    /// </summary>
    public int UnlockAllRemainingSlots()
    {
        int[] counts = ReadUnlockedCounts();
        int remainingBudget = Math.Max(0, HornetCrestRules.MaxSlotsPerCrest - counts.Sum());
        int newlyUnlocked = 0;
        foreach (HornetSlotColor color in HornetCrestRules.SlotColors)
        {
            int colorIndex = (int)color;
            int locked = Math.Max(0, GetTotalSlots(color) - counts[colorIndex]);
            int unlockNow = Math.Min(locked, remainingBudget);
            if (unlockNow <= 0)
            {
                continue;
            }

            counts[colorIndex] += unlockNow;
            newlyUnlocked += unlockNow;
            remainingBudget -= unlockNow;
        }

        if (newlyUnlocked > 0)
        {
            WriteUnlockedCounts(counts);
        }

        return newlyUnlocked;
    }

    /// <summary>
    /// 将四色动态变量同步为当前已解锁数量（仅可变实例；Canonical 原型禁止修改）。
    /// 在解锁、写入槽位、获得纹章与状态同步后调用，确保鼠标悬停描述实时反映最新槽位。
    /// </summary>
    public void RefreshSlotDynamicVars()
    {
        if (!base.IsMutable)
        {
            return;
        }

        DynamicVarSet vars = DynamicVars;
        vars[WhiteUnlockedVar].BaseValue = GetUnlockedCount(HornetSlotColor.White);
        vars[RedUnlockedVar].BaseValue = GetUnlockedCount(HornetSlotColor.Red);
        vars[BlueUnlockedVar].BaseValue = GetUnlockedCount(HornetSlotColor.Blue);
        vars[YellowUnlockedVar].BaseValue = GetUnlockedCount(HornetSlotColor.Yellow);
    }

    public override Task AfterObtained()
    {
        RefreshSlotDynamicVars();
        return Task.CompletedTask;
    }

    /// <summary>读取指定槽位已织入卡牌的 ModelId；空槽或锁定槽返回 null。</summary>
    public string? GetEquippedCardId(HornetSlotColor color, int slotIndex)
    {
        int[] unlockedCounts = ReadUnlockedCounts();
        if (slotIndex < 0 || slotIndex >= unlockedCounts[(int)color])
        {
            return null;
        }

        Dictionary<(HornetSlotColor Color, int Index), string> equipped = ReadEquippedSlots(unlockedCounts);
        return equipped.TryGetValue((color, slotIndex), out string? cardId) ? cardId : null;
    }

    /// <summary>判断指定 ModelId 是否已织入本纹章的任意槽位。</summary>
    public bool IsCardEquipped(string? cardIdEntry)
    {
        if (string.IsNullOrEmpty(cardIdEntry))
        {
            return false;
        }

        int[] unlockedCounts = ReadUnlockedCounts();
        Dictionary<(HornetSlotColor Color, int Index), string> equipped = ReadEquippedSlots(unlockedCounts);
        foreach (string id in equipped.Values)
        {
            if (string.Equals(id, cardIdEntry, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>判断指定 ModelId 是否已织入本纹章的指定颜色槽位（同名共享判定入口）。</summary>
    public bool IsModelWoven(HornetSlotColor color, string? cardIdEntry)
    {
        if (string.IsNullOrEmpty(cardIdEntry))
        {
            return false;
        }

        int[] unlockedCounts = ReadUnlockedCounts();
        Dictionary<(HornetSlotColor Color, int Index), string> equipped = ReadEquippedSlots(unlockedCounts);
        int unlocked = unlockedCounts[(int)color];
        for (int slot = 0; slot < unlocked; slot++)
        {
            if (equipped.TryGetValue((color, slot), out string? id)
                && string.Equals(id, cardIdEntry, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>返回已织入卡牌对应的牌组实例（确定性顺序，按 ModelId 去重）。</summary>
    public IReadOnlyList<CardModel> GetEquippedDeckCards(Player? owner)
    {
        if (owner == null)
        {
            return Array.Empty<CardModel>();
        }

        int[] unlockedCounts = ReadUnlockedCounts();
        Dictionary<(HornetSlotColor Color, int Index), string> equipped = ReadEquippedSlots(unlockedCounts);
        List<CardModel> result = [];
        HashSet<string> seenIds = new(StringComparer.Ordinal);
        foreach (HornetSlotColor color in HornetCrestRules.SlotColors)
        {
            int total = GetTotalSlots(color);
            for (int slot = 0; slot < total; slot++)
            {
                if (!equipped.TryGetValue((color, slot), out string? cardId) || !seenIds.Add(cardId))
                {
                    continue;
                }

                CardModel? deckCard = FindDeckCard(owner, cardId);
                if (deckCard != null)
                {
                    result.Add(deckCard);
                }
            }
        }

        return result;
    }

    // ===== 解锁接口（预留后续药水/事件调用）=====

    /// <summary>解锁下一个锁定槽位（默认按 白→红→蓝→黄 顺序，可指定颜色；总计不超过 7 槽）。</summary>
    public bool UnlockNextSlot(HornetSlotColor? preferredColor = null)
    {
        int[] counts = ReadUnlockedCounts();
        if (counts.Sum() >= HornetCrestRules.MaxSlotsPerCrest)
        {
            return false;
        }

        IEnumerable<HornetSlotColor> order = preferredColor.HasValue
            ? new[] { preferredColor.Value }
            : HornetCrestRules.SlotColors;
        foreach (HornetSlotColor color in order)
        {
            int colorIndex = (int)color;
            if (counts[colorIndex] < GetTotalSlots(color))
            {
                counts[colorIndex]++;
                WriteUnlockedCounts(counts);
                return true;
            }
        }

        return false;
    }

    // ===== 织入 / 卸下 =====

    /// <summary>
    /// 将牌组中一张对应颜色的卡牌按 ModelId 织入指定颜色槽位（slotIndex &lt; 0 时自动选第一个已解锁空槽）。
    /// 同一 ModelId 在牌库中所有副本共享【织入】。
    /// </summary>
    public bool TryEquipCard(Player? owner, HornetSlotColor color, CardModel? card, int slotIndex = -1)
    {
        if (owner == null || card == null || !owner.Relics.Contains(this))
        {
            return false;
        }

        if (!HornetCrestRules.IsCardColor(card, color))
        {
            return false;
        }

        string cardIdEntry = card.Id.Entry;
        CardModel? deckCard = FindDeckCard(owner, cardIdEntry);
        if (deckCard == null)
        {
            return false;
        }

        int total = GetTotalSlots(color);
        if (slotIndex >= total)
        {
            return false;
        }

        int[] unlockedCounts = ReadUnlockedCounts();
        int unlocked = unlockedCounts[(int)color];
        Dictionary<(HornetSlotColor Color, int Index), string> equipped = ReadEquippedSlots(unlockedCounts);
        if (equipped.Values.Any(id => string.Equals(id, cardIdEntry, StringComparison.Ordinal)))
        {
            return false;
        }

        int targetSlot = slotIndex;
        if (targetSlot < 0)
        {
            targetSlot = -1;
            for (int i = 0; i < unlocked; i++)
            {
                if (!equipped.ContainsKey((color, i)))
                {
                    targetSlot = i;
                    break;
                }
            }
        }
        else if (targetSlot >= unlocked || equipped.ContainsKey((color, targetSlot)))
        {
            return false;
        }

        if (targetSlot < 0)
        {
            return false;
        }

        equipped[(color, targetSlot)] = cardIdEntry;
        WriteEquippedSlots(equipped);
        return true;
    }

    /// <summary>卸下指定槽位的卡牌（按 ModelId 解除该纹章的【织入】）。</summary>
    public bool TryUnequipSlot(Player? owner, HornetSlotColor color, int slotIndex)
    {
        if (owner == null || !owner.Relics.Contains(this))
        {
            return false;
        }

        int[] unlockedCounts = ReadUnlockedCounts();
        Dictionary<(HornetSlotColor Color, int Index), string> equipped = ReadEquippedSlots(unlockedCounts);
        if (!equipped.Remove((color, slotIndex)))
        {
            return false;
        }

        WriteEquippedSlots(equipped);
        return true;
    }

    /// <summary>
    /// 清理槽位记录中牌组已无任何副本的 ModelId（读档/切回纹章/牌组变动后调用）；
    /// 旧纹章记录在未被清理前会完整保留（分纹章独立记忆）。
    /// </summary>
    public void PruneMissingDeckCards(Player? owner)
    {
        if (owner == null)
        {
            return;
        }

        int[] unlockedCounts = ReadUnlockedCounts();
        Dictionary<(HornetSlotColor Color, int Index), string> equipped = ReadEquippedSlots(unlockedCounts);
        if (equipped.Count == 0)
        {
            return;
        }

        HashSet<string> deckIds = new(StringComparer.Ordinal);
        foreach (CardModel card in owner.Deck.Cards)
        {
            if (card != null)
            {
                deckIds.Add(card.Id.Entry);
            }
        }

        int removed = equipped.Count(kv => !deckIds.Contains(kv.Value));
        if (removed <= 0)
        {
            return;
        }

        Dictionary<(HornetSlotColor Color, int Index), string> kept = [];
        foreach (KeyValuePair<(HornetSlotColor Color, int Index), string> kv in equipped)
        {
            if (deckIds.Contains(kv.Value))
            {
                kept[kv.Key] = kv.Value;
            }
        }

        WriteEquippedSlots(kept);
    }

    // ===== 编码与辅助 =====

    private int[] ReadUnlockedCounts()
    {
        int[] counts =
        [
            GetDefaultUnlockedCount(HornetSlotColor.White),
            GetDefaultUnlockedCount(HornetSlotColor.Red),
            GetDefaultUnlockedCount(HornetSlotColor.Blue),
            GetDefaultUnlockedCount(HornetSlotColor.Yellow),
        ];
        if (string.IsNullOrWhiteSpace(CrestUnlockedSlots))
        {
            return counts;
        }

        string[] parts = CrestUnlockedSlots.Split(',', StringSplitOptions.TrimEntries);
        for (int i = 0; i < counts.Length; i++)
        {
            if (i < parts.Length && int.TryParse(parts[i], out int parsed))
            {
                counts[i] = parsed;
            }

            counts[i] = Math.Clamp(counts[i], 0, GetTotalSlots((HornetSlotColor)i));
        }

        return counts;
    }

    private void WriteUnlockedCounts(int[] counts)
    {
        int[] clamped = new int[HornetCrestRules.SlotColors.Length];
        for (int i = 0; i < clamped.Length; i++)
        {
            clamped[i] = Math.Clamp(counts[i], 0, GetTotalSlots((HornetSlotColor)i));
        }

        if (clamped.Sum() > HornetCrestRules.MaxSlotsPerCrest)
        {
            for (int i = clamped.Length - 1; i >= 0 && clamped.Sum() > HornetCrestRules.MaxSlotsPerCrest; i--)
            {
                clamped[i] = Math.Max(0, clamped[i] - (clamped.Sum() - HornetCrestRules.MaxSlotsPerCrest));
            }
        }

        CrestUnlockedSlots = string.Join(',', clamped);
        RefreshSlotDynamicVars();
    }

    private Dictionary<(HornetSlotColor Color, int Index), string> ReadEquippedSlots(int[] unlockedCounts)
    {
        Dictionary<(HornetSlotColor Color, int Index), string> equipped = [];
        if (string.IsNullOrWhiteSpace(CrestEquippedSlots))
        {
            return equipped;
        }

        foreach (string rawEntry in CrestEquippedSlots.Split(EntrySeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = rawEntry.IndexOf(KeySeparator);
            if (eq <= 0 || eq >= rawEntry.Length - 1)
            {
                continue;
            }

            string keyPart = rawEntry[..eq].Trim();
            string cardId = rawEntry[(eq + 1)..].Trim();
            if (cardId.Length == 0)
            {
                continue;
            }

            string[] keyParts = keyPart.Split(':');
            if (keyParts.Length != 2
                || !int.TryParse(keyParts[0], out int colorIndex)
                || !int.TryParse(keyParts[1], out int slotIndex)
                || colorIndex < 0
                || colorIndex >= HornetCrestRules.SlotColors.Length)
            {
                continue;
            }

            HornetSlotColor color = (HornetSlotColor)colorIndex;
            if (slotIndex < 0 || slotIndex >= GetTotalSlots(color) || slotIndex >= unlockedCounts[colorIndex])
            {
                continue;
            }

            equipped[(color, slotIndex)] = cardId;
        }

        return equipped;
    }

    private void WriteEquippedSlots(Dictionary<(HornetSlotColor Color, int Index), string> equipped)
    {
        List<string> entries = [];
        foreach (HornetSlotColor color in HornetCrestRules.SlotColors)
        {
            int colorIndex = (int)color;
            int total = GetTotalSlots(color);
            for (int slot = 0; slot < total; slot++)
            {
                if (equipped.TryGetValue((color, slot), out string? cardId) && !string.IsNullOrEmpty(cardId))
                {
                    entries.Add($"{colorIndex}:{slot}{KeySeparator}{cardId}");
                }
            }
        }

        CrestEquippedSlots = string.Join(EntrySeparator, entries);
    }

    private static CardModel? FindDeckCard(Player owner, string? cardIdEntry)
    {
        if (string.IsNullOrEmpty(cardIdEntry))
        {
            return null;
        }

        foreach (CardModel card in owner.Deck.Cards)
        {
            if (card != null && string.Equals(card.Id.Entry, cardIdEntry, StringComparison.Ordinal))
            {
                return card;
            }
        }

        return null;
    }
}
