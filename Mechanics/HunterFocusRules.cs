using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using SilksongMod.Powers;
using SilksongMod.Relics;

namespace SilksongMod.Mechanics;

/// <summary>
/// 阶段 B：猎手纹章核心规则统一入口：
/// - 跨战斗累计专注（0～12，持久化在 <see cref="HunterCrest.FocusHits"/>，同步可见 Power <see cref="HunterFocusPower"/>）；
/// - 专注独立增伤乘区（仅对带【织针攻击】词条的牌生效：6～11 层 ×1.3，12 层 ×1.5）；
/// - 单次受到 ≥10 点生命伤害立即清零专注（含 3↔4 碰撞 10 点固定伤害）；
/// - 10% 拼刀：确定性随机数（RunState.Rng.CombatCardSelection），触发时直接令目标本回合失去 1 点力量，
///   同回合可叠加；在战斗内临时字典追踪实际扣减量，敌方回合结束时恢复，不显示额外过渡 Buff。
/// </summary>
public static class HunterFocusRules
{
    public const int MaxFocusHits = 12;
    public const int Tier1Hits = 6;
    public const int Tier2Hits = 12;

    public const decimal Tier1Multiplier = 1.3m;
    public const decimal Tier2Multiplier = 1.5m;

    /// <summary>拼刀触发概率（10%，与设计文档及卡面文案一致）。</summary>
    public const float ParryChance = 0.10f;

    /// <summary>本回合因拼刀实际失去的力量点数（按首次触发顺序保存，确保联机确定性恢复顺序）。</summary>
    private static readonly Dictionary<Creature, int> ParryStrengthLoss = new();
    private static readonly List<Creature> ParryTrackedOrder = [];

    /// <summary>清空拼刀力量追踪（战斗开始/结束时调用）。</summary>
    public static void ResetParryTracking()
    {
        ParryStrengthLoss.Clear();
        ParryTrackedOrder.Clear();
    }

    /// <summary>单次生命伤害达到该值（≥10）时清零专注。</summary>
    public const int FocusResetDamageThreshold = 10;

    private static HunterCrest? FindHunterCrest(Player? player)
    {
        return player?.Relics.OfType<HunterCrest>().FirstOrDefault();
    }

    /// <summary>读取猎手累计专注命中次数（0～12；未持有猎手纹章时返回 0）。</summary>
    public static int GetFocusHits(Player? player)
    {
        return FindHunterCrest(player)?.FocusHits ?? 0;
    }

    /// <summary>猎手纹章激活且累计命中达到阈值时的独立增伤倍率；否则 1.0。</summary>
    public static decimal GetFocusMultiplier(Player? player)
    {
        if (player == null || !LittleHornetRules.IsHunterCrestActive(player))
        {
            return 1m;
        }

        int hits = GetFocusHits(player);
        if (hits >= Tier2Hits)
        {
            return Tier2Multiplier;
        }

        return hits >= Tier1Hits ? Tier1Multiplier : 1m;
    }

    /// <summary>专注倍率展示文本（1.0 / 1.3 / 1.5）。</summary>
    public static string GetFocusMultiplierText(int hits)
    {
        if (hits >= Tier2Hits)
        {
            return "1.5";
        }

        return hits >= Tier1Hits ? "1.3" : "1.0";
    }

    /// <summary>
    /// 战斗内同步可见专注 Power：仅猎手纹章激活且专注 &gt; 0 时存在；
    /// Power 层数等于累计专注命中次数，描述动态显示当前倍率。
    /// </summary>
    public static async Task SyncFocusPowerAsync(Player? player, CardModel? source = null)
    {
        if (player?.Creature == null)
        {
            return;
        }

        HunterFocusPower? power = player.Creature.GetPower<HunterFocusPower>();
        bool active = LittleHornetRules.IsHunterCrestActive(player) && CombatManager.Instance.IsInProgress;
        int hits = GetFocusHits(player);
        if (!active || hits <= 0)
        {
            if (power != null)
            {
                await PowerCmd.Remove(power);
            }

            return;
        }

        if (power == null)
        {
            await PowerCmd.Apply<HunterFocusPower>(
                new ThrowingPlayerChoiceContext(),
                player.Creature,
                hits,
                player.Creature,
                source,
                silent: true);
        }
        else if (power.Amount != hits)
        {
            power.SetAmount(hits);
        }
    }

