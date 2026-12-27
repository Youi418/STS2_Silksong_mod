using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【生质护甲】（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 跨回合保留的蓝色临时生命盾，层数 = 剩余护甲值；
/// - 严格吸收优先级链：普通格挡 → ①【虚化（BeforeOsty）】→ ②【缓冲（AfterOstyLate）】→
///   ③【生质护甲（AfterOstyLate）】→ ④实际生命值（HP）；
///   本 Power 在 <see cref="ModifyHpLostAfterOstyLate"/> 阶段扣除蓝血，并在持有者拥有原版
///   <see cref="BufferPower"/>（Amount &gt; 0）时主动跳过，交由【缓冲】优先抵消；
/// - 实际结算（timing == None）先记录 <c>PendingAbsorb</c>，随后在
///   <see cref="AfterModifyingHpLostAfterOsty"/> 中记录本段蓝血吸收并通过 <c>PowerCmd.ModifyAmount</c>
///   扣除护甲层数（归零自动移除）；被扣除的蓝血经 <see cref="HornetPlasmiumRules.DidLoseHpOrPlasmiumArmor"/>
///   统一视作「失去生命」。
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

    /// <summary>规范模板悬停预览返回通用规则文案；战斗内保持动态层数描述。</summary>
    public override LocString Description =>
        base.IsMutable
            ? base.Description
            : new LocString("powers", base.Id.Entry + ".preview");

    /// <summary>
    /// 格挡与【虚化】之后、原版【缓冲】同阶段的 Late 钩子：若仍存在待扣生命伤害则由生质护甲吸收；
    /// 持有【缓冲】时主动跳过，确保「格挡 → 虚化 → 缓冲 → 生质护甲 → 生命值」顺序。
    /// </summary>
    public override decimal ModifyHpLostAfterOstyLate(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        if (target == null
            || base.Owner == null
            || !ReferenceEquals(target, base.Owner))
        {
            return amount;
        }

        if (target.GetPower<BufferPower>() is { Amount: > 0 })
        {
            return amount;
        }

        if (amount <= 0m || Amount <= 0)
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

    /// <summary>实际伤害应用前扣除本次吸收掉的生质护甲层数并记录蓝血吸收（归零自动移除）。</summary>
    public override async Task AfterModifyingHpLostAfterOsty()
    {
        Data data = GetInternalData<Data>();
        decimal absorb = data.PendingAbsorb;
        data.PendingAbsorb = 0m;
        if (absorb <= 0m || base.Owner == null || Amount <= 0)
        {
            return;
        }

        HornetPlasmiumRules.RecordLastHitAbsorbed(base.Owner, absorb);
        Flash();
        await PowerCmd.ModifyAmount(
            new ThrowingPlayerChoiceContext(),
            this,
            -absorb,
            null,
            null);
    }
}
