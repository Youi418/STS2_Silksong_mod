using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>衍生鱼牌「盐海胆」（#06 Salt Urchin）：罕见，0 费，技能 / 单体，消耗；对单个敌人施加 2 层【盐蚀】。</summary>
public sealed class HornetFishSaltUrchin : HornetFishTokenCard
{
    private const string FishId = "salt_urchin";
    private const decimal SaltErosionAmount = 2m;

    public HornetFishSaltUrchin()
        : base(FishId, CardType.Skill, CardRarity.Uncommon, TargetType.AnyEnemy)
    {
    }

    protected override bool TossTargetsEnemies => true;

    protected override IEnumerable<IHoverTip> ExtraFishHoverTips =>
    [
        HoverTipFactory.FromPower<HornetSaltErosionPower>()
    ];

    protected override async Task ExecuteFishEffectAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Creature? target = cardPlay.Target;
        if (base.Owner?.Creature == null || target == null || target.IsDead || !target.CanReceivePowers)
        {
            return;
        }

        await PowerCmd.Apply<HornetSaltErosionPower>(
            choiceContext,
            target,
            SaltErosionAmount,
            base.Owner.Creature,
            this);
    }
}
