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
/// 纹章专属缚丝牌抽象基类：
/// - 统一 1 费、消耗 9 点灵丝（RitsuLib 次级资源卡牌费用系统 + 卡面角标）、技能、【滞空】【佩戴】；
/// - 空中打出不会落地；默认回复 30 点生命（子类可覆写 <see cref="HealAmount"/> 并追加纹章效果）。
/// </summary>
public abstract class LittleHornetCrestBindCard : LittleHornetInitialCardTemplate
{
    /// <summary>所有纹章缚丝牌固定的灵丝消耗量（9 丝）。</summary>
    public const int SilkCost = 9;

    protected LittleHornetCrestBindCard()
        : base(1, CardType.Skill, CardRarity.Basic, TargetType.Self, true)
    {
        // 附加卡片第二费用（灵丝）：由 RitsuLib 统一接入 CanPlay / SpendResources / 卡面角标 / 联机历史
        this.SecondaryCosts().Set(SilkResource.Id, SilkCost);
    }

    protected abstract string AssetEntry { get; }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<CardKeyword> InitialKeywords =>
    [
        SilkKeywords.StayAirborneKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected virtual decimal HealAmount => 30m;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new HealVar(HealAmount)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // 灵丝已在 SpendResources 阶段由 RitsuLib 自动校验并扣除，这里只结算治疗效果。
        await CreatureCmd.Heal(base.Owner.Creature, base.DynamicVars.Heal.BaseValue);
    }
}
