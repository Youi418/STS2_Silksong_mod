using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Powers;
using SilksongMod.Relics;

namespace SilksongMod.Mechanics;

/// <summary>朝向方向（大黄蜂与每只敌人各自独立持有；不翻转立绘）。</summary>
public enum FacingDirection
{
    Left,
    Right,
}

/// <summary>受保护的空间状态 Power 标记（身位 / 朝向，不可被净化或外部移除；战斗结束由游戏清理）。</summary>
public interface ILittleHornetSpatialProtectedPower
{
}

/// <summary>
/// 阶段 A：终稿第三节六身位空间系统统一规则入口。
/// - 6 个点位（1～6）与正对/背对 8 组合几何判定；
/// - 逐格移动（3↔4 中线跨越碰撞与绕背回费、1/6 边界抵达转向与停止/预留折返）；
/// - 大黄蜂受击/回合末转向、敌人攻后转身与全场面向同步；
/// - 新召唤敌人朝向继承；
/// - 身位居点减伤倍率、单段伤害上限常量、多段攻击前 3 段计数；
/// - 阶段 B 预留接口：<see cref="IsInHunterRange"/>、<see cref="IsAtWhiffPosition"/>、<see cref="NotifySingleHpLoss"/>。
/// 全程只依赖确定性战斗状态与确定性遍历顺序，不使用任何随机源，联机安全。
/// </summary>
public static class LittleHornetSpatialRules
{
    public const int MinPosition = 1;
    public const int MaxPosition = 6;
    public const int CrossFrom = 3;
    public const int CrossTo = 4;

    /// <summary>非空中跨越 3↔4 的固定碰撞生命损失。</summary>
    public const int CollisionDamage = 10;

    /// <summary>绕背回费量（单次移动至多触发一次）。</summary>
    public const int BackstabEnergyGain = 2;

    /// <summary>单只敌人的单次多段攻击意图中，大黄蜂最多承受的段数。</summary>
    public const int MaxEnemyAttackSegments = 3;

    /// <summary>经减伤与原版倍率结算后，单段对大黄蜂的最高伤害。</summary>
    public const decimal MaxSingleDamageToHornet = 20m;

    private sealed class EnemyAttackTracking
    {
        public ICombatState? CombatState;
        public int HitCount;
    }

    private static readonly Dictionary<Creature, EnemyAttackTracking> EnemyAttackHits = new();
    private static int _collisionDamageDepth;
    private static int _internalProtectedRemovalDepth;

    /// <summary>预留事件：单次生命损失通知（碰撞 10 点等；供阶段 B 猎手专注清零复用）。</summary>
    public static event Action<Player, int>? SingleHpLossNotified;

    /// <summary>当前是否正在结算内部 3↔4 碰撞伤害（无视一切增减伤与上限）。</summary>
    public static bool IsCollisionDamageInProgress => _collisionDamageDepth > 0;

    /// <summary>内部标记：是否正在由空间规则自行移除受保护的身位/朝向 Power（切换朝向时使用）。</summary>
    internal static bool AllowProtectedPowerRemoval => _internalProtectedRemovalDepth > 0;

    // ============================================================
    // 一、几何工具（8 组合正对/背对判定真值表）
    // ============================================================

    /// <summary>
    /// 大黄蜂是否面向敌人（以 3～4 中线为准）：
    /// 位于 1/2/3 号位时朝右为正对；位于 4/5/6 号位时朝左为正对；反之为背对。
    /// </summary>
    public static bool IsLittleHornetFacingEnemies(int position, FacingDirection hornetFacing)
    {
        return position <= CrossFrom
            ? hornetFacing == FacingDirection.Right
            : hornetFacing == FacingDirection.Left;
    }

