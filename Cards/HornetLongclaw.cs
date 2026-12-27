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
/// 蓝色工具「长爪」（Longclaw）：罕见，1 费，能力，自身。
/// 获得 <see cref="HornetLongclawPower"/>（20%(40%)）：所有单体【织针】攻击对主目标造成伤害后，
/// 对左右相邻的存活敌人各造成主目标本次伤害 20%(40%) 的溅射伤害（明确排除【蓄力斩】，不递归触发）。
/// </summary>
public sealed class HornetLongclaw : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_longclaw";
    private const string PowerVarName = "HornetLongclawPower";

    public HornetLongclaw()
        : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromKeyword(SilkKeywords.NeedleKeyword),
            HornetHoverTips.ChargeSlash());

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetLongclawPower>(20m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetLongclawPower>(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[PowerVarName].UpgradeValueBy(20m);
    }
}
