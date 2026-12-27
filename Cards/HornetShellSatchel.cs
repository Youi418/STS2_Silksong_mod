using System;
using System.Collections.Generic;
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
/// 黄色工具「壳囊」（Shell Satchel）：普通，0 费，技能，自身，无消耗。
/// 获得 4(6) 点格挡；从手牌中选择至多 1(2) 张牌（可选择 0 张），使其仅本回合结束时获得【保留】。
/// 使用原版 <see cref="CardCmd.ApplySingleTurnRetain"/>（<c>HasSingleTurnRetain</c>），
/// 引擎在回合末弃手牌后清理该临时状态，绝不永久污染卡牌。
/// </summary>
public sealed class HornetShellSatchel : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_shell_satchel";
    private const string SelectVarName = "Select";

    public HornetShellSatchel()
        : base(0, CardType.Skill, CardRarity.Common, TargetType.Self, AssetEntry)
    {
    }

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.Static(StaticHoverTip.Block),
            HoverTipFactory.FromKeyword(CardKeyword.Retain));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(4m, ValueProp.Move),
        new IntVar(SelectVarName, 1m)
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

        int maxSelect = Math.Max(0, base.DynamicVars[SelectVarName].IntValue);
        if (maxSelect <= 0)
        {
            return;
        }

        CardPile? hand = CardPile.Get(PileType.Hand, owner);
        if (hand == null || hand.Cards.Count == 0)
        {
            return;
        }

        IEnumerable<CardModel> selectedCards = await CardSelectCmd.FromHand(
            choiceContext,
            owner,
            new CardSelectorPrefs(base.SelectionScreenPrompt, 0, maxSelect),
            filter: card => card != null && !ReferenceEquals(card, this),
            source: this);

        int applied = 0;
        foreach (CardModel selected in selectedCards)
        {
            if (applied >= maxSelect)
            {
                break;
            }

            if (selected == null
                || !selected.IsMutable
                || !ReferenceEquals(selected.Owner, owner))
            {
                continue;
            }

            CardCmd.ApplySingleTurnRetain(selected);
            applied++;
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(2m);
        base.DynamicVars[SelectVarName].UpgradeValueBy(1m);
    }
}
