using System;
using System.Threading.Tasks;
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
using SilksongMod.Cards;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【盐袋】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 每次【蓄力斩】命中敌人额外施加的【盐蚀】层数 3(4)（多张叠加累加）；
/// - 内部 Data 记录叠加的盐袋张数（每张使【蓄力斩】伤害 +20% 加法累加，由
///   <see cref="ModifyDamageMultiplicative"/> 返回 <c>1m + 0.2m × 张数</c>）；
/// - 【蓄力斩】造成伤害后（<see cref="AfterDamageGiven"/>，来源为
///   <see cref="HornetCrestChargeSlashCard"/>）对受击存活敌人额外施加等同于 Amount 的【盐蚀】
///   （<see cref="HornetSaltErosionPower"/>）。
/// </summary>
public sealed class HornetSaltSatchelPower : ModPowerTemplate
{
    /// <summary>每张【盐袋】提供的【蓄力斩】伤害增幅（+20%）。</summary>
    public const decimal ChargeSlashBonusPerStack = 0.2m;

    private sealed class Data
    {
        /// <summary>当前生效的【盐袋】张数（每次施加 +1）。</summary>
        public int BonusStacks;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSaltSatchelPowerIcon(),
            SilksongAssetPaths.VanillaHornetSaltSatchelPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSaltSatchelPowerIcon(),
            SilksongAssetPaths.VanillaHornetSaltSatchelPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>【蓄力斩】总增伤百分比（每张盐袋 +20，规范实例返回 0）。</summary>
    public int BonusPercent => base.IsMutable
        ? (int)Math.Round(ChargeSlashBonusPerStack * 100m * GetInternalData<Data>().BonusStacks)
        : 0;

    /// <summary>动态描述：显示【蓄力斩】增伤（{BonusPercent}）与施加盐蚀层数（{Amount}）。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("BonusPercent", BonusPercent);
            return description;
        }
    }

    /// <summary>施加【盐袋】：叠加盐蚀层数并记录增伤张数。</summary>
    public static async Task ApplySaltSatchelAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal saltLayers,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || saltLayers <= 0m)
        {
            return;
        }

        HornetSaltSatchelPower? power = await PowerCmd.Apply<HornetSaltSatchelPower>(
            choiceContext,
            target,
            saltLayers,
            target,
            cardSource);
        if (power == null)
        {
            return;
        }

        power.GetInternalData<Data>().BonusStacks += 1;
    }

    /// <summary>所有【蓄力斩】伤害提高 20% × 盐袋张数。</summary>
    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead || cardSource is not HornetCrestChargeSlashCard)
        {
            return 1m;
        }

        Player? player = owner.Player;
        if (player == null
            || dealer != owner
            || !cardSource.IsMutable
            || cardSource.Owner != player)
        {
            return 1m;
        }

        int stacks = GetInternalData<Data>().BonusStacks;
        return stacks > 0 ? 1m + ChargeSlashBonusPerStack * stacks : 1m;
    }

    /// <summary>【蓄力斩】命中存活敌人时额外施加 Amount 层【盐蚀】。</summary>
    public override async Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || owner.IsDead
            || Amount <= 0
            || dealer != owner
            || result == null
            || target == null
            || target.IsDead
            || target.Side == owner.Side
            || result.TotalDamage <= 0
            || cardSource is not HornetCrestChargeSlashCard)
        {
            return;
        }

        Player? player = owner.Player;
        if (player == null || !cardSource.IsMutable || cardSource.Owner != player)
        {
            return;
        }

        if (!target.CanReceivePowers)
        {
            return;
        }

        await PowerCmd.Apply<HornetSaltErosionPower>(
            choiceContext,
            target,
            Amount,
            owner,
            cardSource);
    }
}
