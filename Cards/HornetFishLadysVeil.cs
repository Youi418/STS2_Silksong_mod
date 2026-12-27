using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>衍生鱼牌「贵妇纱虫」（#22 Lady's Veil）：稀有，0 费，技能，消耗；获得 1 层【虚化】。</summary>
public sealed class HornetFishLadysVeil : HornetFishTokenCard
{
    private const string FishId = "ladys_veil";
    private const decimal PhasedAmount = 1m;

    public HornetFishLadysVeil()
        : base(FishId, CardType.Skill, CardRarity.Rare, TargetType.Self)
    {
    }

    protected override IEnumerable<IHoverTip> ExtraFishHoverTips =>
    [
        HoverTipFactory.FromPower<HornetPhasedPower>()
    ];

    protected override async Task ExecuteFishEffectAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null || base.Owner.Creature.IsDead)
        {
            return;
        }

        await PowerCmd.Apply<HornetPhasedPower>(
            choiceContext,
            base.Owner.Creature,
            PhasedAmount,
            base.Owner.Creature,
            this);
    }
}
