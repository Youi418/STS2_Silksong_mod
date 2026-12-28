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
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【深海珍珠】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 深海珍珠层数（每张牌施加 +1）；
/// - 内部 Data 记录已打出牌数计数器 <c>CardsPlayedCounter</c>（0..6），<see cref="DisplayAmount"/> 实时显示“还差几张牌”
///   （7 → 1，满 7 张触发后归零重新从 7 计），并通过 <see cref="PowerModel.InvokeDisplayAmountChanged"/> 刷新图标数字；
/// - ① <see cref="AfterCardPlayed"/>：持有者每打出 1 张牌计数器 +1；每满 7 张牌计数器归零并立即施加 1 层原版 <see cref="IntangiblePower"/>；
/// - ② <see cref="AfterDamageReceived"/>：持有者实际失去生命（<c>result.UnblockedDamage &gt; 0</c>）时计数器立即清零。
/// </summary>
public sealed class HornetDeepPearlPower : ModPowerTemplate
{
    /// <summary>触发 1 层【无实体】所需的出牌张数。</summary>
    public const int CardsToTrigger = 7;

    private sealed class Data
    {
        /// <summary>当前周期已累计打出的牌数（0..6）。</summary>
        public int CardsPlayedCounter;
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

    /// <summary>当前周期已累计打出的牌数（规范实例返回 0）。</summary>
    public int CardsPlayedCount => base.IsMutable ? GetInternalData<Data>().CardsPlayedCounter : 0;

    /// <summary>图标数字显示当前还差几张牌（7 → 1，触发后重置为 7）。</summary>
    public override int DisplayAmount => Math.Clamp(CardsToTrigger - CardsPlayedCount, 1, CardsToTrigger);

    /// <summary>动态描述：显示触发所需张数与当前还差张数（{Remaining}）。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable || base.Owner == null)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Remaining", DisplayAmount);
            return description;
        }
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || owner.IsDead
            || Amount <= 0
            || cardPlay == null
            || cardPlay.Card == null
            || cardPlay.Player == null
            || owner.Player == null
            || cardPlay.Player != owner.Player)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        data.CardsPlayedCounter++;
        if (data.CardsPlayedCounter >= CardsToTrigger)
        {
            data.CardsPlayedCounter = 0;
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
            || !HornetPlasmiumRules.DidLoseHpOrPlasmiumArmor(target, result))
        {
            return Task.CompletedTask;
        }

        Data data = GetInternalData<Data>();
        if (data.CardsPlayedCounter != 0)
        {
            data.CardsPlayedCounter = 0;
            InvokeDisplayAmountChanged();
        }

        return Task.CompletedTask;
    }
}
