using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 初始牌「跳跃」：
/// 1 费技能，【滞空】【佩戴】；打出后使大黄蜂进入空中状态（重复进入不叠加层数）。
/// </summary>
public sealed class HornetJump : HornetInitialCardTemplate, IHornetAirborneSource
{
    private const string AssetEntry = "silksong_mod_card_hornet_jump";

    public HornetJump()
        : base(1, CardType.Skill, CardRarity.Basic, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<CardKeyword> InitialKeywords =>
    [
        SilkKeywords.StayAirborneKeyword
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await HornetRules.EnterAirborneAsync(choiceContext, base.Owner, this);
    }
}
