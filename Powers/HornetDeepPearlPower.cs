using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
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
/// 大黄蜂蓝色工具【深海珍珠】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 深海珍珠层数（每张牌施加 +1）；
/// - 内部 Data 记录命中计数器 <c>HitCounter</c>（0..6），<see cref="DisplayAmount"/> 实时显示“还差几次”
///   （7 → 1，满 7 次触发后归零重新从 7 计），并通过 <see cref="PowerModel.InvokeDisplayAmountChanged"/> 刷新图标数字；
/// - ① <see cref="AfterDamageGiven"/>：持有者作为伤害来源命中敌人（<c>dealer == Owner</c> 且
///   <c>target.Side != Owner.Side</c>、<c>result.TotalDamage &gt; 0</c>，含多段伤害逐段计数、含被格挡命中）时计数器 +1；
///   每满 7 次计数器归零并立即施加 1 层原版 <see cref="IntangiblePower"/>；
/// - ② <see cref="AfterDamageReceived"/>：持有者实际失去生命（<c>result.UnblockedDamage &gt; 0</c>）时计数器立即清零。
/// </summary>
public sealed class HornetDeepPearlPower : ModPowerTemplate
{
    /// <summary>触发 1 层【无实体】所需的命中次数。</summary>
    public const int HitsToTrigger = 7;

    private sealed class Data
    {
        /// <summary>当前周期已累计命中次数（0..6）。</summary>
        public int HitCounter;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetDeepPearlPowerIcon(),
            SilksongAssetPaths.VanillaHornetDeepPearlPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetDeepPearlPowerIcon(),
            SilksongAssetPaths.VanillaHornetDeepPearlPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>当前周期已累计命中次数（规范实例返回 0）。</summary>
    public int HitCounter => base.IsMutable ? GetInternalData<Data>().HitCounter : 0;

    /// <summary>图标数字显示当前还差几次命中（7 → 1，触发后重置为 7）。</summary>
    public override int DisplayAmount => Math.Clamp(HitsToTrigger - HitCounter, 1, HitsToTrigger);

    /// <summary>动态描述：显示触发所需次数与当前还差次数（{Remaining}）。</summary>
    public override LocString Description
    {
        get
        {
            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Remaining", DisplayAmount);
            return description;
        }
    }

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
            || !ReferenceEquals(dealer, owner)
            || result == null
            || target == null
            || target.Side == owner.Side
            || result.TotalDamage <= 0)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        data.HitCounter++;
        if (data.HitCounter >= HitsToTrigger)
        {
            data.HitCounter = 0;
            InvokeDisplayAmountChanged();
            if (!owner.IsDead)
            {
                await PowerCmd.Apply<IntangiblePower>(
                    choiceContext,
                    owner,
                    1m,
                    owner,
                    null);
            }

            return;
        }

        InvokeDisplayAmountChanged();
    }

    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || Amount <= 0
            || !ReferenceEquals(target, owner)
            || result == null
            || result.UnblockedDamage <= 0)
        {
            return Task.CompletedTask;
        }

        Data data = GetInternalData<Data>();
        if (data.HitCounter != 0)
        {
            data.HitCounter = 0;
            InvokeDisplayAmountChanged();
        }

        return Task.CompletedTask;
    }
}
