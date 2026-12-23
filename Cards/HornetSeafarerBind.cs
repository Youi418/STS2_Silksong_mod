using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 远航者纹章专属 `[远航者]缚丝`：0 费 / 6 丝，技能，锁定不可删/变/入白槽；
/// 标准缚丝（8(12) 格挡 + 5(7) 回血含配额）之上施加 <see cref="HornetSeafarerBindPower"/>：
/// 本回合内持有者的所有攻击牌伤害变为【强制真实伤害】。
/// </summary>
public sealed class HornetSeafarerBind : HornetCrestBindCard, IHornetLockedDeckCard
{
    public HornetSeafarerBind()
        : base("silksong_mod_card_hornet_seafarer_bind")
    {
    }

    protected override async Task OnAfterStandardBindAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetSeafarerBindPower>(
            choiceContext,
            base.Owner.Creature,
            1m,
            base.Owner.Creature,
            this);
    }
}
