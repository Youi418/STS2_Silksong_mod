using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 临时占位牌「丝线占位牌」：0 费技能，带【消耗】，无任何效果。
/// 由 [测试] 塞牌过手生成到手中，用于把当前手牌顶到 14 张验证手牌上限。
/// 令牌稀有度（Token），不会进入随机奖励/商店卡池。
/// </summary>
public sealed class HornetFillerCard : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_filler_card";

    public HornetFillerCard()
        : base(0, CardType.Skill, CardRarity.Token, TargetType.Self, false)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Exhaust
    ];

    protected override Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        return Task.CompletedTask;
    }
}
