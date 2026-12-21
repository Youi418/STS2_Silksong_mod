using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Mechanics;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 初始牌「缚丝」：
/// 0 费，消耗 9 点灵丝，技能，【滞空】【佩戴】；回复 30 点生命值（空中打出不会落地）。
/// 灵丝费用通过 RitsuLib 次级资源卡牌费用系统挂接（<c>SecondaryCosts().Set</c>）：
/// 灵丝不足时 <c>CardModel.CanPlay</c> 自动阻止打出（BlockedByCardLogic），打出时随 SpendResources 自动扣除灵丝，
/// 卡面左上角显示灵丝副费用角标。
/// 猎手纹章下无特殊效果。
/// </summary>
public sealed class HornetBind : HornetInitialCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_bind";

    /// <summary>灵丝消耗量（当前阶段固定 9 丝）。</summary>
    public const int SilkCost = 9;

    public HornetBind()
        : base(0, CardType.Skill, CardRarity.Basic, TargetType.Self, true)
    {
        // 附加卡片第二费用（灵丝）：由 RitsuLib 统一接入 CanPlay / SpendResources / 卡面角标 / 联机历史
        this.SecondaryCosts().Set(SilkResource.Id, SilkCost);
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<CardKeyword> InitialKeywords =>
    [
        SilkKeywords.StayAirborneKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip()
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new HealVar(30m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // 灵丝已在 SpendResources 阶段由 RitsuLib 自动校验并扣除，这里只结算治疗效果。
        await CreatureCmd.Heal(base.Owner.Creature, base.DynamicVars.Heal.BaseValue);
    }
}
