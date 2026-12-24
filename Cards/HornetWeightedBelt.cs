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
/// 黄色工具「负重环带」（Weighted Belt）：罕见，1 费，能力，自身。
/// 获得 <see cref="HornetWeightedBeltPower"/>：免疫敌方的强制弃牌与塞牌干扰；
/// 回合结束时每留有 1 张未打出的手牌，下回合开始获得 3(4) 点格挡与 1 点灵丝（多张叠加累加）。
/// </summary>
public sealed class HornetWeightedBelt : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_weighted_belt";
    private const string PowerVarName = "HornetWeightedBeltPower";
    private const int SilkPerCard = 1;

    public HornetWeightedBelt()
        : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetWeightedBeltPower>(3m)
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
            base.DynamicVars[PowerVarName].BaseValue,
            SilkPerCard,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[PowerVarName].UpgradeValueBy(1m);
    }
}
