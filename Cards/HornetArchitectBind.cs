using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using SilksongMod.Relics;

using MegaCrit.Sts2.Core.HoverTips;
namespace SilksongMod.Cards;

/// <summary>
/// 建筑师纹章专属 `[建筑师]缚丝`：0 费 / 5 丝，技能，锁定不可删/变/入白槽；
/// 完全替换基础缚丝的格挡与回血（<see cref="HornetCrestBindCard.GainsBlock"/> = false）：
/// - 按建筑师纹章红槽顺序（槽位 0→1→2）遍历已织入的红工具 ModelId，在手牌 / 抽牌堆 / 弃牌堆中找出匹配牌；
/// - 实现 <see cref="IHornetAmmoToolCard"/> 且未满弹：若金币 ≥ 20，扣除 20 金币并回满弹药，随后若不在手牌则拉回手牌；
///   若金币不足 20，则按槽位顺序立即停手；
/// - 已满弹或未实现弹药接口：仅拉回手牌，不扣费；
/// - 升级：完成上述结算后额外抽 1 张牌。
/// </summary>
public sealed class HornetArchitectBind : HornetCrestBindCard, IHornetLockedDeckCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HornetHoverTips.Ammo());

    private const int AmmoRefillGoldCost = 20;
    private const int ExtraDrawOnUpgraded = 1;

    private static readonly PileType[] SearchPileOrder =
    [
        PileType.Hand,
        PileType.Draw,
        PileType.Discard,
    ];

    public HornetArchitectBind()
        : base("silksong_mod_card_hornet_architect_bind")
    {
    }

    public override bool GainsBlock => false;

    protected override bool UsesStandardBindCore => false;

    protected override bool UsesStandardBindHealQuota => false;

    protected override IEnumerable<DynamicVar> CanonicalVars => [];

    protected override async Task OnAfterStandardBindAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        HornetCrestRelic? activeCrest = HornetCrestRules.GetActiveCrest(owner);
        if (activeCrest != null)
        {
            int redSlotCount = Math.Min(3, activeCrest.GetTotalSlots(HornetSlotColor.Red));
            for (int slot = 0; slot < redSlotCount; slot++)
            {
                string? cardId = activeCrest.GetEquippedCardId(HornetSlotColor.Red, slot);
                if (string.IsNullOrEmpty(cardId))
                {
                    continue;
                }

                CardModel? card = FindCombatCardById(owner, cardId);
                if (card == null)
                {
                    continue;
                }

                if (card is IHornetAmmoToolCard ammoTool && ammoTool.NeedsReload)
                {
                    if (owner.Gold < AmmoRefillGoldCost)
                    {
                        // 金币不足 20：按槽位顺序停手。
                        break;
                    }

                    await PlayerCmd.LoseGold(AmmoRefillGoldCost, owner);
                    ammoTool.RefillAmmoFull();
                }

                if (card.Pile?.Type != PileType.Hand)
                {
                    await CardPileCmd.Add(card, PileType.Hand);
                }
            }
        }

        if (base.IsUpgraded)
        {
            await CardPileCmd.Draw(choiceContext, ExtraDrawOnUpgraded, owner);
        }
    }

    protected override void OnUpgrade()
    {
        // 升级效果（额外抽 1 张牌）在打出时按 IsUpgraded 结算，无需改动基础动态变量。
    }

    private static CardModel? FindCombatCardById(Player owner, string cardId)
    {
        foreach (PileType pileType in SearchPileOrder)
        {
            CardPile pile = pileType.GetPile(owner);
            foreach (CardModel card in pile.Cards)
            {
                if (card != null && string.Equals(card.Id.Entry, cardId, StringComparison.Ordinal))
                {
                    return card;
                }
            }
        }

        return null;
    }
}
