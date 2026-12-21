using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// [测试] 塞牌过手：0 费技能，向手牌加入 6 张 0 费临时占位牌（<see cref="HornetFillerCard"/>，带消耗）。
/// 用于快速把当前手牌顶到 14 张，直观验证 14 张手牌上限生效（超出上限的牌会按原版规则进入弃牌堆）。
/// 阶段二验收入口，后续可移除。
/// </summary>
public sealed class HornetTestFillHand : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_test_fill_hand";

    public HornetTestFillHand()
        : base(0, CardType.Skill, CardRarity.Token, TargetType.Self, false)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CardsVar(6)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var combatState = base.CombatState;
        if (combatState == null)
        {
            return;
        }

        int count = Math.Max(0, (int)base.DynamicVars.Cards.BaseValue);
        var cards = new List<CardModel>(count);
        for (int i = 0; i < count; i++)
        {
            cards.Add(combatState.CreateCard<HornetFillerCard>(base.Owner));
        }

        await CardPileCmd.AddGeneratedCardsToCombat(cards, PileType.Hand, base.Owner);
    }
}
