using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Potions;

/// <summary>
/// 大黄蜂专属药水「苔莓浓汤」（Mossberry Stew）：罕见，仅战斗中使用，目标自身；
/// 获得 6 点灵丝（<see cref="SilkResource.GainSilk"/>）并回复 10 点生命（<see cref="CreatureCmd.Heal"/>）；
/// 含回血效果，禁用战斗内随机生成（<see cref="CanBeGeneratedInCombat"/> = false）。
/// </summary>
public sealed class HornetMossberryStewPotion : ModPotionTemplate
{
    private const string AssetStem = "silksong_mod_potion_hornet_mossberry_stew";
    private const int SilkAmount = 6;

    public override PotionRarity Rarity => PotionRarity.Uncommon;

    public override PotionUsage Usage => PotionUsage.CombatOnly;

    public override TargetType TargetType => TargetType.Self;

    public override bool CanBeGeneratedInCombat => false;

    public override PotionAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.PotionTexture(AssetStem),
            SilksongAssetPaths.VanillaPotionIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.PotionOutlineTexture(AssetStem),
            SilksongAssetPaths.VanillaPotionIconPlaceholder));

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new HealVar(10m),
        new IntVar("Silk", SilkAmount)
    ];

    protected override async Task OnUse(PlayerChoiceContext choiceContext, Creature? target)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await SilkResource.GainSilk(base.Owner, base.DynamicVars["Silk"].IntValue, null);
        await CreatureCmd.Heal(base.Owner.Creature, base.DynamicVars.Heal.BaseValue);
    }
}
