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
/// 蓝色工具「撬赃钩」（Snitch Pick）：罕见，1 费，能力，自身。
/// 获得 1 层 <see cref="HornetSnitchPickPower"/>：你的【织针】攻击与【蓄力斩】命中敌人时，
/// 从目标身上敲出 5(10) 金币；每个敌人整场战斗最多触发 1 次（多张叠加累加单次金币）。
/// </summary>
public sealed class HornetSnitchPick : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_snitch_pick";
    private const string PowerVarName = "HornetSnitchPickPower";

    public HornetSnitchPick()
        : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetSnitchPickPower>(5m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetSnitchPickPower>(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[PowerVarName].UpgradeValueBy(5m);
    }
}
