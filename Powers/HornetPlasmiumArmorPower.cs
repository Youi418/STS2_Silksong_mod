using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【生质护甲】（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 跨回合保留的蓝色临时生命盾，层数 = 剩余护甲值；
/// - 反编译核实：<c>CreatureCmd.GetDamageResults</c> 先按 <c>Creature.DamageBlockInternal</c> 正常结算格挡，
///   再在 <c>HpLossHookPhase.AfterOsty</c> 阶段断言 <c>ModifyHpLostAfterOsty</c>（非 Late 阶段，早于
///   <c>WeaverSpindle.ModifyHpLostAfterOstyLate</c> 的穿盾单段 20 上限），此处按待扣生命值优先扣除等量护甲；
/// - 预览（timing != <see cref="DamagePreviewTiming.None"/>）只返回减免后的数值，不记录待扣量；
///   实际结算（timing == None）记录 <c>PendingAbsorb</c>，随后由 <c>AfterModifyingHpLostAfterOsty</c>
///   统一通过 <c>PowerCmd.ModifyAmount</c> 扣除护甲层数（归零自动移除本 Power，与 BufferPower 同范式）；
/// - 若护甲吸收全部穿盾伤害，使最终 <c>DamageResult.UnblockedDamage == 0</c>，不会触发「失去生命」惩罚
///   （例如 WeaverSpindle.AfterDamageReceived 中的猎手专注清零判断）。
/// </summary>
public sealed class HornetPlasmiumArmorPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>本次实际伤害计算中由本 Power 吸收的待扣生命值。</summary>
        public decimal PendingAbsorb;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPlasmiumArmorPowerIcon(),
            SilksongAssetPaths.VanillaHornetPlasmiumArmorPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPlasmiumArmorPowerIcon(),
            SilksongAssetPaths.VanillaHornetPlasmiumArmorPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>
    /// 格挡结算之后、待扣生命值优先由生质护甲吸收；返回剩余实际扣血值。
    /// </summary>
    public override decimal ModifyHpLostAfterOsty(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        if (target == null
            || base.Owner == null
            || !ReferenceEquals(target, base.Owner)
            || amount <= 0m
            || Amount <= 0)
        {
            return amount;
        }

        decimal absorb = System.Math.Min(amount, (decimal)Amount);
        if (absorb <= 0m)
        {
            return amount;
        }

        if (timing == DamagePreviewTiming.None)
        {
            GetInternalData<Data>().PendingAbsorb = absorb;
        }

        return amount - absorb;
    }

    /// <summary>实际伤害应用前扣除本次吸收掉的生质护甲层数（归零自动移除）。</summary>
    public override async Task AfterModifyingHpLostAfterOsty()
    {
        Data data = GetInternalData<Data>();
        decimal absorb = data.PendingAbsorb;
        data.PendingAbsorb = 0m;
        if (absorb <= 0m || base.Owner == null || Amount <= 0)
        {
            return;
        }

        Flash();
        await PowerCmd.ModifyAmount(
            new ThrowingPlayerChoiceContext(),
            this,
            -absorb,
            null,
            null);
    }
}
