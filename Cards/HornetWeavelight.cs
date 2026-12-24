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
/// 蓝色工具「织光仪」（Weavelight）：罕见，2 费，能力，自身。
/// 获得 <see cref="HornetWeavelightPower"/>：每回合开始额外获得 2(3) 点灵丝；
/// 每累计消耗 3 点灵丝，立即获得 4(6) 点格挡（多张叠加时两数值均累加）。
/// </summary>
public sealed class HornetWeavelight : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_weavelight";
    private const string GainVarName = "Gain";
    private const string BlockVarName = "Block";

    public HornetWeavelight()
        : base(2, CardType.Power, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(GainVarName, 2m),
        new DynamicVar(BlockVarName, 4m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await HornetWeavelightPower.ApplyWeavelightAsync(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[GainVarName].BaseValue,
            base.DynamicVars[BlockVarName].BaseValue,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[GainVarName].UpgradeValueBy(1m);
        base.DynamicVars[BlockVarName].UpgradeValueBy(2m);
    }
}
