using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 纹章本体遗物通用基类：
/// - 不可被事件、交易或机制丢弃/替换/融化（实现 <see cref="ILittleHornetProtectedRelic"/>）；
/// - 统一承载四色（白/红/蓝/黄）插槽数据模型：总槽位 ≤ 7，区分已解锁/锁定状态与各槽位已装备卡牌；
/// - 槽位解锁状态与装备映射通过 [SavedProperty] 持久化到存档（字符串编码，兼容原版 SavedProperties 支持的 string 类型）；
/// - 装备/卸下时自动调用 <see cref="LittleHornetWornRules.MarkEquippedCardWorn"/> / <see cref="LittleHornetWornRules.ClearEquippedCardWorn"/>
///   联动【佩戴】与局外防删牌；
/// - 预留 <see cref="UnlockNextSlot"/> 供后续「忆境记忆盒」药水解锁锁定槽位。
/// 各纹章具体总槽位配置由子类重写 *SlotTotal 常量属性；初始解锁数量由 DefaultUnlocked* 决定。
/// </summary>
public abstract class LittleHornetCrestRelic : ModRelicTemplate, ILittleHornetProtectedRelic
{
    private const char EntrySeparator = ';';
    private const char KeySeparator = '=';

    // ===== 子类可重写的槽位总配置（每个纹章总数必须 ≤ LittleHornetCrestRules.MaxSlotsPerCrest = 7）=====

    public virtual int WhiteSlotTotal => 1;

    public virtual int RedSlotTotal => 1;

    public virtual int BlueSlotTotal => 1;

    public virtual int YellowSlotTotal => 1;

    // ===== 当前纹章对应的 5 张专属牌类型（由具体纹章子类绑定；规则引擎一律按基类/当前纹章读取，不硬编码具体纹章）=====

    /// <summary>当前纹章对应的普通攻击牌类型（如猎手纹章为 HunterAttack）。</summary>
    public abstract Type AttackCardType { get; }

    /// <summary>当前纹章对应的冲刺攻击牌类型（Token 形态牌）。</summary>
    public abstract Type DashAttackType { get; }

    /// <summary>当前纹章对应的下劈牌类型。</summary>
    public abstract Type DiveCardType { get; }

    /// <summary>当前纹章对应的缚丝牌类型。</summary>
    public abstract Type BindCardType { get; }

    /// <summary>当前纹章对应的蓄力攻击牌类型（Token 形态牌）。</summary>
    public abstract Type ChargeAttackType { get; }

    /// <summary>当前纹章的【织针攻击】射程判定（默认全射程；具体纹章可覆写独立射程）。</summary>
    public virtual bool IsNeedleAttackInRange(Player? player)
    {
        return true;
    }

    /// <summary>初始默认解锁数量（获取纹章时解锁）。</summary>
    public virtual int DefaultUnlockedWhite => 1;

    public virtual int DefaultUnlockedRed => 1;

    public virtual int DefaultUnlockedBlue => 1;

    public virtual int DefaultUnlockedYellow => 1;

    /// <summary>[SavedProperty] 各颜色已解锁槽位数量编码（如 "1,1,1,1"，顺序 白/红/蓝/黄）。</summary>
    [SavedProperty]
    public string CrestUnlockedSlots { get; set; } = string.Empty;

    /// <summary>[SavedProperty] 各槽位已装备卡牌编码（如 "0:0=SILKSONG_MOD_CARD_XXX;1:0=..."）。</summary>
    [SavedProperty]
    public string CrestEquippedSlots { get; set; } = string.Empty;

    // ===== 槽位配置查询 =====

    public int GetTotalSlots(LittleHornetCrestSlotColor color)
    {
        int raw = color switch
        {
            LittleHornetCrestSlotColor.White => WhiteSlotTotal,
            LittleHornetCrestSlotColor.Red => RedSlotTotal,
            LittleHornetCrestSlotColor.Blue => BlueSlotTotal,
            LittleHornetCrestSlotColor.Yellow => YellowSlotTotal,
            _ => 0,
        };
        return Math.Clamp(raw, 0, LittleHornetCrestRules.MaxSlotsPerCrest);
    }

