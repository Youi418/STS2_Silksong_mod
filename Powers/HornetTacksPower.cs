using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂红色工具【钉刺】衍生的本回合状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 叠加层数（每层提供 1 点永久力量流失）；
///   内部 Data 记录累计单次伤害（多张叠加累加，兼容不同升级伤害）；
/// - 反编译核实 <c>CreatureCmd.Damage</c> 在完全格挡（<c>WasFullyBlocked</c>）时同样会分发
///   <c>Hook.AfterDamageReceived</c>（仅目标死亡时跳过），因此本 Power 在 <see cref="AfterDamageReceived"/> 中判断：
///   目标为持有者、来源为敌方攻击（<c>dealer.Side == CombatSide.Enemy</c> 且 <c>props.IsPoweredAttack()</c>）时：
///   1. 对攻击者造成累计伤害（<see cref="ValueProp.Unpowered"/>，正常可被格挡）；
///   2. 若攻击者仍存活且可接受 Power，则对其施加永久力量流失（<c>PowerCmd.Apply&lt;StrengthPower&gt;(-1m * Amount)</c>，
///      <c>StrengthPower.AllowNegative = true</c>，不会随时间衰减）；
/// - 敌方回合结束时由 <see cref="AfterSideTurnEnd"/>（<c>side == CombatSide.Enemy</c>）自动移除，
///   即效果持续至你下个回合开始前，保证敌方回合内的每次攻击都能触发反伤与永久力量流失。
/// </summary>
public sealed class HornetTacksPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>全部叠加钉刺合计的反伤伤害。</summary>
        public decimal TotalDamage;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetTacksPowerIcon(),
            SilksongAssetPaths.VanillaHornetTacksPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetTacksPowerIcon(),
            SilksongAssetPaths.VanillaHornetTacksPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>当前全部叠加钉刺合计的反伤伤害（规范实例无内部数据时返回 0）。</summary>
    public decimal TotalDamage => base.IsMutable ? GetInternalData<Data>().TotalDamage : 0m;

    /// <summary>动态描述：战斗内显示累计反伤伤害（{Damage}）；规范模板预览返回通用规则文案。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Damage", (int)TotalDamage);
            return description;
        }
    }

    /// <summary>累加一层钉刺对应的反伤伤害。</summary>
    public void AddDamage(decimal amount)
    {
        if (amount <= 0m)
        {
            return;
        }

        GetInternalData<Data>().TotalDamage += amount;
    }

    /// <summary>施加/叠加 1 层钉刺并累加其反伤伤害；返回是否成功施加。</summary>
    public static async Task<bool> ApplyTacksAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal tacksDamage,
        Creature? applier,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || !target.CanReceivePowers)
        {
            return false;
        }

        HornetTacksPower? power = await PowerCmd.Apply<HornetTacksPower>(
            choiceContext,
            target,
            1m,
            applier,
            cardSource);
        if (power == null)
        {
            return false;
        }

        power.AddDamage(tacksDamage);
        return true;
    }

    /// <summary>
    /// 持有者受到敌方攻击伤害后（含被格挡完全挡住）：反击攻击者并施加永久力量流失。
    /// </summary>
    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        Creature? owner = base.Owner;
        if (owner == null || target != owner || Amount <= 0)
        {
            return;
        }

        if (dealer == null
            || dealer.Side != CombatSide.Enemy
            || !props.IsPoweredAttack())
        {
            return;
        }

        decimal damage = TotalDamage;
        int strengthLoss = Amount;
        if (damage > 0m && !dealer.IsDead)
        {
            SilksongMod.Audio.HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolTackHitSfx);
            Vector2? dealerCenter = SilksongMod.Vfx.HornetCombatVfx.GetCreatureCenter(dealer);
            if (dealerCenter.HasValue)
            {
                SilksongMod.Vfx.HornetCombatVfx.PlayToolTackHit(dealerCenter.Value);
            }

            await CreatureCmd.Damage(
                choiceContext,
                dealer,
                damage,
                ValueProp.Unpowered,
                owner,
                null,
                null);
            await HornetPollipPouchPower.TryApplyFromSourceAsync(choiceContext, owner, dealer, cardSource: null);
        }

        if (strengthLoss > 0 && !dealer.IsDead && dealer.CanReceivePowers)
        {
            await PowerCmd.Apply<StrengthPower>(
                choiceContext,
                dealer,
                -1m * strengthLoss,
                owner,
                null);
        }
    }

    /// <summary>
    /// 敌方回合全部行动完毕后移除本 Power（持续至你下回合开始前，确保敌方回合内的受击反伤与永久减力量完整生效）。
    /// </summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Enemy)
        {
            await PowerCmd.Remove(this);
        }
    }
}
