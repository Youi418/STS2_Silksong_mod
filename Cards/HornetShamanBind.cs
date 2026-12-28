using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

using MegaCrit.Sts2.Core.HoverTips;
using System.Collections.Generic;
namespace SilksongMod.Cards;

/// <summary>
/// 萨满纹章专属 `[萨满]缚丝`：0 费 / 5 丝，技能，锁定不可删/变/入白槽；
/// 标准缚丝（8(12) 格挡 + 5(7) 回血含配额）之上施加 <see cref="HornetShamanBindPower"/>：
/// 本回合打出的下一张灵丝技能免费重放 1 次且不消耗灵丝。
/// </summary>
public sealed class HornetShamanBind : HornetCrestBindCard, IHornetLockedDeckCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.Static(StaticHoverTip.Block));

    public HornetShamanBind()
        : base("silksong_mod_card_hornet_shaman_bind")
    {
    }

    protected override async Task OnAfterStandardBindAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetShamanBindPower>(
            choiceContext,
            base.Owner.Creature,
            1m,
            base.Owner.Creature,
            this);
    }
}
