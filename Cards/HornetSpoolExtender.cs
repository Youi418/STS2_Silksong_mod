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
/// 蓝色工具「丝轴延展器」（Spool Extender）：稀有，1 费，能力，自身。
/// 获得 <see cref="HornetSpoolExtenderPower"/>：本场战斗灵丝上限 +6(9)（可突破 9 显示），
/// 立即获得 4(6) 点灵丝；每当灵丝溢出时，每溢出 2 点改为抽 1 张牌（余数保留）。
/// </summary>
public sealed class HornetSpoolExtender : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_spool_extender";
    private const string PowerVarName = "HornetSpoolExtenderPower";
    private const string SilkGainVarName = "SilkGain";
    private const decimal BaseImmediateSilkGain = 4m;
    private const decimal UpgradeImmediateSilkGain = 2m;

    public HornetSpoolExtender()
        : base(1, CardType.Power, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetSpoolExtenderPower>(6m),
        new DynamicVar(SilkGainVarName, BaseImmediateSilkGain)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        if (owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetSpoolExtenderPower>(
            choiceContext,
            owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            owner.Creature,
            this);

        // 刷新灵丝计数器上限显示（突破 9，如 0/15），随后立即获得 4(6) 点灵丝。
        SilkResource.NotifyMaxAmountChanged(owner);
        await SilkResource.GainSilk(owner, (int)base.DynamicVars[SilkGainVarName].BaseValue, this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[PowerVarName].UpgradeValueBy(3m);
        base.DynamicVars[SilkGainVarName].UpgradeValueBy(UpgradeImmediateSilkGain);
    }
}
