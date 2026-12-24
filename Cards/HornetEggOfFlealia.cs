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
/// 蓝色工具「蚤母卵」（Egg of Flealia）：罕见，1 费，能力，自身。
/// 获得 <see cref="HornetEggOfFlealiaPower"/>：当生命值 ≥ 100(80)% 时，
/// 所有灵丝技能灵丝消耗 -1（最低 1，与白槽减费叠加），
/// 且每回合首次打出灵丝技能时抽 1 张牌（每张蚤母卵可抽 1 张）。
/// </summary>
public sealed class HornetEggOfFlealia : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_egg_of_flealia";
    private const string ThresholdVarName = "Threshold";
    private const decimal BaseThresholdPercent = 100m;
    private const decimal UpgradeThresholdDelta = -20m;

    public HornetEggOfFlealia()
        : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(ThresholdVarName, BaseThresholdPercent)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        int thresholdPercent = (int)base.DynamicVars[ThresholdVarName].BaseValue;
        await HornetEggOfFlealiaPower.ApplyEggOfFlealiaAsync(
            choiceContext,
            base.Owner.Creature,
            thresholdPercent,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[ThresholdVarName].UpgradeValueBy(UpgradeThresholdDelta);
    }
}