    /// <summary>
    /// 敌人（位于 3～4 中线）是否面向大黄蜂：
    /// 大黄蜂在 1/2/3 号位时敌人朝左为正对；大黄蜂在 4/5/6 号位时敌人朝右为正对；反之为背对。
    /// </summary>
    public static bool IsEnemyFacingLittleHornet(int hornetPosition, FacingDirection enemyFacing)
    {
        return hornetPosition <= CrossFrom
            ? enemyFacing == FacingDirection.Left
            : enemyFacing == FacingDirection.Right;
    }

    /// <summary>大黄蜂面向中线敌人所需的朝向。</summary>
    public static FacingDirection FacingTowardEnemies(int position)
    {
        return position <= CrossFrom ? FacingDirection.Right : FacingDirection.Left;
    }

    /// <summary>敌人面向指定点位大黄蜂所需的朝向。</summary>
    public static FacingDirection FacingTowardHornet(int hornetPosition)
    {
        return hornetPosition <= CrossFrom ? FacingDirection.Left : FacingDirection.Right;
    }

    /// <summary>猎手纹章射程：2～5 号位（1/6 号位视为空挥）。</summary>
    public static bool IsInHunterRange(Player? player)
    {
        int position = GetLittleHornetPosition(player);
        return position >= 2 && position <= 5;
    }

    /// <summary>
    /// 当前激活纹章下【织针攻击】牌的射程判断（阶段 B：仅猎手纹章 2～5 号位有效）。
    /// 未来新增纹章可在此扩展各自独立射程。
    /// </summary>
    public static bool IsInNeedleAttackRange(Player? player)
    {
        if (player == null)
        {
            return true;
        }

        // 按当前激活纹章各自的独立射程判定（猎手纹章为 2～5 号位，其余纹章默认全射程）。
        LittleHornetCrestRelic? activeCrest = LittleHornetCrestRules.GetActiveCrest(player);
        return activeCrest == null || activeCrest.IsNeedleAttackInRange(player);
    }

    /// <summary>预留：白色法术牌独立射程判定（阶段 B 暂未制作白法术，默认全射程）。</summary>
    public static bool IsInWhiteSpellRange(Player? player)
    {
        // TODO(后续白法术)：独立于织针射程的白法术射程在此接入。
        return true;
    }

    /// <summary>预留：红色工具牌独立射程判定（阶段 B 暂未制作红工具，默认全射程）。</summary>
    public static bool IsInRedToolRange(Player? player)
    {
        // TODO(后续红工具)：独立于织针射程的红工具射程在此接入。
        return true;
    }

    /// <summary>目标生物是否为某位大黄蜂玩家（仅大黄蜂本人，不影响联机队友）。</summary>
    public static bool IsLittleHornetTarget(Creature? target)
    {
        return target != null
               && target.IsPlayer
               && target.Player != null
               && LittleHornetRules.IsLittleHornetPlayer(target.Player);
    }

    /// <summary>阶段 B 预留：1/6 号位空挥判断。</summary>
    public static bool IsAtWhiffPosition(Player? player)
    {
        int position = GetLittleHornetPosition(player);
        return position <= MinPosition || position >= MaxPosition;
    }

    /// <summary>身位受击减伤倍率：1/6 号位 ×0.5；2/5 号位 ×0.75；3/4 号位 ×1.0。</summary>
    public static decimal GetPositionDamageMultiplier(int position)
    {
        return position switch
        {
            1 or 6 => 0.5m,
            2 or 5 => 0.75m,
            _ => 1m,
        };
    }

    /// <summary>身位减伤倍率展示文本（供 Power 动态描述使用）。</summary>
    public static string GetPositionDamageMultiplierText(int position)
    {
        return position switch
        {
            1 or 6 => "0.5",
            2 or 5 => "0.75",
            _ => "1.0",
        };
    }

    // ============================================================
    // 二、状态读取与写入（Power）
    // ============================================================

    /// <summary>大黄蜂当前身位（1～6，默认 1）。</summary>
    public static int GetLittleHornetPosition(Player? player)
    {
        if (player?.Creature == null)
        {
            return MinPosition;
        }

        LittleHornetPositionPower? power = player.Creature.GetPower<LittleHornetPositionPower>();
        return power != null ? Math.Clamp(power.Amount, MinPosition, MaxPosition) : MinPosition;
    }

