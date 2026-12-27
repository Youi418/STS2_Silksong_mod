using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace SilksongMod.Cards;

/// <summary>
/// 衍生鱼牌「巨型海凝胶」（#21 Grand Sea Gel）：稀有，0 费，技能，自身，消耗；获得 2 点能量。
/// 自身增益抛鱼动画：向上抛起旋转绽放金紫能量冲击环。
/// </summary>
public sealed class HornetFishGrandSeaGel : HornetFishTokenCard
{
    private const string FishId = "grand_sea_gel";
    private const decimal EnergyAmount = 2m;

    public HornetFishGrandSeaGel()
        : base(FishId, CardType.Skill, CardRarity.Rare, TargetType.Self)
    {
    }

    protected override async Task ExecuteFishEffectAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null || base.Owner.Creature.IsDead)
        {
            return;
        }

        await PlayerCmd.GainEnergy(EnergyAmount, base.Owner);
    }
}
