using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 蓝色工具「针徽」（Pin Badge）：稀有，2(1) 费，能力，自身。
/// 获得 1 层 <see cref="HornetPinBadgePower"/>：本场战斗中，持有者的所有【蓄力斩】
/// （<see cref="HornetCrestChargeSlashCard"/>）能量消耗 -1（与蓄力斩自身保留降费叠加，最低 0 费；多层叠加）。
/// </summary>
public sealed class HornetPinBadge : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_pin_badge";
    private const string PowerVarName = "HornetPinBadgePower";

    public HornetPinBadge()
        : base(2, CardType.Power, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetPinBadgePower>(1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetPinBadgePower>(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        base.EnergyCost.UpgradeBy(-1);
    }
}
