using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 女巫纹章专属 `[女巫]攻击`：1 费，攻击，带【织针】，造成 5(8) 点伤害并产 1 丝；
/// 攻击结算后，若主目标仍存活且可接受 Power，额外对主目标施加 1 层 <see cref="HornetTwistedRootsPower"/>
/// （配合女巫纹章常驻被动，主目标共吃 2 层、其余存活敌人各 1 层）。
/// </summary>
public sealed class HornetWitchAttack : HornetCrestAttackCard
{
    private const decimal ExtraRootsOnTarget = 1m;

    public HornetWitchAttack()
        : base("silksong_mod_card_hornet_witch_attack")
    {
    }

    protected override decimal BaseDamage => 5m;

    protected override decimal UpgradeDamage => 3m;

    protected override int HitCount => 1;

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await ExecuteHunterAttackAsync(this, choiceContext, cardPlay, base.DynamicVars.Damage.BaseValue, HitCount);

        if (base.Owner == null || cardPlay?.Target == null)
        {
            return;
        }

        Creature target = cardPlay.Target;
        if (target.IsDead || !target.CanReceivePowers)
        {
            return;
        }

        await PowerCmd.Apply<HornetTwistedRootsPower>(
            choiceContext,
            target,
            ExtraRootsOnTarget,
            base.Owner.Creature,
            this);
    }
}
