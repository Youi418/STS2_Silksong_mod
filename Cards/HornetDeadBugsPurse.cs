using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models.Powers;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 黄色工具「亡虫囊」（Dead Bug's Purse）：罕见，1 费，技能，自身，无消耗。
/// 本回合结束时保留手牌中的全部卡牌至下回合（原版 <see cref="RetainHandPower"/>）；
/// 升级版额外施加 <see cref="HornetConserveEnergyPower"/>，将本回合未消耗的能量保留至下回合。
/// </summary>
public sealed class HornetDeadBugsPurse : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_dead_bugs_purse";

    public HornetDeadBugsPurse()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromKeyword(CardKeyword.Retain));

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<RetainHandPower>(
            choiceContext,
            base.Owner.Creature,
            1m,
            base.Owner.Creature,
            this);

        if (base.IsUpgraded)
        {
            await PowerCmd.Apply<HornetConserveEnergyPower>(
                choiceContext,
                base.Owner.Creature,
                1m,
                base.Owner.Creature,
                this);
        }
    }
}
