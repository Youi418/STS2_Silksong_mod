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
/// 黄色工具「罗盘」（Compass）：普通，1 费，技能，自身，无消耗。
/// 获得 6(9) 点格挡；预见 3(4)（反编译核实 <c>KiChant</c> 抽牌堆顶顺序：<c>drawPile.Cards.Take(count)</c> 即牌堆顶），
/// 从查看的牌中选 1 张直接加入手牌（<see cref="CardSelectCmd.FromCombatPile"/> + <see cref="CardPileCmd.Add(CardModel, PileType, CardPilePosition, AbstractModel?, bool)"/>），
/// 其余牌按原顺序留在抽牌堆顶；抽牌堆为空或不足时仅检查现有张数，绝不洗牌、不抛异常。
/// </summary>
public sealed class HornetCompass : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_compass";

    public HornetCompass()
        : base(1, CardType.Skill, CardRarity.Common, TargetType.Self, AssetEntry)
    {
    }

    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        SilkKeywords.ForeseeKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.Static(StaticHoverTip.Block));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(6m, ValueProp.Move),
        new CardsVar(3)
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

        int foreseeCount = base.DynamicVars.Cards.IntValue;
        if (foreseeCount <= 0)
        {
            return;
        }

        CardPile? drawPile = CardPile.Get(PileType.Draw, owner);
        if (drawPile == null || drawPile.Cards.Count == 0)
        {
            return;
        }

        // 抽牌堆顶 = Cards 列表前 foreseeCount 张（反编译 KiChant 同源）；不足时仅取现有张数。
        List<CardModel> topCards = drawPile.Cards.Take(foreseeCount).ToList();
        if (topCards.Count == 0)
        {
            return;
        }

        IEnumerable<CardModel> selected = await CardSelectCmd.FromCombatPile(
            choiceContext,
            drawPile,
            owner,
            new CardSelectorPrefs(base.SelectionScreenPrompt, 1),
            topCards.Contains);

        CardModel? chosen = selected.FirstOrDefault();
        if (chosen == null)
        {
            return;
        }

        await CardPileCmd.Add(chosen, PileType.Hand);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(3m);
        base.DynamicVars.Cards.UpgradeValueBy(1m);
    }
}
