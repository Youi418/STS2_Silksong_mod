using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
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
/// 大黄蜂蓝色工具【德鲁伊双瞳】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 每次失去生命获得的灵丝（1(2)，多张叠加累加）；
/// - 内部 Data 记录每次失去生命抽牌张数（每张双瞳 +1，叠加累加）；
/// - 每当持有者实际失去生命（<see cref="AfterDamageReceived"/> 中
///   <see cref="DamageResult.UnblockedDamage"/> &gt; 0 或被扣除【生质护甲】；被格挡完全抵消时不触发，
///   多段掉血攻击每段分别生效）时，获得等同于 Amount 的灵丝并抽等同于 DrawCount 的牌。
/// </summary>
public sealed class HornetDruidsEyesPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>每次失去生命抽牌的总张数。</summary>
        public int DrawCount;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetDruidsEyesPowerIcon(),
            SilksongAssetPaths.VanillaHornetDruidsEyesPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetDruidsEyesPowerIcon(),
            SilksongAssetPaths.VanillaHornetDruidsEyesPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>每次失去生命抽牌的总张数（规范实例返回 0）。</summary>
    public int DrawCount => base.IsMutable ? GetInternalData<Data>().DrawCount : 0;

    /// <summary>动态描述：显示每次失去生命获得灵丝（{Amount}）与抽牌张数（{Draw}）。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Draw", DrawCount);
            return description;
        }
    }

    /// <summary>叠加一层【双瞳】并记录其对应抽牌张数。</summary>
    public static async Task ApplyDruidsEyesAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal silkAmount,
        int drawCount,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || silkAmount <= 0m)
        {
            return;
        }

        HornetDruidsEyesPower? power = await PowerCmd.Apply<HornetDruidsEyesPower>(
            choiceContext,
            target,
            silkAmount,
            target,
            cardSource);
        if (power == null)
        {
            return;
        }

        power.GetInternalData<Data>().DrawCount += System.Math.Max(0, drawCount);
    }

    /// <summary>实际失去生命（含【生质护甲】被扣除）时获得灵丝并抽牌（多段每段分别触发）；被格挡/虚化/缓冲全挡不触发。</summary>
    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || owner.IsDead
            || !ReferenceEquals(target, owner)
            || result == null
            || !HornetPlasmiumRules.DidLoseHpOrPlasmiumArmor(target, result)
            || Amount <= 0)
        {
            return;
        }

        var player = owner.Player;
        if (player == null)
        {
            return;
        }

        await SilkResource.GainSilk(player, Amount, this);

        int draws = DrawCount;
        if (draws > 0 && !owner.IsDead)
        {
            await CardPileCmd.Draw(choiceContext, draws, player);
        }
    }
}
