using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 黄色工具「棘刺手环」（Barbed Bracelet）：罕见，1 费，技能，自身，无消耗。
/// 本回合你造成的所有伤害提高 25(50)%；直到下回合开始，你受到的敌方攻击伤害翻倍
/// （同回合多次打出增伤线性叠加、受击倍率恒为 2 倍不叠乘）。
/// </summary>
public sealed class HornetBarbedBracelet : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_barbed_bracelet";
    private const string BonusVarName = "DamageBonus";

    public HornetBarbedBracelet()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new IntVar(BonusVarName, 25m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await HornetBarbedBraceletPower.ApplyBarbedBraceletAsync(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[BonusVarName].IntValue,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[BonusVarName].UpgradeValueBy(25m);
    }
}
