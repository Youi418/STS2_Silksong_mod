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
///   RitsuLib 亦将其视为免费出牌），因此天然包含：
///   <c>Hook.ModifyCardPlayCount</c>（多重缚丝器两次触发）、<c>OnPlay</c>（标准/野兽/女巫/建筑师等各纹章缚丝结算）、
///   <c>Hook.AfterCardPlayed</c> 及统一缚丝后置总线 <see cref="HornetBindRules.NotifyBindExecutedAsync"/>
///   （护佑钟、锯齿环、注丝套针、爪镜等全部缚丝联动）；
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
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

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

        try
        {
            // AutoPlay：免费真出牌（不扣能量/灵丝），完整触发重放（多重缚丝器）与全部缚丝后置联动。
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
