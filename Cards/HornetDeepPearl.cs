using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

using MegaCrit.Sts2.Core.Models.Powers;
namespace SilksongMod.Cards;

/// <summary>
/// 蓝色工具「深海珍珠」（Deep Pearl）：稀有，2(1) 费，能力，自身。
/// 获得 1 层 <see cref="HornetDeepPearlPower"/>：每打出 7 张牌获得 1 层【无实体】，每失去生命时计数清零。
/// </summary>
public sealed class HornetDeepPearl : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_deep_pearl";
    private const string PowerVarName = "HornetDeepPearlPower";

    public HornetDeepPearl()
        : base(2, CardType.Power, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromPower<IntangiblePower>());

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetDeepPearlPower>(1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetDeepPearlPower>(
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
