using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂红色工具【蜇刺碎片】衍生的【空中锋刺】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 累计施加的碎片枚数；内部 Data 记录累计单次伤害（多张叠加可累加，含不同升级伤害）；
/// - 玩家回合结束时（<see cref="AfterSideTurnEnd"/>，<c>side == CombatSide.Player</c>，敌方尚未出手）结算：
///   反编译核实敌人当前意图经 <c>Creature.Monster.IntendsToAttack</c>（读取 <c>NextMove.Intents</c> 中
///   Attack / DeathBlow 意图）判断；
///   1. 若场上存在意图攻击的存活敌人：对所有意图攻击的敌人各造成累计伤害（<see cref="ValueProp.Unpowered"/>）
///      并施加等同于碎片枚数的【虚弱】（1 枚即 1 层；在敌方出手前生效，削弱其本次攻击）；
///   2. 否则：对全体存活敌人造成累计伤害（<see cref="ValueProp.Unpowered"/>）；
/// - 结算完成后移除本 Power（无论走哪一分支均为一次性延迟效果）。
/// </summary>
public sealed class HornetStingShardPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>全部叠加碎片合计造成的单次伤害。</summary>
        public decimal TotalDamage;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetStingShardPowerIcon(),
            SilksongAssetPaths.VanillaHornetStingShardPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetStingShardPowerIcon(),
            SilksongAssetPaths.VanillaHornetStingShardPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>当前全部碎片合计的单次伤害（规范实例无内部数据时返回 0）。</summary>
    public decimal TotalDamage => base.IsMutable ? GetInternalData<Data>().TotalDamage : 0m;

    /// <summary>动态描述：战斗内显示累计伤害（{Damage}）；规范模板预览返回通用规则文案。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Damage", (int)TotalDamage);
            return description;
        }
    }

    /// <summary>累加一枚碎片对应的伤害。</summary>
    public void AddDamage(decimal amount)
    {
        if (amount <= 0m)
        {
            return;
        }

        GetInternalData<Data>().TotalDamage += amount;
    }

    /// <summary>施加 1 枚【空中锋刺】并累加其伤害；返回 Power 实例（失败返回 null）。</summary>
    public static async Task<bool> ApplyShardAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal shardDamage,
        Creature? applier,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || !target.CanReceivePowers)
        {
            return false;
        }

        HornetStingShardPower? power = await PowerCmd.Apply<HornetStingShardPower>(
            choiceContext,
            target,
            1m,
            applier,
            cardSource);
        if (power == null)
        {
            return false;
        }

        power.AddDamage(shardDamage);
        return true;
    }

    /// <summary>玩家回合结束时结算：意图攻击分支（先手反击 + 虚弱）或全体伤害分支，随后移除本 Power。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player)
        {
            return;
        }

        Creature? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        int shardCount = Amount;
        decimal totalDamage = TotalDamage;

        // 先取出全部状态并移除自身，避免结算伤害期间被异常重入。
        await PowerCmd.Remove(this);

        if (owner.IsDead || shardCount <= 0)
        {
            return;
        }

        ICombatState? combatState = owner.CombatState;
        IReadOnlyList<Creature>? enemies = combatState?.HittableEnemies;
        if (enemies == null)
        {
            return;
        }

        // 快照当前存活敌人与意图攻击的敌人，避免结算过程中列表变化。
        List<Creature> allEnemies = [];
        List<Creature> attackingEnemies = [];
        foreach (Creature enemy in enemies)
        {
            if (enemy == null || enemy.IsDead)
            {
                continue;
            }

            allEnemies.Add(enemy);
            if (enemy.Monster != null && enemy.Monster.IntendsToAttack)
            {
                attackingEnemies.Add(enemy);
            }
        }

        if (attackingEnemies.Count > 0)
        {
            if (totalDamage > 0m)
            {
                SilksongMod.Audio.HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolBarbBurstSfx);
            }

            // 场上有敌人意图攻击：在敌方出手前反击所有意图攻击的敌人并施加虚弱。
            foreach (Creature enemy in attackingEnemies)
            {
                if (enemy.IsDead)
                {
                    continue;
                }

                if (totalDamage > 0m)
                {
                    PlayBurstAtEnemy(enemy);
                    await CreatureCmd.Damage(
                        choiceContext,
                        enemy,
                        totalDamage,
                        ValueProp.Unpowered,
                        owner,
                        null,
                        null);
                    await HornetPollipPouchPower.TryApplyFromSourceAsync(choiceContext, owner, enemy, cardSource: null);
                }

                if (!enemy.IsDead && enemy.CanReceivePowers)
                {
                    await PowerCmd.Apply<WeakPower>(
                        choiceContext,
                        enemy,
                        shardCount,
                        owner,
                        null);
                }
            }

            return;
        }

        if (totalDamage <= 0m)
        {
            return;
        }

        SilksongMod.Audio.HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolBarbBurstSfx);

        // 没有敌人意图攻击：对全体存活敌人造成伤害。
        foreach (Creature enemy in allEnemies)
        {
            if (enemy.IsDead)
            {
                continue;
            }

            PlayBurstAtEnemy(enemy);
            await CreatureCmd.Damage(
                choiceContext,
                enemy,
                totalDamage,
                ValueProp.Unpowered,
                owner,
                null,
                null);
            await HornetPollipPouchPower.TryApplyFromSourceAsync(choiceContext, owner, enemy, cardSource: null);
        }
    }

    /// <summary>在受击敌人中心播放 barb_burst（12 帧 @15 FPS）与 6 枚 barb_splinter_fly 四散飞刺（纯表现层，位置缺失时静默跳过）。</summary>
    private static void PlayBurstAtEnemy(Creature enemy)
    {
        Vector2? center = SilksongMod.Vfx.HornetCombatVfx.GetCreatureCenter(enemy);
        if (center.HasValue)
        {
            SilksongMod.Vfx.HornetCombatVfx.PlayToolBarbBurst(center.Value);
        }
    }
}
