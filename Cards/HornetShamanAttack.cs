using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Mechanics;

namespace SilksongMod.Cards;

/// <summary>
/// 萨满纹章专属 `[萨满]攻击`：1 费，攻击，带【织针】，造成 5(8) 点伤害；
/// 除【织针】基础 1 丝外，额外再获得 1 点灵丝（总计回复 2 点，不吃萨满法术 +40% 加成）。
/// </summary>
public sealed class HornetShamanAttack : HornetCrestAttackCard
{
    private const int ExtraSilkOnPlay = 1;

    public HornetShamanAttack()
        : base("silksong_mod_card_hornet_shaman_attack")
    {
    }

    protected override decimal BaseDamage => 5m;

    protected override decimal UpgradeDamage => 3m;

    protected override int HitCount => 1;

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await ExecuteHunterAttackAsync(this, choiceContext, cardPlay, base.DynamicVars.Damage.BaseValue, HitCount);

        if (base.Owner != null)
        {
            await SilkResource.GainSilk(base.Owner, ExtraSilkOnPlay, this);
        }
    }
}
