using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂红色工具【盐爆弹】衍生的负面状态【盐蚀】（<see cref="PowerType.Debuff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 每层使持有者造成的攻击伤害降低 10%（<see cref="ModifyDamageMultiplicative"/>，
///   当 <c>dealer == Owner</c> 且 <c>props.IsPoweredAttack()</c> 时返回 <c>Max(0, 1 - 0.10 × Amount)</c>，上限降低 100%）；
/// - 每回合结束（持有者所在方回合结束时，与原版 <see cref="MegaCrit.Sts2.Core.Models.Powers.WeakPower"/> 同一时机）
///   调用 <see cref="PowerCmd.TickDownDuration"/> 衰减 1 层（尊重 <c>SkipNextDurationTick</c>）。
/// </summary>
public sealed class HornetSaltErosionPower : ModPowerTemplate
{
    private const decimal DamageReductionPerStack = 0.10m;

    public override PowerType Type => PowerType.Debuff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSaltErosionPowerIcon(),
            SilksongAssetPaths.VanillaHornetSaltErosionPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSaltErosionPowerIcon(),
            SilksongAssetPaths.VanillaHornetSaltErosionPowerIconPlaceholder));

    /// <summary>每层使目标攻击伤害降低 10%（最低为 0 倍），与原版虚弱乘区同层叠加。</summary>
    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        Creature? owner = base.Owner;
        if (owner == null || dealer != owner || !props.IsPoweredAttack())
        {
            return 1m;
        }

        return Math.Max(0m, 1m - DamageReductionPerStack * Amount);
    }

    /// <summary>持有者所在方回合结束时衰减 1 层（刚施加的当回合不提前衰减）。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (base.Owner != null && side == base.Owner.Side)
        {
            await PowerCmd.TickDownDuration(this);
        }
    }
}
