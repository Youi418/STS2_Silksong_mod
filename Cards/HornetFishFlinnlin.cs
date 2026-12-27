using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace SilksongMod.Cards;

/// <summary>衍生鱼牌「飞鳞」（#04 Flinnlin）：普通，0 费，技能，消耗；抽 1 张牌（正常计入漫游者额外抽牌）。</summary>
public sealed class HornetFishFlinnlin : HornetFishTokenCard
{
    private const string FishId = "flinnlin";
    private const decimal DrawAmount = 1m;

    public HornetFishFlinnlin()
        : base(FishId, CardType.Skill, CardRarity.Common, TargetType.Self)
    {
    }

    protected override async Task ExecuteFishEffectAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null || base.Owner.Creature.IsDead)
        {
            return;
        }

        await CardPileCmd.Draw(choiceContext, DrawAmount, base.Owner);
    }
}
