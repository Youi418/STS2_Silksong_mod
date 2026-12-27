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
/// 蓝色工具「护佑钟」（Warding Bell）：罕见，1 费，能力，自身。
/// 获得 <see cref="HornetWardingBellPower"/>（10(14) 层）：每当你打出 1 张【缚丝】牌（含储备缚丝）时，
/// 额外获得等同于层数的格挡并清除自身 1 层随机负面状态，同时播原版金钟护盾 VFX 与音效。
/// 本牌正式替代并彻底删除防崩占位牌。
/// </summary>
public sealed class HornetWardingBell : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_warding_bell";
    private const string PowerVarName = "HornetWardingBellPower";

    public HornetWardingBell()
        : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HornetHoverTips.Bind(),
            HoverTipFactory.Static(StaticHoverTip.Block));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetWardingBellPower>(10m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetWardingBellPower>(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[PowerVarName].UpgradeValueBy(4m);
    }
}
