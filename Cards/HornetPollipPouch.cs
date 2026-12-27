using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 蓝色工具「花芯囊」（Pollip Pouch）：罕见，1 费，能力，自身。
/// 获得 <see cref="HornetPollipPouchPower"/>（2(3) 层）：所有红色工具（含衍生伤害与【齿轮蜂】）造成伤害时，
/// 额外对目标施加等量层数的原版【中毒】（<see cref="PoisonPower"/>）；持有期间红工具卡面 / 投射物 / 齿轮蜂自动紫毒染色。
/// </summary>
public sealed class HornetPollipPouch : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_pollip_pouch";
    private const string PowerVarName = "HornetPollipPouchPower";

    public HornetPollipPouch()
        : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromPower<PoisonPower>(),
            HornetHoverTips.Cogfly());

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetPollipPouchPower>(2m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetPollipPouchPower>(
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
