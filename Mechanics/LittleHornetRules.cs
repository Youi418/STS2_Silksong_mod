using System;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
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
/// 大黄蜂战斗规则统一查询与操作入口（空中状态、蓄力状态、纹章判定、织针攻击命中回丝、下劈费用重置等）。
/// 所有判断均只读取战斗内确定性状态，不使用任何非确定性随机源。
/// </summary>
public static class LittleHornetRules
{
    /// <summary>空中状态受到的伤害倍率（减半）。</summary>
    public const decimal AirborneDamageMultiplier = 0.5m;

    /// <summary>玩家是否属于小黄蜂（Little Hornet）规则范围（角色为 LittleHornet 或持有小黄蜂初始遗物）。</summary>
    public static bool IsLittleHornetPlayer(Player? player)
    {
        return player != null
               && (SilksongCharacterHelpers.IsLittleHornetCharacter(player.Character)
                   || player.GetRelic<LittleHornetStarterRelic>() != null);
    }

    /// <summary>生物是否为小黄蜂玩家生物（非玩家生物一律返回 false）。</summary>
    public static bool IsLittleHornetCreature(Creature? creature)
    {
        return creature != null && creature.Player != null && IsLittleHornetPlayer(creature.Player);
    }

    /// <summary>小黄蜂玩家当前是否处于空中状态。</summary>
    public static bool IsAirborne(Player? player)
    {
        return player != null && player.Creature != null && IsAirborne(player.Creature);
    }

    /// <summary>指定生物当前是否处于空中状态（持有 <see cref="AirbornePower"/>）。</summary>
    public static bool IsAirborne(Creature? creature)
    {
        return creature != null && creature.GetPower<AirbornePower>() != null;
    }

    /// <summary>大黄蜂玩家当前是否处于蓄力状态（持有 <see cref="ChargingPower"/>）。</summary>
    public static bool IsCharging(Player? player)
    {
        return LittleHornetChargeRules.IsCharging(player);
    }

    /// <summary>本次滞空期间是否已使用过空中「冲刺」（地面冲刺不计入；落地后自动重置为 false）。</summary>
    public static bool HasUsedAirDash(Player? player)
    {
        if (player?.Creature == null)
        {
            return false;
        }

        AirbornePower? airborne = player.Creature.GetPower<AirbornePower>();
        return airborne != null && airborne.HasUsedAirDash;
    }

    /// <summary>本次滞空期间「下劈」位移是否已因命中敌人锁定（落地后自动重置）。</summary>
    public static bool IsDiveMovementLocked(Player? player)
    {
        if (player?.Creature == null)
        {
            return false;
        }

        AirbornePower? airborne = player.Creature.GetPower<AirbornePower>();
        return airborne != null && airborne.DiveMovementLocked;
    }

    /// <summary>锁定本次滞空期间后续「下劈」不再触发身位变化。</summary>
    public static void LockDiveMovement(Player? player)
    {
        AirbornePower? airborne = player?.Creature?.GetPower<AirbornePower>();
        if (airborne != null)
        {
            airborne.DiveMovementLocked = true;
        }
    }

    /// <summary>指定卡牌是否属于大黄蜂玩家（仅可变实例且 Owner 为大黄蜂玩家）。</summary>
    public static bool IsLittleHornetOwnedCard(CardModel? card)
    {
        if (card == null || !card.IsMutable)
        {
            return false;
        }

        Player? owner = card.Owner;
        return owner != null && LittleHornetRules.IsLittleHornetPlayer(owner);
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
        LittleHornetStarterRelic? relic = player?.GetRelic<LittleHornetStarterRelic>();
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
        return player != null ? RitsuLibFramework.GetMaxHandSize(player) : SilkResource.LittleHornetMaxHandSize;
    }

