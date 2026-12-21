using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 初始牌「跳跃」：
/// 1 费技能，【佩戴】（无【滞空】）；打出后直接进入空中状态（进入空中类牌不触发当次落地）。
/// 空中状态下禁用，落地后解除。
/// </summary>
public sealed class LittleHornetJump : LittleHornetInitialCardTemplate, ILittleHornetAirborneSource
{
    private const string AssetEntry = "silksong_mod_card_little_hornet_jump";

    public LittleHornetJump()
        : base(1, CardType.Skill, CardRarity.Basic, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<CardKeyword> InitialKeywords => [];

    /// <summary>空中状态下禁用「跳跃」；蓄力期间允许打出（用于触发蓄力攻击减费）。</summary>
    protected override bool IsPlayableInCurrentState()
    {
        return base.Owner == null || !LittleHornetRules.IsAirborne(base.Owner);
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await LittleHornetRules.EnterAirborneAsync(choiceContext, base.Owner, this);
    }
}
