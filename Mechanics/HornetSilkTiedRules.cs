using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace SilksongMod.Mechanics;

/// <summary>
/// 大黄蜂黄色工具【蛛丝弦】的【系丝】实例标签系统（按 <see cref="CardModel"/> 实例引用双向绑定，仅本场战斗有效）：
/// - <see cref="Tie"/>：把两张手牌绑定为【系丝】伙伴（双向映射，同一张牌可拥有多名伙伴，按 List 插入顺序确定性遍历）；
/// - <see cref="HandleCardDrawnAsync"/>：由 <see cref="HornetCharacterCombatDriver.AfterCardDrawn"/> 转发——每当持有者抽到
///   任意已【系丝】的牌时，检查其全部【系丝】伙伴：伙伴当前须仍归属该玩家、未被移出战斗且位于
///   抽牌堆或弃牌堆（即不在手牌 / 打出区 / 消耗堆），且手牌未满时，自动通过
///   <see cref="CardPileCmd.Add(CardModel, PileType, CardPilePosition, AbstractModel?, bool)"/> 直接拽进手牌
///   （不是“抽牌”，不会触发再抽牌钩子）；全程以 <c>_isPulling</c> 递归守卫防止重入无限触发；
/// - <see cref="ClearForPlayer"/>：按玩家隔离清空其系丝实例映射与递归守卫（在 <see cref="Relics.WeaverSpindle"/> 的
///   <c>BeforeCombatStart</c> / <c>AfterCombatEnd</c> 调用，防止双大黄蜂互相误清与跨战斗残留）；
/// </summary>
public static class HornetSilkTiedRules
{
    /// <summary>卡牌实例 → 其全部【系丝】伙伴（引用判等，List 保持确定性插入顺序）。</summary>
    private static readonly Dictionary<CardModel, List<CardModel>> PartnersByCard =
        new(ReferenceEqualityComparer.Instance);

    /// <summary>拽牌递归守卫（按玩家 NetId 隔离）：拽入手牌期间禁止该玩家再次触发【系丝】拽牌。</summary>
    private static readonly HashSet<ulong> PullingPlayerIds = [];

    /// <summary>建立一对双向【系丝】绑定（必须为同属一名玩家、可变的战斗卡牌实例且互不相同）。</summary>
    public static bool Tie(CardModel? first, CardModel? second)
    {
        if (first == null
            || second == null
            || ReferenceEquals(first, second)
            || !first.IsMutable
            || !second.IsMutable
            || first.Owner == null
            || !ReferenceEquals(first.Owner, second.Owner))
        {
            return false;
        }

        if (!AddDirected(first, second))
        {
            return false;
        }

        AddDirected(second, first);

        if (!first.Keywords.Contains(SilkKeywords.SilkTiedKeyword))
        {
            first.AddKeyword(SilkKeywords.SilkTiedKeyword);
        }

        if (!second.Keywords.Contains(SilkKeywords.SilkTiedKeyword))
        {
            second.AddKeyword(SilkKeywords.SilkTiedKeyword);
        }

        return true;
    }

    private static bool AddDirected(CardModel from, CardModel to)
    {
        if (!PartnersByCard.TryGetValue(from, out List<CardModel>? partners))
        {
            partners = [];
            PartnersByCard[from] = partners;
        }

        foreach (CardModel existing in partners)
        {
            if (ReferenceEquals(existing, to))
            {
                return false;
            }
        }

        partners.Add(to);
        return true;
    }

    /// <summary>指定卡牌实例是否已被【系丝】绑定。</summary>
    public static bool IsTied(CardModel? card)
    {
        return card != null
               && PartnersByCard.TryGetValue(card, out List<CardModel>? partners)
               && partners.Count > 0;
    }

    /// <summary>
    /// 返回指定卡牌当前仍有效的【系丝】伙伴列表（非空、可变、同属 <c>card.Owner</c> 且未被移出战斗状态）。
    /// 非系丝或空卡返回 <see cref="Array.Empty{T}"/>。
    /// </summary>
    public static IReadOnlyList<CardModel> GetActivePartners(CardModel? card)
    {
        if (card == null || !PartnersByCard.TryGetValue(card, out List<CardModel>? partners))
        {
            return Array.Empty<CardModel>();
        }

        List<CardModel> activePartners = [];
        foreach (CardModel partner in partners)
        {
            if (partner != null
                && partner.IsMutable
                && ReferenceEquals(partner.Owner, card.Owner)
                && !partner.HasBeenRemovedFromState)
            {
                activePartners.Add(partner);
            }
        }

        return activePartners;
    }