    /// <summary>大黄蜂自身当前朝向（默认朝右）。</summary>
    public static FacingDirection GetLittleHornetFacing(Player? player)
    {
        return GetFacing(player?.Creature) ?? FacingDirection.Right;
    }

    /// <summary>读取指定生物的朝向 Power；没有则返回 null。</summary>
    public static FacingDirection? GetFacing(Creature? creature)
    {
        if (creature == null)
        {
            return null;
        }

        if (creature.GetPower<FacingLeftPower>() != null)
        {
            return FacingDirection.Left;
        }

        if (creature.GetPower<FacingRightPower>() != null)
        {
            return FacingDirection.Right;
        }

        return null;
    }

    public static void SetLittleHornetPosition(Player? player, int position)
    {
        if (player?.Creature == null)
        {
            return;
        }

        int clamped = Math.Clamp(position, MinPosition, MaxPosition);
        LittleHornetPositionPower? power = player.Creature.GetPower<LittleHornetPositionPower>();
        if (power != null)
        {
            if (power.Amount != clamped)
            {
                power.SetAmount(clamped);
            }
        }
    }

    /// <summary>设置指定生物朝向（互斥单层 Power：先移除相反朝向，再附加目标朝向）。</summary>
    public static async Task SetFacingAsync(PlayerChoiceContext choiceContext, Creature? creature, FacingDirection direction)
    {
        if (creature == null || creature.IsDead)
        {
            return;
        }

        PowerModel? opposite = direction == FacingDirection.Left
            ? creature.GetPower<FacingRightPower>()
            : creature.GetPower<FacingLeftPower>();
        if (opposite != null)
        {
            await RemoveProtectedPowerInternalAsync(opposite);
        }

        PowerModel? existing = direction == FacingDirection.Left
            ? creature.GetPower<FacingLeftPower>()
            : creature.GetPower<FacingRightPower>();
        if (existing != null)
        {
            return;
        }

        if (direction == FacingDirection.Left)
        {
            await PowerCmd.Apply<FacingLeftPower>(choiceContext, creature, 1m, null, null, silent: true);
        }
        else
        {
            await PowerCmd.Apply<FacingRightPower>(choiceContext, creature, 1m, null, null, silent: true);
        }
    }

    private static async Task RemoveProtectedPowerInternalAsync(PowerModel power)
    {
        _internalProtectedRemovalDepth++;
        try
        {
            await PowerCmd.Remove(power);
        }
        finally
        {
            _internalProtectedRemovalDepth = Math.Max(0, _internalProtectedRemovalDepth - 1);
        }
    }

    // ============================================================
    // 三、开局初始化、新召唤继承、攻后转身与全场同步
    // ============================================================

    /// <summary>
    /// 战斗开始（由 LittleHornetStarterRelic.BeforeCombatStart 调用）：
    /// 大黄蜂置于 1 号位且朝右（不触发抵达 1 号位的转向）；所有初始敌人默认朝左。
    /// </summary>
    public static async Task InitializeCombatSpatialStateAsync(Player hornet)
    {
        if (hornet?.Creature == null)
        {
            return;
        }

        ICombatState? combatState = hornet.Creature.CombatState;
        if (combatState == null)
        {
            return;
        }

        ResetEnemyAttackTracking();
        var choiceContext = new ThrowingPlayerChoiceContext();

        LittleHornetPositionPower? positionPower = hornet.Creature.GetPower<LittleHornetPositionPower>();
        if (positionPower == null)
        {
            await PowerCmd.Apply<LittleHornetPositionPower>(choiceContext, hornet.Creature, MinPosition, hornet.Creature, null, silent: true);
        }
        else
        {
            positionPower.SetAmount(MinPosition);
        }

        await SetFacingAsync(choiceContext, hornet.Creature, FacingDirection.Right);

        foreach (Creature enemy in combatState.Enemies.ToList())
        {
            if (enemy != null && enemy.IsAlive)
            {
                await SetFacingAsync(choiceContext, enemy, FacingDirection.Left);
            }
        }
    }

