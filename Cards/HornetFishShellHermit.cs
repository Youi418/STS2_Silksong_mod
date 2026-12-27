using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.ValueProps;

namespace SilksongMod.Cards;

/// <summary>衍生鱼牌「壳隐士」（#08 Shell Hermit）：普通，0 费，技能，消耗；获得 6 点格挡。</summary>
public sealed class HornetFishShellHermit : HornetFishTokenCard
{
    private const string FishId = "shell_hermit";
    private const decimal BlockAmount = 6m;

    public HornetFishShellHermit()
        : base(FishId, CardType.Skill, CardRarity.Common, TargetType.Self)
    {
    }

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> ExtraFishHoverTips =>
    [
        HoverTipFactory.Static(StaticHoverTip.Block)
    ];

    protected override async Task ExecuteFishEffectAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null || base.Owner.Creature.IsDead)
        {
            return;
        }

        await CreatureCmd.GainBlock(base.Owner.Creature, BlockAmount, ValueProp.Move, cardPlay);
    }
}