    /// <summary>
    /// 抽到已【系丝】卡牌时的联动：把不在手牌（位于抽牌堆或弃牌堆）的一切伙伴拽进手牌。
    /// 手牌已满、伙伴已在手牌 / 打出区 / 消耗堆、或处于拽牌递归中时均直接跳过。
    /// </summary>
    public static async Task HandleCardDrawnAsync(
        PlayerChoiceContext choiceContext,
        Player? owner,
        CardModel? drawnCard)
    {
        if (owner?.Creature == null
            || drawnCard == null
            || PullingPlayerIds.Contains(owner.NetId)
            || !CombatManager.Instance.IsInProgress
            || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        if (!ReferenceEquals(drawnCard.Owner, owner)
            || !PartnersByCard.TryGetValue(drawnCard, out List<CardModel>? partners)
            || partners.Count == 0)
        {
            return;
        }

        CardPile? hand = CardPile.Get(PileType.Hand, owner);
        if (hand == null)
        {
            return;
        }

        int freeSlots = Math.Max(0, CardPile.MaxCardsInHand - hand.Cards.Count);
        if (freeSlots <= 0)
        {
            return;
        }

        List<CardModel> pullTargets = [];
        foreach (CardModel partner in partners)
        {
            if (pullTargets.Count >= freeSlots)
            {
                break;
            }

            if (partner == null
                || ReferenceEquals(partner, drawnCard)
                || !partner.IsMutable
                || !ReferenceEquals(partner.Owner, owner)
                || partner.HasBeenRemovedFromState)
            {
                continue;
            }

            PileType? partnerPileType = partner.Pile?.Type;
            if (partnerPileType != PileType.Draw && partnerPileType != PileType.Discard)
            {
                continue;
            }

            bool alreadyQueued = false;
            foreach (CardModel queued in pullTargets)
            {
                if (ReferenceEquals(queued, partner))
                {
                    alreadyQueued = true;
                    break;
                }
            }

            if (!alreadyQueued)
            {
                pullTargets.Add(partner);
            }
        }

        if (pullTargets.Count == 0)
        {
            return;
        }

        PullingPlayerIds.Add(owner.NetId);
        try
        {
            foreach (CardModel partner in pullTargets)
            {
                if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsOverOrEnding)
                {
                    break;
                }

                if (owner.Creature == null || owner.Creature.IsDead)
                {
                    break;
                }

                CardPile? currentHand = CardPile.Get(PileType.Hand, owner);
                if (currentHand == null || currentHand.Cards.Count >= CardPile.MaxCardsInHand)
                {
                    break;
                }

                PileType? partnerPileType = partner.Pile?.Type;
                if (partnerPileType != PileType.Draw && partnerPileType != PileType.Discard)
                {
                    continue;
                }

                await CardPileCmd.Add(partner, PileType.Hand);
            }
        }
        finally
        {
            PullingPlayerIds.Remove(owner.NetId);
        }
    }

    /// <summary>
    /// 按玩家隔离清理：仅移除 <c>card.Owner == player</c> 的系丝键与拽牌递归守卫，
    /// 双大黄蜂联机时绝不清除其他队友的系丝映射。
    /// </summary>
    public static void ClearForPlayer(Player? player)
    {
        if (player == null)
        {
            return;
        }

        PullingPlayerIds.Remove(player.NetId);
        List<CardModel> keysToRemove = [];
        HashSet<CardModel> cardsToClear = new(ReferenceEqualityComparer.Instance);
        foreach (KeyValuePair<CardModel, List<CardModel>> pair in PartnersByCard)
        {
            if (pair.Key != null && ReferenceEquals(pair.Key.Owner, player))
            {
                keysToRemove.Add(pair.Key);
                cardsToClear.Add(pair.Key);
                foreach (CardModel partner in pair.Value)
                {
                    if (partner != null)
                    {
                        cardsToClear.Add(partner);
                    }
                }
            }
        }

        foreach (CardModel card in cardsToClear)
        {
            RemoveTiedKeyword(card);
        }

        foreach (CardModel key in keysToRemove)
        {
            PartnersByCard.Remove(key);
        }
    }

    /// <summary>清空全部【系丝】实例映射与递归守卫（战斗开始 / 结束时调用）。</summary>
    public static void ClearAll()
    {
        HashSet<CardModel> cardsToClear = new(ReferenceEqualityComparer.Instance);
        foreach (KeyValuePair<CardModel, List<CardModel>> pair in PartnersByCard)
        {
            if (pair.Key != null)
            {
                cardsToClear.Add(pair.Key);
            }

            foreach (CardModel partner in pair.Value)
            {
                if (partner != null)
                {
                    cardsToClear.Add(partner);
                }
            }
        }

        foreach (CardModel card in cardsToClear)
        {
            RemoveTiedKeyword(card);
        }

        PartnersByCard.Clear();
        PullingPlayerIds.Clear();
    }

    private static void RemoveTiedKeyword(CardModel? card)
    {
        if (card == null || !card.IsMutable)
        {
            return;
        }

        if (card.Keywords.Contains(SilkKeywords.SilkTiedKeyword))
        {
            card.RemoveKeyword(SilkKeywords.SilkTiedKeyword);
        }
    }
}
