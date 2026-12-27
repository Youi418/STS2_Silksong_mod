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
/// 蓝色工具「注丝套针」（Injector Band）：罕见，1 费，能力，自身。
/// 获得 <see cref="HornetInjectorBandPower"/>：每当你打出 1 张【缚丝】牌（含储备缚丝）时，
/// 获得 1(2) 点能量并抽 1 张牌；多张叠加时回能与抽牌张数均累加。
/// </summary>
public sealed class HornetInjectorBand : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_injector_band";
    private const string PowerVarName = "HornetInjectorBandPower";
    private const int DrawPerCopy = 1;

    public HornetInjectorBand()
        : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HornetHoverTips.Bind());

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetInjectorBandPower>(1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await HornetInjectorBandPower.ApplyInjectorBandAsync(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            DrawPerCopy,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[PowerVarName].UpgradeValueBy(1m);
    }
}
