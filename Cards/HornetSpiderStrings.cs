using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;

namespace SilksongMod.Cards;

/// <summary>
/// 黄色工具「蛛丝弦」（Spider Strings）：罕见，1(0) 费，技能，自身。
/// 【系丝】实例标签系统（<see cref="HornetSilkTiedRules"/>）：
/// - 当当前手牌少于 2 张时无法建立系丝，直接结束（不打开选牌界面）；
/// - 通过 <see cref="CardSelectCmd.FromHand"/> 选择手牌中 2 张牌，按 <see cref="CardModel"/> 实例引用
///   双向绑定为【系丝】伙伴；本场战斗中每当持有者抽到其中一张（<c>HornetCharacterCombatDriver.AfterCardDrawn</c>），
///   自动把其不在手牌中的伙伴（位于抽牌堆或弃牌堆且手牌未满时）直接拽进手牌；战后清空。
/// </summary>
public sealed class HornetSpiderStrings : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_spider_strings";
    private const int TiePairSize = 2;

    public HornetSpiderStrings()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromKeyword(SilkKeywords.SilkTiedKeyword));

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        if (owner?.Creature == null)
        {
            return;
        }

        CardPile? hand = CardPile.Get(PileType.Hand, owner);
        if (hand == null || hand.Cards.Count < TiePairSize)
        {
            return;
        }

        List<CardModel> selected = (await CardSelectCmd.FromHand(
            choiceContext,
            owner,
            new CardSelectorPrefs(base.SelectionScreenPrompt, TiePairSize),
            filter: null,
            source: this)).Take(TiePairSize).ToList();

        if (selected.Count < TiePairSize)
        {
            return;
        }

        HornetSilkTiedRules.Tie(selected[0], selected[1]);
    }

    protected override void OnUpgrade()
    {
        base.EnergyCost.UpgradeBy(-1);
    }
}
