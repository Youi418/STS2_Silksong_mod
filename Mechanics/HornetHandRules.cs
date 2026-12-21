using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using SilksongMod.Cards;

namespace SilksongMod.Mechanics;

/// <summary>
/// 大黄蜂手牌辅助规则：
/// - 初始牌标记与【佩戴】判定统一委托给 <see cref="HornetWornRules"/>；
/// - 「冲刺」将手牌中的「攻击」原地替换为「冲刺攻击」，并在下一张打出的牌不是「冲刺攻击」或回合结束时还原。
/// </summary>
public static class HornetHandRules
{
    /// <summary>是否为大黄蜂初始牌（含临时形态「冲刺攻击」）。</summary>
    public static bool IsInitialCard(CardModel? card)
    {
        return card is IHornetInitialCard;
    }

    /// <summary>是否为带有【佩戴】的常驻手牌牌（初始 6 张 + 装备槽牌）。</summary>
    public static bool IsPermanentHandCard(CardModel? card)
    {
        return HornetWornRules.IsWorn(card);
    }

    /// <summary>手牌已满时将最后获得的非【佩戴】牌送回抽牌堆顶（委托 <see cref="HornetWornRules"/>）。</summary>
    public static Task<bool> MakeRoomForPermanentCard(Player player)
    {
        return HornetWornRules.EnsureHandRoomForWornAsync(player);
    }

    /// <summary>
    /// 将大黄蜂战斗中的「冲刺攻击」还原为「攻击」：
    /// - 位于手牌时原地替换（保留同一手牌位）；
    /// - 若因异常位于其他牌堆，替换后尝试送回手牌；
    /// - 正在结算中的牌（Play 牌堆）不处理。
    /// </summary>
    public static async Task RestoreAttackForm(Player player, bool skipVisuals = false)
    {
        if (player == null)
        {
            return;
        }

        PlayerCombatState? state = player.PlayerCombatState;
        var combatState = player.Creature?.CombatState;
        if (state == null || combatState == null)
        {
            return;
        }

        List<CardModel> dashAttacks = state.AllCards
            .Where(card => card is HornetCrestDashAttackCard
                           && card.Owner == player
                           && card.Pile != null
                           && card.Pile.Type != PileType.Play)
            .ToList();

        foreach (CardModel dashAttack in dashAttacks)
        {
            if (dashAttack.HasBeenRemovedFromState || dashAttack.Pile == null || dashAttack.Pile.Type == PileType.Play)
            {
                continue;
            }

            CardModel? replacement = HornetCrestRules.CreateActiveCrestCard(
                combatState,
                player,
                HornetCrestCardKind.Attack);
            if (replacement == null)
            {
                continue;
            }

            PileType originalPileType = dashAttack.Pile.Type;
            CardPileAddResult? result = await CardCmd.Transform(dashAttack, replacement, CardPreviewStyle.None);
            if (originalPileType == PileType.Hand)
            {
                continue;
            }

            if (!result.HasValue || !result.Value.success || result.Value.cardAdded == null)
            {
                continue;
            }

            CardModel attack = result.Value.cardAdded;
            if (attack.Pile != null && attack.Pile.Type != PileType.Hand)
            {
                if (state.Hand.Cards.Count >= HornetRules.GetMaxHandSize(player))
                {
                    await HornetWornRules.EnsureHandRoomForWornAsync(player, state);
                }

                await CardPileCmd.Add(attack, PileType.Hand, CardPilePosition.Bottom, skipVisuals: skipVisuals);
            }
        }
    }
}
