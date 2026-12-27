using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂黄色工具【亡虫囊+】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Single"/>）：
/// - <see cref="ShouldPlayerResetEnergy"/>：仅对持有者返回 false，使本回合未消耗能量在下次玩家回合开始时保留，
///   与原版 <c>IceCream</c> 同源（随后照常叠加下回合最大能量）；
/// - <see cref="AfterEnergyReset"/>（触发顺序在 <see cref="ShouldPlayerResetEnergy"/> 之后）：
///   在本次能量保留已生效后立即移除自身，确保仅生效 1 次。
/// </summary>
public sealed class HornetConserveEnergyPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetConserveEnergyPowerIcon(),
            SilksongAssetPaths.VanillaHornetConserveEnergyPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetConserveEnergyPowerIcon(),
            SilksongAssetPaths.VanillaHornetConserveEnergyPowerIconPlaceholder));

    public override bool ShouldPlayerResetEnergy(Player player) => player != base.Owner?.Player;

    public override async Task AfterEnergyReset(Player player)
    {
        if (base.Owner == null || player == null || !ReferenceEquals(player, base.Owner.Player))
        {
            return;
        }

        await PowerCmd.Remove(this);
    }
}
