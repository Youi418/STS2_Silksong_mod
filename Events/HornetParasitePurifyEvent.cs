using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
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
/// 事件 E2（交付）· 寄生手术（Act 1 / Act 2 / Act 3 非共享事件，类名沿用 HornetParasitePurifyEvent 保持兼容）：
/// 仅当队伍中存在『牌库中持有【寄生诅咒】且尚未持有女巫纹章』的大黄蜂玩家时允许出现；
/// 织者纺锤在 <c>ModifyNextEvent</c> 中会为携带寄生诅咒的大黄蜂优先定向到本事件（优先于建筑师教堂）；
/// - 大黄蜂本人：
///   1) 【支付 100 金币做手术】：金币 &lt; 100 时以原版 <c>EventOption(onChosen: null)</c> 锁定置灰不可点
///      （对应 SURGERY_LOCKED 文案）；金币 ≥ 100 时扣除 100 金币（<see cref="PlayerCmd.LoseGold"/>，GoldLossType.Spent），
///      从牌库移除全部 <see cref="HornetParasiteCurse"/>（<c>CardPileCmd.RemoveFromDeck</c> 绕过 Eternal 限制），
///      免费获得 <see cref="HornetWitchCrest"/> 并调用 <see cref="HornetCrestRules.SyncPlayerCrestState"/>；
///   2) 【不理他】：安全离开；
/// - 联机非大黄蜂队友：通用访客选项（取走供奉获得 50 金币 / 静默离开），绝不给队友发女巫纹章；
/// - 事件为 <see cref="IsShared"/> = false；插图使用模组专属 hornet_parasite_surgery.png（缺图回退原版 zen_weaver）。
/// </summary>
public sealed class HornetParasitePurifyEvent : ModEventTemplate
{
    private const string FallbackVanillaPortraitPath = "res://images/events/zen_weaver.png";

    private const int GuestGoldReward = 50;
    private const int SurgeryCost = 100;
    private const decimal ClinicHealAmount = 10m;

    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetParasiteSurgeryEventImage,
            FallbackVanillaPortraitPath));

    public override bool IsShared => false;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new GoldVar(SurgeryCost)
    ];

    /// <summary>某大黄蜂玩家是否可交付寄生诅咒任务（持有寄生诅咒且尚未持有女巫纹章）。</summary>
    public static bool IsEligibleHornet(Player? player)
    {
        return player != null
               && HornetCrestRules.IsHornetPlayer(player)
               && player.GetRelic<HornetWitchCrest>() == null
               && HornetParasiteCurse.IsInDeck(player);
    }

    /// <summary>联机防呆：队伍中存在至少一名可交付任务的大黄蜂玩家时允许出现。</summary>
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

        return runState != null && ShouldOfferFor(runState);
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
                new EventOption(this, RestAtClinicAsync, InitialOptionKey("REST_AT_CLINIC")),
                new EventOption(this, IgnoreHimAsync, InitialOptionKey("IGNORE_HIM"))
            ];
        }

        // 反编译核实原版金币门槛写法（EndlessConveyor / LuminousChoir / WaterfallOfObviousSecrets）：
        // 金币不足时传入 onChosen: null 构造锁定选项（IsLocked = true → 标题红字、按钮置灰且不可点击）。
        EventOption surgeryOption = owner.Gold >= SurgeryCost
            ? new EventOption(
                this,
                SurgeryAsync,
                InitialOptionKey("SURGERY"),
                HoverTipFactory.FromRelic<HornetWitchCrest>())
            : new EventOption(this, null, InitialOptionKey("SURGERY_LOCKED"));

        return
        [
            surgeryOption,
            new EventOption(this, RestAtClinicAsync, InitialOptionKey("REST_AT_CLINIC")),
            new EventOption(this, IgnoreHimAsync, InitialOptionKey("IGNORE_HIM"))
        ];
    }

    private List<EventOption> BuildGuestOptions()
    {
        return
        [
            new EventOption(this, TakeOfferingAsync, InitialOptionKey("TAKE_OFFERING")),
            new EventOption(this, RestAtClinicAsync, InitialOptionKey("REST_AT_CLINIC")),
            new EventOption(this, LeaveQuietlyAsync, InitialOptionKey("LEAVE_QUIETLY"))
        ];
    }

    private async Task RestAtClinicAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        await CreatureCmd.Heal(owner.Creature, ClinicHealAmount);
        SetEventFinished(PageDescription("REST_AT_CLINIC"));
    }

    private async Task SurgeryAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        int cost = base.DynamicVars.Gold.IntValue;
        if (owner.Gold < cost)
        {
            SetEventFinished(PageDescription("IGNORE_HIM"));
            return;
        }

        await PlayerCmd.LoseGold(cost, owner, GoldLossType.Spent);

        List<CardModel> curseCards = [];
        foreach (CardModel card in owner.Deck.Cards)
        {
            if (card is HornetParasiteCurse)
            {
                curseCards.Add(card);
            }
        }

        if (curseCards.Count > 0)
        {
            await CardPileCmd.RemoveFromDeck(curseCards, showPreview: true);
        }

        if (owner.GetRelic<HornetWitchCrest>() == null)
        {
            await RelicCmd.Obtain<HornetWitchCrest>(owner);
        }

        HornetCrestRules.SyncPlayerCrestState(owner);
        SetEventFinished(PageDescription("SURGERY"));
    }

    private Task IgnoreHimAsync()
    {
        SetEventFinished(PageDescription("IGNORE_HIM"));
        return Task.CompletedTask;
    }

    private async Task TakeOfferingAsync()
    {
        Player? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        await PlayerCmd.GainGold(GuestGoldReward, owner);
        SetEventFinished(PageDescription("TAKE_OFFERING"));
    }

    private Task LeaveQuietlyAsync()
    {
        SetEventFinished(PageDescription("LEAVE_QUIETLY"));
        return Task.CompletedTask;
    }
}
