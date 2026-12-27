using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【深潜突袭】赋予的双阶段潜伏状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 潜伏阶段（Phase 0，敌方回合）：大黄蜂本体实际沉入地下黑池（不可见），脚下留常驻 abyss_pool；
///   每完成一次敌方攻击行动（多段攻击按行动归并仅 1 次），在每名存活敌人脚下破土抽出 2 根漆黑尖刺虚空触须，
///   对全体存活敌人造成累计反抽伤害（<see cref="ValueProp.Unpowered"/>，不受力量影响）；
/// - 破土阶段（Phase 1，下回合开始）：脚下黑池炸开 splash_out 冲天黑水花 + 失心蕾丝破土武魂 + 屏震 + 暗紫冲击波，
///   大黄蜂本体弹射回原位并恢复实体，销毁黑池，立即获得能量、额外抽牌，且该回合全部攻击牌伤害 ×1.5 独立乘区；
/// - 该回合结束时自动移除；<see cref="BeforeDeath"/> / <see cref="AfterRemoved"/> 与战斗结束无条件销毁黑池并恢复本体位置/缩放/透明度/可见性。
/// </summary>
public sealed class HornetAbyssalDivePower : ModPowerTemplate
{
    /// <summary>破土而出后本回合全部攻击伤害的独立乘区百分比（+50%）。</summary>
    public const decimal EmergeAttackBonusPercent = 50m;

    private sealed class Data
    {
        /// <summary>0 = 潜伏等待敌方行动；1 = 已破土并进入本回合攻击增伤窗口。</summary>
        public int Phase;

        /// <summary>每次敌方攻击行动结束后对全体敌人的反抽伤害（多次施放叠加）。</summary>
        public decimal CounterDamage;

        /// <summary>下回合破土时待发放的能量。</summary>
        public int NextTurnEnergy;

