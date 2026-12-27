using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【记忆晶石】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 内部 Data 维护 <see cref="CrystalEntry"/> 列表，每打出一张记忆晶石新增 1 条（记录其比例 50% / 80% 与当前已累计原始攻击伤害）；
/// - <see cref="AfterDamageReceived"/>：仅当敌方攻击命中持有者（<see cref="HornetCombatRules.IsEnemyAttackDamage"/>）时，
///   将本次攻击的 <c>BlockedDamage + Math.Max(IntendedHpLoss, UnblockedDamage)</c> 累加到列表中每一枚已存在晶石的记录上
///   （IntendedHpLoss 为扣除格挡后、所有 ModifyHpLost 减伤/封顶/免疫生效前的原始穿盾伤害，被格挡的伤害同样计入，
///   多段/多次攻击逐次累计；后打出的晶石只记录其打出之后的受击伤害）；
/// - <see cref="BeforeSideTurnStart"/>（玩家方回合开始）：逐枚计算
///   <c>Math.Max(10, Round(RecordedDamage × Ratio))</c>，从列表中按各自比例独立对全体存活敌人引爆
///   （每枚保底 10 点、50%/80% 互不串算），随后移除自身 Power；
/// - <see cref="DisplayAmount"/> 实时显示当前预计总爆破伤害（至少 10 × 晶石数）。
/// </summary>
public sealed class HornetMemoryCrystalPower : ModPowerTemplate
{
    private const int MinimumBlastDamage = 10;

    private sealed class CrystalEntry
    {
        public decimal Ratio;
        public int RecordedDamage;
    }

    private sealed class Data
    {
        public readonly List<CrystalEntry> Entries = [];
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetMemoryCrystalPowerIcon(),
            SilksongAssetPaths.VanillaHornetMemoryCrystalPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetMemoryCrystalPowerIcon(),
            SilksongAssetPaths.VanillaHornetMemoryCrystalPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>当前预计总爆破伤害（每枚晶石独立按比例计算且至少保底 10 点，多枚求和）。</summary>
    public override int DisplayAmount => CalculateTotalBlastDamage();

    /// <summary>动态描述：战斗内显示已记录伤害与预计爆破伤害；规范模板预览返回通用规则文案。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("RecordedDamage", GetDisplayRecordedDamage());
            description.Add("BlastDamage", CalculateTotalBlastDamage());
            return description;
        }
    }

    /// <summary>打出一张记忆晶石：叠加/创建 Power 并追加一条独立比例的晶石记录。</summary>
    public static async Task ApplyCrystalAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal ratio,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || ratio <= 0m)
        {
            return;
        }

        HornetMemoryCrystalPower? power = await PowerCmd.Apply<HornetMemoryCrystalPower>(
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
        data.Entries.Add(new CrystalEntry
        {
            Ratio = ratio,
            RecordedDamage = 0,
        });
        power.InvokeDisplayAmountChanged();
    }

    /// <summary>敌方攻击命中持有者时（含完全格挡）：把 Blocked + Unblocked 原始伤害累加到所有已存在晶石记录。</summary>
    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (base.Owner == null
            || result == null
            || !ReferenceEquals(target, base.Owner)
            || !HornetCombatRules.IsEnemyAttackDamage(dealer, props))
        {
            return Task.CompletedTask;
        }

        // IntendedHpLoss 是扣除格挡后、ModifyHpLost（20 血封顶 / 第 4 段免疫 / 无实体 / 缓冲 / 生质护甲等）生效前的原始穿盾伤害。
        int rawDamage = result.BlockedDamage + Math.Max(result.IntendedHpLoss, result.UnblockedDamage);
        if (rawDamage <= 0)
        {
            return Task.CompletedTask;
        }

        Data data = GetInternalData<Data>();
        if (data.Entries.Count == 0)
        {
            return Task.CompletedTask;
        }

        for (int i = 0; i < data.Entries.Count; i++)
        {
            data.Entries[i].RecordedDamage += rawDamage;
        }

        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    /// <summary>下回合开始时逐枚引爆所有晶石：每枚独立按各自比例（保底 10）对全体存活敌人造成 Unpowered 伤害。</summary>
    public override async Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player)
        {
            return;
        }

        Creature? owner = base.Owner;
        if (owner == null || combatState == null)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        List<CrystalEntry> entries = [];
        for (int i = 0; i < data.Entries.Count; i++)
        {
            CrystalEntry source = data.Entries[i];
            entries.Add(new CrystalEntry
            {
                Ratio = source.Ratio,
                RecordedDamage = source.RecordedDamage,
            });
        }

        data.Entries.Clear();
        await PowerCmd.Remove(this);

        if (owner.IsDead || CombatManager.Instance.IsOverOrEnding || entries.Count == 0)
        {
            return;
        }

        List<Creature> targets = [];
        IReadOnlyList<Creature>? hittable = combatState.HittableEnemies;
        if (hittable != null)
        {
            for (int i = 0; i < hittable.Count; i++)
            {
                Creature? enemy = hittable[i];
                if (enemy != null && !enemy.IsDead && enemy.Side != owner.Side)
                {
                    targets.Add(enemy);
                }
            }
        }

        if (targets.Count == 0)
        {
            return;
        }

        for (int entryIndex = 0; entryIndex < entries.Count; entryIndex++)
        {
            if (owner.IsDead || CombatManager.Instance.IsOverOrEnding)
            {
                break;
            }

            CrystalEntry entry = entries[entryIndex];
            int blastDamage = Math.Max(
                MinimumBlastDamage,
                (int)Math.Round(entry.RecordedDamage * entry.Ratio, MidpointRounding.AwayFromZero));

            for (int targetIndex = 0; targetIndex < targets.Count; targetIndex++)
            {
                if (owner.IsDead || CombatManager.Instance.IsOverOrEnding)
                {
                    break;
                }

                Creature target = targets[targetIndex];
                if (target.IsDead)
                {
                    continue;
                }

                await CreatureCmd.Damage(
                    choiceContext,
                    target,
                    blastDamage,
                    ValueProp.Unpowered,
                    owner,
                    null,
                    null);
            }
        }
    }

    /// <summary>当前显示用已记录敌方攻击总伤害（多枚晶石取各枚记录值中的最大值；无记录返回 0）。</summary>
    private int GetDisplayRecordedDamage()
    {
        if (!base.IsMutable)
        {
            return 0;
        }

        Data data = GetInternalData<Data>();
        int maxRecorded = 0;
        for (int i = 0; i < data.Entries.Count; i++)
        {
            int recorded = data.Entries[i].RecordedDamage;
            if (recorded > maxRecorded)
            {
                maxRecorded = recorded;
            }
        }

        return maxRecorded;
    }

    private int CalculateTotalBlastDamage()
    {
        if (!base.IsMutable)
        {
            return MinimumBlastDamage;
        }

        Data data = GetInternalData<Data>();
        if (data.Entries.Count == 0)
        {
            return MinimumBlastDamage * Math.Max(1, Amount);
        }

        int total = 0;
        for (int i = 0; i < data.Entries.Count; i++)
        {
            CrystalEntry entry = data.Entries[i];
            total += Math.Max(
                MinimumBlastDamage,
                (int)Math.Round(entry.RecordedDamage * entry.Ratio, MidpointRounding.AwayFromZero));
        }

        return total;
    }
}
