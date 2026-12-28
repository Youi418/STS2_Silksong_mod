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
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【蚤母卵】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 生效的【蚤母卵】张数（每施加一张 +1；每张使回合首次灵丝技能抽 1 张牌）；
/// - 内部 Data 记录生效血线阈值百分比（普通 100、升级 80；多张叠加取最低阈值）与每回合首次触发标记；
/// - 当持有者当前生命值满足 <c>CurrentHp × 100 &gt;= MaxHp × threshold</c> 时（<see cref="IsThresholdMet"/>）：
///   ① 所有灵丝技能灵丝消耗 -1（最低 1，接入 <see cref="Relics.WeaverSpindle.ModifySecondaryResourceCost"/>，与白槽减费叠加）；
///   ② 每回合首次打出灵丝技能时抽等同于 Amount 的牌（<see cref="AfterCardPlayed"/>，每回合开始重置标记）。
/// </summary>
public sealed class HornetEggOfFlealiaPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>生效血线阈值百分比（多张叠加取最低值，默认 100）。</summary>
        public int ThresholdPercent = 100;

        /// <summary>本回合是否已触发过首次灵丝技能抽牌。</summary>
        public bool TriggeredThisTurn;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetEggOfFlealiaPowerIcon(),
            SilksongAssetPaths.VanillaHornetEggOfFlealiaPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetEggOfFlealiaPowerIcon(),
            SilksongAssetPaths.VanillaHornetEggOfFlealiaPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>当前生效的血线阈值百分比（规范实例返回 100）。</summary>
    public int ThresholdPercent => base.IsMutable ? GetInternalData<Data>().ThresholdPercent : 100;

    /// <summary>动态描述：显示血线阈值（{Threshold}%）与每回合首次灵丝技能抽牌张数（{Amount}）。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable || base.Owner == null)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Threshold", ThresholdPercent);
            return description;
        }
    }

    /// <summary>施加一张【蚤母卵】：叠加张数并将血线阈值更新为当前全部蚤母卵中的最低值。</summary>
    public static async Task ApplyEggOfFlealiaAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        int thresholdPercent,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead)
        {
            return;
        }

        int clamped = Math.Clamp(thresholdPercent, 1, 100);
        HornetEggOfFlealiaPower? power = await PowerCmd.Apply<HornetEggOfFlealiaPower>(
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
        data.ThresholdPercent = Math.Min(data.ThresholdPercent, clamped);
    }

    /// <summary>指定生物是否持有生效中的【蚤母卵】且当前生命值达到血线阈值。</summary>
    public static bool IsThresholdMet(Creature? creature)
    {
        if (creature == null || creature.IsDead)
        {
            return false;
        }

        HornetEggOfFlealiaPower? power = creature.GetPower<HornetEggOfFlealiaPower>();
        if (power == null || power.Amount <= 0)
        {
            return false;
        }

        int threshold = power.ThresholdPercent;
        return (long)creature.CurrentHp * 100L >= (long)creature.MaxHp * threshold;
    }

    /// <summary>玩家回合开始时重置“本回合首次灵丝技能抽牌”标记。</summary>
    public override Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && base.IsMutable && base.Owner != null && !base.Owner.IsDead)
        {
            GetInternalData<Data>().TriggeredThisTurn = false;
        }

        return Task.CompletedTask;
    }

    /// <summary>每回合首次打出的灵丝技能（达标时）抽等同于 Amount 的牌。</summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead || Amount <= 0 || cardPlay?.Card == null || cardPlay.Player == null)
        {
            return;
        }

        Player? player = owner.Player;
        if (player == null || cardPlay.Player != player)
        {
            return;
        }

        CardModel card = cardPlay.Card;
        if (!card.IsMutable
            || card.Owner != player
            || !HornetCrestRules.IsSilkSkillCard(card)
            || !IsThresholdMet(owner))
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (data.TriggeredThisTurn)
        {
            return;
        }

        data.TriggeredThisTurn = true;
        if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        await CardPileCmd.Draw(choiceContext, Amount, player);
    }
}
