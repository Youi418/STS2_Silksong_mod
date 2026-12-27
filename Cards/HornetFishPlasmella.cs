using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>衍生鱼牌「生质埃拉」（#14 Plasmella）：罕见，0 费，技能，消耗；获得 5 点【生质护甲】（达到 15 点正常触发【生质过载】）。</summary>
public sealed class HornetFishPlasmella : HornetFishTokenCard
{
    private const string FishId = "plasmella";
    private const decimal ArmorAmount = 5m;

    public HornetFishPlasmella()
        : base(FishId, CardType.Skill, CardRarity.Uncommon, TargetType.Self)
    {
    }

    protected override IEnumerable<IHoverTip> ExtraFishHoverTips =>
    [
        HoverTipFactory.FromPower<HornetPlasmiumArmorPower>(),
        HoverTipFactory.FromPower<HornetPlasmiumOverloadPower>()
    ];

    protected override async Task ExecuteFishEffectAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null || base.Owner.Creature.IsDead)
        {
            return;
        }

        await HornetPlasmiumRules.GainArmorAsync(
            choiceContext,
            base.Owner.Creature,
            ArmorAmount,
            base.Owner.Creature,
            this);
    }
}