    public int GetDefaultUnlockedCount(LittleHornetCrestSlotColor color)
    {
        int raw = color switch
        {
            LittleHornetCrestSlotColor.White => DefaultUnlockedWhite,
            LittleHornetCrestSlotColor.Red => DefaultUnlockedRed,
            LittleHornetCrestSlotColor.Blue => DefaultUnlockedBlue,
            LittleHornetCrestSlotColor.Yellow => DefaultUnlockedYellow,
            _ => 0,
        };
        return Math.Clamp(raw, 0, GetTotalSlots(color));
    }

    public int GetUnlockedCount(LittleHornetCrestSlotColor color)
    {
        return ReadUnlockedCounts()[ToIndex(color)];
    }

    public int TotalSlotCount => LittleHornetCrestRules.SlotColors.Sum(GetTotalSlots);

    public int TotalUnlockedSlotCount => ReadUnlockedCounts().Sum();

    private static int ToIndex(LittleHornetCrestSlotColor color)
    {
        return (int)color;
    }

    private static LittleHornetCrestSlotColor FromIndex(int index)
    {
        return (LittleHornetCrestSlotColor)index;
    }

    // ===== 槽位状态读取 =====

    /// <summary>返回当前纹章全部插槽（含锁定状态与已装备卡牌 ID）的确定性快照，供 UI 与规则层消费。</summary>
    public IReadOnlyList<LittleHornetCrestSlotDescriptor> GetSlotDescriptors()
    {
        int[] unlockedCounts = ReadUnlockedCounts();
        Dictionary<(LittleHornetCrestSlotColor Color, int Index), string> equipped = ReadEquippedSlots(unlockedCounts);
        List<LittleHornetCrestSlotDescriptor> result = [];
        foreach (LittleHornetCrestSlotColor color in LittleHornetCrestRules.SlotColors)
        {
            int colorIndex = ToIndex(color);
            int total = GetTotalSlots(color);
            int unlocked = unlockedCounts[colorIndex];
            for (int slot = 0; slot < total; slot++)
            {
                bool isUnlocked = slot < unlocked;
                string? cardId = isUnlocked && equipped.TryGetValue((color, slot), out string? id) ? id : null;
                result.Add(new LittleHornetCrestSlotDescriptor
                {
                    Color = color,
                    Index = slot,
                    Unlocked = isUnlocked,
                    EquippedCardId = cardId,
                });
            }
        }

        return result;
    }

    /// <summary>读取指定槽位已装备卡牌的 ModelId Entry；空槽或锁定槽返回 null。</summary>
    public string? GetEquippedCardId(LittleHornetCrestSlotColor color, int slotIndex)
    {
        int[] unlockedCounts = ReadUnlockedCounts();
        int colorIndex = ToIndex(color);
        if (slotIndex < 0 || slotIndex >= unlockedCounts[colorIndex])
        {
            return null;
        }

        Dictionary<(LittleHornetCrestSlotColor Color, int Index), string> equipped = ReadEquippedSlots(unlockedCounts);
        return equipped.TryGetValue((color, slotIndex), out string? cardId) ? cardId : null;
    }

