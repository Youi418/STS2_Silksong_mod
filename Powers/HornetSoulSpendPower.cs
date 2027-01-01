using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 收割者纹章【灵魂挥霍】战斗状态（Buff / Counter），战斗结束自动清除：
/// - <see cref="PowerModel.Amount"/> = 本场战斗在收割者纹章下通过任意卡牌实际消耗的灵丝总量（无上限，仅防 int 溢出）；
/// - 每消耗 1 点灵丝，持有者本场战斗造成的所有伤害永久 +4%（独立乘区：<c>1 + 0.04 × Amount</c>，无上限）；
/// - 通过 <see cref="ModifyDamageMultiplicative"/> 覆盖全部常规伤害入口；
///   【强制真实伤害】由 <see cref="Mechanics.HornetTrueDamageRules"/> 在结算前单独乘入同一倍率；
/// - 自伤（目标与持有者同侧）不享受该增伤。
/// </summary>
public sealed class HornetSoulSpendPower : ModPowerTemplate
{
    /// <summary>每消耗 1 点灵丝提供的独立伤害乘区增量（+4%）。</summary>
    public const decimal DamageBonusPerSilk = 0.04m;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSoulSpendPowerIcon(),
            SilksongAssetPaths.VanillaHornetSoulSpendPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSoulSpendPowerIcon(),
            SilksongAssetPaths.VanillaHornetSoulSpendPowerIconPlaceholder));

    /// <summary>动态描述：显示本场累计消耗灵丝总量 {Amount} 与总增伤百分比 {BonusPercent}%。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable || base.Owner == null)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Amount", Amount);
            description.Add("BonusPercent", GetBonusPercent(Amount));
            return description;
        }
    }

    /// <summary>当前累计消耗灵丝对应的总增伤百分比（整数）。</summary>
    public static int GetBonusPercent(int spentSilk)
    {
        if (spentSilk <= 0)
        {
            return 0;
        }

        decimal percent = Math.Round(spentSilk * DamageBonusPerSilk * 100m, MidpointRounding.AwayFromZero);
        return percent >= int.MaxValue ? int.MaxValue : (int)percent;
    }

    /// <summary>读取指定玩家当前的灵魂挥霍总增伤倍率（未持有或无消耗时返回 1）。</summary>
    public static decimal GetDamageMultiplier(Player? player)
    {
        HornetSoulSpendPower? power = player?.Creature?.GetPower<HornetSoulSpendPower>();
        return power == null || power.Amount <= 0
            ? 1m
            : 1m + DamageBonusPerSilk * power.Amount;
    }

    /// <summary>读取指定持有者对敌方目标造成伤害时的灵魂挥霍总增伤倍率（自伤返回 1）。</summary>
    public static decimal GetDamageMultiplier(Creature? dealer, Creature? target)
    {
        if (dealer == null || target == null || target.Side == dealer.Side)
        {
            return 1m;
        }

        HornetSoulSpendPower? power = dealer.GetPower<HornetSoulSpendPower>();
        return power == null || power.Amount <= 0
            ? 1m
            : 1m + DamageBonusPerSilk * power.Amount;
    }

    /// <summary>累加本场战斗消耗的灵丝总量并同步可见层数/描述（首次消耗时自动施加本 Power）。</summary>
    public static async Task AddSpentSilkAsync(Player? player, int spentSilk)
    {
        if (!SilksongModSettings.HighCeilingMode
            || spentSilk <= 0
            || player?.Creature == null
            || player.Creature.IsDead
            || !CombatManager.Instance.IsInProgress
            || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        HornetSoulSpendPower? existing = player.Creature.GetPower<HornetSoulSpendPower>();
        if (existing == null)
        {
            await PowerCmd.Apply<HornetSoulSpendPower>(
                new ThrowingPlayerChoiceContext(),
                player.Creature,
                spentSilk,
                player.Creature,
                null,
                silent: true);
            return;
        }

        long next = (long)existing.Amount + spentSilk;
        int capped = next >= int.MaxValue ? int.MaxValue : (int)next;
        if (capped != existing.Amount)
        {
            existing.SetAmount(capped);
        }
    }

    /// <summary>所有由持有者对敌方造成的常规伤害（含 Unpowered 衍生伤害）乘入 <c>1 + 0.04 × Amount</c>。</summary>
    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (!SilksongModSettings.HighCeilingMode
            || base.Owner == null
            || Amount <= 0
            || dealer != base.Owner
            || target == null
            || target.Side == base.Owner.Side)
        {
            return 1m;
        }

        return 1m + DamageBonusPerSilk * Amount;
    }
}
