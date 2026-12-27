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
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底技能牌「金环瞬步」（Ring Step）：罕见，1 费，技能，自身，<see cref="CardKeyword.Exhaust"/> 消耗。
/// 获得 1(2) 层【虚化】，并从抽牌堆筛选所有【织针】攻击牌或可织入四色槽位的牌（<see cref="IHornetSlotCard"/>）
/// 选择 1 张加入手牌；若无符合条件牌则安全跳过选牌。
/// 原版演出：沙克拉武魂真身（Mapper block_stance）→ 金环瞬步残影 + 旋转金环。
/// </summary>
public sealed class HornetRingStep : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_ring_step";
    private const string PhasedVarName = "Phased";

    public HornetRingStep()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, true)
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
            HoverTipFactory.FromPower<HornetPhasedPower>(),
            HoverTipFactory.FromKeyword(SilkKeywords.NeedleKeyword),
            HoverTipFactory.FromKeyword(CardKeyword.Exhaust));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(PhasedVarName, 1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        if (owner?.Creature == null || owner.Creature.IsDead)
        {
            return;
        }

        // 原版沙克拉武魂真身举双金环亮相 → 瞬步残影掠过 + 双金环旋转闪光。
        HornetCombatVfx.PlayShakraAvatarAndRings(owner.Creature, base.CombatState);

        await PowerCmd.Apply<HornetPhasedPower>(
            choiceContext,
            owner.Creature,
            base.DynamicVars[PhasedVarName].BaseValue,
            owner.Creature,
            this);

        if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        CardPile? drawPile = CardPile.Get(PileType.Draw, owner);
        if (drawPile == null || drawPile.Cards.Count == 0)
        {
            return;
        }

        List<CardModel> eligible = [];
        HashSet<CardModel> eligibleSet = new();
        for (int i = 0; i < drawPile.Cards.Count; i++)
        {
            CardModel? card = drawPile.Cards[i];
            if (card == null || ReferenceEquals(card, this))
            {
                continue;
            }

            if (SilkKeywords.IsHornetNeedle(card) || card is IHornetSlotCard)
            {
                eligible.Add(card);
                eligibleSet.Add(card);
            }
        }

        if (eligible.Count == 0)
        {
            return;
        }

        IEnumerable<CardModel> selected = await CardSelectCmd.FromCombatPile(
            choiceContext,
            drawPile,
            owner,
            new CardSelectorPrefs(base.SelectionScreenPrompt, 1),
            filter: card => card != null && eligibleSet.Contains(card));

        CardModel? chosen = null;
        foreach (CardModel card in selected)
        {
            if (card != null)
            {
                chosen = card;
                break;
            }
        }

        if (chosen == null || chosen.Pile?.Type != PileType.Draw)
        {
            return;
        }

        await CardPileCmd.Add(chosen, PileType.Hand);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[PhasedVarName].UpgradeValueBy(1m);
    }
}
