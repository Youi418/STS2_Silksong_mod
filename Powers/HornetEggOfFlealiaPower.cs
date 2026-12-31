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
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【蚤母卵】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 生效的【蚤母卵】张数（每施加一张 +1；每张使回合首次灵丝技能抽 1 张牌）；
/// - 内部 Data 记录生效血线阈值百分比（普通 100、升级 80；多张叠加取最低阈值）与每回合首次触发标记；
/// - 当持有者当前生命值满足 <c>CurrentHp × 100 &gt;= MaxHp × threshold</c> 时（<see cref="IsThresholdMet"/>）：
///   ① 所有灵丝技能灵丝消耗 -1（最低 1，由本 Power 实现 RitsuLib <see cref="ISecondaryResourceHookListener.ModifySecondaryResourceCost"/>，不依赖遗物是否被禁用，与白槽减费叠加）；
///   ② 每回合首次打出灵丝技能时抽等同于 Amount 的牌（<see cref="AfterCardPlayed"/>，每回合开始重置标记）。
/// </summary>
public sealed class HornetEggOfFlealiaPower : ModPowerTemplate, ISecondaryResourceHookListener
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

    /// <summary>
    /// RitsuLib 次级资源费用钩子（由本 Power 独立承载，不依赖 WeaverSpindle 遗物）：
    /// - 仅作用于持有者的灵丝技能牌且生命值达到蚤母卵血线；
    /// - 【借我点丝】生效时归零优先（直接返回 0，保证与钩子执行顺序无关）；
    /// - 否则若当前费用 &gt; 1 则 -1（最低 1，可与白槽【织入】减费叠加）。
    /// </summary>
    public decimal ModifySecondaryResourceCost(SecondaryResourceCostContext context, decimal cost)
    {
        Creature? owner = base.Owner;
        if (owner?.Player == null
            || base.Amount <= 0
            || context.Player != owner.Player
            || context.Definition == null
            || !string.Equals(context.Definition.Id, SilkResource.Id, StringComparison.Ordinal)
            || context.Card == null
            || !HornetCrestRules.IsSilkSkillCard(context.Card))
        {
            return cost;
        }

        if (cost <= 0m)
        {
            return cost;
        }

        if (HornetFreeSilkPower.IsActiveFor(owner))
        {
            return 0m;
        }

        if (cost <= 1m || !IsThresholdMet(owner))
        {
            return cost;
        }

        return Math.Max(1m, cost - 1m);
    }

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
