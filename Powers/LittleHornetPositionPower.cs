using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Localization;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂身位状态（专属状态 Power，<see cref="PowerStackType.Counter"/>：层数即当前点位 1～6）：
/// - 战斗开始默认 1 号位（不触发抵达 1 号位的转向），回合结束保留至下回合；
/// - 受保护不可被净化/移除（实现 <see cref="ILittleHornetSpatialProtectedPower"/>）；
/// - 动态悬停描述显示当前点位与对应身位减伤（1/6 ×0.5、2/5 ×0.75、3/4 ×1.0）；
/// - 身位叠乘减伤与单段 20 点上限由 <see cref="LittleHornetSpatialRules.ApplyLittleHornetDamageModifiers"/>
///   在 Hook.ModifyDamage 上统一结算（读取本 Power 层数作为当前点位）。
/// </summary>
public sealed class LittleHornetPositionPower : ModPowerTemplate, ILittleHornetSpatialProtectedPower
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPositionPowerIcon(),
            SilksongAssetPaths.VanillaHornetPositionPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPositionPowerIcon(),
            SilksongAssetPaths.VanillaHornetPositionPowerIconPlaceholder));

    /// <summary>动态描述：当前位置与对应减伤倍率。</summary>
    public override LocString Description
    {
        get
        {
            int position = Amount is >= LittleHornetSpatialRules.MinPosition and <= LittleHornetSpatialRules.MaxPosition
                ? Amount
                : LittleHornetSpatialRules.MinPosition;
            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Position", position);
            description.Add("Multiplier", LittleHornetSpatialRules.GetPositionDamageMultiplierText(position));
            return description;
        }
    }

}
