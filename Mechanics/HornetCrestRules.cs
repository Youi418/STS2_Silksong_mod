using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Cards;
using SilksongMod.Relics;

namespace SilksongMod.Mechanics;

/// <summary>大黄蜂（Hornet）四色【织入】插槽颜色（白=灵丝技能、红=红工具、蓝=蓝工具、黄=黄工具）。</summary>
public enum HornetSlotColor
{
    White = 0,
    Red = 1,
    Blue = 2,
    Yellow = 3,
}

/// <summary>
/// 四色【织入】候选卡标记接口：后续白/红/蓝/黄正式卡牌实现本接口以声明所属颜色。
/// 仅实现本接口的牌可被装入对应颜色槽位；`[纹章]缚丝`不实现本接口，天然不可插入白槽。
/// </summary>
public interface IHornetSlotCard
{
    HornetSlotColor SlotColor { get; }
}

/// <summary>受保护遗物标记接口：{{织者纺锤}}与所有大黄蜂纹章遗物不可被丢弃/替换/融化/交易。</summary>
public interface IHornetProtectedRelic
{
}

/// <summary>锁定牌组卡标记接口：`[纹章]缚丝`局外不可删除、不可变形。</summary>
public interface IHornetLockedDeckCard
{
}

/// <summary>
/// 大黄蜂（Hornet）纹章与四色【织入】插槽通用规则入口：
/// - 同名共享：【织入】仅按卡牌 ModelId（<c>card.Id.Entry</c>）查询当前激活纹章的已织入集合，
///   牌库中所有同名牌与战斗内临时复制副本自动共享；
/// - 独立于原版附魔：绝不读写 <c>CardModel.Enchantment</c> 来实现【织入】；
/// - 分纹章独立记忆：切换纹章不清空旧纹章槽位记录，切回自动恢复，仅剔除牌组中已无副本的 ModelId；
/// - 跨纹章替换牌组核心牌时完整继承升级等级与原版附魔。
/// </summary>
public static class HornetCrestRules
{
    /// <summary>单个纹章的总插槽上限。</summary>
    public const int MaxSlotsPerCrest = 7;

    /// <summary>四色固定枚举顺序（确定性顺序）。</summary>
    public static readonly HornetSlotColor[] SlotColors =
    [
        HornetSlotColor.White,
        HornetSlotColor.Red,
        HornetSlotColor.Blue,
        HornetSlotColor.Yellow,
    ];

    private static int _internalCrestDeckSwapDepth;

    /// <summary>
    /// 内部先古升级替换守卫（织者纺锤 → 织者圣纺锤）：仅在该异步替换窗口内放行受保护遗物的 RelicCmd.Remove，
    /// 确保原 Replace 被拦截后仍能先移除旧遗物再无重复地授予升级版。
    /// </summary>
    internal static bool IsInternalAncientUpgradeActive { get; private set; }

    /// <summary>设置内部先古升级替换守卫（仅供替换补丁在 try...finally 中调用）。</summary>
    internal static void SetInternalAncientUpgradeActive(bool active)
    {
        IsInternalAncientUpgradeActive = active;
    }

    /// <summary>内部白名单守卫：切换纹章替换牌组核心牌期间为 true。</summary>
    public static bool IsInternalCrestDeckSwapActive => _internalCrestDeckSwapDepth > 0;

    /// <summary>在内部白名单守卫内执行动作（绕过锁定牌防删/防变形拦截）。</summary>
    public static void RunInternalCrestDeckSwap(Action action)
    {
        _internalCrestDeckSwapDepth++;
        try
        {
            action();
        }
        finally
        {
            _internalCrestDeckSwapDepth = Math.Max(0, _internalCrestDeckSwapDepth - 1);
        }
    }

    /// <summary>是否为新「大黄蜂（Hornet）」角色玩家（持有{{织者纺锤}}或角色本体为 Hornet）。</summary>
    public static bool IsHornetPlayer(Player? player)
    {
        return player != null
               && (SilksongCharacterHelpers.IsHornetCharacter(player.Character)
                   || player.GetRelic<WeaverSpindle>() != null);
    }

