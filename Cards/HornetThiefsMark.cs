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
/// 黄色工具「窃贼印记」（Thief's Mark）：罕见，1 费，能力，自身。
/// 获得 <see cref="HornetThiefsMarkPower"/>：战斗结束时额外掉落 50 金币；
/// 本场战斗中每次失去生命时，扣除 8(5) 金币（仅实际掉血扣钱，完全格挡不扣）。
/// </summary>
public sealed class HornetThiefsMark : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_thiefs_mark";
    private const string PowerVarName = "HornetThiefsMarkPower";
    private const int BonusGoldPerCopy = 50;
    private const decimal UpgradePenaltyReduction = 3m;

    public HornetThiefsMark()
        : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetThiefsMarkPower>(8m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await HornetThiefsMarkPower.ApplyThiefsMarkAsync(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            BonusGoldPerCopy,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[PowerVarName].UpgradeValueBy(-UpgradePenaltyReduction);
    }
}
