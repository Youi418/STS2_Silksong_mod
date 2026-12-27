using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Characters;
using STS2RitsuLib.Scaffolding.Content;

using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;
namespace SilksongMod.Cards;

/// <summary>
/// 通用基底牌「蛛攀术」：普通，1 费，技能，自身；
/// 获得 7(10) 点格挡，从弃牌堆选择 1 张牌置于抽牌堆顶（升级后直接加入手牌）。
/// </summary>
public sealed class HornetSpiderClimb : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_spider_climb";
    private const string DefendAnimName = "hornet_defend";

    public HornetSpiderClimb()
        : base(1, CardType.Skill, CardRarity.Common, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.Static(StaticHoverTip.Block));

    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(7m, ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner.Creature,
            DefendAnimName,
            null,
            SilksongAssetPaths.HornetDefendSfx,
            sfxGainOffsetDb: -4f);

        await CreatureCmd.GainBlock(base.Owner.Creature, base.DynamicVars.Block, cardPlay);

        CardPile discardPile = PileType.Discard.GetPile(base.Owner);
        if (discardPile.Cards.Count == 0)
        {
            return;
        }

        IEnumerable<CardModel> selected = await CardSelectCmd.FromCombatPile(
            choiceContext,
            discardPile,
            base.Owner,
            new CardSelectorPrefs(base.SelectionScreenPrompt, 1));

        CardModel? chosen = null;
        foreach (CardModel candidate in selected)
        {
            chosen = candidate;
            break;
        }

        if (chosen == null)
        {
            return;
        }

        if (base.IsUpgraded)
        {
            await CardPileCmd.Add(chosen, PileType.Hand);
        }
        else
        {
            await CardPileCmd.Add(chosen, PileType.Draw, CardPilePosition.Top);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(3m);
    }
}
