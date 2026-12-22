using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using SilksongMod.UI;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Interactions.RightClick;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂（Hornet）总控初始遗物【织者纺锤】：
/// - 不可丢弃/替换/融化/交易（<see cref="IHornetProtectedRelic"/>）；
/// - 非战斗时间右键打开 <see cref="HornetCrestMenu"/> 切换纹章与装卸四色【织入】插槽（战斗/事件战斗中严禁打开并弹 Toast）；
/// - 承接大黄蜂全局战斗钩子：
///   1. 【织针】产丝（含重放）、猎手专注叠层、缚丝双倍专注消费、黄槽【织入】额外抽 1；
///   2. 穿盾受击底线：单段 20 上限 + 单敌单行动第 4 段起穿盾免疫；
///   3. 任意来源实际掉血 &gt; 0 清零猎手专注；
///   4. 白槽【织入】能量费 -1（最低 0）与灵丝费 -1（最低 1，经 RitsuLib 次级资源费用钩子统一作用于卡面角标/可打出判定/实际扣丝）；
///   5. 蓝槽【织入】：能力牌获得【固有】，技能/攻击牌获得【保留】；
/// - 战斗开始/结束重置灵丝、清理追踪计数并同步纹章状态与猎手专注 Power；
/// - 贴图优先 silksong_mod_relic_weaver_spindle.png，缺图时回退复用现有 silksong_mod_relic_hornet_starter_relic.png（零复制）。
/// </summary>
public sealed class WeaverSpindle : ModRelicTemplate, IHornetProtectedRelic, IModRightClickableRelic, ISecondaryResourceHookListener
{
    private const string AssetFileStem = "silksong_mod_relic_weaver_spindle";

    /// <summary>织者纺锤缺图时回退复用的现有资源（零复制）。</summary>
    private const string FallbackAssetFileStem = "silksong_mod_relic_hornet_starter_relic";

    public override RelicRarity Rarity => RelicRarity.Starter;

    public override RelicAssetProfile AssetProfile => new(
        ResolveTexture(SilksongAssetPaths.RelicTexture(AssetFileStem), SilksongAssetPaths.VanillaRelicIconPlaceholder),
        ResolveTexture(SilksongAssetPaths.RelicOutlineTexture(AssetFileStem), SilksongAssetPaths.VanillaRelicIconOutlinePlaceholder),
        ResolveTexture(SilksongAssetPaths.RelicTexture(AssetFileStem), SilksongAssetPaths.VanillaRelicBigIconPlaceholder));

