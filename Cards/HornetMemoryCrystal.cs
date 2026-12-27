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
/// 获得 8(11) 点格挡，并向自身施加 1 枚 <see cref="HornetMemoryCrystalPower"/> 记忆晶石：
/// 记录直到我方下回合开始前敌方对你发起攻击的原始面板总伤害（Blocked + Unblocked，被格挡的伤害同样计入），
/// 下回合开始时对全体存活敌人造成记录总伤 50%(80%) 的伤害（四舍五入，保底 10 点）。
/// </summary>
public sealed class HornetMemoryCrystal : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_memory_crystal";
    private const string RatioVarName = "Ratio";
    private const decimal BaseRatioPercent = 50m;
    private const decimal UpgradeRatioPercentDelta = 30m;

    public HornetMemoryCrystal()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.Static(StaticHoverTip.Block));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(8m, ValueProp.Move),
        new DynamicVar(RatioVarName, BaseRatioPercent)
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

        decimal ratio = base.DynamicVars[RatioVarName].BaseValue / 100m;
        await HornetMemoryCrystalPower.ApplyCrystalAsync(
            choiceContext,
            base.Owner.Creature,
            ratio,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(3m);
        base.DynamicVars[RatioVarName].UpgradeValueBy(UpgradeRatioPercentDelta);
    }
}
