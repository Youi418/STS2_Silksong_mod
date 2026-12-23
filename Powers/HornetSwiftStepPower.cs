using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【疾风步】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 层数 = 本回合剩余“额外触发 1 次产丝”的次数；
/// - 每打出 1 张带【织针】词条的攻击牌消耗 1 层，并额外获得 1 点灵丝
///   （明确不对无【织针】标签的「蓄力斩」生效）；
/// - 我方回合结束时自动移除。
/// </summary>
public sealed class HornetSwiftStepPower : ModPowerTemplate
{
    private const int ExtraSilkPerTrigger = 1;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSwiftStepPowerIcon(),
            SilksongAssetPaths.VanillaHornetSwiftStepPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSwiftStepPowerIcon(),
            SilksongAssetPaths.VanillaHornetSwiftStepPowerIconPlaceholder));

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay == null
            || cardPlay.Player == null
            || cardPlay.Player.Creature != base.Owner
            || Amount <= 0
            || cardPlay.Card == null
            || cardPlay.Card.Type != CardType.Attack
            || !SilkKeywords.IsHornetNeedle(cardPlay.Card))
        {
            return;
        }

        Player? player = base.Owner.Player;
        if (player == null)
        {
            return;
        }

        await PowerCmd.Decrement(this);
        await SilkResource.GainSilk(player, ExtraSilkPerTrigger, cardPlay.Card);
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