    /// <summary>
    /// 当前是否应彻底关闭大黄蜂全部专属事件与首战【畸芽】：
    /// - RitsuLib 设置「联机精简模式」开启时为 true；
    /// - 或本局任意大黄蜂玩家持有的【织者纺锤】已置位持久属性 <see cref="WeaverSpindle.EventsDisabledInRun"/>。
    /// </summary>
    public static bool AreHornetEventsDisabled(IRunState? runState)
    {
        if (SilksongModSettings.CoopLiteMode)
        {
            return true;
        }

        if (runState?.Players == null)
        {
            return false;
        }

        foreach (Player player in runState.Players)
        {
            if (player == null || !IsHornetPlayer(player))
            {
                continue;
            }

            WeaverSpindle? spindle = player.GetRelic<WeaverSpindle>();
            if (spindle != null && spindle.EventsDisabledInRun)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>读取卡牌声明的四色插槽颜色；非四色牌返回 null。</summary>
    public static HornetSlotColor? GetCardSlotColor(CardModel? card)
    {
        return card is IHornetSlotCard slotCard ? slotCard.SlotColor : null;
    }

    /// <summary>判断卡牌是否可为指定颜色插槽的装备候选（颜色匹配且非诅咒/状态牌）。</summary>
    public static bool IsCardColor(CardModel? card, HornetSlotColor color)
    {
        if (card == null || card.Type is CardType.Curse or CardType.Status)
        {
            return false;
        }

        return GetCardSlotColor(card) == color;
    }

    /// <summary>该遗物是否为大黄蜂受保护遗物（织者纺锤 / 任意纹章本体遗物）。</summary>
    public static bool IsProtectedRelic(RelicModel? relic)
    {
        return relic is IHornetProtectedRelic;
    }

    /// <summary>卡牌是否为局外不可删除/不可变形的锁定牌组卡（`[纹章]缚丝`）。</summary>
    public static bool IsLockedDeckCard(CardModel? card)
    {
        return card is IHornetLockedDeckCard;
    }

    /// <summary>
    /// 卡牌是否为白卡池「灵丝技能」（<see cref="HornetSilkSkillCard"/>）：
    /// 为后续萨满 +40%、伏特丝、蚤母卵、符文之怒引爆预留统一判定入口。
    /// </summary>
    public static bool IsSilkSkillCard(CardModel? card)
    {
        return card is HornetSilkSkillCard;
    }

    /// <summary>卡牌是否为红色工具（<see cref="Cards.HornetRedToolCard"/>），用于全局限定「不受力量加成」等规则。</summary>
    public static bool IsRedToolCard(CardModel? card)
    {
        return card is HornetRedToolCard;
    }

    /// <summary>
    /// 卡牌是否为单体【织针】攻击牌（供【长爪】等溅射 / 联动判定）：
    /// 攻击牌 + 单体敌人目标（<see cref="TargetType.AnyEnemy"/>）+ 带【织针】关键词，
    /// 并明确排除所有【蓄力斩】（<see cref="HornetCrestChargeSlashCard"/>）。
    /// </summary>
    public static bool IsNeedleAttackCard(CardModel? card)
    {
        return card != null
               && card.Type == CardType.Attack
               && card.TargetType == TargetType.AnyEnemy
               && SilkKeywords.IsHornetNeedle(card)
               && card is not HornetCrestChargeSlashCard;
    }

    /// <summary>卡牌是否为蓝色工具（<see cref="Cards.HornetBlueToolCard"/>），用于蓝槽【织入】等规则判定。</summary>
    public static bool IsBlueToolCard(CardModel? card)
    {
        return card is HornetBlueToolCard;
    }

    /// <summary>卡牌是否为黄色工具（<see cref="Cards.HornetYellowToolCard"/>），用于黄槽【织入】与【登极握爪】等规则判定。</summary>
    public static bool IsYellowToolCard(CardModel? card)
    {
        return card is HornetYellowToolCard;
    }

    /// <summary>获取玩家持有的当前激活纹章遗物；优先走织者纺锤 O(1) 缓存，避免高频费用/关键词钩子重复扫遗物列表。</summary>
    public static HornetCrestRelic? GetActiveCrest(Player? player)
    {
        if (player == null)
        {
            return null;
        }

        WeaverSpindle? spindle = player.GetRelic<WeaverSpindle>();
        if (spindle != null)
        {
            return spindle.ResolveActiveCrestCached(player);
        }

        HornetCrestRelic? fallback = null;
        foreach (RelicModel relic in player.Relics)
        {
            if (relic is HornetCrestRelic crest)
            {
                if (crest is HornetHunterCrest)
                {
                    return crest;
                }

                fallback ??= crest;
            }
        }

        return fallback;
    }

    /// <summary>
    /// 判断指定 ModelId 是否已【织入】当前激活纹章的指定颜色槽位，或（蓝/黄槽）织入蜕形纹章通用槽。
    /// 牌库中同名牌与战斗内临时副本拥有相同 ModelId，自动继承同一【织入】效果。
    /// 读取蜕形纹章通用槽时不因 <c>IsMelted</c> 或遗物禁用状态拦截，确保已织入牌强化在 Boss 禁用遗物时仍生效。
    /// </summary>
    public static bool IsModelWovenInColor(Player? player, HornetSlotColor color, string? cardIdEntry)
    {
        if (player == null || string.IsNullOrEmpty(cardIdEntry))
        {
            return false;
        }

        HornetCrestRelic? crest = GetActiveCrest(player);
        if (crest != null && crest.IsModelWoven(color, cardIdEntry))
        {
            return true;
        }

        return (color is HornetSlotColor.Blue or HornetSlotColor.Yellow)
               && player.GetRelic<HornetVesticrestRelic>() is HornetVesticrestRelic vesticrest
               && vesticrest.IsModelWoven(color, cardIdEntry);
    }

    /// <summary>
    /// 判断卡牌是否已【织入】当前激活纹章或蜕形纹章通用槽的指定颜色槽位（按 ModelId 同名共享）。
    /// </summary>
    public static bool IsCardWovenInColor(Player? player, CardModel? card, HornetSlotColor color)
    {
        return player != null && card != null && IsModelWovenInColor(player, color, card.Id.Entry);
    }

    /// <summary>
    /// 该卡是否为可吃猎手【专注】独立增伤乘区的牌：
    /// 带【织针】词条的攻击牌，或任意【蓄力斩】形态牌（任何状态下均生效）。
    /// </summary>
    public static bool IsFocusBoostedCard(CardModel? card)
    {
        return card != null
               && card.Type == CardType.Attack
               && (SilkKeywords.IsHornetNeedle(card) || card is HornetCrestChargeSlashCard);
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

    /// <summary>
    /// 切换纹章时局外替换牌组中的 `[旧纹章]攻击`、`[旧纹章]缚丝`（以及未来蓄力斩）为新纹章对应卡牌：
    /// - 保留原牌组位置，不产生重复牌；
    /// - 按原牌 CurrentUpgradeLevel 循环调用 UpgradeInternal() 完整继承升级；
    /// - 原牌带有原版附魔时克隆附魔并 EnchantInternal + ModifyCard() 完整继承。
    /// </summary>
    public static void ReplaceCrestDeckCards(Player? owner, HornetCrestRelic? oldCrest, HornetCrestRelic? newCrest)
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
            if (card is HornetCrestAttackCard && card.GetType() == oldCrest.AttackCardType)
            {
                newType = newCrest.AttackCardType;
            }
            else if (card is HornetCrestBindCard && card.GetType() == oldCrest.BindCardType)
            {
                newType = newCrest.BindCardType;
            }
            else if (oldCrest.ChargeAttackCardType != null
                     && card.GetType() == oldCrest.ChargeAttackCardType
                     && newCrest.ChargeAttackCardType != null)
            {
                newType = newCrest.ChargeAttackCardType;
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

        RunInternalCrestDeckSwap(() =>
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

                int upgradeLevel = oldCard.CurrentUpgradeLevel;
                EnchantmentModel? oldEnchantment = oldCard.Enchantment;
                int oldEnchantmentAmount = oldEnchantment?.Amount ?? 0;

                deck.RemoveInternal(oldCard);
                oldCard.RemoveFromState();
                runState.RemoveCard(oldCard);

                CardModel replacement = runState.CreateCard(canonical, owner);
                for (int i = 0; i < upgradeLevel; i++)
                {
                    replacement.UpgradeInternal();
                }

                if (oldEnchantment != null)
                {
                    EnchantmentModel clonedEnchantment = (EnchantmentModel)oldEnchantment.ClonePreservingMutability();
                    replacement.EnchantInternal(clonedEnchantment, oldEnchantmentAmount);
                    clonedEnchantment.ModifyCard();
                }

                deck.AddInternal(replacement, index);
            }
        });
    }

    /// <summary>
    /// 同步玩家所有大黄蜂纹章的显示状态（激活=Active，其余=Disabled），
    /// 并清理各纹章槽位中牌组已无任何副本的 ModelId 记录（含读档/新建局后恢复）。
    /// <para>
    /// 注意：本方法会修改持久/联机校验状态（槽位解锁、灰槽计数、牌组剔除、织者圣纺锤【佩戴】词条等），
    /// <b>仅允许在全端确定性同步路径调用</b>（如 <see cref="HornetCrestSyncAction"/>、事件选项、
    /// <c>AfterObtained</c>、<c>NRelicInventory.Initialize</c>、战斗钩子）；
    /// <b>严禁本地 UI 直接调用</b>，本地界面请改用 <see cref="RefreshPlayerCrestVisuals"/>。
    /// </para>
    /// </summary>
    public static void SyncPlayerCrestState(Player? player)
    {
        if (player == null || !IsHornetPlayer(player))
        {
            return;
        }

        WeaverSpindle? spindle = player.GetRelic<WeaverSpindle>();
        spindle?.InvalidateActiveCrestCache();
        Type activeType = spindle != null ? spindle.ActiveCrestType : typeof(HornetHunterCrest);
        bool unlockAllByEva = spindle?.AllCrestSlotsUnlockedByEva == true;
        int autoUnlocked = 0;
        foreach (RelicModel relic in player.Relics)
        {
            if (relic is not HornetCrestRelic crest)
            {
                continue;
            }

            crest.Status = crest.GetType() == activeType ? RelicStatus.Active : RelicStatus.Disabled;
            if (unlockAllByEva)
            {
                autoUnlocked += crest.UnlockAllRemainingSlots();
            }

            crest.PruneMissingDeckCards(player);
            crest.RefreshSlotDynamicVars();
        }

        if (spindle != null && autoUnlocked > 0)
        {
            spindle.TotalUnlockedGreySlots += autoUnlocked;
        }

        if (spindle is HornetUpgradedWeaverSpindle)
        {
            HornetUpgradedWeaverSpindle.ApplyWornKeywordsToDeckBinds(player);
        }

        player.GetRelic<HornetVesticrestRelic>()?.PruneMissingDeckCards(player);
        HornetCrestRelicVisuals.RefreshTopBarInventory(player);
    }

    /// <summary>
    /// 纯只读表现层刷新：仅更新纹章激活状态与槽位动态变量、刷新顶栏库存显示，不修改任何持久/联机校验状态。
    /// 适用于本地 UI（如 <c>HornetCrestMenu.Open</c>、<c>HornetCrestOverlay.Begin / RefreshAllData</c>）；
    /// 严禁调用 <see cref="HornetCrestRelic.UnlockAllRemainingSlots"/>、修改 <c>TotalUnlockedGreySlots</c>、
    /// <see cref="HornetCrestRelic.PruneMissingDeckCards"/> 或
    /// <see cref="HornetUpgradedWeaverSpindle.ApplyWornKeywordsToDeckBinds"/> 等会修改持久状态的逻辑。
    /// </summary>
    public static void RefreshPlayerCrestVisuals(Player? player)
    {
        if (player == null || !IsHornetPlayer(player))
        {
            return;
        }

        WeaverSpindle? spindle = player.GetRelic<WeaverSpindle>();
        spindle?.InvalidateActiveCrestCache();
        Type activeType = spindle != null ? spindle.ActiveCrestType : typeof(HornetHunterCrest);
        foreach (RelicModel relic in player.Relics)
        {
            if (relic is not HornetCrestRelic crest)
            {
                continue;
            }

            crest.Status = crest.GetType() == activeType ? RelicStatus.Active : RelicStatus.Disabled;
            crest.RefreshSlotDynamicVars();
        }

        HornetCrestRelicVisuals.RefreshTopBarInventory(player);
    }
}