    /// <summary>
    /// 新召唤敌人朝向处理（由 LittleHornetStarterRelic.AfterCreatureAddedToCombat 调用）：
    /// 继承当前场上其他存活敌人的朝向；若场上无其他存活敌人，则默认面向大黄蜂
    /// （大黄蜂在 1～3 朝左，4～6 朝右）。不主动改动其它已有敌人的朝向，避免破坏绕背状态。
    /// </summary>
    public static async Task OnCreatureAddedToCombatAsync(Player hornet, Creature? creature)
    {
        if (hornet?.Creature == null || creature == null)
        {
            return;
        }

        ICombatState? combatState = hornet.Creature.CombatState;
        if (combatState == null
            || creature.CombatState != combatState
            || ReferenceEquals(creature, hornet.Creature)
            || !creature.IsMonster
            || creature.Side != CombatSide.Enemy
            || !creature.IsAlive)
        {
            return;
        }

        FacingDirection? inherited = null;
        foreach (Creature enemy in combatState.Enemies.ToList())
        {
            if (enemy == null || ReferenceEquals(enemy, creature) || !enemy.IsAlive)
            {
                continue;
            }

            FacingDirection? facing = GetFacing(enemy);
            if (facing.HasValue)
            {
                inherited = facing.Value;
                break;
            }
        }

        FacingDirection direction = inherited ?? FacingTowardHornet(GetLittleHornetPosition(hornet));
        await SetFacingAsync(new ThrowingPlayerChoiceContext(), creature, direction);
    }

    /// <summary>
    /// 敌人攻击意图（全段）完成后的转身与全场同步（由 LittleHornetStarterRelic.AfterAttack 调用）：
    /// 仅攻击意图（含 DeathBlow）触发；全部存活敌人同步面向大黄蜂。
    /// </summary>
    public static async Task OnEnemyAttackCompletedAsync(Player hornet, AttackCommand command)
    {
        if (hornet?.Creature == null || hornet.Creature.IsDead)
        {
            return;
        }

        Creature? attacker = command.Attacker;
        if (attacker == null
            || attacker.Side != CombatSide.Enemy
            || attacker.Monster == null
            || !ReferenceEquals(attacker.CombatState, hornet.Creature.CombatState))
        {
            return;
        }

        // 仅攻击意图（Attack / DeathBlow）完成后转身；Buff/格挡/召唤等非攻击意图不转身。
        if (!attacker.Monster.IntendsToAttack)
        {
            return;
        }

        int position = GetLittleHornetPosition(hornet);
        FacingDirection towardHornet = FacingTowardHornet(position);
        await SetAllAliveEnemiesFacingAsync(hornet.Creature.CombatState, towardHornet);
    }

    private static async Task SetAllAliveEnemiesFacingAsync(ICombatState? combatState, FacingDirection direction)
    {
        if (combatState == null)
        {
            return;
        }

        var choiceContext = new ThrowingPlayerChoiceContext();
        foreach (Creature enemy in combatState.Enemies.ToList())
        {
            if (enemy == null || !enemy.IsAlive)
            {
                continue;
            }

            await SetFacingAsync(choiceContext, enemy, direction);
        }
    }

    /// <summary>
    /// 大黄蜂受到敌人攻击伤害或碰撞伤害后的受击转向：
    /// 若当前背对中线敌人则转向面向敌人；若已经面向敌人则不转向。
    /// </summary>
    public static async Task TurnLittleHornetToFaceEnemiesIfNeededAsync(Player? hornet)
    {
        if (hornet?.Creature == null || hornet.Creature.IsDead)
        {
            return;
        }

        int position = GetLittleHornetPosition(hornet);
        FacingDirection facing = GetLittleHornetFacing(hornet);
        if (IsLittleHornetFacingEnemies(position, facing))
        {
            return;
        }

        await SetFacingAsync(new ThrowingPlayerChoiceContext(), hornet.Creature, FacingTowardEnemies(position));
    }

