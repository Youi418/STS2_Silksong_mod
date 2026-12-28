using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【速射索】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 每回合可重放红色工具的次数（普通 1、升级 2；多张叠加累加）；
/// - 内部 Data 记录本回合已重放的次数（每回合开始由 <see cref="BeforeSideTurnStart"/> 清零）；
/// - 通过 <see cref="ModifyCardPlayCount"/> 为本回合前 Amount 张红色工具（<see cref="HornetRedToolCard"/>）
///   追加 1 次执行（<c>playCount + 1</c>），<see cref="AfterModifyingCardPlayCount"/> 记录已用次数；
/// - 重放消耗双倍弹药与双倍额外资源（能量仅首轮支付 1 次）：
///   触发前必须校验剩余弹药 <c>CurrentAmmo &gt;= 2</c>，且若为耗固定灵丝的红工具（熔炉之女 / 建筑师丝弹）
///   当前灵丝需 <c>&gt;= 2</c>；编织者丝弹为 X 丝（首轮耗光全部灵丝，次轮以 0 丝打出基础 20 伤）；
///   不满足时保持 <c>playCount</c> 不变，也不扣本回合速射索次数。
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

    public override LocString Description =>
        !base.IsMutable || base.Owner == null
            ? new LocString("powers", base.Id.Entry + ".preview")
            : base.Description;

    protected override object InitInternalData()
    {
        return new Data();
    }

    public override int ModifyCardPlayCount(CardModel card, Creature? target, int playCount)
    {
        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead || Amount <= 0 || card is not HornetRedToolCard tool || !card.IsMutable)
        {
            return playCount;
        }

        Player? player = owner.Player;
        if (player == null || card.Owner != player)
        {
            return playCount;
        }

        // 双倍消耗校验：剩余弹药必须至少 2 发；固定灵丝的丝弹还须足够支付双倍灵丝（>= 2 丝）。
        if (tool.CurrentAmmo < 2)
        {
            return playCount;
        }

        if (tool is HornetWebShotCard webShot
            && webShot.FixedSilkCost > 0
            && SilkResource.GetSilk(player) < webShot.FixedSilkCost * 2)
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
