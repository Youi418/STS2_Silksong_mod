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
/// 事件 E1 · 织巢礼拜堂（Act 1 非共享三段式原生多页事件）：
/// - 第 1 页（INITIAL）：显示三教堂全景（hornet_weaver_chapel.png），大黄蜂在尚未持有的
///   【进入收割者教堂】/【进入漫游者教堂】/【进入野兽教堂】中三选一；
/// - 第 2 页（ENTER_*）：切换为对应教堂未取走纹章图（hornet_chapel_reaper/wanderer/beast.png），
///   仅提供 1 个【拿走对应纹章】选项；
/// - 第 3 页（完成页）：获得对应纹章并同步纹章栏状态，切换为对应取走后图（hornet_chapel_*_taken.png）；
/// - 联机非大黄蜂队友：提供收集遗落念珠（+60 金币）/ 在祭坛小憩（回复 10 生命）/ 静默离开三个通用选项，
///   不发放大黄蜂纹章，不变更图片，永不返回空选项列表。
/// </summary>
public sealed class HornetWeaverChapelEvent : ModEventTemplate
{
    private const string FallbackVanillaPortraitPath = "res://images/events/luminous_choir.png";

    private const int GuestGoldReward = 60;
    private const decimal GuestHealAmount = 10m;

    private static readonly string[] ChapelPortraitPaths =
    [
        SilksongAssetPaths.HornetWeaverChapelEventImage,
        SilksongAssetPaths.HornetChapelReaperEventImage,
        SilksongAssetPaths.HornetChapelWandererEventImage,
        SilksongAssetPaths.HornetChapelBeastEventImage,
        SilksongAssetPaths.HornetChapelReaperTakenEventImage,
        SilksongAssetPaths.HornetChapelWandererTakenEventImage,
        SilksongAssetPaths.HornetChapelBeastTakenEventImage,
    ];

    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWeaverChapelEventImage,
            FallbackVanillaPortraitPath));

    public override IEnumerable<string> GetAssetPaths(IRunState runState)
    {
        List<string> paths = [.. base.GetAssetPaths(runState)];
        foreach (string portraitPath in ChapelPortraitPaths)
        {
            HornetEventPortraitHelper.AppendExistingPath(paths, portraitPath);
        }

        return paths;
    }

    /// <summary>某玩家是否已集齐全部 3 个礼拜堂纹章。</summary>
    public static bool HasAllChapelCrests(Player? player)
    {
        return player != null
               && player.GetRelic<HornetReaperCrest>() != null
               && player.GetRelic<HornetWandererCrest>() != null
               && player.GetRelic<HornetBeastCrest>() != null;
    }

    /// <summary>联机防呆：队伍中存在至少一名尚未集齐 3 个礼拜堂纹章的大黄蜂玩家时允许出现。</summary>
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
            if (player != null && HornetCrestRules.IsHornetPlayer(player) && !HasAllChapelCrests(player))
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

        return runState != null && runState.CurrentActIndex == 0 && ShouldOfferFor(runState);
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

        List<EventOption> options = [];
        if (owner.GetRelic<HornetReaperCrest>() == null)
        {
            options.Add(new EventOption(
                    this,
                    EnterReaperChapelAsync,
                    InitialOptionKey("REAPER_ALTAR"),
                    HoverTipFactory.FromRelic<HornetReaperCrest>())
                .WithRelic<HornetReaperCrest>(owner));
        }

        if (owner.GetRelic<HornetWandererCrest>() == null)
        {
            options.Add(new EventOption(
                    this,
                    EnterWandererChapelAsync,
                    InitialOptionKey("WANDERER_ALTAR"),
                    HoverTipFactory.FromRelic<HornetWandererCrest>())
                .WithRelic<HornetWandererCrest>(owner));
        }

        if (owner.GetRelic<HornetBeastCrest>() == null)
        {
            options.Add(new EventOption(
                    this,
                    EnterBeastChapelAsync,
                    InitialOptionKey("BEAST_ALTAR"),
                    HoverTipFactory.FromRelic<HornetBeastCrest>())
                .WithRelic<HornetBeastCrest>(owner));
        }

        if (options.Count == 0)
        {
            return BuildGuestOptions();
        }

        options.Add(new EventOption(this, RestAtAltarAsync, InitialOptionKey("REST_AT_ALTAR")));
        return options;
    }

    private string SubOptionKey(string pageName, string optionName)
    {
        return $"{base.Id.Entry}.pages.{pageName}.options.{optionName}";
    }

    private Task EnterReaperChapelAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return Task.CompletedTask;
        }

        HornetEventPortraitHelper.TrySetLocalPortrait(this, SilksongAssetPaths.HornetChapelReaperEventImage);
        SetEventState(
            PageDescription("ENTER_REAPER"),
            [
                new EventOption(
                        this,
                        ObtainReaperAsync,
                        SubOptionKey("ENTER_REAPER", "TAKE_REAPER"),
                        HoverTipFactory.FromRelic<HornetReaperCrest>())
                    .WithRelic<HornetReaperCrest>(owner)
            ]);
        return Task.CompletedTask;
    }

    private Task EnterWandererChapelAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return Task.CompletedTask;
        }

        HornetEventPortraitHelper.TrySetLocalPortrait(this, SilksongAssetPaths.HornetChapelWandererEventImage);
        SetEventState(
            PageDescription("ENTER_WANDERER"),
            [
                new EventOption(
                        this,
                        ObtainWandererAsync,
                        SubOptionKey("ENTER_WANDERER", "TAKE_WANDERER"),
                        HoverTipFactory.FromRelic<HornetWandererCrest>())
                    .WithRelic<HornetWandererCrest>(owner)
            ]);
        return Task.CompletedTask;
    }

    private Task EnterBeastChapelAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return Task.CompletedTask;
        }

        HornetEventPortraitHelper.TrySetLocalPortrait(this, SilksongAssetPaths.HornetChapelBeastEventImage);
        SetEventState(
            PageDescription("ENTER_BEAST"),
            [
                new EventOption(
                        this,
                        ObtainBeastAsync,
                        SubOptionKey("ENTER_BEAST", "TAKE_BEAST"),
                        HoverTipFactory.FromRelic<HornetBeastCrest>())
                    .WithRelic<HornetBeastCrest>(owner)
            ]);
        return Task.CompletedTask;
    }

    private async Task ObtainReaperAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        await RelicCmd.Obtain<HornetReaperCrest>(owner);
        HornetCrestRules.SyncPlayerCrestState(owner);
        HornetEventPortraitHelper.TrySetLocalPortrait(this, SilksongAssetPaths.HornetChapelReaperTakenEventImage);
        SetEventFinished(PageDescription("REAPER_ALTAR"));
    }

    private async Task ObtainWandererAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        await RelicCmd.Obtain<HornetWandererCrest>(owner);
        HornetCrestRules.SyncPlayerCrestState(owner);
        HornetEventPortraitHelper.TrySetLocalPortrait(this, SilksongAssetPaths.HornetChapelWandererTakenEventImage);
        SetEventFinished(PageDescription("WANDERER_ALTAR"));
    }

    private async Task ObtainBeastAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        await RelicCmd.Obtain<HornetBeastCrest>(owner);
        HornetCrestRules.SyncPlayerCrestState(owner);
        HornetEventPortraitHelper.TrySetLocalPortrait(this, SilksongAssetPaths.HornetChapelBeastTakenEventImage);
        SetEventFinished(PageDescription("BEAST_ALTAR"));
    }

    private List<EventOption> BuildGuestOptions()
    {
        return
        [
            new EventOption(this, CollectBeadsAsync, InitialOptionKey("COLLECT_BEADS")),
            new EventOption(this, RestAtAltarAsync, InitialOptionKey("REST_AT_ALTAR")),
            new EventOption(this, LeaveQuietlyAsync, InitialOptionKey("LEAVE_QUIETLY"))
        ];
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

    private async Task RestAtAltarAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        await CreatureCmd.Heal(owner.Creature, GuestHealAmount);
        SetEventFinished(PageDescription("REST_AT_ALTAR"));
    }

    private Task LeaveQuietlyAsync()
    {
        SetEventFinished(PageDescription("LEAVE_QUIETLY"));
        return Task.CompletedTask;
    }
}