    /// <summary>玩家回合结束时（怪物行动前）：若大黄蜂背对敌人则自动转向面向敌人。</summary>
    public static Task OnPlayerTurnEndAsync(Player? hornet)
    {
        return TurnLittleHornetToFaceEnemiesIfNeededAsync(hornet);
    }

    // ============================================================
    // 四、移动引擎（逐格移动、3↔4 碰撞/绕背、1/6 边界）
    // ============================================================

    /// <summary>
    /// 沿大黄蜂当前朝向逐格移动 <paramref name="steps"/> 步。
    /// - 每步检测 3→4 / 4→3 跨越：非空中触发固定 10 点碰撞失血（无视一切增减伤与上限）并受击转向；
    ///   同时判定绕背回费（敌人朝左且3→4 / 朝右且4→3），单次调用至多一次 +2 能量；
    /// - 抵达 1 或 6 号位自动转向；默认立即停下（<paramref name="allowBoundaryBounce"/> = false），
    ///   为 true 时继续剩余步数（预留未来黄工具折返）。
    /// </summary>
    public static async Task MoveLittleHornetStepsAsync(Player owner, int steps, bool allowBoundaryBounce = false)
    {
        if (owner?.Creature == null || steps <= 0 || owner.Creature.IsDead)
        {
            return;
        }

        var choiceContext = new ThrowingPlayerChoiceContext();
        int remaining = steps;
        bool backstabTriggered = false;

        while (remaining > 0)
        {
            if (owner.Creature.IsDead || owner.Creature.CombatState == null || CombatManager.Instance.IsOverOrEnding)
            {
                break;
            }

            int currentPosition = GetLittleHornetPosition(owner);
            FacingDirection facing = GetLittleHornetFacing(owner);
            int delta = facing == FacingDirection.Right ? 1 : -1;
            int nextPosition = currentPosition + delta;

            if (nextPosition < MinPosition || nextPosition > MaxPosition)
            {
                if (!allowBoundaryBounce)
                {
                    break;
                }

                // 预留折返：撞墙后反向继续剩余步数。
                await SetFacingAsync(choiceContext, owner.Creature, facing == FacingDirection.Right ? FacingDirection.Left : FacingDirection.Right);
                delta = -delta;
                nextPosition = currentPosition + delta;
                if (nextPosition < MinPosition || nextPosition > MaxPosition)
                {
                    break;
                }
            }

            bool movedRight = nextPosition > currentPosition;
            bool crossedCenter = (currentPosition == CrossFrom && nextPosition == CrossTo)
                                 || (currentPosition == CrossTo && nextPosition == CrossFrom);

            SetLittleHornetPosition(owner, nextPosition);
            remaining--;

            if (crossedCenter)
            {
                // 1) 非空中跨越 3↔4：固定 10 点碰撞生命损失（无视一切增伤、减伤与单段上限），
                //    满足 ≥10 点生命伤害从而清零专注，但不触发大黄蜂的受击自动转向。
                if (!LittleHornetRules.IsAirborne(owner))
                {
                    await ApplyCollisionDamageAsync(owner);
                    if (owner.Creature.IsDead)
                    {
                        break;
                    }
                }

                // 2) 绕背回费：敌人朝左且 3→4，或敌人朝右且 4→3（单次移动至多触发一次）。
                FacingDirection backstabRequirement = movedRight ? FacingDirection.Left : FacingDirection.Right;
                if (!backstabTriggered && HasAliveEnemyWithFacing(owner, backstabRequirement))
                {
                    backstabTriggered = true;
                    await PlayerCmd.GainEnergy(BackstabEnergyGain, owner);
                }
            }

            // 3) 抵达 1/6 边界：自动转向并默认停止（或按 allowBoundaryBounce 继续剩余步数）。
            if (nextPosition == MinPosition || nextPosition == MaxPosition)
            {
                FacingDirection facingAtBoundary = GetLittleHornetFacing(owner);
                FacingDirection turned = facingAtBoundary == FacingDirection.Right
                    ? FacingDirection.Left
                    : FacingDirection.Right;
                await SetFacingAsync(choiceContext, owner.Creature, turned);
                if (!allowBoundaryBounce)
                {
                    break;
                }
            }
        }
    }

