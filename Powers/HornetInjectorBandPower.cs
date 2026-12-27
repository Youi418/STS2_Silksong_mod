using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【注丝套针】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 每次打出缚丝牌获得的能量 1(2)（多张叠加累加）；
/// - 内部 Data 记录每次打出缚丝牌抽牌张数（每张注丝套针 +1，叠加累加）；
/// - 通过统一【缚丝】出牌级总线 <see cref="IHornetBindCardPlayedListener"/>，每次打出 1 张
///   `[纹章]缚丝` 或 `储备缚丝` 固定只触发 1 次（无论远航者 3 连还是多重缚丝器加次）：
///   获得等同于 Amount 的能量并抽等同于 DrawCount 的牌，播放 <c>tool_injector_band.ogg</c>。
/// </summary>
public sealed class HornetInjectorBandPower : ModPowerTemplate, IHornetBindCardPlayedListener
{
    private sealed class Data
    {
        /// <summary>每次发动缚丝抽牌张数。</summary>
        public int DrawCount;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetInjectorBandPowerIcon(),
            SilksongAssetPaths.VanillaHornetInjectorBandPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetInjectorBandPowerIcon(),
            SilksongAssetPaths.VanillaHornetInjectorBandPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>每次缚丝抽牌张数（规范实例返回 0）。</summary>
    public int DrawCount => base.IsMutable ? GetInternalData<Data>().DrawCount : 0;

    /// <summary>动态描述：显示回能（{Amount}）与抽牌（{Draw}）。</summary>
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

    /// <summary>叠加一层【注丝套针】并累加其抽牌张数。</summary>
    public static async Task ApplyInjectorBandAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal energyGain,
        int drawCount,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || energyGain <= 0m)
        {
            return;
        }

        HornetInjectorBandPower? power = await PowerCmd.Apply<HornetInjectorBandPower>(
            choiceContext,
            target,
            energyGain,
            target,
            cardSource);
        if (power == null)
        {
            return;
        }

        power.GetInternalData<Data>().DrawCount += System.Math.Max(0, drawCount);
    }

    public async Task OnHornetBindCardPlayedAsync(
        PlayerChoiceContext choiceContext,
        Player owner,
        CardModel? bindCard)
    {
        Creature? self = base.Owner;
        if (self == null || self.IsDead || owner == null || owner.Creature != self || Amount <= 0)
        {
            return;
        }

        await PlayerCmd.GainEnergy(Amount, owner);

        int draws = DrawCount;
        if (draws > 0 && !self.IsDead)
        {
            await CardPileCmd.Draw(choiceContext, draws, owner);
        }

        SilksongMod.Audio.HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolInjectorBandSfx);
    }
}
