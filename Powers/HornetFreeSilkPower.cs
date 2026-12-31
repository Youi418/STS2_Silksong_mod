using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【借我点丝】赋予的本回合灵丝免耗状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Single"/>）：
/// 生效期间，持有者所有带固定灵丝消耗的卡牌（<see cref="SilkResource.CardHasSilkCost"/>）由本 Power 实现
/// RitsuLib <see cref="ISecondaryResourceHookListener.ModifySecondaryResourceCost"/> 统一修正为 0 点灵丝（不依赖遗物是否被禁用）：
/// 卡面角标显示 0、0 灵丝时可打出、实际扣丝为 0，三者一致；
/// 明确排除 X 灵丝牌（<see cref="IHornetVariableSilkCostCard"/>，如编织者丝弹），其仍按原规则读取并消耗全部灵丝。
/// 本回合结束时自动移除并刷新本地手牌角标。
/// </summary>
public sealed class HornetFreeSilkPower : ModPowerTemplate, ISecondaryResourceHookListener
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetFreeSilkPowerIcon(),
            SilksongAssetPaths.VanillaHornetFreeSilkPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetFreeSilkPowerIcon(),
            SilksongAssetPaths.VanillaHornetFreeSilkPowerIconPlaceholder));

    /// <summary>
    /// RitsuLib 次级资源费用钩子：生效期间把持有者的固定灵丝消耗牌费用归 0（不依赖 WeaverSpindle 遗物）；
    /// X 灵丝牌（<see cref="IHornetVariableSilkCostCard"/>，如编织者丝弹）保持原费用不变。
    /// </summary>
    public decimal ModifySecondaryResourceCost(SecondaryResourceCostContext context, decimal cost)
    {
        if (base.Owner?.Player == null
            || base.Amount <= 0
            || context.Player != base.Owner.Player
            || context.Definition == null
            || !string.Equals(context.Definition.Id, SilkResource.Id, StringComparison.Ordinal)
            || context.Card == null)
        {
            return cost;
        }

        if (context.Card is IHornetVariableSilkCostCard)
        {
            return cost;
        }

        return 0m;
    }

    /// <summary>指定生物当前是否处于【借我点丝】的固定灵丝免耗状态。</summary>
    public static bool IsActiveFor(Creature? creature)
    {
        return creature != null
               && !creature.IsDead
               && creature.GetPower<HornetFreeSilkPower>() is { Amount: > 0 };
    }

    /// <summary>施加后立刻刷新本地手牌中的灵丝费用角标（显示为 0）。</summary>
    public override Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        Player? player = base.Owner?.Player;
        if (player != null)
        {
            SilkResource.RefreshHandCardPreviews(player);
        }

        return Task.CompletedTask;
    }

    /// <summary>移除后（含回合结束自动移除 / 战斗结束 / 净化）刷新本地手牌角标恢复原费用。</summary>
    public override Task AfterRemoved(Creature oldOwner)
    {
        Player? player = oldOwner?.Player;
        if (player != null)
        {
            SilkResource.RefreshHandCardPreviews(player);
        }

        return Task.CompletedTask;
    }

    /// <summary>我方回合结束时自动移除。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && Amount > 0)
        {
            await PowerCmd.Remove(this);
        }
    }
}
