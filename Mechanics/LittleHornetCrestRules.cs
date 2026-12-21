using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Cards;
using SilksongMod.Relics;

namespace SilksongMod.Mechanics;

/// <summary>纹章专属 5 张牌的分类（规则引擎按当前激活纹章动态取类型，不硬编码具体纹章）。</summary>
public enum LittleHornetCrestCardKind
{
    Attack = 0,
    DashAttack = 1,
    Dive = 2,
    Bind = 3,
    ChargeAttack = 4,
}

/// <summary>纹章四色插槽颜色（白=法术、红=红工具、蓝=蓝工具、黄=黄工具）。</summary>
public enum LittleHornetCrestSlotColor
{
    White = 0,
    Red = 1,
    Blue = 2,
    Yellow = 3,
}

/// <summary>
/// 四色卡牌标记接口：后续白/红/蓝/黄正式卡牌实现此接口以声明所属插槽颜色。
/// 仅实现此接口的牌可被装入对应颜色插槽；装入后自动获得【佩戴】，卸下后解除。
/// </summary>
public interface ILittleHornetCrestSlotCard
{
    LittleHornetCrestSlotColor CrestSlotColor { get; }
}

/// <summary>受保护遗物标记接口：大黄蜂遗物与所有纹章本体遗物不可被事件、交易或任何机制丢弃/替换/融化。</summary>
public interface ILittleHornetProtectedRelic
{
}

/// <summary>单个纹章插槽的只读状态描述（供 UI 与规则层复用）。</summary>
public sealed class LittleHornetCrestSlotDescriptor
{
    public LittleHornetCrestSlotColor Color { get; init; }

    /// <summary>同颜色内的 0 起始槽位序号。</summary>
    public int Index { get; init; }

    public bool Unlocked { get; init; }

    /// <summary>已装备卡牌的 ModelId Entry；空槽或锁定槽为 null。</summary>
    public string? EquippedCardId { get; init; }

    public bool IsEmpty => string.IsNullOrEmpty(EquippedCardId);
}

/// <summary>
/// 纹章与四色插槽通用规则入口（颜色判定、受保护遗物判定等），
/// 与具体槽位数据模型（<see cref="LittleHornetCrestRelic"/>）分离。
/// </summary>
public static class LittleHornetCrestRules
{
    /// <summary>单个纹章的总插槽上限（任何遗物/卡牌均不可突破）。</summary>
    public const int MaxSlotsPerCrest = 7;

    /// <summary>四色固定枚举顺序（确定性顺序，用于解锁与 UI 展示）。</summary>
    public static readonly LittleHornetCrestSlotColor[] SlotColors =
    [
        LittleHornetCrestSlotColor.White,
        LittleHornetCrestSlotColor.Red,
        LittleHornetCrestSlotColor.Blue,
        LittleHornetCrestSlotColor.Yellow,
    ];

    /// <summary>读取卡牌声明的四色插槽颜色；非四色牌返回 null。</summary>
    public static LittleHornetCrestSlotColor? GetCardSlotColor(CardModel? card)
    {
        return card is ILittleHornetCrestSlotCard slotCard ? slotCard.CrestSlotColor : null;
    }

    /// <summary>判断卡牌是否可为指定颜色插槽的装备候选（四色标记匹配且非诅咒/状态牌）。</summary>
    public static bool IsCardColor(CardModel? card, LittleHornetCrestSlotColor color)
    {
        if (card == null || card.Type is CardType.Curse or CardType.Status)
        {
            return false;
        }

        return GetCardSlotColor(card) == color;
    }

    /// <summary>该遗物是否为大黄蜂受保护遗物（大黄蜂遗物 / 任意纹章本体遗物）。</summary>
    public static bool IsProtectedRelic(RelicModel? relic)
    {
        return relic is ILittleHornetProtectedRelic;
    }

    /// <summary>获取玩家持有的当前激活纹章遗物；没有则返回 null。</summary>
    public static LittleHornetCrestRelic? GetActiveCrest(Player? player)
    {
        if (player == null)
        {
            return null;
        }

        LittleHornetStarterRelic? starter = player.GetRelic<LittleHornetStarterRelic>();
        Type activeType = starter != null ? starter.ActiveCrestType : typeof(HunterCrest);
        foreach (RelicModel relic in player.Relics)
        {
            if (relic is LittleHornetCrestRelic crest && crest.GetType() == activeType)
            {
                return crest;
            }
        }

        return player.Relics.OfType<LittleHornetCrestRelic>().FirstOrDefault();
    }

    /// <summary>读取纹章对应的专属牌类型。</summary>
    public static Type GetCrestCardType(LittleHornetCrestRelic? crest, LittleHornetCrestCardKind kind)
    {
        if (crest == null)
        {
            return typeof(LittleHornetCrestAttackCard);
        }

        return kind switch
        {
            LittleHornetCrestCardKind.Attack => crest.AttackCardType,
            LittleHornetCrestCardKind.DashAttack => crest.DashAttackType,
            LittleHornetCrestCardKind.Dive => crest.DiveCardType,
            LittleHornetCrestCardKind.Bind => crest.BindCardType,
            LittleHornetCrestCardKind.ChargeAttack => crest.ChargeAttackType,
            _ => crest.AttackCardType,
        };
    }

