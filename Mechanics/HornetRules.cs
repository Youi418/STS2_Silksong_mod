using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Cards;
using SilksongMod.Powers;
using SilksongMod.Relics;
using STS2RitsuLib;

namespace SilksongMod.Mechanics;

/// <summary>
/// 大黄蜂战斗规则统一查询与操作入口（空中状态、纹章判定、下劈费用重置等）。
/// 所有判断均只读取战斗内确定性状态，不使用任何非确定性随机源。
/// </summary>
public static class HornetRules
{
    /// <summary>空中状态受到的伤害倍率（减半）。</summary>
    public const decimal AirborneDamageMultiplier = 0.5m;

    /// <summary>猎手纹章下【蓄力攻击】延后结算的伤害倍率（相对当前「攻击」牌伤害）。</summary>
    public const decimal HunterChargeMultiplier = 1.4m;

    /// <summary>猎手纹章下【蓄力攻击】延后结算的伤害段数。</summary>
    public const int HunterChargeHits = 2;

    /// <summary>大黄蜂玩家当前是否处于空中状态。</summary>
    public static bool IsAirborne(Player? player)
    {
        return player != null && player.Creature != null && IsAirborne(player.Creature);
    }

    /// <summary>指定生物当前是否处于空中状态（持有 <see cref="AirbornePower"/>）。</summary>
    public static bool IsAirborne(Creature? creature)
    {
        return creature != null && creature.GetPower<AirbornePower>() != null;
    }

    /// <summary>
    /// 让大黄蜂进入空中状态；已处于空中时不叠加层数，仅保持状态存在。
    /// </summary>
    public static async Task EnterAirborneAsync(PlayerChoiceContext choiceContext, Player player, CardModel? source)
    {
        if (player == null || player.Creature == null || IsAirborne(player))
        {
            return;
        }

        await PowerCmd.Apply<AirbornePower>(choiceContext, player.Creature, 1m, player.Creature, source);
    }

    /// <summary>让大黄蜂立即落地（移除空中状态；移除时由 AirbornePower.AfterRemoved 重置下劈费用）。</summary>
    public static async Task LandAsync(Player player)
    {
        if (player == null || player.Creature == null)
        {
            return;
        }

        AirbornePower? power = player.Creature.GetPower<AirbornePower>();
        if (power != null)
        {
            await PowerCmd.Remove(power);
        }
    }

    /// <summary>当前激活纹章是否为【猎手纹章】（默认开局自带）。</summary>
    public static bool IsHunterCrestActive(Player? player)
    {
        HornetStarterRelic? relic = player?.GetRelic<HornetStarterRelic>();
        return relic != null && relic.ActiveCrestType == typeof(HunterCrest);
    }

    /// <summary>
    /// TODO(披风类效果)：后续实现后改为检查玩家是否持有「可将空中状态延长至本回合结束」的披风效果；
    /// 当前恒为 false，空中状态会在本回合怪物行动前自动落地。
    /// </summary>
    public static bool CanExtendAirborneThroughTurnEnd(Player? player)
    {
        return false;
    }

    /// <summary>玩家当前有效手牌上限（经 RitsuLib 手牌上限修改器计算，大黄蜂为 14）。</summary>
    public static int GetMaxHandSize(Player? player)
    {
        return player != null ? RitsuLibFramework.GetMaxHandSize(player) : SilkResource.HornetMaxHandSize;
    }

    /// <summary>
    /// 读取大黄蜂当前普通「攻击」牌的伤害值（用于蓄力攻击 1.4 倍结算）。
    /// 若「攻击」当前不在战斗牌堆（例如被临时替换为冲刺攻击），回退到基础伤害 6。
    /// TODO(织针升级/专注倍率)：后续接入织针升级与猎手纹章专注倍率后，统一从此处计算最终伤害。
    /// </summary>
    public static decimal GetCurrentAttackDamage(Player? player)
    {
        HornetAttack? attack = player?.PlayerCombatState?.AllCards.OfType<HornetAttack>().FirstOrDefault();
        return attack?.DynamicVars.Damage.BaseValue ?? HornetAttack.BaseDamage;
    }

    /// <summary>
    /// 落地重置：将大黄蜂所有「下劈」牌的费用递增恢复为基础 1 费。
    /// TODO(六身位)：后续在此同步重置猎手下劈命中后的「身位锁定」标记。
    /// </summary>
    public static void ResetDiveCosts(Player? player)
    {
        var cards = player?.PlayerCombatState?.AllCards;
        if (cards == null)
        {
            return;
        }

        foreach (HornetDive dive in cards.OfType<HornetDive>())
        {
            if (dive.EnergyCost.GetWithModifiers(CostModifiers.None) != dive.EnergyCost.Canonical)
            {
                dive.EnergyCost.SetCustomBaseCost(dive.EnergyCost.Canonical);
            }
        }
    }
}