    private static string ResolveTexture(string primaryPath, string vanillaPlaceholder)
    {
        string existingFallback = SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(FallbackAssetFileStem),
            vanillaPlaceholder);
        return SilksongAssetPaths.ExistsOrPlaceholder(primaryPath, existingFallback);
    }

    /// <summary>[SavedProperty] 当前激活纹章的 ModelId Entry；空字符串默认指向猎手纹章。</summary>
    [SavedProperty]
    public string ActiveCrestId { get; set; } = string.Empty;

    /// <summary>当前激活纹章类型：优先按 <see cref="ActiveCrestId"/> 在玩家持有的纹章遗物中解析，失效时回退猎手纹章。</summary>
    public Type ActiveCrestType
    {
        get
        {
            if (string.IsNullOrEmpty(ActiveCrestId) || !base.IsMutable)
            {
                return typeof(HornetHunterCrest);
            }

            Player? owner = base.Owner;
            if (owner != null)
            {
                foreach (RelicModel relic in owner.Relics)
                {
                    if (relic is HornetCrestRelic && string.Equals(relic.Id.Entry, ActiveCrestId, StringComparison.Ordinal))
                    {
                        return relic.GetType();
                    }
                }
            }

            return typeof(HornetHunterCrest);
        }
    }

    // ===== 全局战斗钩子 =====

    /// <summary>
    /// 出牌后结算：
    /// - 【织针】攻击牌获得 1 点灵丝（含重放；多段按牌计）；
    /// - 猎手纹章激活时，每打出 1 张【织针】攻击牌专注 +1 并同步 Power；
    /// - 猎手缚丝赋予的“下张攻击牌双倍专注倍率”在本回合下次打出攻击牌后消耗；
    /// - 黄槽【织入】牌额外抽 1 张牌。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null || cardPlay?.Card == null || cardPlay.Player != base.Owner)
        {
            return;
        }

        CardModel card = cardPlay.Card;
        bool isNeedleAttack = card.Type == CardType.Attack && SilkKeywords.IsHornetNeedle(card);

        if (isNeedleAttack)
        {
            await SilkResource.GainSilk(base.Owner, SilkResource.NeedleAttackSilkGain, card);
        }

        if (isNeedleAttack && HornetHunterFocusRules.GetActiveHunterCrest(base.Owner) != null)
        {
            await HornetHunterFocusRules.AddFocusHitAsync(base.Owner, card);
        }

        if (card.Type == CardType.Attack && HornetHunterFocusRules.IsDoubleFocusPending(base.Owner))
        {
            HornetHunterFocusRules.ConsumeDoubleFocus(base.Owner);
        }

        if (HornetCrestRules.IsCardWovenInColor(base.Owner, card, HornetSlotColor.Yellow))
        {
            await CardPileCmd.Draw(choiceContext, 1m, base.Owner);
        }
    }

    /// <summary>
    /// 穿盾受击底线（纯只读，不修改任何状态）：
    /// 先正常结算格挡，仅对实际穿盾待扣生命值生效；
    /// 敌方攻击伤害中，该敌人本次行动已造成 3 段穿盾扣血后，第 4 段起返回 0（免疫）；
    /// 否则单段穿盾掉血至多 20 点。战斗外事件扣血不封顶。
    /// </summary>
    public override decimal ModifyHpLostAfterOstyLate(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        if (!CombatManager.Instance.IsInProgress
            || base.Owner?.Creature == null
            || target != base.Owner.Creature
            || amount <= 0m)
        {
            return amount;
        }

        if (HornetCombatRules.IsEnemyAttackDamage(dealer, props)
            && HornetCombatRules.GetEnemyUnblockedHitCount(base.Owner, dealer) >= HornetCombatRules.MaxEnemyUnblockedHitsPerMove)
        {
            return 0m;
        }

        return Math.Min(amount, HornetCombatRules.MaxUnblockedHpLossPerHit);
    }

    /// <summary>
    /// 实际受到伤害后：
    /// - 敌方攻击造成实际穿盾扣血（UnblockedDamage &gt; 0）时登记 1 段穿盾计数；
    /// - 任意来源实际掉血 &gt; 0 立即清零猎手专注并移除可见 Power（无血量阈值）。
    /// </summary>
    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (base.Owner?.Creature == null
            || target != base.Owner.Creature
            || result == null
            || result.UnblockedDamage <= 0)
        {
            return Task.CompletedTask;
        }

        if (HornetCombatRules.IsEnemyAttackDamage(dealer, props))
        {
            HornetCombatRules.RecordEnemyUnblockedHit(base.Owner, dealer);
        }

        return HornetHunterFocusRules.ClearFocusAsync(base.Owner, cardSource);
    }

    /// <summary>白槽【织入】：战斗内能量消耗 -1（最低 0）。</summary>
    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (base.Owner == null
            || card == null
            || card.Owner != base.Owner
            || originalCost <= 0m
            || !HornetCrestRules.IsCardWovenInColor(base.Owner, card, HornetSlotColor.White))
        {
            return false;
        }

        decimal reduced = Math.Max(0m, originalCost - 1m);
        if (reduced == originalCost)
        {
            return false;
        }

        modifiedCost = reduced;
        return true;
    }

    /// <summary>
    /// 白槽【织入】灵丝消耗 -1（最低 1）：
    /// 通过 RitsuLib <see cref="ISecondaryResourceHookListener.ModifySecondaryResourceCost"/> 统一接入次级资源费用计算，
    /// 卡面角标、可打出判定与实际扣丝三者一致。
    /// </summary>
    public decimal ModifySecondaryResourceCost(SecondaryResourceCostContext context, decimal cost)
    {
        if (base.Owner == null
            || context.Card == null
            || context.Definition == null
            || !string.Equals(context.Definition.Id, SilkResource.Id, StringComparison.Ordinal)
            || context.Player != base.Owner
            || !HornetCrestRules.IsCardWovenInColor(base.Owner, context.Card, HornetSlotColor.White)
            || cost <= 1m)
        {
            return cost;
        }

        return Math.Max(1m, cost - 1m);
    }

    /// <summary>蓝槽【织入】：能力牌获得【固有】，技能/攻击牌获得【保留】。</summary>
    public override bool TryModifyKeywordsInCombat(CardModel card, ISet<CardKeyword> keywords)
    {
        if (base.Owner == null
            || card == null
            || card.Owner != base.Owner
            || !HornetCrestRules.IsCardWovenInColor(base.Owner, card, HornetSlotColor.Blue))
        {
            return false;
        }

        if (card.Type == CardType.Power)
        {
            return keywords.Add(CardKeyword.Innate);
        }

        if (card.Type is CardType.Skill or CardType.Attack)
        {
            return keywords.Add(CardKeyword.Retain);
        }

        return false;
    }

    /// <summary>敌方回合结束（玩家侧回合结束）时清理本回合缚丝双倍专注临时状态。</summary>
    public override Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player)
        {
            HornetHunterFocusRules.ClearTurnState(base.Owner);
        }

        return Task.CompletedTask;
    }

    /// <summary>战斗开始：重置灵丝、清理战斗追踪与本回合状态、同步纹章状态并同步猎手专注 Power。</summary>
    public override async Task BeforeCombatStart()
    {
        SilkResource.ResetSilk(base.Owner, this);
        HornetCombatRules.ClearCombatTracking(base.Owner);
        HornetHunterFocusRules.ClearTurnState(base.Owner);
        HornetCrestRules.SyncPlayerCrestState(base.Owner);
        await HornetHunterFocusRules.SyncFocusPowerAsync(base.Owner);
    }

    /// <summary>战斗结束：清零灵丝、清理追踪计数与本回合状态并同步纹章状态。</summary>
    public override Task AfterCombatEnd(CombatRoom room)
    {
        SilkResource.ResetSilk(base.Owner, this);
        HornetCombatRules.ClearCombatTracking(base.Owner);
        HornetHunterFocusRules.ClearTurnState(base.Owner);
        HornetCrestRules.SyncPlayerCrestState(base.Owner);
        return Task.CompletedTask;
    }

    // ===== 纹章切换与非战斗右键菜单 =====

    public bool CanSwitchCrestNow => !CombatManager.Instance.IsInProgress;

    /// <summary>右键本地快速筛选：仅本遗物响应；战斗中给出轻提示并返回 false。</summary>
    public bool CanHandleRightClickLocal(ModRightClickContext context)
    {
        if (!ReferenceEquals(context.Model, this))
        {
            return false;
        }

        if (CombatManager.Instance.IsInProgress)
        {
            HornetCrestMenu.ShowCombatBlockedToast();
            return false;
        }

        return true;
    }

    /// <summary>右键同步执行前校验：非战斗时间且属于大黄蜂玩家。</summary>
    public bool CanExecuteRightClick(ModRightClickExecutionContext context)
    {
        return !CombatManager.Instance.IsInProgress
               && context.Player != null
               && HornetCrestRules.IsHornetPlayer(context.Player);
    }

    /// <summary>右键点击：仅在本地玩家端打开纹章切换与四色插槽管理弹窗。</summary>
    public Task OnRightClick(ModRightClickExecutionContext context)
    {
        if (context.Player == null
            || !LocalContext.IsMe(context.Player)
            || CombatManager.Instance.IsInProgress)
        {
            return Task.CompletedTask;
        }

        HornetCrestMenu.Open(context.Player);
        return Task.CompletedTask;
    }

    /// <summary>
    /// 非战斗切换激活纹章：
    /// - 跨纹章时把牌组中旧纹章核心牌（攻击/缚丝/未来蓄力斩）替换为新纹章对应牌（继承升级与附魔）；
    /// - 不清空旧纹章槽位记录（分纹章独立记忆），切回时自动恢复并清理已无副本的 ModelId。
    /// </summary>
    public bool TrySwitchActiveCrest(Player? owner, HornetCrestRelic? target)
    {
        if (!CanSwitchCrestNow || owner == null || target == null || !owner.Relics.Contains(this))
        {
            return false;
        }

        HornetCrestRelic? current = HornetCrestRules.GetActiveCrest(owner);
        if (current != null && !ReferenceEquals(current, target))
        {
            HornetCrestRules.ReplaceCrestDeckCards(owner, current, target);
        }

        ActiveCrestId = target.Id.Entry;
        HornetCrestRules.SyncPlayerCrestState(owner);
        return true;
    }
}
