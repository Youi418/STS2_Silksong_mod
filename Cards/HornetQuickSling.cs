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
/// 蓝色工具「速射索」（Quick Sling）：稀有，2(1) 费，能力，自身。
/// 获得 <see cref="HornetQuickSlingPower"/>（每回合免费重放次数 1(2)）：
/// 每回合打出的前 1(2) 张红色工具自动重放 1 次，且不消耗额外弹药与任何其他资源（能量、灵丝、金币）。
/// </summary>
public sealed class HornetQuickSling : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_quick_sling";
    private const string PowerVarName = "HornetQuickSlingPower";

    public HornetQuickSling()
        : base(2, CardType.Power, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HornetHoverTips.Ammo());

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetQuickSlingPower>(1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetQuickSlingPower>(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[PowerVarName].UpgradeValueBy(1m);
    }
}
