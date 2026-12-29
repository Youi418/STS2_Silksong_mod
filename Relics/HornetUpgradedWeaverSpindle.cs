using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Cards;
using SilksongMod.Mechanics;

namespace SilksongMod.Relics;

/// <summary>
/// 先古之民升级版初始遗物【织者圣纺锤】（<see cref="WeaverSpindle"/> 的继承子类）：
/// - 完整继承【织者纺锤】所有功能、受保护遗物身份、右键纹章/插槽菜单与灵丝系统钩子
///   （全仓 <c>GetRelic&lt;WeaverSpindle&gt;()</c> / <c>is WeaverSpindle</c> 自动兼容）；
/// - 贴图暂复用织者纺锤（缺图回退初始遗物贴图）；
/// - 持有期间为所有 `[纹章]缚丝`（<see cref="HornetCrestBindCard"/>）附加【佩戴】效果：
///   1. 战斗外牌组仅持久附加【佩戴】关键词；战斗内由 <see cref="TryModifyKeywordsInCombat"/> 全端确定性附加
///      【固有】+【保留】+【佩戴】关键词（不向持久牌组写入原版【固有】，避免联机校验不同步）；
///   2. 打出后强制返回手牌（不进入弃牌堆/消耗堆）；
///   3. 因弃置、消耗、洗回抽牌堆等任何效果离开手牌时，立即拉回手牌；
///   4. 回手时若手牌已满 10 张，将手牌中最后获得的非【佩戴】牌送回抽牌堆顶后再置入手牌。
/// </summary>
public sealed class HornetUpgradedWeaverSpindle : WeaverSpindle
{
    private bool _restoringWornBind;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromKeyword(SilkKeywords.WornKeyword),
            HornetHoverTips.Bind());

    /// <summary>获得【织者圣纺锤】时立即同步牌组中所有纹章缚丝的【佩戴】关键词（战斗外看牌组即刻可见）。</summary>
    public override Task AfterObtained()
    {
        if (base.Owner != null)
        {
            ApplyWornKeywordsToDeckBinds(base.Owner);
        }

        return base.AfterObtained();
    }

    /// <summary>
    /// 幂等为指定玩家牌组中所有纹章缚丝补齐【佩戴】关键词，并清除旧存档可能残留的持久【固有】关键词。
    /// 严禁向持久牌组写入 <see cref="CardKeyword.Innate"/>：【固有】仅在战斗中由全端确定性的
    /// <see cref="TryModifyKeywordsInCombat"/> 临时附加，否则会参与联机 <c>SerializableCard</c> 校验并导致 State Divergence。
    /// </summary>
    internal static void ApplyWornKeywordsToDeckBinds(MegaCrit.Sts2.Core.Entities.Players.Player? player)
    {
        if (player?.Deck?.Cards == null)
        {
            return;
        }

        foreach (CardModel card in player.Deck.Cards)
        {
            if (card is not HornetCrestBindCard || !card.IsMutable)
            {
                continue;
            }

            if (!card.Keywords.Contains(SilkKeywords.WornKeyword))
            {
                card.AddKeyword(SilkKeywords.WornKeyword);
            }

            if (card.Keywords.Contains(CardKeyword.Innate))
            {
                card.RemoveKeyword(CardKeyword.Innate);
            }
        }
    }

    /// <summary>为高亮中的纹章缚丝附加【固有】+【保留】+【佩戴】关键词（并保留蓝槽织入原逻辑）。</summary>
    public override bool TryModifyKeywordsInCombat(CardModel card, ISet<CardKeyword> keywords)
    {
        bool baseChanged = base.TryModifyKeywordsInCombat(card, keywords);
        if (base.Owner == null
            || card == null
            || !ReferenceEquals(card.Owner, base.Owner)
            || card is not HornetCrestBindCard)
        {
            return baseChanged;
        }

        bool changed = keywords.Add(CardKeyword.Innate);
        changed |= keywords.Add(CardKeyword.Retain);
        changed |= keywords.Add(SilkKeywords.WornKeyword);
        return baseChanged || changed;
    }

    /// <summary>纹章缚丝打出后的结果去向强制改为手牌（覆盖引擎默认弃牌堆 / 消耗堆去向）。</summary>
    public override CardLocation ModifyCardPlayResultLocation(
        CardModel card,
        bool isAutoPlay,
        ResourceInfo resources,
        CardLocation cardLocation)
    {
        if (base.Owner != null
            && card != null
            && ReferenceEquals(card.Owner, base.Owner)
            && ReferenceEquals(cardLocation.player, base.Owner)
            && card is HornetCrestBindCard
            && !(card is HornetCrestBindCard tempBind && tempBind.IsReserveBindTemp)
            && cardLocation.pileType is PileType.Discard or PileType.Exhaust)
        {
            return new CardLocation(cardLocation.player, PileType.Hand, CardPilePosition.Bottom);
        }

        return base.ModifyCardPlayResultLocation(card!, isAutoPlay, resources, cardLocation);
    }

    /// <summary>缚丝打出后、引擎归堆前先腾出手牌位置，确保满手牌时将其自动送回抽牌堆顶。</summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await base.AfterCardPlayed(choiceContext, cardPlay);

        if (base.Owner == null
            || cardPlay == null
            || cardPlay.Player != base.Owner
            || cardPlay.Card is not HornetCrestBindCard bindCard
            || bindCard.IsReserveBindTemp
            || !CombatManager.Instance.IsInProgress
            || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        await HornetWornRules.EnsureHandRoomForWornAsync(base.Owner);
    }

    /// <summary>
    /// 缚丝因弃置、消耗、洗回抽牌堆等效果离开手牌时，立即腾位并拉回手牌（防重入）。
    /// </summary>
    public override async Task AfterCardChangedPiles(CardModel card, PileType oldPileType, AbstractModel? clonedBy)
    {
        await base.AfterCardChangedPiles(card, oldPileType, clonedBy);

        if (_restoringWornBind
            || base.Owner == null
            || card == null
            || !ReferenceEquals(card.Owner, base.Owner)
            || card is not HornetCrestBindCard bindCard
            || bindCard.IsReserveBindTemp
            || !CombatManager.Instance.IsInProgress
            || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        PileType? pileType = card.Pile?.Type;
        if (pileType is PileType.Hand or PileType.Play || pileType == null)
        {
            return;
        }

        _restoringWornBind = true;
        try
        {
            if (!await HornetWornRules.EnsureHandRoomForWornAsync(base.Owner))
            {
                return;
            }

            await CardPileCmd.Add(card, PileType.Hand, CardPilePosition.Bottom);
        }
        finally
        {
            _restoringWornBind = false;
        }
    }
}