    private static bool HasAliveEnemyWithFacing(Player owner, FacingDirection requiredFacing)
    {
        ICombatState? combatState = owner.Creature?.CombatState;
        if (combatState == null)
        {
            return false;
        }

        foreach (Creature enemy in combatState.Enemies)
        {
            if (enemy == null || !enemy.IsAlive)
            {
                continue;
            }

            if (GetFacing(enemy) == requiredFacing)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 3↔4 碰撞固定生命损失：直接写入生命值并手动派发关键事件，绕过一切伤害修正
    /// （增伤/减伤/格挡/单段上限/生命损失修正全部无效）。触发 <see cref="NotifySingleHpLoss"/>。
    /// </summary>
    private static async Task ApplyCollisionDamageAsync(Player owner)
    {
        Creature? target = owner.Creature;
        if (target == null || target.IsDead)
        {
            return;
        }

        ICombatState? combatState = target.CombatState;
        IRunState runState = owner.RunState;

        _collisionDamageDepth++;
        try
        {
            ValueProp props = ValueProp.Unblockable | ValueProp.Unpowered;
            HpLossResult hpLoss = target.LoseHpInternal(CollisionDamage);
            var result = new DamageResult(target, props)
            {
                UnblockedDamage = hpLoss.hpLost,
                OverkillDamage = hpLoss.overkillAmount,
                IntendedHpLoss = CollisionDamage,
                WasTargetKilled = hpLoss.killed,
            };

            if (combatState != null && CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsEnding)
            {
                CombatManager.Instance.History.DamageReceived(combatState, target, null, result, null);
            }

            if (hpLoss.hpLost > 0)
            {
                await Hook.AfterCurrentHpChanged(runState, combatState, target, -(decimal)hpLoss.hpLost);
            }

            var choiceContext = new ThrowingPlayerChoiceContext();
            if (combatState != null)
            {
                await Hook.AfterDamageGiven(choiceContext, combatState, null, result, props, target, null);
                if (!(hpLoss.killed && target.IsDead))
                {
                    await Hook.AfterDamageReceived(choiceContext, runState, combatState, target, result, props, null, null);
                }
            }

            NotifySingleHpLoss(owner, CollisionDamage);

            if (hpLoss.killed)
            {
                await CreatureCmd.Kill(target);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 3↔4 碰撞伤害结算异常（已忽略）：{ex}");
        }
        finally
        {
            _collisionDamageDepth = Math.Max(0, _collisionDamageDepth - 1);
        }
    }

    /// <summary>预留事件派发：单次生命损失通知（阶段 B 专注清零等复用）。</summary>
    public static void NotifySingleHpLoss(Player? owner, int amount)
    {
        if (owner == null || amount <= 0)
        {
            return;
        }

        SingleHpLossNotified?.Invoke(owner, amount);
    }

    // ============================================================
    // 六、受击融合减伤 / 单段 20 上限 / 猎手专注独立增伤乘区
    // ============================================================

    /// <summary>
    /// 在 Hook.ModifyDamage 最终结果上统一应用：
    /// 1) 猎手专注独立增伤（仅对大黄蜂打出的、带【织针攻击】词条的牌生效；目标为空时也用于卡牌伤害预览）；
    /// 2) 大黄蜂作为受击目标时的身位 × 空中叠乘减伤（覆盖一切非碰撞伤害来源）；
    /// 3) 非碰撞单段伤害封顶 20（先叠乘减伤，再按上限截断）。
    /// 3↔4 碰撞伤害不经过伤害管道（直接 LoseHpInternal），因此完全不受这些修正影响。
    /// </summary>
    public static decimal ApplyLittleHornetDamageModifiers(Creature? target, CardModel? cardSource, decimal amount)
    {
        if (amount <= 0m)
        {
            return amount;
        }

        decimal value = amount;

        // 猎手专注独立 Buff 乘区：仅对带【织针攻击】的大黄蜂牌生效，与卡面基础伤害分开计算。
        if (cardSource != null
            && cardSource.IsMutable
            && SilkKeywords.IsNeedleAttack(cardSource))
        {
            Player? sourceOwner = cardSource.Owner;
            if (sourceOwner != null
                && LittleHornetRules.IsLittleHornetPlayer(sourceOwner)
                && (target == null || target != sourceOwner.Creature))
            {
                decimal focusMultiplier = HunterFocusRules.GetFocusMultiplier(sourceOwner);
                if (focusMultiplier != 1m)
                {
                    value *= focusMultiplier;
                }
            }
        }

        // 大黄蜂受击融合结算：身位与空中减伤叠乘，随后单段封顶 20。
        if (target != null && IsLittleHornetTarget(target) && !IsCollisionDamageInProgress)
        {
            Player? hornet = target.Player;
            decimal factor = GetPositionDamageMultiplier(GetLittleHornetPosition(hornet));
            if (LittleHornetRules.IsAirborne(hornet))
            {
                factor *= LittleHornetRules.AirborneDamageMultiplier;
            }

            value *= factor;
            if (value > MaxSingleDamageToHornet)
            {
                value = MaxSingleDamageToHornet;
            }
        }

        return value;
    }

    // ============================================================
    // 五、敌人多段攻击计数（前 3 段可承受，第 4 段起整段免疫）
    // ============================================================

    /// <summary>敌人开始执行一次行动时调用（MonsterModel.PerformMove Prefix）：重置其本次意图的段数计数。</summary>
    public static void BeginEnemyMove(MonsterModel? monster)
    {
        Creature? creature = monster?.Creature;
        if (creature == null)
        {
            return;
        }

        EnemyAttackHits[creature] = new EnemyAttackTracking
        {
            CombatState = creature.CombatState,
            HitCount = 0,
        };
    }

    /// <summary>
    /// 登记敌人一次实际打向大黄蜂的攻击结算段，返回段序号（1 起始）。
    /// 同一敌人同一行动内累计；跨行动由 <see cref="BeginEnemyMove"/> 重置。
    /// </summary>
    public static int RegisterEnemyAttackSegment(Creature dealer)
    {
        if (!EnemyAttackHits.TryGetValue(dealer, out EnemyAttackTracking? tracking)
            || tracking == null
            || !ReferenceEquals(tracking.CombatState, dealer.CombatState))
        {
            tracking = new EnemyAttackTracking
            {
                CombatState = dealer.CombatState,
                HitCount = 0,
            };
            EnemyAttackHits[dealer] = tracking;
        }

        tracking.HitCount++;
        return tracking.HitCount;
    }

    /// <summary>战斗开始/结束时清理敌人多段攻击计数与内部状态。</summary>
    public static void ResetEnemyAttackTracking()
    {
        EnemyAttackHits.Clear();
        _collisionDamageDepth = 0;
        _internalProtectedRemovalDepth = 0;
    }

    /// <summary>战斗结束时清理（保留 <see cref="SingleHpLossNotified"/> 事件订阅）。</summary>
    public static void ClearCombatTracking()
    {
        EnemyAttackHits.Clear();
        _collisionDamageDepth = 0;
        _internalProtectedRemovalDepth = 0;
    }
}
