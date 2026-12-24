using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂黄色工具【棘刺手环】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 持有者造成伤害的增伤百分比 25(50)（多张叠加累加）；
/// - 重写 <see cref="ModifyDamageMultiplicative"/>：
///   1. 当 <c>dealer == Owner</c> 时返回 <c>1m + Amount / 100m</c>（覆盖攻击牌、灵丝技能、红工具、反伤等由持有者造成的全部常规伤害）；
///   2. 当 <c>target == Owner</c> 且 <see cref="HornetCombatRules.IsEnemyAttackDamage"/> 为真（敌方怪物攻击行动产生的受力量加成攻击伤害）时
///      恒返回 <c>2m</c>（受击翻倍不随层数叠乘）；
/// - 因伤害倍率在格挡扣除前结算，穿透格挡后的待扣生命仍由 <c>WeaverSpindle.ModifyHpLostAfterOstyLate</c>
///   既有的单段 20 伤上限保护，不会被本 Power 跳过。
/// </summary>
public sealed class HornetBarbedBraceletPower : ModPowerTemplate
{
    private const decimal IncomingAttackMultiplier = 2m;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetBarbedBraceletPowerIcon(),
            SilksongAssetPaths.VanillaHornetBarbedBraceletPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetBarbedBraceletPowerIcon(),
            SilksongAssetPaths.VanillaHornetBarbedBraceletPowerIconPlaceholder));

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead || Amount <= 0)
        {
            return 1m;
        }

        if (ReferenceEquals(dealer, owner))
        {
            return 1m + Amount / 100m;
        }

        if (ReferenceEquals(target, owner) && HornetCombatRules.IsEnemyAttackDamage(dealer, props))
        {
            return IncomingAttackMultiplier;
        }

        return 1m;
    }
}
