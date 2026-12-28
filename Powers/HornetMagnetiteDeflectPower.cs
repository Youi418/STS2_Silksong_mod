using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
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
/// 大黄蜂黄色工具【磁石骰】5～6 点衍生的【磁石偏转】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 可偏转次数（每次触发消耗 1 层）；
/// - 反编译核实（参考 <c>IntangiblePower</c> / <c>BufferPower</c> / <c>HornetPlasmiumArmorPower</c>）：
///   <see cref="ModifyHpLostAfterOstyLate"/> 在格挡结算后、其他减伤之后检查本次待扣生命：
///   仅当目标是持有者、本次为敌方攻击伤害（<see cref="HornetCombatRules.IsEnemyAttackDamage"/>：
///   敌方怪物正在攻击行动且为受力量加成的攻击伤害）、且待扣生命 <c>&gt; 1</c> 时返回 <c>1m</c>；
///   伤害预览复用同一纯函数，不修改任何状态；
/// - <see cref="AfterModifyingHpLostAfterOsty"/> 仅在实际伤害结算且本 Power 确实改写了最终生命损失时被引擎回调，
///   此处消耗 1 层（归零由 <c>PowerCmd.Decrement</c> 自动移除）；
/// - 直到大黄蜂下回合开始（<see cref="BeforeSideTurnStart"/>，<c>side == CombatSide.Player</c>）自动移除，
///   完整覆盖本回合与接下来的敌方回合。
/// </summary>
public sealed class HornetMagnetiteDeflectPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetMagnetiteDeflectPowerIcon(),
            SilksongAssetPaths.VanillaHornetMagnetiteDeflectPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetMagnetiteDeflectPowerIcon(),
            SilksongAssetPaths.VanillaHornetMagnetiteDeflectPowerIconPlaceholder));

    public override LocString Description =>
        !base.IsMutable || base.Owner == null
            ? new LocString("powers", base.Id.Entry + ".preview")
            : base.Description;

    /// <summary>
    /// 本回合下次受到敌方攻击伤害时，将本次待承受的生命伤害偏转为 1 点（纯只读，兼容伤害预览）。
    /// </summary>
    public override decimal ModifyHpLostAfterOstyLate(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        Creature? owner = base.Owner;
        if (!CombatManager.Instance.IsInProgress
            || owner == null
            || owner.IsDead
            || Amount <= 0
            || !ReferenceEquals(target, owner)
            || amount <= 1m)
        {
            return amount;
        }

        return HornetCombatRules.IsEnemyAttackDamage(dealer, props) ? 1m : amount;
    }

    /// <summary>实际伤害结算生效且本 Power 已偏转伤害：消耗 1 层。</summary>
    public override async Task AfterModifyingHpLostAfterOsty()
    {
        Creature? owner = base.Owner;
        if (!base.IsMutable || owner == null || owner.IsDead || Amount <= 0)
        {
            return;
        }

        Flash();
        if (Amount <= 1)
        {
            await PowerCmd.Remove(this);
        }
        else
        {
            await PowerCmd.Decrement(this);
        }
    }

    /// <summary>大黄蜂下回合开始时自动移除本 Power（覆盖完整敌方回合）。</summary>
    public override async Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && base.Owner != null)
        {
            await PowerCmd.Remove(this);
        }
    }
}
