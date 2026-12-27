using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底技能牌「征骑号令」（Rally Call）：罕见，1 费，技能，自身，无消耗。
/// 获得 7(10) 点格挡；施加 <see cref="HornetRallyCallPower"/>：下回合开始获得 1 点能量，
/// 且下回合打出的首张【织针】攻击或【蓄力斩】伤害 +50%(75%)（独立乘区，漫游者正常享受，整张牌全段生效）；
/// 若下回合结束仍未打出对应攻击牌则自动清除。
/// 原版演出：加蒙德与扎扎武魂真身举枪战吼 + 暖金声波环与护盾金光。
/// </summary>
public sealed class HornetRallyCall : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_rally_call";
    private const string BonusPercentVarName = "BonusPercent";
    private const decimal BaseBlock = 7m;
    private const decimal BaseBonusPercent = 50m;

    public HornetRallyCall()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.Static(StaticHoverTip.Block),
            HornetHoverTips.ChargeSlash(),
            HoverTipFactory.FromPower<HornetRallyCallPower>());

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(BaseBlock, ValueProp.Move),
        new DynamicVar(BonusPercentVarName, BaseBonusPercent)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        if (owner?.Creature == null || owner.Creature.IsDead)
        {
            return;
        }

        // 原版加蒙德与扎扎武魂真身战吼：暖金声波环 + 护盾金光。
        HornetCombatVfx.PlayGarmondRallyAvatar(owner.Creature, base.CombatState);

        await CreatureCmd.GainBlock(
            owner.Creature,
            base.DynamicVars.Block.BaseValue,
            ValueProp.Move,
            cardPlay);

        if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        await HornetRallyCallPower.ApplyRallyAsync(
            choiceContext,
            owner.Creature,
            base.DynamicVars[BonusPercentVarName].BaseValue,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(3m);
        base.DynamicVars[BonusPercentVarName].UpgradeValueBy(25m);
    }
}
