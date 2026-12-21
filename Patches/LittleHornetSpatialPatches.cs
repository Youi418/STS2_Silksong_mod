using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 【多段攻击上限 · 第 4 段起整段免疫】：
/// 补丁 <c>CreatureCmd.Damage(PlayerChoiceContext, IEnumerable&lt;DamageTargetData&gt;?, decimal, ValueProp, Creature?, CardModel?, CardPlay?, ModifyDamageHookType)</c>
/// （AttackCommand 每一段命中对所有玩家调用一次的最终伤害入口）。
/// 仅对敌方怪物攻击（<c>dealer.IsMonster &amp;&amp; dealer.IsAttacking &amp;&amp; props.IsPoweredAttack()</c>）且目标包含大黄蜂时，
/// 按「单只敌人的单次行动（意图）」累计段数（MonsterModel.PerformMove Prefix 重置，不同敌人独立计数）：
/// 前 3 段正常结算；第 4 段及以后把大黄蜂从 targetData 中移除（伤害不结算，且该段一切命中后置 Hook /
/// 附带异常状态 / 塞牌 / 偷钱等触发一并跳过），联机队友仍保留原目标不受影响。
/// </summary>
public sealed class LittleHornetMultiAttackSegmentImmunityPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_multi_attack_segment_immunity";

    public static bool IsCritical => false;

    public static string Description =>
        "Skip enemy attack segments 4+ against Hornet only (per-enemy move), filtering Hornet out of targetData";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(CreatureCmd),
                nameof(CreatureCmd.Damage),
                [
                    typeof(PlayerChoiceContext),
                    typeof(IEnumerable<DamageTargetData>),
                    typeof(decimal),
                    typeof(ValueProp),
                    typeof(Creature),
                    typeof(CardModel),
                    typeof(CardPlay),
                    typeof(ModifyDamageHookType),
                ])
        ];
    }

    public static bool Prefix(
        ref IEnumerable<DamageTargetData>? targetData,
        ValueProp props,
        Creature? dealer,
        ref Task<IEnumerable<DamageResult>> __result)
    {
        if (targetData == null
            || dealer == null
            || dealer.Side != CombatSide.Enemy
            || dealer.Monster == null
            || !dealer.IsAttacking
            || !props.IsPoweredAttack())
        {
            return true;
        }

        bool targetsHornet = false;
        foreach (DamageTargetData data in targetData)
        {
            if (LittleHornetSpatialRules.IsLittleHornetTarget(data.target))
            {
                targetsHornet = true;
                break;
            }
        }

        if (!targetsHornet)
        {
            return true;
        }

        int segment = LittleHornetSpatialRules.RegisterEnemyAttackSegment(dealer);
        if (segment <= LittleHornetSpatialRules.MaxEnemyAttackSegments)
        {
            return true;
        }

        List<DamageTargetData> filtered = targetData
            .Where(data => !LittleHornetSpatialRules.IsLittleHornetTarget(data.target))
            .ToList();
        if (filtered.Count == 0)
        {
            __result = Task.FromResult<IEnumerable<DamageResult>>(Array.Empty<DamageResult>());
            return false;
        }

        targetData = filtered;
        return true;
    }
}

/// <summary>
/// 【敌方多段计数重置】：
/// 补丁 <c>MonsterModel.PerformMove()</c>（敌人每次执行行动的入口；async 方法 Prefix 在启动时同步执行），
/// 重置该敌人本次行动/意图的「打向大黄蜂的段数」计数（不同敌人独立，下回合重置）。
/// </summary>
public sealed class LittleHornetEnemyMoveSegmentResetPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_enemy_move_segment_reset";

    public static bool IsCritical => false;

    public static string Description =>
        "Reset per-enemy multi-attack segment counter at the start of MonsterModel.PerformMove";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(MonsterModel), nameof(MonsterModel.PerformMove))
        ];
    }

    public static void Prefix(MonsterModel __instance)
    {
        LittleHornetSpatialRules.BeginEnemyMove(__instance);
    }
}

/// <summary>
/// 【受击融合减伤 / 单段 20 上限 / 猎手专注独立增伤】：
/// 直接对 <c>Hook.ModifyDamage</c> 的返回值做 Postfix（不依赖模组 Power 的 ModifyDamageMultiplicative 派发）：
/// - 大黄蜂作为受击目标：最终伤害 × 身位倍率（1/6 ×0.5、2/5 ×0.75、3/4 ×1.0）；
///   空中再 ×0.5（叠乘）；随后单段封顶 20；
/// - 卡牌来源为大黄蜂的【织针攻击】牌：× 猎手专注倍率（6～11 层 ×1.3、12 层 ×1.5），独立于卡面基础值；
/// - 目标为空时的卡牌伤害预览同样生效；3↔4 碰撞伤害直接 LoseHpInternal，不进入本管道。
/// 覆盖敌人攻击意图预览、实际扣血、状态牌/烧伤、炸弹、直接扣血等所有经 Hook.ModifyDamage 的伤害。
/// </summary>
public sealed class LittleHornetDamageModifierPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_damage_modifier_hook_postfix";

    public static bool IsCritical => false;

    public static string Description =>
        "Apply Hornet position/airborne multiplicative reduction, 20 cap, and Hunter focus multiplier on Hook.ModifyDamage result";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(Hook), nameof(Hook.ModifyDamage))
        ];
    }

    public static void Postfix(
        Creature? target,
        CardModel? cardSource,
        ModifyDamageHookType modifyDamageHookType,
        ref decimal __result)
    {
        // 仅 Cap 的调用（如部分原版牌把已算好的伤害按上限转嫁）已含乘区，跳过避免重复计算。
        if ((modifyDamageHookType & (ModifyDamageHookType.Additive | ModifyDamageHookType.Multiplicative)) == 0)
        {
            return;
        }

        __result = LittleHornetSpatialRules.ApplyLittleHornetDamageModifiers(target, cardSource, __result);
    }
}

/// <summary>
/// 【身位/朝向 Power 不可被净化或外部移除】：
/// 拦截 <c>PowerCmd.Remove(PowerModel?)</c>；对实现 <see cref="ILittleHornetSpatialProtectedPower"/> 的
/// 身位 Power 与朝左/朝右 Power，除战斗结束、持有者死亡或空间规则内部切换朝向时，一律跳过。
/// </summary>
public sealed class LittleHornetSpatialPowerRemovalGuardPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_spatial_power_removal_guard";

    public static bool IsCritical => false;

    public static string Description =>
        "Block external PowerCmd.Remove on protected Hornet position/facing powers during combat";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(PowerCmd), nameof(PowerCmd.Remove), [typeof(PowerModel)])
        ];
    }

    public static bool Prefix(PowerModel? power, ref Task __result)
    {
        if (power is not ILittleHornetSpatialProtectedPower)
        {
            return true;
        }

        if (LittleHornetSpatialRules.AllowProtectedPowerRemoval)
        {
            return true;
        }

        if (CombatManager.Instance.IsOverOrEnding
            || !CombatManager.Instance.IsInProgress
            || power.Owner == null
            || power.Owner.IsDead)
        {
            return true;
        }

        __result = Task.CompletedTask;
        return false;
    }
}
