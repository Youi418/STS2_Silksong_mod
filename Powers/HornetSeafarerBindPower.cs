using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【远航者缚丝】状态（Buff / Single），持续到本回合结束：
/// 本回合内持有者的所有攻击牌伤害变为【强制真实伤害】（复用 <see cref="Mechanics.HornetTrueDamageRules"/>：
/// 绕过格挡、减伤、无形与限伤/锁血，直接扣除生命）。
/// 由 <c>HornetSeafarerTrueDamagePatch</c> 拦截 <c>CreatureCmd.Damage</c>，
/// 当造成伤害的是持有者的攻击牌时改由 <c>HornetTrueDamageRules.DealForcedTrueDamageAsync</c> 结算；
/// 我方回合结束时由 <see cref="AfterSideTurnEnd"/> 自动移除。
/// </summary>
public sealed class HornetSeafarerBindPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSeafarerBindPowerIcon(),
            SilksongAssetPaths.VanillaHornetSeafarerBindPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSeafarerBindPowerIcon(),
            SilksongAssetPaths.VanillaHornetSeafarerBindPowerIconPlaceholder));

    /// <summary>该生物当前是否处于【远航者缚丝】的强制真实伤害状态。</summary>
    public static bool IsActiveOn(Creature? creature)
    {
        return creature != null && creature.GetPower<HornetSeafarerBindPower>() != null;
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
