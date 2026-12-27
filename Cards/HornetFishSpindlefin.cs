using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;

namespace SilksongMod.Cards;

/// <summary>衍生鱼牌「纺鳍」（#01 Spindlefin）：普通，0 费，技能，消耗；获得 2 点灵丝（溢出正常触发丝轴延展器）。</summary>
public sealed class HornetFishSpindlefin : HornetFishTokenCard
{
    private const string FishId = "spindlefin";
    private const int SilkAmount = 2;

    public HornetFishSpindlefin()
        : base(FishId, CardType.Skill, CardRarity.Common, TargetType.Self)
    {
    }

    protected override IEnumerable<IHoverTip> ExtraFishHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override async Task ExecuteFishEffectAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null || base.Owner.Creature.IsDead)
        {
            return;
        }

        await SilkResource.GainSilk(base.Owner, SilkAmount, this);
    }
}
