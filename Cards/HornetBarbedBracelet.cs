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
/// 黄色工具「棘刺手环」（Barbed Bracelet）：罕见，1 费，能力，自身。
/// 获得 <see cref="HornetBarbedBraceletPower"/>：你造成的所有伤害提高 25(50)%，
/// 但每次受到敌方攻击伤害翻倍（受击倍率恒为 ×2 不叠乘）。
/// </summary>
public sealed class HornetBarbedBracelet : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_barbed_bracelet";
    private const string PowerVarName = "HornetBarbedBraceletPower";

    public HornetBarbedBracelet()
        : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetBarbedBraceletPower>(25m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetBarbedBraceletPower>(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[PowerVarName].UpgradeValueBy(25m);
    }
}
