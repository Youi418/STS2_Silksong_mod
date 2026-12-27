using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Cards;
using SilksongMod.Relics;

namespace SilksongMod.Mechanics;

/// <summary>
/// 大黄蜂【佩戴】词条通用规则（由先古升级版初始遗物【织者圣纺锤】赋予所有 `[纹章]缚丝`）：
/// - 战斗开始时直接置入手牌（通过 <see cref="HornetUpgradedWeaverSpindle.TryModifyKeywordsInCombat"/> 附加固有/保留/佩戴）；
/// - 打出后自动返回手牌、因弃置/消耗/洗回抽牌堆等任何效果离开手牌时立即拉回手牌；
/// - 回手时若手牌达到 10 张上限，将手牌中最后获得的非【佩戴】牌送回抽牌堆顶，再置入手牌。
/// 全程无随机数，联机确定性安全。
/// </summary>
public static class HornetWornRules
{
    /// <summary>判断卡牌当前是否带有【佩戴】词条（运行时关键词，或持有升级纺锤的纹章缚丝回退判定）。</summary>
    public static bool IsWorn(CardModel? card)
    {
        if (card == null)
        {
            return false;
        }

        if (SilkKeywords.HasWorn(card))
        {
            return true;
        }

        if (!card.IsMutable || card.Owner == null)
        {
            return false;
        }

        return card is HornetCrestBindCard
               && card.Owner.GetRelic<HornetUpgradedWeaverSpindle>() != null;
    }

    /// <summary>
    /// 为即将回手的【佩戴】牌腾出 1 个手牌位置：若手牌已达上限（10 张），将手牌中最后获得的
    /// 非【佩戴】牌送回抽牌堆顶；若全手牌皆【佩戴】牌则返回 false（安全中止，不移动任何牌）。
    /// </summary>
    public static async Task<bool> EnsureHandRoomForWornAsync(Player? player)
    {
        PlayerCombatState? pcs = player?.PlayerCombatState;
        if (player == null || pcs?.Hand == null)
        {
            return false;
        }

        int guard = 0;
        while (pcs.Hand.Cards.Count >= CardPile.MaxCardsInHand)
        {
            if (++guard > 64)
            {
                return false;
            }

            CardModel? victim = null;
            for (int i = pcs.Hand.Cards.Count - 1; i >= 0; i--)
            {
                CardModel card = pcs.Hand.Cards[i];
                if (card != null && !IsWorn(card))
                {
                    victim = card;
                    break;
                }
            }

            if (victim == null)
            {
                return false;
            }

            await CardPileCmd.Add(victim, PileType.Draw, CardPilePosition.Top);
        }

        return true;
    }
}
