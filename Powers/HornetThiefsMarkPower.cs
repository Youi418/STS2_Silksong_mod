using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂黄色工具【窃贼印记】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 每次实际失去生命时扣除的金币总数（基础 8 / 升级 5，多张叠加累加）；
/// - 内部 Data 记录 <c>BonusGold</c>（每打出 1 张窃贼印记 +50，多张叠加）；
/// - <see cref="AfterDamageReceived"/>：仅当持有者实际失去生命（<c>result.UnblockedDamage &gt; 0</c>，完全格挡不扣钱）时，
///   通过 <see cref="PlayerCmd.LoseGold"/> 扣除 <c>Math.Min(Amount, Owner.Player.Gold)</c> 金币；
/// - <see cref="AfterCombatEnd"/>：复用 <c>HornetFarsightPower</c> / 原版 <c>RoyaltiesPower</c> 已验证的
///   <c>room.AddExtraReward(player, new GoldReward(bonusGold, player))</c> 在战斗结束奖励中追加额外金币。
/// </summary>
public sealed class HornetThiefsMarkPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>本场战斗累计的战后额外金币奖励（每打出 1 张窃贼印记 +50）。</summary>
        public int BonusGold;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetThiefsMarkPowerIcon(),
            SilksongAssetPaths.VanillaHornetThiefsMarkPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetThiefsMarkPowerIcon(),
            SilksongAssetPaths.VanillaHornetThiefsMarkPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>施加/叠加 1 层【窃贼印记】：累加掉血扣金币数并增加战后额外金币。</summary>
    public static async Task ApplyThiefsMarkAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal goldPenaltyPerHpLoss,
        int bonusGold,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || goldPenaltyPerHpLoss <= 0m)
        {
            return;
        }

        HornetThiefsMarkPower? power = await PowerCmd.Apply<HornetThiefsMarkPower>(
            choiceContext,
            target,
            goldPenaltyPerHpLoss,
            target,
            cardSource);
        if (power == null)
        {
            return;
        }

        power.GetInternalData<Data>().BonusGold += Math.Max(0, bonusGold);
    }

    /// <summary>实际失去生命（UnblockedDamage &gt; 0）时扣除不超过当前金币数的金币。</summary>
    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        Creature? owner = base.Owner;
        if (owner == null || Amount <= 0 || !ReferenceEquals(target, owner) || result == null || result.UnblockedDamage <= 0)
        {
            return;
        }

        Player? player = owner.Player;
        if (player == null)
        {
            return;
        }

        int deduct = Math.Min(Amount, Math.Max(0, player.Gold));
        if (deduct <= 0)
        {
            return;
        }

        Flash();
        await PlayerCmd.LoseGold(deduct, player, GoldLossType.Lost);
    }

    /// <summary>战斗结束：追加本场累计的额外金币奖励（50 × 窃贼印记张数）。</summary>
    public override Task AfterCombatEnd(CombatRoom room)
    {
        Player? player = base.Owner.Player;
        if (player == null || room == null || room.Encounter == null || !room.Encounter.ShouldGiveRewards)
        {
            return Task.CompletedTask;
        }

        int bonusGold = GetInternalData<Data>().BonusGold;
        if (bonusGold > 0)
        {
            room.AddExtraReward(player, new GoldReward(bonusGold, player));
        }

        return Task.CompletedTask;
    }
}
