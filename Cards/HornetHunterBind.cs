using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Mechanics;

namespace SilksongMod.Cards;

/// <summary>
/// 猎手纹章专属 `[猎手]缚丝`：0 费 / 6 丝，技能；
/// 不可删除、不可变形、不可插入白槽（<see cref="IHornetLockedDeckCard"/>，且未实现 <see cref="IHornetSlotCard"/>）；
/// 标准缚丝底座（8(12) 格挡 + 5(7) 回血含配额）之上追加猎手专属效果：
/// 保留当前专注，激活本回合“下张攻击牌触发双倍专注倍率”，并抽 1 张牌。
/// </summary>
public sealed class HornetHunterBind : HornetCrestBindCard, IHornetLockedDeckCard
{
    private const string CardsVarName = "Cards";

    public HornetHunterBind()
        : base("silksong_mod_card_hornet_hunter_bind")
    {
    }

    protected override IEnumerable<DynamicVar> CanonicalVars
    {
        get
        {
            foreach (DynamicVar dynamicVar in base.CanonicalVars)
            {
                yield return dynamicVar;
            }

            yield return new CardsVar(1);
        }
    }

    protected override async Task OnAfterStandardBindAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        // 保留当前专注：不修改 FocusHits；激活本回合“下张攻击牌触发双倍专注倍率”。
        HornetHunterFocusRules.ActivateDoubleFocus(base.Owner);

        await CardPileCmd.Draw(choiceContext, base.DynamicVars[CardsVarName].BaseValue, base.Owner);
    }
}
