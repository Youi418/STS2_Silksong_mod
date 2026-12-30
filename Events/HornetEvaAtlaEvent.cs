using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Events;

/// <summary>
/// 事件 E3 · 阿特拉织巢·伊娃（Act 1 / Act 2 / Act 3 全层非共享事件）：
/// 仅当大黄蜂玩家本局累计解锁纹章灰槽数 &gt;= 3 且尚未访问过本事件时允许出现；
/// 织者纺锤在 <c>ModifyNextEvent</c> 中（排在寄生手术之后、建筑师/萨满教堂之前）会优先定向到本事件；
/// - 大黄蜂本人二选一：
///   1) 【接受蜕形纹章】：获得 <see cref="HornetVesticrestRelic"/> 并同步纹章状态；
///   2) 【深层调谐】：失去 15% 最大生命（受【熔岩钟】免疫保护），将织者纺锤
///      <see cref="WeaverSpindle.AllCrestSlotsUnlockedByEva"/> 置为 true 并解锁全部纹章剩余灰槽；
///   两个选项都会立即将本地事件插图切换为 hornet_eva_atla_after.png；
/// - 联机非大黄蜂队友：极简访客选项（收集散落念珠 +60 金币 / 静默离开），不变更图片、不发放纹章。
/// </summary>
public sealed class HornetEvaAtlaEvent : ModEventTemplate
{
    private const string FallbackVanillaPortraitPath = "res://images/events/dense_vegetation.png";
    private const int GuestGoldReward = 60;

    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetEvaAtlaEventImage,
            FallbackVanillaPortraitPath));

    public override IEnumerable<string> GetAssetPaths(IRunState runState)
    {
        List<string> paths = [.. base.GetAssetPaths(runState)];
        HornetEventPortraitHelper.AppendExistingPath(paths, SilksongAssetPaths.HornetEvaAtlaEventImage);
        HornetEventPortraitHelper.AppendExistingPath(paths, SilksongAssetPaths.HornetEvaAtlaAfterEventImage);
        return paths;
    }

    public override bool IsShared => false;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new IntVar("HpLoss", 1m)
    ];

    /// <summary>
    /// 某大黄蜂玩家是否满足伊娃事件条件：累计解锁灰槽数 &gt;= 3，且本局尚未访问过本事件。
    /// </summary>
    public static bool IsEligibleHornet(Player? player)
    {
        if (player == null
            || !HornetCrestRules.IsHornetPlayer(player)
            || WeaverSpindle.GetTotalUnlockedGreySlots(player) < 3)
        {
            return false;
        }

        return player.RunState is not RunState runState
               || !runState.VisitedEventIds.Contains(ModelDb.Event<HornetEvaAtlaEvent>().Id);
    }

    /// <summary>联机防呆：队伍中存在至少一名满足伊娃事件条件的大黄蜂玩家时允许出现。</summary>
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

        if (runState == null)
        {
            return false;
        }

        if (runState is RunState state
            && state.VisitedEventIds.Contains(ModelDb.Event<HornetEvaAtlaEvent>().Id))
        {
            return false;
        }

        return ShouldOfferFor(runState);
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

        // 进入事件房间时引擎已将本事件写入 VisitedEventIds，
        // 因此这里不再用 IsEligibleHornet（自然刷出/定向条件）拦截：
        // 只要是大黄蜂玩家（含控制台直接进入测试），一律提供完整二选一正式选项。
        int hpLoss = Math.Max(1, (int)Math.Floor(owner.Creature.MaxHp * 0.15m));
        base.DynamicVars["HpLoss"].BaseValue = hpLoss;

        return
        [
            new EventOption(
                    this,
                    TakeVesticrestAsync,
                    InitialOptionKey("TAKE_VESTICREST"),
                    HoverTipFactory.FromRelic<HornetVesticrestRelic>())
                .WithRelic<HornetVesticrestRelic>(owner),
            new EventOption(this, DeepTuneAsync, InitialOptionKey("DEEP_TUNE"))
        ];
    }

    private List<EventOption> BuildGuestOptions()
    {
        return
        [
            new EventOption(this, CollectBeadsAsync, InitialOptionKey("COLLECT_BEADS")),
            new EventOption(this, LeaveQuietlyAsync, InitialOptionKey("LEAVE_QUIETLY"))
        ];
    }

    private async Task TakeVesticrestAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        if (owner.GetRelic<HornetVesticrestRelic>() == null)
        {
            await RelicCmd.Obtain<HornetVesticrestRelic>(owner);
        }

        HornetCrestRules.SyncPlayerCrestState(owner);
        HornetEventPortraitHelper.TrySetLocalPortrait(this, SilksongAssetPaths.HornetEvaAtlaAfterEventImage);
        SetEventFinished(PageDescription("AFTER_VESTICREST"));
    }

    private async Task DeepTuneAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        int hpLoss = Math.Max(1, (int)Math.Floor(owner.Creature.MaxHp * 0.15m));
        await CreatureCmd.LoseMaxHp(
            new ThrowingPlayerChoiceContext(),
            owner.Creature,
            hpLoss,
            null);

        WeaverSpindle? spindle = owner.GetRelic<WeaverSpindle>();
        if (spindle != null)
        {
            spindle.AllCrestSlotsUnlockedByEva = true;
        }

        int newlyUnlocked = 0;
        foreach (HornetCrestRelic crest in owner.Relics.OfType<HornetCrestRelic>())
        {
            newlyUnlocked += crest.UnlockAllRemainingSlots();
        }

        if (spindle != null)
        {
            spindle.TotalUnlockedGreySlots += newlyUnlocked;
        }

        HornetCrestRules.SyncPlayerCrestState(owner);
        HornetEventPortraitHelper.TrySetLocalPortrait(this, SilksongAssetPaths.HornetEvaAtlaAfterEventImage);
        SetEventFinished(PageDescription("AFTER_TUNE"));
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

    private Task LeaveQuietlyAsync()
    {
        SetEventFinished(PageDescription("LEAVE_QUIETLY"));
        return Task.CompletedTask;
    }
}
