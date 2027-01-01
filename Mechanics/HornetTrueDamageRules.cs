using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Powers;

namespace SilksongMod.Mechanics;

/// <summary>
/// 【强制真实伤害】通用底层（苍白之爪、后续远航者缚丝 / 远航者蓄力斩 / 电枢球 / 灵火提灯共同复用）：
/// - 无视格挡、无视一切减伤与无形，强行穿透每回合限伤 / 锁血机制；
/// - 绕过 <c>DamageBlockInternal</c>、<c>Hook.ModifyDamage</c>、<c>Hook.ModifyHpLost</c>，
///   直接调用 <see cref="Creature.LoseHpInternal(decimal, bool)"/> 扣血并构造 <see cref="DamageResult"/>
///   （Props = <see cref="ValueProp.Unblockable"/> | <see cref="ValueProp.Unpowered"/>）；
/// - 正常播放伤害飘字 / 命中特效 / 可选命中 VFX，并记录战斗历史；
/// - 正常触发 <c>Hook.AfterCurrentHpChanged</c>、<c>Hook.AfterDamageGiven</c>、<c>Hook.AfterDamageReceived</c>
///   （因此可触发符文之怒等“受到灵丝技能伤害时引爆”的联动），若击杀则调用 <c>CreatureCmd.Kill</c>。
/// </summary>
public static class HornetTrueDamageRules
{
    /// <summary>强制真实伤害的 ValueProp 口径：无视格挡 + 非力量加成（不进入原版增伤结算）。</summary>
    public const ValueProp ForcedTrueDamageProps = ValueProp.Unblockable | ValueProp.Unpowered;

    public static async Task<DamageResult?> DealForcedTrueDamageAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal amount,
        Creature? dealer,
        CardModel? cardSource,
        string? hitVfx = null)
    {
        if (target == null || target.IsDead || amount <= 0m)
        {
            return null;
        }

        // 收割者【灵魂挥霍】独立乘区：强制真实伤害不经过 ModifyDamage 钩子，在此统一乘入（自伤不享受）。
        decimal soulMultiplier = dealer != null
            ? HornetSoulSpendPower.GetDamageMultiplier(dealer, target)
            : 1m;
        amount = Math.Round(amount * soulMultiplier, MidpointRounding.AwayFromZero);

        if (amount <= 0m)
        {
            return null;
        }

        ICombatState? combatState = target.CombatState;
        List<Creature> creatures = [target];
        if (dealer != null)
        {
            creatures.Add(dealer);
        }

        IRunState runState = IRunState.GetFrom(creatures);

        // 绕过格挡、减伤与一切 HpLost 钩子，直接扣除生命。
        HpLossResult loss = target.LoseHpInternal(amount);
        var result = new DamageResult(target, ForcedTrueDamageProps)
        {
            UnblockedDamage = loss.hpLost,
            WasTargetKilled = loss.killed,
            OverkillDamage = loss.overkillAmount,
            IntendedHpLoss = (int)Math.Clamp(amount, 0m, int.MaxValue),
        };

        if (CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsEnding && combatState != null)
        {
            CombatManager.Instance.History.DamageReceived(combatState, target, dealer, result, cardSource);
        }

        PlayDamageFeedback(target, result, loss, hitVfx);

        if (loss.hpLost > 0)
        {
            await Hook.AfterCurrentHpChanged(runState, combatState, target, -loss.hpLost);
        }

        if (combatState != null)
        {
            await Hook.AfterDamageGiven(choiceContext, combatState, dealer, result, ForcedTrueDamageProps, target, cardSource);
        }

        await Hook.AfterDamageReceived(choiceContext, runState, combatState, target, result, ForcedTrueDamageProps, dealer, cardSource);

        if (loss.killed)
        {
            await CreatureCmd.Kill(target, cardSource);
        }

        return result;
    }

    private static void PlayDamageFeedback(Creature target, DamageResult result, HpLossResult loss, string? hitVfx)
    {
        try
        {
            Node? vfxContainer = target.GetVfxContainer();
            NDamageNumVfx? damageNum = NDamageNumVfx.Create(target, result);
            if (damageNum != null)
            {
                if (vfxContainer != null)
                {
                    vfxContainer.AddChildSafely(damageNum);
                }
                else if (NRun.Instance?.GlobalUi is Node globalUi)
                {
                    globalUi.AddChildSafely(damageNum);
                }
            }

            if (loss.hpLost > 0 || loss.killed)
            {
                NHitSparkVfx? spark = NHitSparkVfx.Create(target);
                if (spark != null && vfxContainer != null)
                {
                    vfxContainer.AddChildSafely(spark);
                }
            }

            if (!string.IsNullOrEmpty(hitVfx))
            {
                VfxCmd.PlayOnCreature(target, hitVfx, loss.killed);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 强制真实伤害播放特效失败（已忽略）: {ex.Message}");
        }
    }
}
