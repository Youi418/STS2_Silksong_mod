using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 漫游者纹章专属 `[漫游者]缚丝`：0 费 / 6 丝，技能，锁定不可删/变/入白槽；
/// 标准缚丝（8(12) 格挡 + 5(7) 回血含配额）之上追加 <see cref="HornetWandererBindPower"/>：
/// 本回合内每第 3 张【织针】攻击牌伤害翻倍（2 倍独立乘区）。
/// </summary>
public sealed class HornetWandererBind : HornetCrestBindCard, IHornetLockedDeckCard
{
    public HornetWandererBind()
        : base("silksong_mod_card_hornet_wanderer_bind")
    {
    }

    protected override async Task OnAfterStandardBindAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetWandererBindPower>(
            choiceContext,
            base.Owner.Creature,
            1m,
            base.Owner.Creature,
            this);
    }
}
