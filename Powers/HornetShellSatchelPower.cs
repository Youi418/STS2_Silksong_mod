using MegaCrit.Sts2.Core.Entities.Powers;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂黄色工具【壳囊】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 本场战斗为全部红色工具提供的临时弹药上限增量（每张壳囊 +1，多张叠加）；
/// - <see cref="Cards.HornetRedToolCard.GetMaxAmmo"/> 在战斗内读取本 Power 的 Amount 并累加到 <c>MaxAmmo</c>；
/// - 战斗结束 Power 随战斗清理，红工具 <c>MaxAmmo</c> 自动还原为原值，无战外污染。
/// </summary>
public sealed class HornetShellSatchelPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetShellSatchelPowerIcon(),
            SilksongAssetPaths.VanillaHornetShellSatchelPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetShellSatchelPowerIcon(),
            SilksongAssetPaths.VanillaHornetShellSatchelPowerIconPlaceholder));
}
