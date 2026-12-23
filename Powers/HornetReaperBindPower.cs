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
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【收割者缚丝】状态（Buff / Counter），持续到本回合结束：
/// 1. 本回合每打出 1 张【织针】攻击牌，额外获得 1 点灵丝（<see cref="AfterCardPlayed"/>）；
/// 2. 本回合【织针】攻击牌每次命中敌人（<see cref="AfterDamageGiven"/>，含被格挡命中、多段按每次命中计）
///    或【收割者】蓄力斩命中敌人时，往手牌生成 1 张 <see cref="HornetSilkOrb"/>（灵丝球）；
/// 3. 我方回合结束时由 <see cref="AfterSideTurnEnd"/> 自动移除。
/// </summary>
public sealed class HornetReaperBindPower : ModPowerTemplate
{
    private const int ExtraSilkPerNeedleAttack = 1;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetReaperBindPowerIcon(),
            SilksongAssetPaths.VanillaHornetReaperBindPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetReaperBindPowerIcon(),
            SilksongAssetPaths.VanillaHornetReaperBindPowerIconPlaceholder));

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null || cardPlay == null)
        {
            return;
        }

        Player? player = base.Owner.Player;
        if (player == null || cardPlay.Player != player)
        {
            return;
        }

        CardModel? card = cardPlay.Card;
        if (card == null || card.Type != CardType.Attack || !SilkKeywords.IsHornetNeedle(card))
        {
            return;
        }

        await SilkResource.GainSilk(player, ExtraSilkPerNeedleAttack, card);
    }

    public override async Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        if (base.Owner == null || dealer != base.Owner || target == null || target.Side == base.Owner.Side || cardSource == null)
        {
            return;
        }

        Player? player = base.Owner.Player;
        if (player == null || cardSource.Owner != player)
        {
            return;
        }

        bool isNeedleAttack = cardSource.Type == CardType.Attack && SilkKeywords.IsHornetNeedle(cardSource);
        bool isReaperChargeSlash = cardSource is HornetReaperChargeSlash;
        if (!isNeedleAttack && !isReaperChargeSlash)
        {
            return;
        }

        await AddSilkOrbToHandAsync(player);
    }

    /// <summary>在战斗手牌中生成 1 张【灵丝球】（手牌已满时由引擎默认送入弃牌堆）。</summary>
    public static async Task AddSilkOrbToHandAsync(Player player)
    {
        if (player?.Creature == null || !CombatManager.Instance.IsInProgress)
        {
            return;
        }

        ICombatState? combatState = player.Creature.CombatState;
        if (combatState == null)
        {
            return;
        }

        HornetSilkOrb orb = combatState.CreateCard<HornetSilkOrb>(player);
        await CardPileCmd.AddGeneratedCardToCombat(orb, PileType.Hand, player);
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
