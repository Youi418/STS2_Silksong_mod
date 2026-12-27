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
/// 蓝色工具「裂痕面具」（Fractured Mask）：稀有，1 费，技能，自身（<see cref="CardKeyword.Exhaust"/> 消耗）。
/// 获得 1 层 <see cref="HornetFracturedMaskPower"/>：抵挡下一次致死伤害并将其降为 0，立刻回复 6(9) 点灵丝。
/// </summary>
public sealed class HornetFracturedMask : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_fractured_mask";
    private const string PowerVarName = "HornetFracturedMaskPower";

    public HornetFracturedMask()
        : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Exhaust
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromPower<HornetFracturedMaskPower>());

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetFracturedMaskPower>(6m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await HornetFracturedMaskPower.ApplyMaskAsync(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[PowerVarName].UpgradeValueBy(3m);
    }
}
