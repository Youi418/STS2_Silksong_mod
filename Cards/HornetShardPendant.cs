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

namespace SilksongMod.Cards;

/// <summary>
/// 黄色工具「碎壳挂坠」（Shard Pendant）：普通，0 费，技能，自身，无消耗。
/// 获得 3(5) 点格挡；施加本回合有效的 <see cref="HornetShardPendantPower"/>：
/// 本回合每打出 1 张 <see cref="HornetRedToolCard"/> 获得 1 点灵丝（升级版每张额外获得 2 点格挡）。
/// </summary>
public sealed class HornetShardPendant : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_shard_pendant";

    public HornetShardPendant()
        : base(0, CardType.Skill, CardRarity.Common, TargetType.Self, AssetEntry)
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
        new BlockVar(3m, ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        if (owner?.Creature == null)
        {
            return;
        }

        await CreatureCmd.GainBlock(
            owner.Creature,
            base.DynamicVars.Block.BaseValue,
            ValueProp.Move,
            cardPlay);

        if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        await HornetShardPendantPower.ApplyShardPendantAsync(
            choiceContext,
            owner.Creature,
            base.IsUpgraded,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(2m);
    }
}
