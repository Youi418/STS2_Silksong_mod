using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Events;

/// <summary>
/// 事件 E5 · 萨满教堂（第 2 层 Hive 非共享事件，与 <see cref="HornetArchitectChapelEvent"/> 同构）：
/// 仅当第 2 层（<c>CurrentActIndex == 1</c>）且队伍中存在尚未持有 <see cref="HornetShamanCrest"/> 的大黄蜂玩家时允许出现；
/// 织者纺锤在 <c>ModifyNextEvent</c> 中（优先级排在寄生手术与建筑师教堂之后）会将第 2 层下一个合格 ? 事件定向到本事件；
/// - 大黄蜂本人：
///   1) 【拿走萨满纹章】：免费获得 <see cref="HornetShamanCrest"/> 并调用 <see cref="HornetCrestRules.SyncPlayerCrestState"/>；
///   2) 【路过】：安全离开；
/// - 联机非大黄蜂队友：通用访客选项（收集散落念珠 +60 金币 / 路过），绝不给队友发放大黄蜂专属纹章；
/// - 事件为 <see cref="IsShared"/> = false，永不返回空选项列表；
/// - 插图使用模组专属 hornet_shaman_chapel.png（缺图回退原版 colossal_flower）；
///   仅选择【拿走萨满纹章】后在本地玩家端切换为结果页 hornet_shaman_chapel_taken.png，
///   【路过】与联机访客选项不变更图片。
/// </summary>
public sealed class HornetShamanChapelEvent : ModEventTemplate
{
    private const string FallbackVanillaPortraitPath = "res://images/events/colossal_flower.png";

    private const int GuestGoldReward = 60;
    private const decimal AltarHealAmount = 10m;

    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetShamanChapelEventImage,
            FallbackVanillaPortraitPath));

    public override IEnumerable<string> GetAssetPaths(IRunState runState)
    {
        List<string> paths = [.. base.GetAssetPaths(runState)];
        HornetEventPortraitHelper.AppendExistingPath(paths, SilksongAssetPaths.HornetShamanChapelEventImage);
        HornetEventPortraitHelper.AppendExistingPath(paths, SilksongAssetPaths.HornetShamanChapelTakenEventImage);
        return paths;
    }

    public override bool IsShared => false;

    /// <summary>某大黄蜂玩家是否可领取萨满纹章（尚未持有萨满纹章）。</summary>
    public static bool IsEligibleHornet(Player? player)
    {
        return player != null
               && HornetCrestRules.IsHornetPlayer(player)
               && player.GetRelic<HornetShamanCrest>() == null;
    }

    /// <summary>联机防呆：队伍中存在至少一名尚未持有萨满纹章的大黄蜂玩家时允许出现。</summary>
    public static bool ShouldOfferFor(IRunState? runState)
    {
        if (runState == null)
        {
            return false;
        }

        IReadOnlyList<Player> players = runState.Players;
        if (players == null)
        {
            return false;
        }

        foreach (Player player in players)
        {
            if (IsEligibleHornet(player))
            {
                return true;
            }
        }

        return false;
    }

    public override bool IsAllowed(IRunState runState)
    {
        if (HornetCrestRules.AreHornetEventsDisabled(runState))
        {
            return false;
        }

        return runState != null
               && runState.CurrentActIndex == 1
               && ShouldOfferFor(runState);
    }

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return
            [
                new EventOption(this, NEventRoom.Proceed, "PROCEED", disableOnChosen: false, isProceed: true)
            ];
        }

        if (!HornetCrestRules.IsHornetPlayer(owner))
        {
            return BuildGuestOptions();
        }

        if (!IsEligibleHornet(owner))
        {
            return
            [
                new EventOption(this, RestAtAltarAsync, InitialOptionKey("REST_AT_ALTAR")),
                new EventOption(this, PassByAsync, InitialOptionKey("PASS_BY"))
            ];
        }

        return
        [
            new EventOption(
                    this,
                    ObtainShamanAsync,
                    InitialOptionKey("TAKE_CREST"),
                    HoverTipFactory.FromRelic<HornetShamanCrest>())
                .WithRelic<HornetShamanCrest>(owner),
            new EventOption(this, RestAtAltarAsync, InitialOptionKey("REST_AT_ALTAR")),
            new EventOption(this, PassByAsync, InitialOptionKey("PASS_BY"))
        ];
    }

    private List<EventOption> BuildGuestOptions()
    {
        return
        [
            new EventOption(this, CollectBeadsAsync, InitialOptionKey("COLLECT_BEADS")),
            new EventOption(this, RestAtAltarAsync, InitialOptionKey("REST_AT_ALTAR")),
            new EventOption(this, PassByGuestAsync, InitialOptionKey("PASS_BY_GUEST"))
        ];
    }

    private async Task ObtainShamanAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        await RelicCmd.Obtain<HornetShamanCrest>(owner);
        HornetCrestRules.SyncPlayerCrestState(owner);
        HornetEventPortraitHelper.TrySetLocalPortrait(this, SilksongAssetPaths.HornetShamanChapelTakenEventImage);
        SetEventFinished(PageDescription("TAKE_CREST"));
    }

    private async Task RestAtAltarAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        await CreatureCmd.Heal(owner.Creature, AltarHealAmount);
        SetEventFinished(PageDescription("REST_AT_ALTAR"));
    }

    private async Task CollectBeadsAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        await PlayerCmd.GainGold(GuestGoldReward, owner);
        SetEventFinished(PageDescription("COLLECT_BEADS"));
    }

    private Task PassByAsync()
    {
        SetEventFinished(PageDescription("PASS_BY"));
        return Task.CompletedTask;
    }

    private Task PassByGuestAsync()
    {
        SetEventFinished(PageDescription("PASS_BY_GUEST"));
        return Task.CompletedTask;
    }
}
