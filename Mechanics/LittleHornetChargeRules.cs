using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using SilksongMod.Cards;
using SilksongMod.Powers;

namespace SilksongMod.Mechanics;

/// <summary>
/// 新版「蓄力（HornetCharge）↔ 蓄力攻击（HornetChargeAttack）」双形态规则统一入口。
/// - 蓄力态由 <see cref="ChargingPower"/> 记录（可被 UI 看见）；
/// - 蓄力期间禁用「攻击」「下劈」以及由「冲刺」替换出的「冲刺攻击」；
/// - 「蓄力攻击」在手期间，每打出一张可打出的牌（非自身），其费用变为 0 并保持；
/// - 敌方回合结束时未受到敌人伤害则保留形态与费用；受到敌人伤害则变回「蓄力」并解除禁用。
/// 全部逻辑只依赖确定性战斗状态，不使用任何随机数。
/// </summary>
public static class LittleHornetChargeRules
{
    /// <summary>大黄蜂当前是否处于蓄力状态（持有 <see cref="ChargingPower"/>）。</summary>
    public static bool IsCharging(Player? player)
    {
        return player != null && player.Creature != null && player.Creature.GetPower<ChargingPower>() != null;
    }

    /// <summary>查找手牌中的纹章专属「蓄力攻击」实例。</summary>
    public static LittleHornetCrestChargeAttackCard? FindChargeAttackInHand(Player? player)
    {
        return player?.PlayerCombatState?.Hand.Cards
            .OfType<LittleHornetCrestChargeAttackCard>()
            .FirstOrDefault(card => card != null && card.Owner == player);
    }

    /// <summary>「蓄力攻击」在手期间，打出可打出的牌后将其费用变为 0（跨回合保持，直到被打出/变回「蓄力」）。</summary>
    public static void SetChargeAttackCostToZero(Player? player)
    {
        LittleHornetCrestChargeAttackCard? card = FindChargeAttackInHand(player);
        if (card == null || !card.IsMutable)
        {
            return;
        }

        if (card.EnergyCost.GetWithModifiers(CostModifiers.None) == 0)
        {
            return;
        }

        card.EnergyCost.SetCustomBaseCost(0);
    }

    /// <summary>
    /// 将手牌中的「蓄力攻击」原地变回「蓄力」（保留同一手牌位，属于【佩戴】内部白名单形态切换）。
    /// 仅处理手牌实例，正在打出结算（Play 牌堆）的牌不处理。
    /// </summary>
    public static async Task<bool> RestoreChargeCardFormAsync(Player? player)
    {
        if (player == null || player.Creature == null)
        {
            return false;
        }

        var combatState = player.Creature.CombatState;
        var pcs = player.PlayerCombatState;
        if (combatState == null || pcs == null)
        {
            return false;
        }

        LittleHornetCrestChargeAttackCard? chargeAttack = pcs.Hand.Cards
            .OfType<LittleHornetCrestChargeAttackCard>()
            .FirstOrDefault(card => card.Owner == player);
        if (chargeAttack == null)
        {
            return false;
        }

        LittleHornetCharge replacement = combatState.CreateCard<LittleHornetCharge>(player);
        await CardCmd.Transform(chargeAttack, replacement, CardPreviewStyle.None);
        return true;
    }

    /// <summary>仅解除蓄力状态（移除 <see cref="ChargingPower"/>），不负责变形（由「蓄力攻击」自身 TransformIntoAfterPlay 负责）。</summary>
    public static async Task EndChargeAsync(Player? player)
    {
        if (player?.Creature == null)
        {
            return;
        }

        ChargingPower? power = player.Creature.GetPower<ChargingPower>();
        if (power != null)
        {
            await PowerCmd.Remove(power);
        }
    }

    /// <summary>打断蓄力：先把「蓄力攻击」变回「蓄力」，再移除蓄力状态并解除全部禁用。</summary>
    public static async Task BreakChargeAsync(Player? player)
    {
        if (player == null)
        {
            return;
        }

        await RestoreChargeCardFormAsync(player);
        await EndChargeAsync(player);
    }

    /// <summary>
    /// 兜底一致性修复：若当前未处于蓄力状态但手牌中仍有「蓄力攻击」（例如蓄力状态被外部效果移除），
    /// 将其安全变回「蓄力」；正在结算中的牌与战斗结束阶段一律跳过。
    /// </summary>
    public static async Task EnsureFormMatchesChargingStateAsync(Player? player)
    {
        if (player == null || player.Creature == null)
        {
            return;
        }

        if (CombatManager.Instance.IsOverOrEnding || !CombatManager.Instance.IsInProgress || IsCharging(player))
        {
            return;
        }

        await RestoreChargeCardFormAsync(player);
    }
}
