using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Mechanics;

using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Powers;
namespace SilksongMod.Cards;

/// <summary>
/// 猎手纹章专属 `[猎手]缚丝`：0 费 / 5 丝，技能；
/// 不可删除、不可变形、不可插入白槽（<see cref="IHornetLockedDeckCard"/>，且未实现 <see cref="IHornetSlotCard"/>）；
/// 标准缚丝底座（8(12) 格挡 + 5(7) 回血含配额）之上追加猎手专属效果：
/// 立即获得 2 层【专注】（上限 8，不加抽牌），并激活“下张【织针】攻击或【蓄力斩】触发双倍专注倍率”
/// （跨回合保留，直至该牌完整结算后消耗；多段攻击全段生效）。
/// </summary>
public sealed class HornetHunterBind : HornetCrestBindCard, IHornetLockedDeckCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromPower<HornetHunterFocusPower>(),
            HoverTipFactory.FromKeyword(SilkKeywords.NeedleKeyword),
            HornetHoverTips.ChargeSlash(),
            HoverTipFactory.Static(StaticHoverTip.Block));

    public HornetHunterBind()
        : base("silksong_mod_card_hornet_hunter_bind")
    {
    }

    protected override async Task OnAfterStandardBindAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        // 立即获得 2 层专注（上限 8），并激活跨回合双倍专注（不抽牌）。
        await HornetHunterFocusRules.AddFocusHitsAsync(base.Owner, 2, this);
        HornetHunterFocusRules.ActivateDoubleFocus(base.Owner);
    }
}