    /// <summary>
    /// 织针攻击每实际命中并结算 1 段计 +1 次专注（含被完全格挡；1/6 空挥与目标已死亡不会进入此处）。
    /// </summary>
    public static async Task AddFocusHitsAsync(Player? player, int hits, CardModel? source = null)
    {
        if (player == null || hits <= 0 || !LittleHornetRules.IsHunterCrestActive(player))
        {
            return;
        }

        HunterCrest? crest = FindHunterCrest(player);
        if (crest == null)
        {
            return;
        }

        int next = Math.Clamp(crest.FocusHits + hits, 0, MaxFocusHits);
        if (next == crest.FocusHits)
        {
            return;
        }

        crest.FocusHits = next;
        await SyncFocusPowerAsync(player, source);
    }

    /// <summary>单次受到 ≥10 点生命伤害时立即清零专注并同步遗物与战斗 Power。</summary>
    public static async Task ResetFocusAsync(Player? player, CardModel? source = null)
    {
        HunterCrest? crest = FindHunterCrest(player);
        if (crest == null)
        {
            return;
        }

        crest.FocusHits = 0;
        await SyncFocusPowerAsync(player, source);
    }

    /// <summary>
    /// 订阅 <see cref="LittleHornetSpatialRules.SingleHpLossNotified"/> 的回调：
    /// 3↔4 碰撞固定 10 点伤害等通过预留事件清零专注。
    /// </summary>
    public static void OnSingleHpLossNotified(Player owner, int amount)
    {
        if (owner == null || amount < FocusResetDamageThreshold)
        {
            return;
        }

        HunterCrest? crest = FindHunterCrest(owner);
        if (crest == null)
        {
            return;
        }

        crest.FocusHits = 0;
        TaskHelper.RunSafely(SyncFocusPowerAsync(owner));
    }

    // ===== 10% 拼刀 =====

    /// <summary>大黄蜂自身是否正对敌人（复用 8 组合几何判定：1～3 号位朝右或 4～6 号位朝左）。</summary>
    public static bool IsLittleHornetFacingEnemy(Player? player)
    {
        int position = LittleHornetSpatialRules.GetLittleHornetPosition(player);
        FacingDirection facing = LittleHornetSpatialRules.GetLittleHornetFacing(player);
        return LittleHornetSpatialRules.IsLittleHornetFacingEnemies(position, facing);
    }

    /// <summary>指定敌人是否正对大黄蜂（复用 8 组合几何判定）。</summary>
    public static bool IsEnemyFacingLittleHornet(Player? player, Creature? enemy)
    {
        FacingDirection? enemyFacing = LittleHornetSpatialRules.GetFacing(enemy);
        if (!enemyFacing.HasValue)
        {
            return false;
        }

        return LittleHornetSpatialRules.IsEnemyFacingLittleHornet(LittleHornetSpatialRules.GetLittleHornetPosition(player), enemyFacing.Value);
    }

    /// <summary>目标当前行动意图是否为攻击（Attack / DeathBlow 等）。</summary>
    public static bool IsTargetIntendingAttack(Creature? target)
    {
        return target?.Monster != null && target.Monster.IntendsToAttack;
    }

    /// <summary>
    /// 确定性 10% 拼刀检定：使用战斗确定性 RNG（RunState.Rng.CombatCardSelection），
    /// 仅在大黄蜂实际命中并结算至少 1 段后调用；禁用 System.Random / GD.Randf。
    /// </summary>
    public static bool TryRollParry(Player? player)
    {
        if (player?.RunState?.Rng == null)
        {
            return false;
        }

        return player.RunState.Rng.CombatCardSelection.NextFloat() < ParryChance;
    }

