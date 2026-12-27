using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.ValueProps;

namespace SilksongMod.Cards;

/// <summary>衍生鱼牌「碎甲鳍」（#44 Shardfin）：普通，0 费，攻击 / 单体，消耗；造成 8 点普通攻击伤害（不触发花芯囊/长爪/织针）。</summary>
public sealed class HornetFishShardfin : HornetFishTokenCard
{
    private const string FishId = "shardfin";
    private const decimal DamageAmount = 8m;

    public HornetFishShardfin()
        : base(FishId, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy)
    {
    }

    protected override bool TossTargetsEnemies => true;

    protected override async Task ExecuteFishEffectAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Creature? target = cardPlay.Target;
        if (base.Owner?.Creature == null || target == null || target.IsDead)
        {
            return;
        }

        await DamageCmd.Attack(DamageAmount)
            .FromCard(this, cardPlay)
            .WithNoAttackerAnim()
            .Targeting(target)
            .Execute(choiceContext);
    }
}
