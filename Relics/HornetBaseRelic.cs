using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 新「大黄蜂（Hornet）」初始遗物：
/// - 视觉复用现有大黄蜂遗物贴图（单一资源存放，不复制图片）；
/// - 【织针】产丝统一钩子：每次打出自带【织针】词条的攻击牌（含重放 / 自动打出，多段按牌计）获得 1 点灵丝；
/// - 穿盾受击底线：先正常结算格挡，仅对实际穿盾待扣生命值封顶单段 20 点，
///   且单只敌人的单次多段攻击中至多承受 3 段穿盾扣血（第 4 段起免疫）；
/// - 战斗开始/结束时清零灵丝并清理穿盾段数与缚丝回血配额追踪计数。
/// 不挂载小黄蜂的【佩戴】对账、纹章菜单、六身位/朝向/空中限制。
/// </summary>
public sealed class HornetBaseRelic : ModRelicTemplate
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_starter_relic";

    public override RelicRarity Rarity => RelicRarity.Starter;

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

    /// <summary>
    /// 【织针】产丝统一钩子：<c>CardModel.OnPlayWrapper</c> 的每次重放迭代都会调用一次
    /// <c>Hook.AfterCardPlayed</c>（涵盖正常打出、重放与自动打出），多段攻击牌也只触发一次。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null || cardPlay?.Card == null)
        {
            return;
        }

        if (cardPlay.Player == base.Owner
            && cardPlay.Card.Type == CardType.Attack
            && SilkKeywords.IsHornetNeedle(cardPlay.Card))
        {
            await SilkResource.GainSilk(base.Owner, SilkResource.NeedleAttackSilkGain, cardPlay.Card);
        }
    }

    /// <summary>
    /// 穿盾受击底线（纯只读，不修改任何状态）：
    /// 该钩子会在单次伤害结算中被 VFX 预判、正式结算与伤害预览多次调用，因此这里只查询计数。
    /// - 战斗外事件扣血不封顶（仅战斗进行中生效）；
    /// - 敌方攻击伤害：若该敌人本次行动已造成至少 3 段穿盾扣血，则第 4 段起返回 0（免疫）；
    /// - 否则单段实际穿盾扣血至多 20 点。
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
    /// 实际扣血后（每次伤害结算仅触发一次）：仅当本次确实对大黄蜂造成敌方攻击的穿盾扣血时，登记 1 段。
    /// </summary>
    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (base.Owner?.Creature != null
            && target == base.Owner.Creature
            && result != null
            && result.UnblockedDamage > 0
            && HornetCombatRules.IsEnemyAttackDamage(dealer, props))
        {
            HornetCombatRules.RecordEnemyUnblockedHit(base.Owner, dealer);
        }

        return Task.CompletedTask;
    }

    /// <summary>战斗开始：清零灵丝并清理上一场残留的穿盾段数/缚丝配额追踪计数。</summary>
    public override Task BeforeCombatStart()
    {
        SilkResource.ResetSilk(base.Owner, this);
        HornetCombatRules.ClearCombatTracking(base.Owner);
        return Task.CompletedTask;
    }

    /// <summary>战斗结束：清零灵丝（不跨战斗保留）并清理穿盾段数/缚丝配额追踪计数。</summary>
    public override Task AfterCombatEnd(CombatRoom room)
    {
        SilkResource.ResetSilk(base.Owner, this);
        HornetCombatRules.ClearCombatTracking(base.Owner);
        return Task.CompletedTask;
    }
}
