using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【跳蚤秘酿】（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 层数 = 本回合每次打出攻击牌获得的格挡值 3(4)（多张叠加累加并同步升级数值）；本回合有效；
/// - <see cref="AfterCardPlayed"/>：持有者打出任意 <see cref="CardType.Attack"/> 卡牌后，
///   立即通过 <c>CreatureCmd.GainBlock(..., ValueProp.Unpowered, cardPlay, fast: true)</c> 获得等同于当前层数的格挡；
/// - 我方回合结束时（<see cref="AfterSideTurnEnd"/>，<c>side == CombatSide.Player</c>）自动移除。
/// </summary>
public sealed class HornetFleaBrewPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetFleaBrewPowerIcon(),
            SilksongAssetPaths.VanillaHornetFleaBrewPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetFleaBrewPowerIcon(),
            SilksongAssetPaths.VanillaHornetFleaBrewPowerIconPlaceholder));

    /// <summary>规范模板悬停预览返回通用规则文案；战斗内保持实时层数动态显示。</summary>
    public override LocString Description =>
        base.IsMutable
            ? base.Description
            : new LocString("powers", base.Id.Entry + ".preview");

    /// <summary>打出攻击牌后获得等同于当前层数的格挡。</summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || Amount <= 0
            || cardPlay == null
            || cardPlay.Card == null
            || cardPlay.Card.Type != CardType.Attack
            || cardPlay.Player == null
            || cardPlay.Player != owner.Player)
        {
            return;
        }

        await CreatureCmd.GainBlock(owner, Amount, ValueProp.Unpowered, cardPlay, fast: true);
    }

    /// <summary>施加时开启跳蚤秘酿持续金色气泡光环。</summary>
    public override Task AfterApplied(Creature? applier, MegaCrit.Sts2.Core.Models.CardModel? cardSource)
    {
        Creature? owner = base.Owner;
        if (owner != null)
        {
            HornetCombatVfx.StartFleaBrewBubbleHalo(owner);
        }

        return Task.CompletedTask;
    }

    /// <summary>移除时立即关闭并销毁金色气泡光环。</summary>
    public override Task AfterRemoved(Creature oldOwner)
    {
        HornetCombatVfx.StopFleaBrewBubbleHalo(oldOwner);
        return Task.CompletedTask;
    }

    /// <summary>我方回合结束时自动移除（并立即关闭金色气泡光环）。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player)
        {
            HornetCombatVfx.StopFleaBrewBubbleHalo(base.Owner);
            await PowerCmd.Remove(this);
        }
    }
}
