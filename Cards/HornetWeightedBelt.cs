using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 黄色工具「负重环带」（Weighted Belt）：罕见，1 费，技能，自身，无消耗。
/// 打出后，本回合结束时每留有 1 张未打出的手牌，下回合开始时获得 4(6) 点格挡与 1 点灵丝。
/// </summary>
public sealed class HornetWeightedBelt : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_weighted_belt";
    private const int SilkPerRetainedCard = 1;

    public HornetWeightedBelt()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.Static(StaticHoverTip.Block));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(4m, ValueProp.Unpowered)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await HornetWeightedBeltPower.ApplyWeightedBeltAsync(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars.Block.BaseValue,
            SilkPerRetainedCard,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(2m);
    }
}