    /// <summary>判断指定卡牌 Id 是否已装备在当前纹章的某个槽位中。</summary>
    public bool IsCardEquipped(string? cardIdEntry)
    {
        if (string.IsNullOrEmpty(cardIdEntry))
        {
            return false;
        }

        int[] unlockedCounts = ReadUnlockedCounts();
        Dictionary<(LittleHornetCrestSlotColor Color, int Index), string> equipped = ReadEquippedSlots(unlockedCounts);
        foreach (string id in equipped.Values)
        {
            if (string.Equals(id, cardIdEntry, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>返回当前纹章已装备卡牌对应的牌组实例（按颜色/槽位确定性顺序，按牌组唯一性保证无重复）。</summary>
    public IReadOnlyList<CardModel> GetEquippedDeckCards(Player? owner)
    {
        if (owner == null)
        {
            return Array.Empty<CardModel>();
        }

        int[] unlockedCounts = ReadUnlockedCounts();
        Dictionary<(LittleHornetCrestSlotColor Color, int Index), string> equipped = ReadEquippedSlots(unlockedCounts);
        List<CardModel> result = [];
        HashSet<string> seenIds = new(StringComparer.Ordinal);
        foreach (LittleHornetCrestSlotColor color in LittleHornetCrestRules.SlotColors)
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

    // ===== 槽位解锁接口（预留「忆境记忆盒」药水调用）=====

    /// <summary>
    /// 解锁下一个锁定槽位（按 白→红→蓝→黄 的确定性顺序；可指定颜色）。
    /// 每个纹章解锁总数永不超过 <see cref="LittleHornetCrestRules.MaxSlotsPerCrest"/>（7）。
    /// </summary>
    public bool UnlockNextSlot(LittleHornetCrestSlotColor? preferredColor = null)
    {
        int[] counts = ReadUnlockedCounts();
        if (counts.Sum() >= LittleHornetCrestRules.MaxSlotsPerCrest)
        {
            return false;
        }

        IEnumerable<LittleHornetCrestSlotColor> order = preferredColor.HasValue
            ? new[] { preferredColor.Value }
            : LittleHornetCrestRules.SlotColors;
        foreach (LittleHornetCrestSlotColor color in order)
        {
            int colorIndex = ToIndex(color);
            int total = GetTotalSlots(color);
            if (counts[colorIndex] < total)
            {
                counts[colorIndex]++;
                WriteUnlockedCounts(counts);
                return true;
            }
        }

        return false;
    }

    // ===== 装牌 / 卸牌（联动【佩戴】与局外防删牌）=====

    /// <summary>
    /// 将牌组中的一张对应颜色卡牌装入指定插槽（slotIndex &lt; 0 时自动选择该颜色第一个已解锁空槽）。
    /// 成功后为目标牌附加【佩戴】关键词并持久化装备映射。
    /// </summary>
    public bool TryEquipCard(Player? owner, LittleHornetCrestSlotColor color, CardModel? card, int slotIndex = -1)
    {
        if (owner == null || card == null || !owner.Relics.Contains(this))
        {
            return false;
        }

        if (!LittleHornetCrestRules.IsCardColor(card, color))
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
        int unlocked = unlockedCounts[ToIndex(color)];
        Dictionary<(LittleHornetCrestSlotColor Color, int Index), string> equipped = ReadEquippedSlots(unlockedCounts);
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
        LittleHornetWornRules.MarkEquippedCardWorn(deckCard);
        return true;
    }

    /// <summary>卸下指定槽位的卡牌并解除其【佩戴】关键词。</summary>
    public bool TryUnequipSlot(Player? owner, LittleHornetCrestSlotColor color, int slotIndex)
    {
        if (owner == null || !owner.Relics.Contains(this))
        {
            return false;
        }

        int[] unlockedCounts = ReadUnlockedCounts();
        Dictionary<(LittleHornetCrestSlotColor Color, int Index), string> equipped = ReadEquippedSlots(unlockedCounts);
        if (!equipped.Remove((color, slotIndex), out string? cardIdEntry))
        {
            return false;
        }

        WriteEquippedSlots(equipped);
        CardModel? deckCard = FindDeckCard(owner, cardIdEntry);
        if (deckCard != null && !IsCardEquippedAnywhereInOwner(owner, cardIdEntry))
        {
            LittleHornetWornRules.ClearEquippedCardWorn(deckCard);
        }

        return true;
    }

    /// <summary>卸下当前纹章槽位中的全部卡牌（切换纹章时调用，自动解除全部【佩戴】）。</summary>
    public void UnequipAll(Player? owner)
    {
        int[] unlockedCounts = ReadUnlockedCounts();
        Dictionary<(LittleHornetCrestSlotColor Color, int Index), string> equipped = ReadEquippedSlots(unlockedCounts);
        if (equipped.Count == 0)
        {
            return;
        }

        List<string> cardIds = equipped.Values.Distinct(StringComparer.Ordinal).ToList();
        WriteEquippedSlots(new Dictionary<(LittleHornetCrestSlotColor Color, int Index), string>());
        if (owner == null)
        {
            return;
        }

        foreach (string cardId in cardIds)
        {
            CardModel? deckCard = FindDeckCard(owner, cardId);
            if (deckCard != null)
            {
                LittleHornetWornRules.ClearEquippedCardWorn(deckCard);
            }
        }
    }

    /// <summary>
    /// 同步当前纹章已装备卡牌的【佩戴】关键词：已装备牌确保带有【佩戴】，未装备的四色牌清除残留【佩戴】。
    /// 用于读档后动态关键词丢失时恢复。
    /// </summary>
    public void SyncWornKeywords(Player? owner)
    {
        if (owner == null)
        {
            return;
        }

        HashSet<string> equippedIds = new(
            ReadEquippedSlots(ReadUnlockedCounts()).Values,
            StringComparer.Ordinal);
        foreach (CardModel card in owner.Deck.Cards)
        {
            if (card == null || card is not ILittleHornetCrestSlotCard)
            {
                continue;
            }

            if (equippedIds.Contains(card.Id.Entry))
            {
                LittleHornetWornRules.MarkEquippedCardWorn(card);
            }
            else if (card is not ILittleHornetInitialCard)
            {
                LittleHornetWornRules.ClearEquippedCardWorn(card);
            }
        }
    }

    // ===== 编码与辅助 =====

    private int[] ReadUnlockedCounts()
    {
        int[] counts =
        [
            GetDefaultUnlockedCount(LittleHornetCrestSlotColor.White),
            GetDefaultUnlockedCount(LittleHornetCrestSlotColor.Red),
            GetDefaultUnlockedCount(LittleHornetCrestSlotColor.Blue),
            GetDefaultUnlockedCount(LittleHornetCrestSlotColor.Yellow),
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

            counts[i] = Math.Clamp(counts[i], 0, GetTotalSlots(FromIndex(i)));
        }

        return counts;
    }

    private void WriteUnlockedCounts(int[] counts)
    {
        int[] clamped = new int[LittleHornetCrestRules.SlotColors.Length];
        for (int i = 0; i < clamped.Length; i++)
        {
            clamped[i] = Math.Clamp(counts[i], 0, GetTotalSlots(FromIndex(i)));
        }

        if (clamped.Sum() > LittleHornetCrestRules.MaxSlotsPerCrest)
        {
            // 防御性兜底：任何配置/异常数据都不得让总解锁数超过 7。
            for (int i = clamped.Length - 1; i >= 0 && clamped.Sum() > LittleHornetCrestRules.MaxSlotsPerCrest; i--)
            {
                clamped[i] = Math.Max(0, clamped[i] - (clamped.Sum() - LittleHornetCrestRules.MaxSlotsPerCrest));
            }
        }

        CrestUnlockedSlots = string.Join(',', clamped);
    }

    private Dictionary<(LittleHornetCrestSlotColor Color, int Index), string> ReadEquippedSlots(int[] unlockedCounts)
    {
        Dictionary<(LittleHornetCrestSlotColor Color, int Index), string> equipped = [];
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
                || colorIndex >= LittleHornetCrestRules.SlotColors.Length)
            {
                continue;
            }

            LittleHornetCrestSlotColor color = FromIndex(colorIndex);
            if (slotIndex < 0 || slotIndex >= GetTotalSlots(color) || slotIndex >= unlockedCounts[colorIndex])
            {
                continue;
            }

            equipped[(color, slotIndex)] = cardId;
        }

        return equipped;
    }

    private void WriteEquippedSlots(Dictionary<(LittleHornetCrestSlotColor Color, int Index), string> equipped)
    {
        List<string> entries = [];
        foreach (LittleHornetCrestSlotColor color in LittleHornetCrestRules.SlotColors)
        {
            int colorIndex = ToIndex(color);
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

    private bool IsCardEquippedAnywhereInOwner(Player owner, string? cardIdEntry)
    {
        if (string.IsNullOrEmpty(cardIdEntry))
        {
            return false;
        }

        foreach (RelicModel relic in owner.Relics)
        {
            if (relic is LittleHornetCrestRelic crest && !ReferenceEquals(crest, this) && crest.IsCardEquipped(cardIdEntry))
            {
                return true;
            }
        }

        return false;
    }
}
