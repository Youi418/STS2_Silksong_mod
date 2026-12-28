using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【丝轴延展器】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 本场战斗灵丝上限加成 6(9)（多张叠加累加）；
///   由 <see cref="Relics.WeaverSpindle.ModifyMaxSecondaryResource"/> 累加到灵丝上限，
///   并在灵丝计数器上突破 9 显示（如 12/15）；【寄生诅咒】在手时上限压为 3 的优先级仍最高；
/// - 出牌立即获得 4 点灵丝（由卡牌 OnPlay 结算）；
/// - 溢出转化抽牌：在 <see cref="SilkResource.GainSilk"/> 计算实际溢出量并转发到
///   <see cref="OnSilkOverflowAsync"/>，累计溢出计数器，每溢出 2 点立即抽 1 张牌，余数保留。
/// </summary>
public sealed class HornetSpoolExtenderPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>已溢出但尚未满 2 点的余数。</summary>
        public int OverflowRemainder;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSpoolExtenderPowerIcon(),
            SilksongAssetPaths.VanillaHornetSpoolExtenderPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSpoolExtenderPowerIcon(),
            SilksongAssetPaths.VanillaHornetSpoolExtenderPowerIconPlaceholder));

    public override LocString Description =>
        !base.IsMutable || base.Owner == null
            ? new LocString("powers", base.Id.Entry + ".preview")
            : base.Description;

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>灵丝溢出累计处理：每溢出 2 点抽 1 张牌，余数保留至下次溢出。</summary>
    public static async Task OnSilkOverflowAsync(Player? player, int overflow, AbstractModel? source)
    {
        Creature? owner = player?.Creature;
        if (owner == null || owner.IsDead || overflow <= 0 || player == null)
        {
            return;
        }

        HornetSpoolExtenderPower? power = owner.GetPower<HornetSpoolExtenderPower>();
        if (power == null || power.Amount <= 0)
        {
            return;
        }

        Data data = power.GetInternalData<Data>();
        data.OverflowRemainder += overflow;
        int draws = data.OverflowRemainder / 2;
        if (draws <= 0)
        {
            return;
        }

        data.OverflowRemainder %= 2;
        if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        await CardPileCmd.Draw(new ThrowingPlayerChoiceContext(), draws, player);
    }

    /// <summary>移除时通知灵丝计数器刷新上限显示（战斗结束/异常移除兜底）。</summary>
    public override async Task AfterRemoved(Creature oldOwner)
    {
        Player? player = oldOwner?.Player;
        if (player == null || oldOwner == null || !CombatManager.Instance.IsInProgress)
        {
            return;
        }

        await SecondaryResourceCmd.ClampToMax(player, SilkResource.Id, this);
        SilkResource.NotifyMaxAmountChanged(player);
    }
}
