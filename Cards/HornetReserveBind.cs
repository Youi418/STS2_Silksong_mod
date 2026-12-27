using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using SilksongMod.Relics;

namespace SilksongMod.Cards;

/// <summary>
/// 蓝色工具「储备缚丝」（Reserve Bind）：罕见，1(0) 费，技能，自身（<see cref="CardKeyword.Exhaust"/> 消耗）。
/// 免费且不消耗任何灵丝，立即发动一次当前激活纹章的完整【缚丝】：
/// - 通过 <see cref="HornetCrestRules.GetActiveCrest"/> 取得当前纹章的 <see cref="HornetCrestRelic.BindCardType"/>，
///   从 ModelDb 取规范原型并在战斗内创建临时缚丝实例；
/// - 通过 <c>CardCmd.AutoPlay</c> 走完整真出牌流程（<c>IsAutoPlay = true</c>，不进入资源扣费阶段，
///   RitsuLib 亦将其视为免费出牌），因此天然接入统一【缚丝】两层架构：
///   <see cref="HornetCrestBindCard.OnPlay"/> 内的总执行次数（远航者 3 连、多重缚丝器 +1）、
///   出牌级一次性回血配额快照与护佑钟/注丝套针、执行级爪镜/锯齿环，以及各纹章专属效果；
/// - 结算完毕后在 <c>finally</c> 中将该临时缚丝牌静默移出战斗，不残留到任何牌堆。
/// </summary>
public sealed class HornetReserveBind : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_reserve_bind";

    public HornetReserveBind()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Exhaust
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HornetHoverTips.Bind());

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner?.Creature == null || combatState == null)
        {
            return;
        }

        HornetCrestRelic? activeCrest = HornetCrestRules.GetActiveCrest(owner);
        Type? bindCardType = activeCrest?.BindCardType;
        CardModel? canonicalBind = HornetCrestRules.GetCanonicalCardForType(bindCardType);
        if (canonicalBind is not HornetCrestBindCard)
        {
            return;
        }

        CardModel created = combatState.CreateCard(canonicalBind, owner);
        if (created is not HornetCrestBindCard tempBind)
        {
            combatState.RemoveCard(created);
            return;
        }

        tempBind.IsReserveBindTemp = true;

        try
        {
            // AutoPlay：免费真出牌（不扣能量/灵丝），由临时缚丝自身统一完成两层结算。
            await CardCmd.AutoPlay(
                choiceContext,
                tempBind,
                owner.Creature,
                AutoPlayType.Default,
                skipXCapture: true,
                skipCardPileVisuals: true);
        }
        finally
        {
            if (tempBind.Pile != null && tempBind.Pile.IsCombatPile)
            {
                await CardPileCmd.RemoveFromCombat(tempBind, skipVisuals: true);
            }
            else
            {
                combatState.RemoveCard(tempBind);
            }
        }
    }

    protected override void OnUpgrade()
    {
        base.EnergyCost.UpgradeBy(-1);
    }
}
