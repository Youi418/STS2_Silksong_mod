using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Events;

/// <summary>
/// 事件 E2（接取）· 重生仪式（Act 1 &amp; Act 2 非共享事件，类名沿用 HornetParasiteCurseEvent 保持兼容）：
/// 仅当队伍中存在『持有首战遗物【畸芽】、尚未持有女巫纹章、牌库尚无【寄生诅咒】，
/// 且本局已访问过织巢礼拜堂（三教堂）』的大黄蜂玩家时允许出现；
/// 织者纺锤在 <c>ModifyNextEvent</c> 中位于三教堂判断之后、寄生手术判断之前，会将下一个合格 ? 事件优先定向到本事件；
/// - 大黄蜂本人：
///   1) 【把畸芽交给灰根】：移除【畸芽】（<see cref="RelicCmd.Remove"/>），向牌库加入 1 张【寄生诅咒】；
///   2) 【不理他】：安全离开；
/// - 联机非大黄蜂队友：通用访客选项（采集藤液回复 8 生命 / 静默离开），绝不给队友塞寄生诅咒；
/// - 若大黄蜂本人不符合条件，仅提供安全的【不理他】选项，永不返回空选项列表；
/// - 事件为 <see cref="IsShared"/> = false；插图使用模组专属 hornet_rite_of_rebirth.png（缺图回退原版 dense_vegetation）；
///   仅选择【把畸芽交给灰根】后在本地玩家端切换为结果页 hornet_rite_of_rebirth_given.png，
///   【不理他】与联机访客选项不变更图片。
/// </summary>
public sealed class HornetParasiteCurseEvent : ModEventTemplate
{
    private const string FallbackVanillaPortraitPath = "res://images/events/dense_vegetation.png";

    private const decimal SapHealAmount = 10m;

    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetRiteOfRebirthEventImage,
            FallbackVanillaPortraitPath));

    public override IEnumerable<string> GetAssetPaths(IRunState runState)
    {
        List<string> paths = [.. base.GetAssetPaths(runState)];
        HornetEventPortraitHelper.AppendExistingPath(paths, SilksongAssetPaths.HornetRiteOfRebirthEventImage);
        HornetEventPortraitHelper.AppendExistingPath(paths, SilksongAssetPaths.HornetRiteOfRebirthGivenEventImage);
        return paths;
    }

    public override bool IsShared => false;

    /// <summary>本局是否已访问过织巢礼拜堂（完成三教堂事件）。</summary>
    public static bool HasVisitedWeaverChapel(IRunState? runState)
    {
        return runState is RunState state
               && state.VisitedEventIds.Contains(ModelDb.Event<HornetWeaverChapelEvent>().Id);
    }

    /// <summary>
    /// 某大黄蜂玩家是否可接取重生仪式任务：持有【畸芽】、尚未持有女巫纹章、牌库尚无【寄生诅咒】。
    /// （是否已完成三教堂由 <see cref="HasVisitedWeaverChapel"/> / <see cref="ShouldOfferFor"/> 单独校验。）
    /// </summary>
    public static bool IsEligibleHornet(Player? player)
    {
        return player != null
               && HornetCrestRules.IsHornetPlayer(player)
               && player.GetRelic<HornetWitchCrest>() == null
               && player.GetRelic<HornetTwistedBudRelic>() != null
               && !HornetParasiteCurse.IsInDeck(player);
    }

    /// <summary>联机防呆：本局已完成三教堂，且队伍中存在至少一名可接取任务的大黄蜂玩家时允许出现。</summary>
    public static bool ShouldOfferFor(IRunState? runState)
    {
        if (!HasVisitedWeaverChapel(runState))
        {
            return false;
        }

        IReadOnlyList<Player> players = runState!.Players;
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
               && runState.CurrentActIndex is 0 or 1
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
                new EventOption(this, GatherSapAsync, InitialOptionKey("GATHER_SAP")),
                new EventOption(this, IgnoreHimAsync, InitialOptionKey("IGNORE_HIM"))
            ];
        }

        return
        [
            new EventOption(this, GiveBudAsync, InitialOptionKey("GIVE_BUD")),
            new EventOption(this, GatherSapAsync, InitialOptionKey("GATHER_SAP")),
            new EventOption(this, IgnoreHimAsync, InitialOptionKey("IGNORE_HIM"))
        ];
    }

    private List<EventOption> BuildGuestOptions()
    {
        return
        [
            new EventOption(this, GatherSapAsync, InitialOptionKey("GATHER_SAP")),
            new EventOption(this, LeaveQuietlyAsync, InitialOptionKey("LEAVE_QUIETLY"))
        ];
    }

    private async Task GiveBudAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        HornetTwistedBudRelic? bud = owner.GetRelic<HornetTwistedBudRelic>();
        if (bud == null)
        {
            SetEventFinished(PageDescription("IGNORE_HIM"));
            return;
        }

        await RelicCmd.Remove(bud);
        await CardPileCmd.AddCurseToDeck<HornetParasiteCurse>(owner);
        HornetEventPortraitHelper.TrySetLocalPortrait(this, SilksongAssetPaths.HornetRiteOfRebirthGivenEventImage);
        SetEventFinished(PageDescription("GIVE_BUD"));
    }

    private Task IgnoreHimAsync()
    {
        SetEventFinished(PageDescription("IGNORE_HIM"));
        return Task.CompletedTask;
    }

    private async Task GatherSapAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        await CreatureCmd.Heal(owner.Creature, SapHealAmount);
        SetEventFinished(PageDescription("GATHER_SAP"));
    }

    private Task LeaveQuietlyAsync()
    {
        SetEventFinished(PageDescription("LEAVE_QUIETLY"));
        return Task.CompletedTask;
    }
}
