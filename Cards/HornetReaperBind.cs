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
/// 收割者纹章专属 `[收割者]缚丝`：0 费 / 6 丝，技能，锁定不可删/变/入白槽；
/// 标准缚丝（8(12) 格挡 + 5(7) 回血含配额）之上施加 3 层 <see cref="HornetReaperBindPower"/>：
/// 你接下来打出的 3 次攻击伤害 +4，且每次攻击命中敌人时往手牌置入 1 张【灵丝球】（跨回合保留剩余次数）。
/// </summary>
public sealed class HornetReaperBind : HornetCrestBindCard, IHornetLockedDeckCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromKeyword(SilkKeywords.NeedleKeyword),
            HoverTipFactory.Static(StaticHoverTip.Block),
            HoverTipFactory.FromCard<HornetSilkOrb>());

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
            3m,
            base.Owner.Creature,
            this);
    }
}
