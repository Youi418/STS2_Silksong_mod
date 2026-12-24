using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂黄色工具【碎壳挂坠】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 每次触发获得的能量数 1(2)（多张叠加累加）；
/// - 反编译核实 <c>AbstractModel.AfterDeath</c> 与 <c>AbstractModel.AfterBlockBroken</c> 均为原版战斗钩子：
///   1. <see cref="AfterDeath"/>：当敌人死亡且未被防死效果阻止（<c>creature.Side == CombatSide.Enemy &amp;&amp; !wasRemovalPrevented</c>）
///      时回复 <see cref="Amount"/> 点能量（<c>PlayerCmd.GainEnergy</c>）；
///   2. <see cref="AfterBlockBroken"/>（由 <c>CreatureCmd.Damage</c> 的 <c>WasBlockBroken</c> 与 <c>CreatureCmd.LoseBlock</c>
///      清空格挡时触发）：当目标是存活敌人（<c>target.Side == CombatSide.Enemy &amp;&amp; target.IsAlive</c>）、
///      且由玩家方生物击破（<c>breaker != null &amp;&amp; breaker.Side == Owner.Side</c>）时回复能量；
///      因 <c>IsAlive</c> 排除了同一击同时破盾并击杀的情况，避免与 <see cref="AfterDeath"/> 重复双触发。
/// </summary>
public sealed class HornetShardPendantPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetShardPendantPowerIcon(),
            SilksongAssetPaths.VanillaHornetShardPendantPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetShardPendantPowerIcon(),
            SilksongAssetPaths.VanillaHornetShardPendantPowerIconPlaceholder));

    /// <summary>敌人死亡（未被防死阻断）时获得能量。</summary>
    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
    {
        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead || Amount <= 0)
        {
            return;
        }

        if (creature == null
            || wasRemovalPrevented
            || ReferenceEquals(creature, owner)
            || creature.Side != CombatSide.Enemy)
        {
            return;
        }

        Player? player = owner.Player;
        if (player == null)
        {
            return;
        }

        Flash();
        await PlayerCmd.GainEnergy(Amount, player);
    }

    /// <summary>存活敌人的格挡被玩家方击破时获得能量（击杀同击已由 AfterDeath 结算，避免重复）。</summary>
    public override async Task AfterBlockBroken(
        PlayerChoiceContext choiceContext,
        Creature target,
        Creature? breaker)
    {
        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead || Amount <= 0)
        {
            return;
        }

        if (target == null
            || !target.IsAlive
            || ReferenceEquals(target, owner)
            || target.Side != CombatSide.Enemy
            || breaker == null
            || breaker.Side != owner.Side)
        {
            return;
        }

        Player? player = owner.Player;
        if (player == null)
        {
            return;
        }

        Flash();
        await PlayerCmd.GainEnergy(Amount, player);
    }
}
