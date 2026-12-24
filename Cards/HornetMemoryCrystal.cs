using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 蓝色工具「记忆晶石」（Memory Crystal）：罕见，1 费，技能，自身。
/// 获得 8(11) 点格挡；施加 <see cref="HornetMemoryCrystalPower"/>（累计延迟总伤 12(16)，多张叠加）：
/// 下回合开始时对全体存活敌人造成累计伤害并移除该 Power。
/// </summary>
public sealed class HornetMemoryCrystal : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_memory_crystal";
    private const string PowerVarName = "HornetMemoryCrystalPower";

    public HornetMemoryCrystal()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(8m, ValueProp.Move),
        new PowerVar<HornetMemoryCrystalPower>(12m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await CreatureCmd.GainBlock(
            base.Owner.Creature,
            base.DynamicVars.Block.BaseValue,
            ValueProp.Move,
            cardPlay);

        await PowerCmd.Apply<HornetMemoryCrystalPower>(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(3m);
        base.DynamicVars[PowerVarName].UpgradeValueBy(4m);
    }
}
