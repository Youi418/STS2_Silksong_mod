using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Combat;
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
/// 蓝色工具「纯净花环」（Wreath of Purity）：罕见，1(0) 费，技能，自身。
/// 获得 8(12) 点格挡；按“手牌 → 抽牌堆”顺序扫描至多 2(3) 张可消耗（非 <see cref="CardKeyword.Eternal"/>，
/// 即 <c>IsRemovable</c>）的 <see cref="CardType.Status"/> / <see cref="CardType.Curse"/> 牌并消耗，
/// 每成功消耗 1 张立即获得 1 点灵丝；随后抽 1 张牌（即使没有可消耗牌也照常获得格挡并抽 1 张牌）。
/// </summary>
public sealed class HornetWreathOfPurity : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_wreath_of_purity";
    private const int SilkPerExhaust = 1;
    private const int DrawAfterCleanup = 1;

    public HornetWreathOfPurity()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(8m, ValueProp.Move),
        new CardsVar(2)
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

        int maxCount = base.DynamicVars.Cards.IntValue;
        List<CardModel> candidates = [];
        if (maxCount > 0 && !owner.Creature.IsDead)
        {
            CollectExhaustibleCurses(owner, PileType.Hand, maxCount, candidates);
            CollectExhaustibleCurses(owner, PileType.Draw, maxCount, candidates);
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
            {
                break;
            }

            CardModel card = candidates[i];
            CardPileAddResult? result = await CardCmd.Exhaust(choiceContext, card);
            if (result.HasValue && result.Value.success)
            {
                await SilkResource.GainSilk(owner, SilkPerExhaust, this);
            }
        }

        if (!owner.Creature.IsDead && !CombatManager.Instance.IsOverOrEnding)
        {
            await CardPileCmd.Draw(choiceContext, DrawAfterCleanup, owner);
        }
    }

    private static void CollectExhaustibleCurses(
        Player owner,
        PileType pileType,
        int maxCount,
        List<CardModel> candidates)
    {
        CardPile? pile = pileType.GetPile(owner);
        if (pile == null)
        {
            return;
        }

        foreach (CardModel card in pile.Cards)
        {
            if (candidates.Count >= maxCount)
            {
                break;
            }

            if (card == null
                || card.HasBeenRemovedFromState
                || (card.Type != CardType.Status && card.Type != CardType.Curse)
                || !card.IsRemovable
                || card.Keywords.Contains(CardKeyword.Eternal))
            {
                continue;
            }

            candidates.Add(card);
        }
    }

    protected override void OnUpgrade()
    {
        base.EnergyCost.UpgradeBy(-1);
        base.DynamicVars.Block.UpgradeValueBy(4m);
        base.DynamicVars.Cards.UpgradeValueBy(1m);
    }
}
