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
/// - <see cref="PowerModel.Amount"/> = 每留 1 张未打出手牌在下回合开始提供的格挡值（3(4)，多张叠加累加）；
/// - 内部 Data 记录 <c>SilkPerCard</c>（每打出 1 张负重环带 +1，多张叠加累加）与 <c>RetainedCount</c>；
/// - 反编译核实回合流程（<c>CombatManager.EndPlayerTurnPhaseOne/Two</c>）：
///   1. <see cref="BeforeSideTurnEnd"/> 早于 <c>DoTurnEnd</c> 与 <c>FlushPlayerHand</c>（自动弃手牌），
///      此时统计持有者当前手牌数存入 <c>RetainedCount</c>；
///   2. 下回合 <see cref="AfterPlayerTurnStart"/> 在格挡清零（<c>AfterBlockCleared</c>）与回合开始抽牌之后触发：
///      若 <c>RetainedCount &gt; 0</c>，一次性给予 <c>RetainedCount × Amount</c> 格挡（<see cref="ValueProp.Unpowered"/>）
///      与 <c>RetainedCount × SilkPerCard</c> 灵丝（<see cref="SilkResource.GainSilk"/>），并清零计数；
/// - 敌方强制弃牌 / 塞牌免疫由 <see cref="Patches.HornetWeightedBeltBlockGeneratedCardsPatch"/> 与
///   <see cref="Patches.HornetWeightedBeltBlockEnemyDiscardPatch"/> 精准拦截。
/// </summary>
public sealed class HornetWeightedBeltPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>每留 1 张未打出手牌下回合提供的灵丝（每打出 1 张负重环带 +1）。</summary>
        public int SilkPerCard;

        /// <summary>上个我方回合结束时（弃手牌前）统计的手牌留牌数。</summary>
        public int RetainedCount;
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

    /// <summary>每留 1 张未打出手牌下回合提供的灵丝（规范实例返回默认 1）。</summary>
    public int SilkPerCard => base.IsMutable ? GetInternalData<Data>().SilkPerCard : 1;

    /// <summary>动态描述：显示每张留牌提供的格挡（{Amount}）与灵丝（{SilkPerCard}）。</summary>
    public override LocString Description
    {
        get
        {
            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("SilkPerCard", SilkPerCard);
            return description;
        }
    }

    /// <summary>施加/叠加 1 层【负重环带】：格挡量累加，并累加每留牌灵丝倍率。</summary>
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
            blockPerCard,
            target,
            cardSource);
        if (power == null)
        {
            return;
        }

        power.GetInternalData<Data>().SilkPerCard += Math.Max(0, silkPerCard);
    }

    /// <summary>指定玩家是否持有生效中的【负重环带】（供 Harmony 拦截补丁 O(1) 判定）。</summary>
    public static bool HasBeltShield(Player? player)
    {
        return player?.Creature?.GetPower<HornetWeightedBeltPower>() is { Amount: > 0 };
    }

    /// <summary>供 Harmony 拦截补丁在成功拦下敌方塞牌 / 强制弃牌时触发持有者的 Power Flash 反馈。</summary>
    public static void FlashShieldFor(Player? player)
    {
        HornetWeightedBeltPower? power = player?.Creature?.GetPower<HornetWeightedBeltPower>();
        if (power != null && power.IsMutable && power.Amount > 0)
        {
            power.Flash();
        }
    }

    /// <summary>我方回合结束（手牌尚未弃置前）：统计当前手牌数。</summary>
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
        GetInternalData<Data>().RetainedCount = hand?.Cards.Count ?? 0;
        return Task.CompletedTask;
    }

    /// <summary>下回合开始（格挡已清零、回合开始抽牌之后）：按上回合留牌数一次性给予格挡与灵丝。</summary>
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead || player == null || !ReferenceEquals(player, owner.Player))
        {
            return;
        }

        Data data = GetInternalData<Data>();
        int retained = data.RetainedCount;
        data.RetainedCount = 0;
        if (retained <= 0)
        {
            return;
        }

        decimal block = retained * Amount;
        int silk = retained * Math.Max(0, data.SilkPerCard);

        if (block > 0m && !owner.IsDead)
        {
            await CreatureCmd.GainBlock(owner, block, ValueProp.Unpowered, null);
        }

        if (silk > 0 && !owner.IsDead)
        {
            await SilkResource.GainSilk(player, silk, this);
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