    /// <summary>读取当前激活纹章对应分类的专属牌类型；无纹章时返回 null。</summary>
    public static Type? GetActiveCardType(Player? player, LittleHornetCrestCardKind kind)
    {
        LittleHornetCrestRelic? crest = GetActiveCrest(player);
        return crest == null ? null : GetCrestCardType(crest, kind);
    }

    /// <summary>按类型查找 ModelDb 中的规范（不可变）卡牌模板。</summary>
    public static CardModel? GetCanonicalCardForType(Type? cardType)
    {
        if (cardType == null)
        {
            return null;
        }

        return ModelDb.AllCards.FirstOrDefault(card => card != null && card.GetType() == cardType && card.IsCanonical);
    }

    /// <summary>读取当前激活纹章对应分类的规范卡牌模板。</summary>
    public static CardModel? GetActiveCanonicalCard(Player? player, LittleHornetCrestCardKind kind)
    {
        return GetCanonicalCardForType(GetActiveCardType(player, kind));
    }

    /// <summary>按当前激活纹章创建对应分类的可变卡牌实例；无法解析时返回 null。</summary>
    public static CardModel? CreateActiveCrestCard(ICombatState? combatState, Player owner, LittleHornetCrestCardKind kind)
    {
        if (combatState == null || owner == null)
        {
            return null;
        }

        CardModel? canonical = GetActiveCanonicalCard(owner, kind);
        return canonical == null ? null : combatState.CreateCard(canonical, owner);
    }

    /// <summary>
    /// 切换纹章时局外替换牌组中的 3 张核心专属牌（普通攻击、下劈、缚丝）为新纹章对应牌。
    /// 在内部白名单守卫内直接操作牌组，绕过【佩戴】防删/防变形、卡池锁定与牌组唯一性拦截；
    /// 保留原牌组位置，确保不留旧纹章残牌、不产生重复牌。
    /// </summary>
    public static void ReplaceCrestCoreDeckCards(Player? owner, LittleHornetCrestRelic? oldCrest, LittleHornetCrestRelic? newCrest)
    {
        if (owner == null || oldCrest == null || newCrest == null || ReferenceEquals(oldCrest, newCrest))
        {
            return;
        }

        IRunState? runState = owner.RunState;
        CardPile deck = owner.Deck;
        List<(CardModel OldCard, Type NewType)> replacements = [];
        foreach (CardModel card in deck.Cards)
        {
            if (card == null)
            {
                continue;
            }

            Type? newType = null;
            if (card is LittleHornetCrestAttackCard && card.GetType() == oldCrest.AttackCardType)
            {
                newType = newCrest.AttackCardType;
            }
            else if (card is LittleHornetCrestDiveCard && card.GetType() == oldCrest.DiveCardType)
            {
                newType = newCrest.DiveCardType;
            }
            else if (card is LittleHornetCrestBindCard && card.GetType() == oldCrest.BindCardType)
            {
                newType = newCrest.BindCardType;
            }

            if (newType != null && card.GetType() != newType)
            {
                replacements.Add((card, newType));
            }
        }

        if (replacements.Count == 0)
        {
            return;
        }

        LittleHornetWornRules.RunInternalCrestDeckSwap(() =>
        {
            foreach ((CardModel oldCard, Type newType) in replacements)
            {
                int index = -1;
                for (int i = 0; i < deck.Cards.Count; i++)
                {
                    if (ReferenceEquals(deck.Cards[i], oldCard))
                    {
                        index = i;
                        break;
                    }
                }

                if (index < 0)
                {
                    continue;
                }

                CardModel? canonical = GetCanonicalCardForType(newType);
                if (canonical == null || runState == null)
                {
                    Log.Warn($"[SilksongMod] 切换纹章替换牌组核心牌失败：未找到目标原型 {newType.Name}");
                    continue;
                }

                bool alreadyHasTarget = deck.Cards.Any(card => card != null
                                                              && !ReferenceEquals(card, oldCard)
                                                              && card.GetType() == newType);
                deck.RemoveInternal(oldCard);
                oldCard.RemoveFromState();
                runState.RemoveCard(oldCard);

                if (alreadyHasTarget)
                {
                    continue;
                }

                CardModel replacement = runState.CreateCard(canonical, owner);
                deck.AddInternal(replacement, index);
            }
        });
    }

    /// <summary>
    /// 同步玩家所有纹章遗物的显示状态（激活=正常，未激活=禁用/变灰）与当前激活纹章的【佩戴】关键词：
    /// 在新建/读档后 UI 初始化、战斗开始以及右键菜单打开前调用，确保存档读回后的动态关键词与状态一致。
    /// </summary>
    public static void SyncPlayerCrestState(Player? player)
    {
        if (player == null || !LittleHornetRules.IsLittleHornetPlayer(player))
        {
            return;
        }

        LittleHornetStarterRelic? starter = player.GetRelic<LittleHornetStarterRelic>();
        Type activeType = starter != null ? starter.ActiveCrestType : typeof(HunterCrest);
        LittleHornetCrestRelic? activeCrest = null;
        foreach (RelicModel relic in player.Relics)
        {
            if (relic is not LittleHornetCrestRelic crest)
            {
                continue;
            }

            bool isActive = crest.GetType() == activeType;
            crest.Status = isActive ? MegaCrit.Sts2.Core.Entities.Relics.RelicStatus.Normal
                                    : MegaCrit.Sts2.Core.Entities.Relics.RelicStatus.Disabled;
            if (isActive)
            {
                activeCrest = crest;
            }
        }

        activeCrest?.SyncWornKeywords(player);
    }
}
