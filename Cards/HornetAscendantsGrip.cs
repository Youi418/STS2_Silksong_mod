using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;

namespace SilksongMod.Cards;

/// <summary>
/// 黄色工具「登极握爪」（Ascendant's Grip）：普通，1 费，技能，自身。
/// 获得 6(9) 点格挡；反编译核实 <c>WahKi</c> 弃牌堆选牌 → <c>CardPileCmd.Add(card, PileType.Draw, CardPilePosition.Top)</c>：
/// 从弃牌堆中筛选所有【织针】牌（<see cref="HornetCrestRules.IsNeedleAttackCard"/>）或工具牌
/// （<see cref="HornetCrestRules.IsRedToolCard"/> / <see cref="HornetCrestRules.IsBlueToolCard"/> /
/// <see cref="HornetCrestRules.IsYellowToolCard"/>），让玩家选择 1 张置于抽牌堆顶；
/// 弃牌堆无可选项或选择为空时直接跳过选牌，不抛异常。
/// </summary>
public sealed class HornetAscendantsGrip : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_ascendants_grip";

    public HornetAscendantsGrip()
        : base(1, CardType.Skill, CardRarity.Common, TargetType.Self, AssetEntry)
    {
    }

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromKeyword(SilkKeywords.NeedleKeyword),
            HoverTipFactory.Static(StaticHoverTip.Block));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(6m, ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        if (owner?.Creature == null)
        {
            return;
        }

        await CreatureCmd.GainBlock(
            owner.Creature,
            base.DynamicVars.Block.BaseValue,
            ValueProp.Move,
            cardPlay);

        if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        CardPile? discardPile = CardPile.Get(PileType.Discard, owner);
        if (discardPile == null || discardPile.Cards.Count == 0)
        {
            return;
        }

        List<CardModel> candidates = [];
        foreach (CardModel card in discardPile.Cards)
        {
            if (IsEligibleCard(card))
            {
                candidates.Add(card);
            }
        }

        if (candidates.Count == 0)
        {
            return;
        }

        CardModel? chosen = (await CardSelectCmd.FromCombatPile(
            choiceContext,
            discardPile,
            owner,
            new CardSelectorPrefs(base.SelectionScreenPrompt, 1),
            candidates.Contains)).FirstOrDefault();

        if (chosen == null)
        {
            return;
        }

        await CardPileCmd.Add(chosen, PileType.Draw, CardPilePosition.Top);
    }

    private static bool IsEligibleCard(CardModel? card)
    {
        return card != null
               && (HornetCrestRules.IsNeedleAttackCard(card)
                   || HornetCrestRules.IsRedToolCard(card)
                   || HornetCrestRules.IsBlueToolCard(card)
                   || HornetCrestRules.IsYellowToolCard(card));
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(3m);
    }
}
