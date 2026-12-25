using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 蜕形纹章（事件 E3「阿特拉织巢·伊娃」二选一获取，<see cref="RelicRarity.Event"/>）：
/// - 受保护遗物（<see cref="IHornetProtectedRelic"/>），不可丢弃、替换、融化或交易；
/// - 在当前激活纹章之外永久追加 1 个通用蓝槽与 1 个通用黄槽（<see cref="UniversalBlueCardId"/> /
///   <see cref="UniversalYellowCardId"/> 持久化保存卡牌 ModelId）；
/// - 切换任意纹章绝不卸下，仅当牌组中彻底没有该 ModelId 副本时由 <see cref="PruneMissingDeckCards"/> 清空；
/// - 通用蓝/黄槽织入通过 <see cref="HornetCrestRules.IsModelWovenInColor"/> 与全链路织入判定统一生效。
/// </summary>
public sealed class HornetVesticrestRelic : ModRelicTemplate, IHornetProtectedRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_vesticrest";

    /// <summary>[SavedProperty] 通用蓝槽已织入的卡牌 ModelId。</summary>
    [SavedProperty]
    public string UniversalBlueCardId { get; set; } = string.Empty;

    /// <summary>[SavedProperty] 通用黄槽已织入的卡牌 ModelId。</summary>
    [SavedProperty]
    public string UniversalYellowCardId { get; set; } = string.Empty;

    public override RelicRarity Rarity => RelicRarity.Event;

    public override RelicAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicOutlineTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicIconOutlinePlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicBigIconPlaceholder));

    /// <summary>读取通用蓝/黄槽当前织入的 ModelId；白/红槽或空槽返回 null。</summary>
    public string? GetEquippedCardId(HornetSlotColor color)
    {
        string? cardId = color switch
        {
            HornetSlotColor.Blue => UniversalBlueCardId,
            HornetSlotColor.Yellow => UniversalYellowCardId,
            _ => null,
        };
        return string.IsNullOrEmpty(cardId) ? null : cardId;
    }

    /// <summary>判断指定 ModelId 是否织入通用蓝槽或通用黄槽（仅 Blue / Yellow 生效）。</summary>
    public bool IsModelWoven(HornetSlotColor color, string? cardIdEntry)
    {
        if (string.IsNullOrEmpty(cardIdEntry))
        {
            return false;
        }

        return color switch
        {
            HornetSlotColor.Blue => string.Equals(UniversalBlueCardId, cardIdEntry, StringComparison.Ordinal),
            HornetSlotColor.Yellow => string.Equals(UniversalYellowCardId, cardIdEntry, StringComparison.Ordinal),
            _ => false,
        };
    }

    /// <summary>
    /// 将牌组中一张对应颜色的卡牌按 ModelId 织入通用蓝槽或通用黄槽（仅接受 Blue / Yellow）；
    /// 槽位已有卡牌时返回 false（需先卸下）。
    /// </summary>
    public bool TryEquipCard(Player? owner, HornetSlotColor color, CardModel? card)
    {
        if (owner == null
            || card == null
            || !owner.Relics.Contains(this)
            || color is not (HornetSlotColor.Blue or HornetSlotColor.Yellow)
            || !HornetCrestRules.IsCardColor(card, color))
        {
            return false;
        }

        string cardIdEntry = card.Id.Entry;
        if (string.IsNullOrEmpty(cardIdEntry)
            || GetEquippedCardId(color) != null
            || !DeckContainsModelId(owner, cardIdEntry))
        {
            return false;
        }

        if (color == HornetSlotColor.Blue)
        {
            UniversalBlueCardId = cardIdEntry;
        }
        else
        {
            UniversalYellowCardId = cardIdEntry;
        }

        return true;
    }

    /// <summary>卸下通用蓝槽或通用黄槽的卡牌（白/红槽或空槽返回 false）。</summary>
    public bool TryUnequipSlot(HornetSlotColor color)
    {
        if (color == HornetSlotColor.Blue)
        {
            if (string.IsNullOrEmpty(UniversalBlueCardId))
            {
                return false;
            }

            UniversalBlueCardId = string.Empty;
            return true;
        }

        if (color == HornetSlotColor.Yellow)
        {
            if (string.IsNullOrEmpty(UniversalYellowCardId))
            {
                return false;
            }

            UniversalYellowCardId = string.Empty;
            return true;
        }

        return false;
    }

    /// <summary>
    /// 仅当牌组中彻底没有该 ModelId 副本时清空对应通用槽；切换纹章不会卸下通用槽。
    /// </summary>
    public void PruneMissingDeckCards(Player? owner)
    {
        if (owner == null)
        {
            return;
        }

        if (!string.IsNullOrEmpty(UniversalBlueCardId) && !DeckContainsModelId(owner, UniversalBlueCardId))
        {
            UniversalBlueCardId = string.Empty;
        }

        if (!string.IsNullOrEmpty(UniversalYellowCardId) && !DeckContainsModelId(owner, UniversalYellowCardId))
        {
            UniversalYellowCardId = string.Empty;
        }
    }

    private static bool DeckContainsModelId(Player owner, string cardIdEntry)
    {
        foreach (CardModel card in owner.Deck.Cards)
        {
            if (card != null && string.Equals(card.Id.Entry, cardIdEntry, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
