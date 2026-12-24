using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Cards;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【速射索】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 每回合可免费重放红色工具的次数（普通 1、升级 2；多张叠加累加）；
/// - 内部 Data 记录本回合已免费重放的次数（每回合开始由 <see cref="BeforeSideTurnStart"/> 清零）；
/// - 通过 <see cref="ModifyCardPlayCount"/> 为本回合前 Amount 张红色工具（<see cref="HornetRedToolCard"/>）
///   追加 1 次执行（<c>playCount + 1</c>），<see cref="AfterModifyingCardPlayCount"/> 记录已用次数；
/// - 引擎只在进入重放循环前扣一次费用，因此能量 / 灵丝 / 金币等不重复消耗；
///   弹药消耗由 <see cref="HornetRedToolCard"/> 按 <c>cardPlay.PlayIndex &gt; 0</c> 跳过，
///   【念珠炮】重放亦跳过金币校验与扣金（见各卡实现）。
/// </summary>
public sealed class HornetQuickSlingPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>本回合已免费重放的红色工具张数。</summary>
        public int UsedThisTurn;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetQuickSlingPowerIcon(),
            SilksongAssetPaths.VanillaHornetQuickSlingPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetQuickSlingPowerIcon(),
            SilksongAssetPaths.VanillaHornetQuickSlingPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    public override int ModifyCardPlayCount(CardModel card, Creature? target, int playCount)
    {
        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead || Amount <= 0 || card is not HornetRedToolCard || !card.IsMutable)
        {
            return playCount;
        }

        Player? player = owner.Player;
        if (player == null || card.Owner != player)
        {
            return playCount;
        }

        if (GetInternalData<Data>().UsedThisTurn >= Amount)
        {
            return playCount;
        }

        return playCount + 1;
    }

    public override Task AfterModifyingCardPlayCount(CardModel card)
    {
        Creature? owner = base.Owner;
        if (owner != null
            && card is HornetRedToolCard
            && card.IsMutable
            && card.Owner == owner.Player)
        {
            Data data = GetInternalData<Data>();
            if (data.UsedThisTurn < Amount)
            {
                data.UsedThisTurn++;
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>玩家回合开始时重置本回合已重放计数。</summary>
    public override Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && base.IsMutable && base.Owner != null && !base.Owner.IsDead)
        {
            GetInternalData<Data>().UsedThisTurn = 0;
        }

        return Task.CompletedTask;
    }
}
