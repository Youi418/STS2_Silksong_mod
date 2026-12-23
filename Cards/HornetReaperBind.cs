using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 收割者纹章专属 `[收割者]缚丝`：0 费 / 6 丝，技能，锁定不可删/变/入白槽；
/// 标准缚丝（8(12) 格挡 + 5(7) 回血含配额）之上追加 <see cref="HornetReaperBindPower"/>：
/// 本回合【织针】攻击额外 +1 丝，且每次命中敌人（含【收割者】蓄力斩）往手牌生成 1 张【灵丝球】。
/// </summary>
public sealed class HornetReaperBind : HornetCrestBindCard, IHornetLockedDeckCard
{
    public HornetReaperBind()
        : base("silksong_mod_card_hornet_reaper_bind")
    {
    }

    protected override async Task OnAfterStandardBindAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetReaperBindPower>(
            choiceContext,
            base.Owner.Creature,
            1m,
            base.Owner.Creature,
            this);
    }
}
