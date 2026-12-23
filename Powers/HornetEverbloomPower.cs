using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【永绽花】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Single"/>，单层不可叠加）：
/// 本场战斗中持有者不会获得任何负面效果。
/// - 拦截钩子：<see cref="AbstractModel.TryModifyPowerAmountReceived"/>（与原版 <c>ArtifactPower</c> 同一入口，
///   同时覆盖 <c>PowerCmd.Apply</c> 新增与 <c>PowerCmd.ModifyAmount</c> 叠加两条路径）；
/// - 通过 <c>canonicalPower.GetTypeForAmount(amount)</c> 判断实际生效类型为 <see cref="PowerType.Debuff"/> 时将施加量归零，
///   既拦截敌方施加的减益 Power，也拦截负力量/负敏捷等负层数施加；本 Power 自身不消耗。
/// </summary>
public sealed class HornetEverbloomPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetEverbloomPowerIcon(),
            SilksongAssetPaths.VanillaHornetEverbloomPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetEverbloomPowerIcon(),
            SilksongAssetPaths.VanillaHornetEverbloomPowerIconPlaceholder));

    public override bool TryModifyPowerAmountReceived(
        PowerModel canonicalPower,
        Creature target,
        decimal amount,
        Creature? applier,
        out decimal modifiedAmount)
    {
        if (target == base.Owner
            && canonicalPower != null
            && canonicalPower.GetTypeForAmount(amount) == PowerType.Debuff)
        {
            modifiedAmount = 0m;
            return true;
        }

        modifiedAmount = amount;
        return false;
    }
}
