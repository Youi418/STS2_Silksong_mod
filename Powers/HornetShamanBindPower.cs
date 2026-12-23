using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【萨满缚丝】状态（Buff / Counter），持续到本回合结束：
/// 本回合打出的下一张白卡「灵丝技能」（<see cref="HornetCrestRules.IsSilkSkillCard"/>）免费重放 1 次。
/// - 反编译核实 <c>CardModel.OnPlayWrapper</c>：重放循环只重复执行 <c>OnPlay</c> 与各 <c>CardPlay</c> 钩子，
///   而 <c>CardModel.SpendResources</c> 由 <c>PlayCardAction</c> 在进入 <c>OnPlayWrapper</c> 之前仅调用一次；
///   RitsuLib 次级资源扣费通过 <c>CardModelSpendResourcesSecondaryResourcesPatch</c> 挂在同一 <c>SpendResources</c> 入口，
///   因此 <c>ModifyCardPlayCount</c> 增加的重放不会二次扣除灵丝，无需额外屏蔽。
/// - 仿原版 <c>BurstPower</c>：<see cref="ModifyCardPlayCount"/> 为下一张灵丝技能 +1 次，
///   <see cref="AfterModifyingCardPlayCount"/> 减 1 层；我方回合结束时自动移除。
/// </summary>
public sealed class HornetShamanBindPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetShamanBindPowerIcon(),
            SilksongAssetPaths.VanillaHornetShamanBindPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetShamanBindPowerIcon(),
            SilksongAssetPaths.VanillaHornetShamanBindPowerIconPlaceholder));

    public override int ModifyCardPlayCount(CardModel card, Creature? target, int playCount)
    {
        if (base.Owner == null || Amount <= 0 || card == null)
        {
            return playCount;
        }

        Player? player = base.Owner.Player;
        if (player == null || !card.IsMutable || card.Owner != player)
        {
            return playCount;
        }

        if (!HornetCrestRules.IsSilkSkillCard(card))
        {
            return playCount;
        }

        return playCount + 1;
    }

    public override async Task AfterModifyingCardPlayCount(CardModel card)
    {
        await PowerCmd.Decrement(this);
    }

    /// <summary>我方回合结束时自动移除本 Power。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player)
        {
            await PowerCmd.Remove(this);
        }
    }
}
