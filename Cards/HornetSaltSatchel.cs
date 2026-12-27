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
/// 蓝色工具「盐袋」（Salt Satchel）：罕见，1 费，能力，自身。
/// 获得 <see cref="HornetSaltSatchelPower"/>：所有【蓄力斩】伤害提高 20%，
/// 且【蓄力斩】命中敌人时额外施加 3(4) 层【盐蚀】。
/// </summary>
public sealed class HornetSaltSatchel : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_salt_satchel";
    private const string PowerVarName = "HornetSaltSatchelPower";

    public HornetSaltSatchel()
        : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HornetHoverTips.ChargeSlash(),
            HoverTipFactory.FromPower<HornetSaltErosionPower>());

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetSaltSatchelPower>(3m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await HornetSaltSatchelPower.ApplySaltSatchelAsync(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[PowerVarName].UpgradeValueBy(1m);
    }
}
