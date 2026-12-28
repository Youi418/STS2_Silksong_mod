using System;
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
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂黄色工具【负重环带】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 内部 Data 按同回合多次打出线性累加 <c>BlockPerRetainedCard</c>（4/6）与 <c>SilkPerRetainedCard</c>（1）；
/// - <see cref="BeforeSideTurnEnd"/>（玩家回合结束、手牌尚未弃置前）统计当前手牌数，锁定
///   <c>PendingBlock = 手牌数 × BlockPerRetainedCard</c>、<c>PendingSilk = 手牌数 × SilkPerRetainedCard</c>；
/// - <see cref="AfterPlayerTurnStart"/>（下回合开始、格挡已清零后）先移除本 Power，再一次性发放
///   PendingBlock（<see cref="ValueProp.Unpowered"/>）与 PendingSilk。
/// </summary>
public sealed class HornetWeightedBeltPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>每留 1 张未打出手牌下回合提供的格挡（同回合多张累积）。</summary>
        public decimal BlockPerRetainedCard;

        /// <summary>每留 1 张未打出手牌下回合提供的灵丝（同回合多张累积）。</summary>
        public int SilkPerRetainedCard;

        /// <summary>上回合结束锁定的待发放总格挡。</summary>
        public decimal PendingBlock;

        /// <summary>上回合结束锁定的待发放总灵丝。</summary>
        public int PendingSilk;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWeightedBeltPowerIcon(),
            SilksongAssetPaths.VanillaHornetWeightedBeltPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWeightedBeltPowerIcon(),
            SilksongAssetPaths.VanillaHornetWeightedBeltPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    private decimal DisplayBlockPerCard =>
        base.IsMutable ? GetInternalData<Data>().BlockPerRetainedCard : 4m;

    private int DisplaySilkPerCard =>
        base.IsMutable ? GetInternalData<Data>().SilkPerRetainedCard : 1;

    public override LocString Description
    {
        get
        {
            if (!base.IsMutable || base.Owner == null)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("BlockPerCard", DisplayBlockPerCard);
            description.Add("SilkPerCard", DisplaySilkPerCard);
            return description;
        }
    }

    /// <summary>施加/叠加 1 张负重环带：累加每张留牌提供的格挡与灵丝。</summary>
    public static async Task ApplyWeightedBeltAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal blockPerCard,
        int silkPerCard,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || blockPerCard <= 0m)
        {
            return;
        }

        HornetWeightedBeltPower? power = await PowerCmd.Apply<HornetWeightedBeltPower>(
            choiceContext,
            target,
            1m,
            target,
            cardSource);
        if (power == null)
        {
            return;
        }

        Data data = power.GetInternalData<Data>();
        data.BlockPerRetainedCard += blockPerCard;
        data.SilkPerRetainedCard += Math.Max(0, silkPerCard);
    }

    /// <summary>我方回合结束（手牌尚未弃置前）：统计当前手牌数并锁定待发放格挡与灵丝。</summary>
    public override Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        Creature? owner = base.Owner;
        if (owner == null || side != CombatSide.Player || !ContainsParticipant(participants, owner))
        {
            return Task.CompletedTask;
        }

        Player? player = owner.Player;
        if (player == null)
        {
            return Task.CompletedTask;
        }

        CardPile? hand = CardPile.Get(PileType.Hand, player);
        int count = hand?.Cards.Count ?? 0;
        Data data = GetInternalData<Data>();
        data.PendingBlock = count * data.BlockPerRetainedCard;
        data.PendingSilk = count * Math.Max(0, data.SilkPerRetainedCard);
        return Task.CompletedTask;
    }

    /// <summary>下回合开始（格挡已清零）：先移除本 Power，再一次性发放待结算格挡与灵丝。</summary>
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead || player == null || !ReferenceEquals(player, owner.Player))
        {
            return;
        }

        Data data = GetInternalData<Data>();
        decimal pendingBlock = data.PendingBlock;
        int pendingSilk = data.PendingSilk;
        data.PendingBlock = 0m;
        data.PendingSilk = 0;

        await PowerCmd.Remove(this);

        if (owner.IsDead)
        {
            return;
        }

        if (pendingBlock > 0m)
        {
            await CreatureCmd.GainBlock(owner, pendingBlock, ValueProp.Unpowered, null);
        }

        if (pendingSilk > 0 && !owner.IsDead)
        {
            await SilkResource.GainSilk(player, pendingSilk, this);
        }
    }

    private static bool ContainsParticipant(IEnumerable<Creature>? participants, Creature owner)
    {
        if (participants == null)
        {
            return false;
        }

        foreach (Creature creature in participants)
        {
            if (ReferenceEquals(creature, owner))
            {
                return true;
            }
        }

        return false;
    }
}
