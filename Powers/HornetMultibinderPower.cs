using MegaCrit.Sts2.Core.Entities.Powers;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【多重缚丝器】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Single"/>）：
/// - 仅作为“本次缚丝执行次数 +1”的状态标识，由 <see cref="Mechanics.HornetBindRules.GetTotalBindExecutionCount"/>
///   统一读取（至多 +1，多张不叠加）；
/// - <b>严禁</b>通过 <c>ModifyCardPlayCount</c> 重放卡牌：重放会让护佑钟 / 注丝套针等出牌级效果与回血配额被重复结算，
///   并把远航者 3 次放大成 6 次、叠加两张变成 5 次；
/// - 追加的 1 段执行与基础执行处于同一循环内，作用于格挡/回血（或转盾）、纹章特效与执行级联动（爪镜/锯齿环），
///   不增加出牌级（护佑钟/注丝套针）触发次数，也不额外消耗每战回血配额。
/// </summary>
public sealed class HornetMultibinderPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetMultibinderPowerIcon(),
            SilksongAssetPaths.VanillaHornetMultibinderPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetMultibinderPowerIcon(),
            SilksongAssetPaths.VanillaHornetMultibinderPowerIconPlaceholder));
}
