using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace SilksongMod.Cards;

/// <summary>
/// 衍生鱼牌「绿叶虫」（#60 Greenleaf）：罕见，0 费，技能，自身，消耗；
/// 回复 4 点生命（普通回血，不计入【缚丝】1/2/4 次回血配额）；自身增益抛鱼动画，向上抛起旋转绽放翠绿治愈光环。
/// </summary>
public sealed class HornetFishGreenleaf : HornetFishTokenCard
{
    private const string FishId = "greenleaf";
    private const decimal HealAmount = 4m;

    public HornetFishGreenleaf()
        : base(FishId, CardType.Skill, CardRarity.Uncommon, TargetType.Self)
    {
    }

    protected override async Task ExecuteFishEffectAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null || base.Owner.Creature.IsDead)
        {
            return;
        }

        await CreatureCmd.Heal(base.Owner.Creature, HealAmount);
    }
}