    /// <summary>
    /// 攻击 / 下劈命中后的 10% 拼刀结算：
    /// - 公共条件：大黄蜂正对敌人 + 目标意图为攻击 + 实际命中（含被格挡，空挥不触发）；
    /// - <paramref name="requireEnemyFacingHornet"/> = true（猎手攻击）：额外要求敌人正对大黄蜂（双方互相正对）；
    /// - <paramref name="requireEnemyFacingHornet"/> = false（猎手下劈）：不要求敌人正对大黄蜂；
    /// - 触发时直接对目标施加 -1 力量（标准力量 Buff/Debuff，无额外过渡 Power），并记录实际扣减量，
    ///   敌方回合结束时恢复；若被人工制品等完全抵消则实际扣减为 0，不记录。
    /// </summary>
    public static async Task TryTriggerParryAsync(
        PlayerChoiceContext choiceContext,
        Player? player,
        Creature? target,
        CardModel? sourceCard,
        bool requireEnemyFacingHornet,
        int landedHits)
    {
        if (player?.Creature == null
            || target == null
            || target.IsDead
            || sourceCard == null
            || landedHits <= 0
            || player.Creature.IsDead
            || CombatManager.Instance.IsOverOrEnding
            || !LittleHornetRules.IsHunterCrestActive(player))
        {
            return;
        }

        if (!IsLittleHornetFacingEnemy(player) || !IsTargetIntendingAttack(target))
        {
            return;
        }

        if (requireEnemyFacingHornet && !IsEnemyFacingLittleHornet(player, target))
        {
            return;
        }

        if (!TryRollParry(player))
        {
            return;
        }

        StrengthPower? beforePower = target.GetPower<StrengthPower>();
        int beforeAmount = beforePower?.Amount ?? 0;
        await PowerCmd.Apply<StrengthPower>(
            choiceContext,
            target,
            -1m,
            player.Creature,
            sourceCard,
            silent: true);
        int afterAmount = target.GetPower<StrengthPower>()?.Amount ?? 0;
        int actualLoss = beforeAmount - afterAmount;
        if (actualLoss <= 0)
        {
            return;
        }

        if (!ParryStrengthLoss.ContainsKey(target))
        {
            ParryTrackedOrder.Add(target);
        }

        ParryStrengthLoss[target] =
            (ParryStrengthLoss.TryGetValue(target, out int recorded) ? recorded : 0) + actualLoss;
    }

    /// <summary>
    /// 敌方回合结束时恢复本回合拼刀造成的全部实际力量损失（仅恢复仍存活的敌人），随后清空追踪字典。
    /// 由 <see cref="LittleHornetStarterRelic.AfterSideTurnEnd"/> 在敌方回合结束时调用。
    /// </summary>
    public static async Task RestoreParryStrengthAsync(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature>? participants)
    {
        if (side != CombatSide.Enemy || ParryTrackedOrder.Count == 0)
        {
            return;
        }

        List<(Creature Enemy, int Amount)> pending = [];
        foreach (Creature enemy in ParryTrackedOrder)
        {
            if (enemy != null
                && ParryStrengthLoss.TryGetValue(enemy, out int amount)
                && amount > 0)
            {
                pending.Add((enemy, amount));
            }
        }

        try
        {
            foreach ((Creature enemy, int amount) in pending)
            {
                if (enemy == null || enemy.IsDead || !enemy.IsAlive)
                {
                    continue;
                }

                await PowerCmd.Apply<StrengthPower>(
                    choiceContext,
                    enemy,
                    amount,
                    enemy,
                    null,
                    silent: true);
            }
        }
        finally
        {
            ResetParryTracking();
        }
    }
}
