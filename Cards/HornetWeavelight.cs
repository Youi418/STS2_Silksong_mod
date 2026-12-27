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
/// 蓝色工具「织光仪」（Weavelight）：稀有，2(1) 费，能力，自身。
/// 获得 1 层 <see cref="HornetWeavelightPower"/>：使【丝之心】每回合开始自动补丝的保底目标值 +1
/// （多张叠加；回合开始目标 = 已收集丝之心层数 + 织光仪层数；0 个丝之心时补至 1 丝）。
/// </summary>
public sealed class HornetWeavelight : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_weavelight";
    private const string PowerVarName = "HornetWeavelightPower";

    public HornetWeavelight()
        : base(2, CardType.Power, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HornetHoverTips.SilkHeart());

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetWeavelightPower>(1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetWeavelightPower>(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        base.EnergyCost.UpgradeBy(-1);
    }
}
