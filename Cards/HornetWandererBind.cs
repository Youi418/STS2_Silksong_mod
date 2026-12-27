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
/// 漫游者纹章专属 `[漫游者]缚丝`：0 费 / 5 丝，技能，锁定不可删/变/入白槽；
/// 标准缚丝（8(12) 格挡 + 5(7) 回血含配额）之上追加：
/// 施加 2 层 <see cref="HornetWandererBindPower"/>（持续到本回合结束；配合【多重缚丝器】触发两次叠加为 4 层）：
/// 本回合内你的【织针】攻击与【蓄力斩】每造成 1 段伤害，获得等于层数的格挡。
/// </summary>
public sealed class HornetWandererBind : HornetCrestBindCard, IHornetLockedDeckCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromKeyword(SilkKeywords.NeedleKeyword),
            HornetHoverTips.ChargeSlash(),
            HoverTipFactory.Static(StaticHoverTip.Block));

    private const decimal BindPowerStacks = 2m;

    public HornetWandererBind()
        : base("silksong_mod_card_hornet_wanderer_bind")
    {
    }

    protected override async Task OnAfterStandardBindAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetWandererBindPower>(
            choiceContext,
            base.Owner.Creature,
            BindPowerStacks,
            base.Owner.Creature,
            this);
    }
}