    /// <summary>
    /// 读取大黄蜂当前激活纹章的普通攻击牌伤害值（用于纹章专属蓄力攻击倍率结算）。
    /// 优先匹配当前纹章的攻击牌类型；若攻击牌当前不在战斗牌堆（例如被临时替换为冲刺攻击），
    /// 则读取当前纹章冲刺攻击牌的伤害；仍不存在时回退到基础伤害 6。
    /// TODO(织针升级)：后续接入织针升级后，统一从此处计算最终伤害（猎手专注独立乘区由 Hook.ModifyDamage 统一应用）。
    /// </summary>
    public static decimal GetCurrentAttackDamage(Player? player)
    {
        var allCards = player?.PlayerCombatState?.AllCards;
        LittleHornetCrestRelic? crest = LittleHornetCrestRules.GetActiveCrest(player);
        if (allCards != null)
        {
            if (crest != null)
            {
                LittleHornetCrestAttackCard? attack = allCards
                    .OfType<LittleHornetCrestAttackCard>()
                    .FirstOrDefault(card => card != null && card.GetType() == crest.AttackCardType);
                if (attack != null)
                {
                    return attack.DynamicVars.Damage.BaseValue;
                }

                LittleHornetCrestDashAttackCard? dashAttack = allCards
                    .OfType<LittleHornetCrestDashAttackCard>()
                    .FirstOrDefault(card => card != null && card.GetType() == crest.DashAttackType);
                if (dashAttack != null)
                {
                    return dashAttack.DynamicVars.Damage.BaseValue;
                }
            }

            LittleHornetCrestAttackCard? fallbackAttack = allCards.OfType<LittleHornetCrestAttackCard>().FirstOrDefault();
            if (fallbackAttack != null)
            {
                return fallbackAttack.DynamicVars.Damage.BaseValue;
            }

            LittleHornetCrestDashAttackCard? fallbackDash = allCards.OfType<LittleHornetCrestDashAttackCard>().FirstOrDefault();
            if (fallbackDash != null)
            {
                return fallbackDash.DynamicVars.Damage.BaseValue;
            }
        }

        return LittleHornetCrestAttackCard.DefaultBaseDamage;
    }

    /// <summary>
    /// 【织针攻击】统一伤害结算：
    /// - 目标已死亡或不存在时直接跳过（不造成伤害、不回丝）；
    /// - 执行 <see cref="AttackCommand"/> 后按实际结算的命中段数获得灵丝：每段 +1（包含被怪物格挡、
    ///   怪物掉 0 血的情况）；多段攻击目标中途死亡时，后续未命中段不回丝；
    /// - 返回实际命中并结算的段数，供「冲刺攻击」进入空中、下劈锁定位移与拼刀判定使用。
    /// - 1/6 号位空挥（猎手纹章 2～5 号位射程外）直接返回 0（0 伤、不回丝、不叠专注、不触发拼刀）。
    /// </summary>
    public static async Task<int> ExecuteNeedleAttackAsync(
        PlayerChoiceContext choiceContext,
        Player? player,
        CardModel? sourceCard,
        CardPlay? cardPlay,
        Creature? target,
        decimal damagePerHit,
        int hitCount = 1,
        string hitFx = "vfx/vfx_attack_slash")
    {
        if (player == null || sourceCard == null || target == null)
        {
            return 0;
        }

        // 猎手纹章 2～5 号位射程：1/6 号位视为空挥（0 伤害、不回丝、不叠专注、不触发拼刀、不进入空中）。
        if (!LittleHornetSpatialRules.IsInNeedleAttackRange(player))
        {
            return 0;
        }

        // 目标已死亡：不结算伤害，也不回复灵丝。
        if (target.IsDead)
        {
            return 0;
        }

        // 允许 0 点伤害：被减伤/格挡导致掉 0 血仍算实际命中并回复灵丝。
        damagePerHit = Math.Max(0m, damagePerHit);
        AttackCommand command = DamageCmd.Attack(damagePerHit)
            .FromCard(sourceCard, cardPlay)
            .Targeting(target)
            .WithHitFx(hitFx);
        if (hitCount > 1)
        {
            command.WithHitCount(hitCount);
        }

        await command.Execute(choiceContext);

        // 每个非空的命中结果列表代表一段实际结算的命中（含被完全格挡的情况）。
        int landedHits = command.Results.Count(resultsPerHit => resultsPerHit != null && resultsPerHit.Count > 0);
        for (int i = 0; i < landedHits; i++)
        {
            await SilkResource.GainSilk(player, SilkResource.NeedleAttackSilkGain, sourceCard);
        }

        // 猎手跨战斗专注：每实际命中并结算 1 段计 +1 次（含被完全格挡，最多至 12）。
        if (landedHits > 0)
        {
            await HunterFocusRules.AddFocusHitsAsync(player, landedHits, sourceCard);
        }

        return landedHits;
    }

    /// <summary>
    /// 落地重置：将大黄蜂所有纹章专属「下劈」牌的费用递增恢复为基础 1 费
    /// （位移锁定在 AirbornePower 落地移除时同步清除）。
    /// </summary>
    public static void ResetDiveCosts(Player? player)
    {
        var cards = player?.PlayerCombatState?.AllCards;
        if (cards == null)
        {
            return;
        }

        foreach (LittleHornetCrestDiveCard dive in cards.OfType<LittleHornetCrestDiveCard>())
        {
            if (dive.EnergyCost.GetWithModifiers(CostModifiers.None) != dive.EnergyCost.Canonical)
            {
                dive.EnergyCost.SetCustomBaseCost(dive.EnergyCost.Canonical);
            }
        }
    }
}
