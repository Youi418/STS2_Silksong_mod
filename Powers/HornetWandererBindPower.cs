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
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【漫游者缚丝】状态（Buff / Counter），持续到本回合结束：
/// - 追踪本回合已打出的【织针】攻击牌计数（0 → 1 → 2 → …）；
/// - 当即将结算的是本回合第 3、6、9… 张【织针】攻击牌时（计数 % 3 == 2），
///   在 <see cref="ModifyDamageMultiplicative"/> 返回 2 倍独立乘区（卡面预览与实际结算一致）；
/// - 每张【织针】攻击牌结算完成后在 <see cref="AfterCardPlayed"/> 计数 +1（重放同样计次）；
/// - 我方回合结束时自动移除。
/// </summary>
public sealed class HornetWandererBindPower : ModPowerTemplate
{
    private const int AttacksPerCrit = 3;
    private const decimal CritMultiplier = 2m;

    private int _needleAttacksPlayed;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWandererBindPowerIcon(),
            SilksongAssetPaths.VanillaHornetWandererBindPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWandererBindPowerIcon(),
            SilksongAssetPaths.VanillaHornetWandererBindPowerIconPlaceholder));

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (base.Owner == null || cardSource == null)
        {
            return 1m;
        }

        Player? player = base.Owner.Player;
        if (player == null || cardSource.Owner != player)
        {
            return 1m;
        }

        if (cardSource.Type != CardType.Attack || !SilkKeywords.IsHornetNeedle(cardSource))
        {
            return 1m;
        }

        return _needleAttacksPlayed % AttacksPerCrit == AttacksPerCrit - 1 ? CritMultiplier : 1m;
    }

    public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null || cardPlay == null)
        {
            return Task.CompletedTask;
        }

        Player? player = base.Owner.Player;
        if (player == null || cardPlay.Player != player)
        {
            return Task.CompletedTask;
        }

        CardModel? card = cardPlay.Card;
        if (card != null && card.Type == CardType.Attack && SilkKeywords.IsHornetNeedle(card))
        {
            _needleAttacksPlayed++;
        }

        return Task.CompletedTask;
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
