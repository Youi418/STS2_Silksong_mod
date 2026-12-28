using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Blitz;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【遥观仪】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>，Amount = 总生效张数）：
/// - 内部按普通版（<see cref="Data.NormalCount"/>）与升级版（<see cref="Data.UpgradedCount"/>）分别计数，
///   多张叠加时每张各自独立再判一轮；
/// - 战后在 <see cref="AfterCombatEnd"/> 中以游戏确定性 RNG <c>Player.PlayerRng.Rewards</c> 判定：
///   - 每张普通版：独立判 2 次 25%，依次对应追加 1 个常规卡牌奖励 / 1 个常规金币奖励；
///   - 每张升级版：独立判 2 次 50%，若均未命中再 50%/50% 补发其一（仅卡 37.5% / 仅钱 37.5% / 双拿 25%）；
/// - 按命中次数向当前战斗房间追加对应数量奖励（与原版 <c>RoyaltiesPower</c> / <c>ForbiddenGrimoirePower</c> 一致）。
/// </summary>
public sealed class HornetFarsightPower : ModPowerTemplate
{
    private const float NormalChance = 0.25f;
    private const float UpgradedChance = 0.50f;

    private sealed class Data
    {
        public int NormalCount;

        public int UpgradedCount;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetFarsightPowerIcon(),
            SilksongAssetPaths.VanillaHornetFarsightPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetFarsightPowerIcon(),
            SilksongAssetPaths.VanillaHornetFarsightPowerIconPlaceholder));

    public override LocString Description =>
        !base.IsMutable || base.Owner == null
            ? new LocString("powers", base.Id.Entry + ".preview")
            : base.Description;

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>当前生效的普通版遥观仪张数。</summary>
    public int NormalCount => base.IsMutable ? GetInternalData<Data>().NormalCount : 0;

    /// <summary>当前生效的升级版遥观仪张数。</summary>
    public int UpgradedCount => base.IsMutable ? GetInternalData<Data>().UpgradedCount : 0;

    /// <summary>打出 1 张遥观仪（普通/升级）时累加对应计数并叠加可见层数。</summary>
    public static async Task ApplyFarsightAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        bool upgraded,
        CardModel? cardSource)
    {
        HornetFarsightPower? power = await PowerCmd.Apply<HornetFarsightPower>(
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
        if (upgraded)
        {
            data.UpgradedCount++;
        }
        else
        {
            data.NormalCount++;
        }
    }

    /// <summary>
    /// 战后追加奖励判定（原版 Power 范例：<c>RoyaltiesPower.AfterCombatEnd(CombatRoom)</c>）。
    /// 此时战斗态仍存活，可通过 <c>room.AddExtraReward</c> 向 <c>RewardsSet.WithRewardsFromRoom</c> 注入额外奖励。
    /// </summary>
    public override Task AfterCombatEnd(CombatRoom room)
    {
        Player? player = base.Owner.Player;
        if (player == null || room == null)
        {
            return Task.CompletedTask;
        }

        if (!room.Encounter.ShouldGiveRewards)
        {
            return Task.CompletedTask;
        }

        RoomType roomType = room.RoomType;
        if (roomType != RoomType.Monster && roomType != RoomType.Elite && roomType != RoomType.Boss)
        {
            return Task.CompletedTask;
        }

        Data data = GetInternalData<Data>();
        Rng rng = player.PlayerRng.Rewards;
        int extraCards = 0;
        int extraGolds = 0;

        for (int i = 0; i < data.NormalCount; i++)
        {
            if (rng.NextFloat() < NormalChance)
            {
                extraCards++;
            }

            if (rng.NextFloat() < NormalChance)
            {
                extraGolds++;
            }
        }

        for (int i = 0; i < data.UpgradedCount; i++)
        {
            bool gotCard = rng.NextFloat() < UpgradedChance;
            bool gotGold = rng.NextFloat() < UpgradedChance;
            if (!gotCard && !gotGold)
            {
                if (rng.NextFloat() < UpgradedChance)
                {
                    gotCard = true;
                }
                else
                {
                    gotGold = true;
                }
            }

            if (gotCard)
            {
                extraCards++;
            }

            if (gotGold)
            {
                extraGolds++;
            }
        }

        for (int i = 0; i < extraCards; i++)
        {
            CardCreationOptions options = player.RunState.GameMode == GameMode.Blitz
                ? BlitzRunModel.GetCardRewardOptions(player, roomType)
                : CardCreationOptions.ForRoom(player, roomType).WithFlags(CardCreationFlags.IsFromCombat);
            room.AddExtraReward(player, new CardReward(options, 3, player));
        }

        int minGold = room.Encounter.MinGoldReward;
        int maxGold = room.Encounter.MaxGoldReward;
        for (int i = 0; i < extraGolds; i++)
        {
            room.AddExtraReward(player, new GoldReward(minGold, maxGold, player));
        }

        return Task.CompletedTask;
    }
}
