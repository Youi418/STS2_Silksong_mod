using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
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
/// 大黄蜂黄色工具【棘刺手环】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// 拆清两个独立窗口：
/// 1. 本回合造成伤害增伤（Data.DamageBonusPercent，25/50 可同回合线性叠加）：我方回合结束清零；
/// 2. 受击攻击伤害翻倍（Data.DoubleIncomingActive 布尔，恒为 2 倍不叠乘）：覆盖完整敌方回合，
///    至大黄蜂下回合开始移除整个 Power；
/// 先翻倍结算来袭伤害与格挡，穿盾扣血仍受穿盾受击底线（单段 20 伤）保护。
/// </summary>
public sealed class HornetBarbedBraceletPower : ModPowerTemplate
{
    private const decimal IncomingAttackMultiplier = 2m;

    private sealed class Data
    {
        /// <summary>本回合持有者造成伤害的增伤百分比（同回合多次打出累加）。</summary>
        public int DamageBonusPercent;

        /// <summary>直到下回合开始前，受击攻击伤害翻倍（布尔状态，绝不叠乘）。</summary>
        public bool DoubleIncomingActive;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetBarbedBraceletPowerIcon(),
            SilksongAssetPaths.VanillaHornetBarbedBraceletPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetBarbedBraceletPowerIcon(),
            SilksongAssetPaths.VanillaHornetBarbedBraceletPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    private int DisplayBonus => base.IsMutable ? GetInternalData<Data>().DamageBonusPercent : 0;

    public override LocString Description
    {
        get
        {
            if (!base.IsMutable)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Bonus", DisplayBonus);
            return description;
        }
    }

    /// <summary>施加/叠加 1 张棘刺手环的本回合增伤与跨敌方回合受击翻倍窗口。</summary>
    public static async Task ApplyBarbedBraceletAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        int bonusPercent,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || bonusPercent <= 0)
        {
            return;
        }

        HornetBarbedBraceletPower? existing = target.GetPower<HornetBarbedBraceletPower>();
        if (existing != null && existing.IsMutable)
        {
            Data existingData = existing.GetInternalData<Data>();
            existingData.DamageBonusPercent += bonusPercent;
            existingData.DoubleIncomingActive = true;
            existing.Flash();
            return;
        }

        HornetBarbedBraceletPower? power = await PowerCmd.Apply<HornetBarbedBraceletPower>(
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
        data.DamageBonusPercent += bonusPercent;
        data.DoubleIncomingActive = true;
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead || !base.IsMutable)
        {
            return 1m;
        }

        Data data = GetInternalData<Data>();
        if (ReferenceEquals(dealer, owner) && data.DamageBonusPercent > 0)
        {
            return 1m + data.DamageBonusPercent / 100m;
        }

        if (ReferenceEquals(target, owner)
            && data.DoubleIncomingActive
            && HornetCombatRules.IsEnemyAttackDamage(dealer, props))
        {
            return IncomingAttackMultiplier;
        }

        return 1m;
    }

    /// <summary>大黄蜂回合结束时清零增伤部分，保留受击翻倍覆盖即将到来的敌方回合。</summary>
    public override Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && base.IsMutable)
        {
            GetInternalData<Data>().DamageBonusPercent = 0;
            InvokeDisplayAmountChanged();
        }

        return Task.CompletedTask;
    }

    /// <summary>大黄蜂下回合开始时移除整个 Power（受击翻倍窗口结束）。</summary>
    public override async Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && base.Owner != null && !base.Owner.IsDead)
        {
            await PowerCmd.Remove(this);
        }
    }
}