        /// <summary>下回合破土时待额外抽牌数。</summary>
        public int NextTurnDraw;

    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetAbyssalDivePowerIcon(),
            SilksongAssetPaths.VanillaHornetAbyssalDivePowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetAbyssalDivePowerIcon(),
            SilksongAssetPaths.VanillaHornetAbyssalDivePowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>战斗内动态描述（显示反抽伤害、能量、抽牌与增伤）；规范模板预览使用 .preview 通用文案。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            Data data = GetInternalData<Data>();
            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("CounterDamage", (int)data.CounterDamage);
            description.Add("EnergyNextTurn", data.NextTurnEnergy);
            description.Add("DrawNextTurn", data.NextTurnDraw);
            description.Add("AttackBonus", (int)EmergeAttackBonusPercent);
            return description;
        }
    }

    /// <summary>施加/叠加双阶段潜伏状态；记录反抽伤害与下回合破土能量、抽牌。</summary>
    public static async Task ApplyAbyssalDiveAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal counterDamage,
        int nextTurnEnergy,
        int nextTurnDraw,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead)
        {
            return;
        }

        HornetAbyssalDivePower? power = await PowerCmd.Apply<HornetAbyssalDivePower>(
            choiceContext,
            target,
            1m,
            target,
            cardSource);
        if (power == null)
        {
            return;
        }

        Data data = power.GetInternalData<Data>();
        data.CounterDamage += System.Math.Max(0m, counterDamage);
        data.NextTurnEnergy += System.Math.Max(0, nextTurnEnergy);
        data.NextTurnDraw += System.Math.Max(0, nextTurnDraw);
        if (data.Phase == 1)
        {
            data.Phase = 0;
        }

        power.Flash();
    }

    /// <summary>
    /// 无条件兜底清理：立即销毁指定大黄蜂脚下的深渊黑池节点，并恢复本体 Position / Scale / Modulate.A = 1 与 Visible = true。
    /// 用于失败回滚、玩家死亡、Power 被意外移除与战斗结束。
    /// </summary>
    public static void RestoreVisualFor(Creature? creature)
    {
        try
        {
            HornetCombatVfx.RemoveAbyssDivePool(creature);
            HornetCreatureVisuals.TryGetForCreature(creature)?.RestoreAbyssalImmediate();
        }
        catch (System.Exception)
        {
            // 纯表现层兜底：节点已销毁时忽略。
        }
    }

    /// <summary>整次敌方攻击行动（含全部段数）结束后统一触发 1 次全体虚空触须反抽。</summary>
    public override async Task AfterAttack(PlayerChoiceContext choiceContext, AttackCommand command)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || owner.IsDead
            || Amount <= 0
            || command?.Attacker == null
            || command.Attacker.Side != CombatSide.Enemy)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (data.Phase != 0)
        {
            return;
        }

        // 整次攻击行动（含多段攻击、完全格挡）只判定一次：结果中任意一段实际/原始目标为持有者即触发。
        bool targetedOwner = false;
        foreach (List<DamageResult> hitList in command.Results)
        {
            if (hitList == null)
            {
                continue;
            }

            for (int i = 0; i < hitList.Count; i++)
            {
                DamageResult? result = hitList[i];
                if (result != null
                    && (ReferenceEquals(result.Receiver, owner) || ReferenceEquals(result.OriginalTarget, owner)))
                {
                    targetedOwner = true;
                    break;
                }
            }

            if (targetedOwner)
            {
                break;
            }
        }

        if (!targetedOwner)
        {
            return;
        }

        decimal counterDamage = data.CounterDamage;
        if (counterDamage <= 0m)
        {
            return;
        }

        List<Creature> enemies = SnapshotAliveEnemies(owner);
        if (enemies.Count == 0)
        {
            return;
        }

        // 每名存活敌人脚下各破土抽出 2 根真正的尖刺黑虚空触须（绝不放失心蕾丝人物本体）。
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.LostLaceDiveCounterSfx);
        for (int i = 0; i < enemies.Count; i++)
        {
            Creature enemy = enemies[i];
            Vector2? enemyCenter = HornetCombatVfx.GetCreatureCenter(enemy);
            if (enemyCenter.HasValue)
            {
                HornetCombatVfx.PlayLostLaceAbyssalCounter(enemyCenter.Value);
            }
        }

        for (int i = 0; i < enemies.Count; i++)
        {
            Creature enemy = enemies[i];
            if (owner.IsDead || enemy.IsDead)
            {
                continue;
            }

            await CreatureCmd.Damage(
                choiceContext,
                enemy,
                counterDamage,
                ValueProp.Unpowered,
                owner,
                null,
                null);
        }
    }

    /// <summary>下回合开始：破土而出，恢复本体，获得能量、抽牌并开启本回合攻击伤害 ×1.5 窗口。</summary>
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || owner.IsDead
            || player == null
            || !ReferenceEquals(player.Creature, owner)
            || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (data.Phase != 0)
        {
            return;
        }

        data.Phase = 1;

        int energy = data.NextTurnEnergy;
        int draw = data.NextTurnDraw;
        data.NextTurnEnergy = 0;
        data.NextTurnDraw = 0;

        // Phase 3：黑水冲天 splash_out + 失心蕾丝破土武魂 + 屏震 + 暗紫冲击波；大黄蜂弹射回原位并恢复实体。
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.LostLaceDiveEmergeSfx);
        Vector2? ownerCenter = HornetCombatVfx.GetCreatureCenter(owner);
        Vector2? enemyCenter = HornetCombatVfx.GetEnemySideCenter(owner.CombatState);
        if (ownerCenter.HasValue)
        {
            HornetCombatVfx.PlayLostLaceAbyssalEmerge(ownerCenter.Value, enemyCenter);
        }

        HornetCreatureVisuals.TryGetForCreature(owner)?.PlayAbyssalEmerge(0.18f);
        await Cmd.CustomScaledWait(0.15f, 0.18f);

        if (owner.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            RestoreVisualFor(owner);
            return;
        }

        // 大黄蜂已弹射破土，随后销毁脚下黑池节点。
        HornetCombatVfx.RemoveAbyssDivePool(owner);

        if (energy > 0 && !owner.IsDead)
        {
            await PlayerCmd.GainEnergy(energy, player);
        }

        if (draw > 0 && !owner.IsDead && !CombatManager.Instance.IsOverOrEnding)
        {
            await CardPileCmd.Draw(choiceContext, draw, player);
        }

        if (!owner.IsDead)
        {
            Flash();
        }
    }

    /// <summary>破土回合内，持有者所有攻击牌伤害获得 +50% 独立乘区（与其他乘区正常连乘，漫游者额外段数均享受）。</summary>
    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        Creature? owner = base.Owner;
        Player? player = owner?.Player;
        if (owner == null
            || owner.IsDead
            || player == null
            || !ReferenceEquals(dealer, owner)
            || cardSource == null
            || !cardSource.IsMutable
            || !ReferenceEquals(cardSource.Owner, player)
            || cardSource.Type != CardType.Attack)
        {
            return 1m;
        }

        Data data = GetInternalData<Data>();
        if (data.Phase != 1)
        {
            return 1m;
        }

        return 1m + EmergeAttackBonusPercent / 100m;
    }

    /// <summary>敌方回合结束仅清理攻击者登记；破土回合我方回合结束后自动移除本 Power。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (!base.IsMutable)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (side == CombatSide.Enemy)
        {
            return;
        }

        if (side == CombatSide.Player && data.Phase == 1)
        {
            RestoreVisualFor(base.Owner);
            if (Amount > 0)
            {
                await PowerCmd.Remove(this);
            }
        }
    }

    /// <summary>大黄蜂将死亡前立即恢复本体实体，防止隐身状态带进死亡演出或下个房间。</summary>
    public override Task BeforeDeath(Creature creature)
    {
        if (base.Owner != null && ReferenceEquals(creature, base.Owner))
        {
            RestoreVisualFor(creature);
        }

        return Task.CompletedTask;
    }

    /// <summary>Power 被移除（回合结束 / 战斗结束 / 失败）时兜底恢复本体实体。</summary>
    public override Task AfterRemoved(Creature oldOwner)
    {
        RestoreVisualFor(oldOwner);
        return Task.CompletedTask;
    }

    private static List<Creature> SnapshotAliveEnemies(Creature owner)
    {
        List<Creature> enemies = [];
        IReadOnlyList<Creature>? hittable = owner.CombatState?.HittableEnemies;
        if (hittable == null)
        {
            return enemies;
        }

        for (int i = 0; i < hittable.Count; i++)
        {
            Creature? enemy = hittable[i];
            if (enemy != null && !enemy.IsDead && enemy.Side != owner.Side)
            {
                enemies.Add(enemy);
            }
        }

        return enemies;
    }
}
