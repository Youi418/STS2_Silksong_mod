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
/// 黄色工具「迅捷脊锁」（Scuttlebrace）：罕见，0 费，技能，自身。
/// 不获得格挡；通过 <see cref="CardSelectCmd.FromHandForDiscard"/> 从手牌选择并弃置 1 张牌：
/// - 若弃置的是攻击牌（<c>CardType.Attack</c>），改为回复 1 点能量（不抽牌）；
/// - 否则（含除本牌外无手牌可弃、跳过弃牌的情形）抽 1(2) 张牌。
/// </summary>
public sealed class HornetScuttlebrace : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_scuttlebrace";
    private const int EnergyGainOnAttackDiscard = 1;

    public HornetScuttlebrace()
        : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    public override bool GainsBlock => false;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CardsVar(1)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        if (owner?.Creature == null)
        {
            return;
        }

        CardPile? hand = CardPile.Get(PileType.Hand, owner);
        if (hand != null && hand.Cards.Count > 0)
        {
            CardModel? discarded = (await CardSelectCmd.FromHandForDiscard(
                choiceContext,
                owner,
                new CardSelectorPrefs(base.SelectionScreenPrompt, 1),
                filter: null,
                source: this)).FirstOrDefault();

            if (discarded != null)
            {
                bool isAttack = discarded.Type == CardType.Attack;

                await CardCmd.Discard(choiceContext, discarded);

                if (isAttack)
                {
                    await PlayerCmd.GainEnergy(EnergyGainOnAttackDiscard, owner);
                    return;
                }
            }
        }

        // 除本牌外无手牌可弃、或弃置的不是攻击牌时，照常抽牌。
        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.IntValue, owner);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Cards.UpgradeValueBy(1m);
    }
}
