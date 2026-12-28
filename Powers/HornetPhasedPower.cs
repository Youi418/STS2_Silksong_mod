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
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂专属状态【虚化】（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 在 <see cref="ModifyHpLostBeforeOsty"/> 阶段拦截穿盾生命伤害：格挡已先扣除，当本次仍有即将扣除的
///   生命伤害（<c>amount &gt; 0</c>）时返回 0 并消耗 1 层（<see cref="AfterModifyingHpLostBeforeOsty"/>）；
///   严格优先于原版【缓冲】（BufferPower 位于 AfterOstyLate 阶段），且 amount 归零后不会触发
///   猎手专注减半 / 德鲁伊双瞳 / 窃贼印记扣钱 / 深海珍珠清零 / 单怪 3 段穿盾免伤计数等任何掉血联动；
/// - 被格挡完全挡住的伤害（amount 已为 0）不触发、不耗层；
/// - 大黄蜂回合开始时层数减半并向下取整（1 层则直接移除）。
/// </summary>
public sealed class HornetPhasedPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPhasedPowerIcon(),
            SilksongAssetPaths.VanillaHornetPhasedPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPhasedPowerIcon(),
            SilksongAssetPaths.VanillaHornetPhasedPowerIconPlaceholder));

    public override LocString Description =>
        !base.IsMutable || base.Owner == null
            ? new LocString("powers", base.Id.Entry + ".preview")
            : base.Description;

    /// <summary>
    /// 格挡扣除之后、任何 ModifyHpLostAfterOsty（含 BufferPower）之前拦截穿盾生命伤害：
    /// 仅当目标为持有者、仍有即将扣除的生命伤害（&gt; 0）且自身层数 &gt; 0 时归零。
    /// </summary>
    public override decimal ModifyHpLostBeforeOsty(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        if (base.Owner == null || target != base.Owner || amount <= 0m || Amount <= 0)
        {
            return amount;
        }

        return 0m;
    }

    /// <summary>本段伤害被虚化归零后消耗 1 层（已被格挡完全挡住时不会进入本钩子）。</summary>
    public override async Task AfterModifyingHpLostBeforeOsty()
    {
        if (base.Owner == null || Amount <= 0)
        {
            return;
        }

        await PowerCmd.Decrement(this);
    }

    /// <summary>大黄蜂回合开始时层数减半（向下取整）；不足 1 层时移除。</summary>
    public override async Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player || base.Owner == null || Amount <= 0)
        {
            return;
        }

        int next = Amount / 2;
        if (next <= 0)
        {
            await PowerCmd.Remove(this);
            return;
        }

        SetAmount(next);
    }
}
