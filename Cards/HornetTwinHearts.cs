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
using SilksongMod.Mechanics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底技能牌「双生之心」（Twin Hearts）：稀有，1 费，技能，自身，<see cref="CardKeyword.Exhaust"/> 消耗。
/// 选择 1 张手牌，生成 1(2) 张临时复制品置入手牌（保留升级等级、附魔、织入归属与红工具状态）；
/// 复制品动态附加 <see cref="CardKeyword.Exhaust"/>（严禁附加 Ethereal）。
/// 选牌硬过滤：所有纹章缚丝 / 佩戴索回牌、双生之心自身；无合法目标时安全跳过选牌。
/// 原版演出：机枢舞者双人武魂真身相拥旋舞 + 双层金色共鸣光环。
/// </summary>
public sealed class HornetTwinHearts : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_twin_hearts";

    public HornetTwinHearts()
        : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Exhaust
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromKeyword(CardKeyword.Exhaust));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CardsVar(1)
    ];

    private static bool IsEligibleCopyTarget(CardModel? card, Player owner)
    {
        if (card == null
            || !card.IsMutable
            || !ReferenceEquals(card.Owner, owner)
            || card.Pile?.Type != PileType.Hand)
        {
            return false;
        }

        // 高优红线：排除所有纹章缚丝（含升级纺锤【佩戴】回手体系）与双生之心自身。
        if (card is HornetCrestBindCard || card is HornetTwinHearts)
        {
            return false;
        }

        return !SilkKeywords.HasWorn(card);
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        if (owner?.Creature == null || owner.Creature.IsDead)
        {
            return;
        }

        HornetCombatVfx.PlayDancersTwinHeartsAvatar(owner.Creature, base.CombatState);

        CardPile? hand = CardPile.Get(PileType.Hand, owner);
        if (hand == null || hand.Cards.Count == 0)
        {
            return;
        }

        HashSet<CardModel> candidates = new();
        for (int i = 0; i < hand.Cards.Count; i++)
        {
            CardModel? card = hand.Cards[i];
            if (IsEligibleCopyTarget(card, owner))
            {
                candidates.Add(card!);
            }
        }

        if (candidates.Count == 0)
        {
            // 无任何合法目标时直接安全结束，绝不卡死选牌协程。
            return;
        }

        IEnumerable<CardModel> selected = await CardSelectCmd.FromHand(
            choiceContext,
            owner,
            new CardSelectorPrefs(base.SelectionScreenPrompt, 1),
            filter: card => card != null && candidates.Contains(card),
            source: this);

        CardModel? selection = null;
        foreach (CardModel card in selected)
        {
            if (card != null && candidates.Contains(card))
            {
                selection = card;
                break;
            }
        }

        if (selection == null)
        {
            return;
        }

        int copies = System.Math.Max(1, base.DynamicVars.Cards.IntValue);
        for (int i = 0; i < copies; i++)
        {
            if (owner.Creature.IsDead
                || !CombatManager.Instance.IsInProgress
                || CombatManager.Instance.IsOverOrEnding)
            {
                break;
            }

            CardModel clone = selection.CreateCloneForPlayer(owner);
            clone.AddKeyword(CardKeyword.Exhaust);
            await CardPileCmd.AddGeneratedCardToCombat(clone, PileType.Hand, owner);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Cards.UpgradeValueBy(1m);
    }
}
