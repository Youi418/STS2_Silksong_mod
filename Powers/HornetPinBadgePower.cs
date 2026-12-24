using System;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Cards;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【针徽】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 针徽层数（每层使本场战斗全部【蓄力斩】能量消耗 -1，多张叠加）；
/// - 覆写 <see cref="TryModifyEnergyCostInCombat"/>：持有者打出的任意
///   <see cref="HornetCrestChargeSlashCard"/> 费用改为 <c>Math.Max(0, originalCost - Amount)</c>；
///   <paramref name="originalCost"/> 已包含蓄力斩自身保留降费等已有修正，因此天然与其叠加（3 → 2 → 1 费），最低 0 费。
/// </summary>
public sealed class HornetPinBadgePower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPinBadgePowerIcon(),
            SilksongAssetPaths.VanillaHornetPinBadgePowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPinBadgePowerIcon(),
            SilksongAssetPaths.VanillaHornetPinBadgePowerIconPlaceholder));

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead || Amount <= 0 || card is not HornetCrestChargeSlashCard)
        {
            return false;
        }

        Player? player = owner.Player;
        if (player == null || card.Owner == null || card.Owner != player)
        {
            return false;
        }

        decimal reducedCost = Math.Max(0m, originalCost - Amount);
        if (reducedCost >= originalCost)
        {
            return false;
        }

        modifiedCost = reducedCost;
        return true;
    }
}
