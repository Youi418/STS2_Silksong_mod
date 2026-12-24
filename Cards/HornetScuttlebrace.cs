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
/// 黄色工具「迅捷脊锁」（Scuttlebrace）：普通，0 费，技能，自身。
/// 获得 4(6) 点格挡；通过 <see cref="CardSelectCmd.FromHandForDiscard"/> 从手牌选择并弃置 1 张牌：
/// - 反编译核实 <c>HornetRedToolCard.CurrentAmmo</c> 与 <c>CardType.Curse</c>：
///   若弃置的是空匣红色工具（<c>CurrentAmmo &lt;= 0</c>）或诅咒牌，改为回复 1 点能量（不抽牌）；
/// - 否则（含除本牌外无手牌可弃、跳过弃牌的情形）抽 1(2) 张牌。
/// </summary>
public sealed class HornetScuttlebrace : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_scuttlebrace";
    private const int EnergyGainOnSpecialDiscard = 1;

    public HornetScuttlebrace()
        : base(0, CardType.Skill, CardRarity.Common, TargetType.Self, AssetEntry)
    {
    }

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(4m, ValueProp.Move),
        new CardsVar(1)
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
                bool isEmptyAmmoRedTool = discarded is HornetRedToolCard redTool && redTool.CurrentAmmo <= 0;
                bool isCurse = discarded.Type == CardType.Curse;

                await CardCmd.Discard(choiceContext, discarded);

                if (isEmptyAmmoRedTool || isCurse)
                {
                    await PlayerCmd.GainEnergy(EnergyGainOnSpecialDiscard, owner);
                    return;
                }
            }
        }

        // 除本牌外无手牌可弃、或弃置的不是空匣红工具 / 诅咒牌时，照常抽牌。
        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.IntValue, owner);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(2m);
        base.DynamicVars.Cards.UpgradeValueBy(1m);
    }
}
