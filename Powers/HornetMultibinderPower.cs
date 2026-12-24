using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【多重缚丝器】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Single"/>）：
/// - 通过 <see cref="ModifyCardPlayCount"/> 为持有者打出的任意【缚丝】（<see cref="HornetCrestBindCard"/>）
///   追加 1 次完整执行（<c>playCount + 1</c>）；
/// - 反编译核实 <c>CardModel.OnPlayWrapper</c> 的重放循环会完整执行每轮 <c>OnPlay</c> 与
///   <c>Hook.AfterCardPlayed</c>，而 <c>SpendResources</c>（含 RitsuLib 扣丝）仅在进入循环前调用一次，
///   因此重放不二次扣丝，且第 2 次触发照常执行格挡 / 回血配额判定、纹章特效与
///   <see cref="HornetBindRules.NotifyBindExecutedAsync"/> 的全部缚丝联动（护佑钟 / 锯齿环 / 注丝套针 / 爪镜等）。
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

    public override int ModifyCardPlayCount(CardModel card, Creature? target, int playCount)
    {
        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead || card is not HornetCrestBindCard || !card.IsMutable)
        {
            return playCount;
        }

        if (owner.Player == null || card.Owner != owner.Player)
        {
            return playCount;
        }

        return playCount + 1;
    }
}
