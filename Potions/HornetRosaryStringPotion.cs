using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Potions;

/// <summary>
/// 大黄蜂专属药水「念珠串」（Rosary String）：普通，可在任意时刻使用（<see cref="PotionUsage.AnyTime"/>），目标自身。
/// 获得 80 金币（<see cref="GoldVar"/>）；禁用战斗内随机生成（<see cref="CanBeGeneratedInCombat"/> = false），防止战斗中炼药刷金。
/// </summary>
public sealed class HornetRosaryStringPotion : ModPotionTemplate
{
    private const string AssetStem = "silksong_mod_potion_hornet_rosary_string";

    public override PotionRarity Rarity => PotionRarity.Common;

    public override PotionUsage Usage => PotionUsage.AnyTime;

    public override TargetType TargetType => TargetType.Self;

    public override bool CanBeGeneratedInCombat => false;

    public override PotionAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.PotionTexture(AssetStem),
            SilksongAssetPaths.VanillaPotionIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.PotionOutlineTexture(AssetStem),
            SilksongAssetPaths.VanillaPotionIconPlaceholder));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new GoldVar(80)
    ];

    protected override async Task OnUse(PlayerChoiceContext choiceContext, Creature? target)
    {
        if (base.Owner == null)
        {
            return;
        }

        await PlayerCmd.GainGold(base.DynamicVars.Gold.BaseValue, base.Owner);
    }
}
