using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 新「大黄蜂（Hornet）」白板占位牌「丝线编织」：
/// 1 费技能，获得 2 点灵丝；若当前灵丝不少于 3 点，则消耗 3 点灵丝并抽 1 张牌。
/// 用于验证新角色可正常获取/消耗共享灵丝副资源（0～9 上限）。
/// </summary>
public sealed class HornetSilkWeave : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_silk_weave";
    private const int GainAmount = 2;
    private const int SpendThreshold = 3;

    public HornetSilkWeave()
        : base(1, CardType.Skill, CardRarity.Basic, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.Owner)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CardsVar(1)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await SilkResource.GainSilk(base.Owner, GainAmount, this);
        if (SilkResource.GetSilk(base.Owner) >= SpendThreshold
            && await SilkResource.SpendSilk(base.Owner, SpendThreshold, this, this))
        {
            await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, base.Owner);
        }
    }
}
