using System.Collections.Generic;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace SilksongMod.Mechanics;

/// <summary>
/// 大黄蜂（Hornet）专属战斗规则底座（严格独立于小黄蜂六身位规则类）：
/// - 穿盾受击底线：先正常结算格挡，仅对实际穿盾待扣生命值生效；
///   单段穿盾掉血封顶 <see cref="MaxUnblockedHpLossPerHit"/>（20）；
///   单只敌人的单次行动中，大黄蜂至多承受 <see cref="MaxEnemyUnblockedHitsPerMove"/>（3）段穿盾扣血，
///   自第 4 段起免疫该敌人本次行动的穿盾生命伤害（不同敌人各自独立计数）。
/// - 计数按 <c>player.NetId</c> 分桶并记录到具体敌方 <see cref="Creature"/>，以支持联机多名大黄蜂。
/// - <see cref="ModifyHpLostAfterOstyLate"/> 调用链会同时服务于 VFX 预判、正式结算与伤害预览，
///   因此 <see cref="GetEnemyUnblockedHitCount"/> 只做纯只读查询，真正的段数递增仅在
///   <c>AfterDamageReceived</c>（每次实际扣血后触发一次）里调用 <see cref="RecordEnemyUnblockedHit"/>。
/// </summary>
public static class HornetCombatRules
{
    /// <summary>单段实际穿盾掉血的硬上限。</summary>
    public const decimal MaxUnblockedHpLossPerHit = 20m;

    /// <summary>单只敌人单次行动内，大黄蜂最多承受的穿盾扣血段数（第 4 段起免疫）。</summary>
    public const int MaxEnemyUnblockedHitsPerMove = 3;

    /// <summary>玩家 NetId → （敌方 Creature → 本次行动已承受的穿盾扣血段数）。</summary>
    private static readonly Dictionary<ulong, Dictionary<Creature, int>> EnemyUnblockedHitsByPlayer = new();

    /// <summary>
    /// 敌人开始一次行动（<c>MonsterModel.PerformMove</c> Prefix）时，清空该敌人在所有大黄蜂玩家上的穿盾段数计数。
    /// </summary>
    public static void BeginEnemyMove(MonsterModel? monster)
    {
        Creature? creature = monster?.Creature;
        if (creature == null)
        {
            return;
        }

        foreach (Dictionary<Creature, int> bucket in EnemyUnblockedHitsByPlayer.Values)
        {
            bucket.Remove(creature);
        }
    }

    /// <summary>纯只读查询：该敌人本次行动已对指定玩家造成实际穿盾扣血的段数。</summary>
    public static int GetEnemyUnblockedHitCount(Player? player, Creature? dealer)
    {
        if (player == null || dealer == null)
        {
            return 0;
        }

        return EnemyUnblockedHitsByPlayer.TryGetValue(player.NetId, out Dictionary<Creature, int>? bucket)
               && bucket.TryGetValue(dealer, out int count)
            ? count
            : 0;
    }

    /// <summary>
    /// 记录该敌人本次行动刚才对指定玩家实际造成了 1 段穿盾扣血（仅在 <c>AfterDamageReceived</c> 中调用）。
    /// </summary>
    public static void RecordEnemyUnblockedHit(Player? player, Creature? dealer)
    {
        if (player == null || dealer == null)
        {
            return;
        }

        if (!EnemyUnblockedHitsByPlayer.TryGetValue(player.NetId, out Dictionary<Creature, int>? bucket))
        {
            bucket = new Dictionary<Creature, int>();
            EnemyUnblockedHitsByPlayer[player.NetId] = bucket;
        }

        bucket.TryGetValue(dealer, out int count);
        bucket[dealer] = count + 1;
    }

    /// <summary>
    /// 战斗开始/结束时清理该玩家的全部战斗追踪计数（含穿盾段数计数与缚丝回血配额计数）。
    /// <paramref name="player"/> 为 null 时清空全部玩家。
    /// </summary>
    public static void ClearCombatTracking(Player? player)
    {
        if (player == null)
        {
            EnemyUnblockedHitsByPlayer.Clear();
        }
        else
        {
            EnemyUnblockedHitsByPlayer.Remove(player.NetId);
        }

        HornetBindRules.ClearBindHealTracking(player);
    }

    /// <summary>
    /// 判定一次伤害是否来自敌方单体的攻击行动：
    /// 来源必须是敌方 Creature、是怪物、正处于攻击行动（<see cref="Creature.IsAttacking"/>）且为受力量加成的攻击伤害。
    /// </summary>
    public static bool IsEnemyAttackDamage(Creature? dealer, ValueProp props)
    {
        return dealer != null
               && dealer.Side == CombatSide.Enemy
               && dealer.IsMonster
               && dealer.IsAttacking
               && props.IsPoweredAttack();
    }
}
