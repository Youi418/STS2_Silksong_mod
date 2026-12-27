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
/// 蓝色工具「锯齿环」（Sawtooth Circlet）：罕见，1 费，能力，自身。
/// 获得 <see cref="HornetSawtoothCircletPower"/>：每当你打出技能牌或发动【缚丝】时，
/// 对随机一名存活敌人造成 4(6) 点伤害；缚丝技能牌不会重复触发两次。
/// </summary>
public sealed class HornetSawtoothCirclet : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_sawtooth_circlet";
    private const string PowerVarName = "HornetSawtoothCircletPower";

    public HornetSawtoothCirclet()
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
        new PowerVar<HornetSawtoothCircletPower>(4m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetSawtoothCircletPower>(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[PowerVarName].UpgradeValueBy(2m);
    }
}
