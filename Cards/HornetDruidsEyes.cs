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
/// 蓝色工具「德鲁伊双瞳」（Druid's Eyes）：罕见，1 费，能力，自身。
/// 获得 <see cref="HornetDruidsEyesPower"/>：每当你实际失去生命（每段掉血分别生效）时，
/// 获得 1(2) 点灵丝并抽 1 张牌；多张叠加时灵丝与抽牌张数均累加。
/// </summary>
public sealed class HornetDruidsEyes : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_druids_eyes";
    private const string PowerVarName = "HornetDruidsEyesPower";
    private const int DrawPerCopy = 1;

    public HornetDruidsEyes()
        : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetDruidsEyesPower>(1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await HornetDruidsEyesPower.ApplyDruidsEyesAsync(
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
