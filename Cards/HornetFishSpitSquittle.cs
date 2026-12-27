using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models.Powers;

namespace SilksongMod.Cards;

/// <summary>衍生鱼牌「酸涎飞蚋幼虫」（#55 Spit Squittle）：罕见，0 费，技能 / 单体，消耗；对单个敌人施加 4 层原版【中毒】。</summary>
public sealed class HornetFishSpitSquittle : HornetFishTokenCard
{
    private const string FishId = "spit_squittle";
    private const decimal PoisonAmount = 4m;

    public HornetFishSpitSquittle()
        : base(FishId, CardType.Skill, CardRarity.Uncommon, TargetType.AnyEnemy)
    {
    }

    protected override bool TossTargetsEnemies => true;

    protected override IEnumerable<IHoverTip> ExtraFishHoverTips =>
    [
        HoverTipFactory.FromPower<PoisonPower>()
    ];

    protected override async Task ExecuteFishEffectAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Creature? target = cardPlay.Target;
        if (base.Owner?.Creature == null || target == null || target.IsDead || !target.CanReceivePowers)
        {
            return;
        }

        await PowerCmd.Apply<PoisonPower>(
            choiceContext,
            target,
            PoisonAmount,
            base.Owner.Creature,
            this);
    }
}
