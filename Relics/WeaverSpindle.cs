using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Cards;
using SilksongMod.Characters;
using SilksongMod.Events;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.UI;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Interactions.RightClick;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂（Hornet）总控初始遗物【织者纺锤】：
/// - 不可丢弃/替换/融化/交易（<see cref="IHornetProtectedRelic"/>）；
/// - 非战斗时间右键打开 <see cref="HornetCrestMenu"/> 切换纹章与装卸四色【织入】插槽（战斗/事件战斗中严禁打开并弹 Toast）；
/// - 仅作为纹章与织入槽位数据存储、角标展示、非战斗右键菜单与非战斗规则入口；
///   全部核心战斗钩子（织针产丝、受击底线、齿轮蜂、8 大纹章被动、佩戴回手、灵丝/金币/能量规则等）
///   已迁至角色本体级非遗物驱动器 <see cref="HornetCharacterCombatDriver"/>，免疫 Boss 禁用/融化遗物；
/// - 贴图优先 silksong_mod_relic_weaver_spindle.png，缺图时回退复用现有 silksong_mod_relic_hornet_starter_relic.png（零复制）。
/// </summary>
public class WeaverSpindle : ModRelicTemplate, IHornetProtectedRelic, IModRightClickableRelic
{
    private const string AssetFileStem = "silksong_mod_relic_weaver_spindle";

    /// <summary>织者纺锤缺图时回退复用的现有资源（零复制）。</summary>
    private const string FallbackAssetFileStem = "silksong_mod_relic_hornet_starter_relic";

    public override RelicRarity Rarity => RelicRarity.Starter;

    public override RelicAssetProfile AssetProfile => new(
        ResolveTexture(SilksongAssetPaths.RelicTexture(AssetFileStem), SilksongAssetPaths.VanillaRelicIconPlaceholder),
        ResolveTexture(SilksongAssetPaths.RelicOutlineTexture(AssetFileStem), SilksongAssetPaths.VanillaRelicIconOutlinePlaceholder),
        ResolveTexture(SilksongAssetPaths.RelicTexture(AssetFileStem), SilksongAssetPaths.VanillaRelicBigIconPlaceholder));

    private static string ResolveTexture(string primaryPath, string vanillaPlaceholder)
    {
        string existingFallback = SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(FallbackAssetFileStem),
            vanillaPlaceholder);
        return SilksongAssetPaths.ExistsOrPlaceholder(primaryPath, existingFallback);
    }

    /// <summary>[SavedProperty] 当前激活纹章的 ModelId Entry；空字符串默认指向猎手纹章。</summary>
    [SavedProperty]
    public string ActiveCrestId { get; set; } = string.Empty;

    /// <summary>
    /// [SavedProperty] 首战可选遗物【畸芽】是否已提供过：整局仅在大黄蜂第 1 场给予奖励的战斗结束后
    /// 追加 1 次可选 <see cref="RelicReward"/>（无论玩家拿或不拿，置位后不再重复提供）。
    /// </summary>
    [SavedProperty]
    public bool TwistedBudOffered { get; set; }

    /// <summary>[SavedProperty] 本局累计通过解锁操作开启的纹章灰槽数量。</summary>
    [SavedProperty]
    public int TotalUnlockedGreySlots { get; set; }

    /// <summary>
    /// [SavedProperty] 伊娃事件选择「深层调谐」后置为 true：
    /// <see cref="HornetCrestRules.SyncPlayerCrestState"/> 检测到此标记时对玩家持有的任意纹章
    /// （含后续新获得的纹章）自动调用 <see cref="HornetCrestRelic.UnlockAllRemainingSlots"/>。
    /// </summary>
    [SavedProperty]
    public bool AllCrestSlotsUnlockedByEva { get; set; }

    /// <summary>
    /// [SavedProperty] 联机精简模式局内锁：本局是否关闭大黄蜂全部专属事件与首战【畸芽】。
    /// 获得纺锤时按设置写入后随存档与联机状态同步，中途修改设置不影响进行中的局。
    /// </summary>
    [SavedProperty]
    public bool EventsDisabledInRun { get; set; }

    /// <summary>
    /// [SavedProperty] 联机精简模式局内锁：本局是否待领取「开局纹章自由多选」。
    /// 领取成功（经 <c>HornetCrestSyncAction.ClaimStarterCrest</c> 全端确定性执行）后置为 false。
    /// </summary>
    [SavedProperty]
    public bool PendingStarterCrestChoice { get; set; }

    /// <summary>
    /// 获得纺锤时初始化联机精简模式局内锁：仅在非升级版实例上、且设置开启时置位；
    /// 升级为先古纺锤时由子类/升级迁移保留原值，不重置已完成的领取状态。
    /// </summary>
    public override Task AfterObtained()
    {
        if (this is not HornetUpgradedWeaverSpindle
            && SilksongMod.SilksongModSettings.CoopLiteMode)
        {
            EventsDisabledInRun = true;
            PendingStarterCrestChoice = true;
        }

        return base.AfterObtained();
    }

    private HornetCrestRelic? _cachedActiveCrest;
    private string? _cachedActiveCrestId;

    /// <summary>清理当前激活纹章实例缓存（切纹章/同步遗物/战斗起止时调用）。</summary>
    internal void InvalidateActiveCrestCache()
    {
        _cachedActiveCrest = null;
        _cachedActiveCrestId = null;
    }

    /// <summary>O(1) 读取当前激活纹章遗物实例（命中缓存且仍归属玩家时直接返回，避免热路径反复遍历 Relics）。</summary>
    internal HornetCrestRelic? ResolveActiveCrestCached(Player? owner)
    {
        if (owner == null)
        {
            return null;
        }

        if (_cachedActiveCrest != null
            && string.Equals(_cachedActiveCrestId, ActiveCrestId, StringComparison.Ordinal)
            && ReferenceEquals(_cachedActiveCrest.Owner, owner))
        {
            return _cachedActiveCrest;
        }

        HornetCrestRelic? fallback = null;
        HornetCrestRelic? hunter = null;
        foreach (RelicModel relic in owner.Relics)
        {
            if (relic is not HornetCrestRelic crest)
            {
                continue;
            }

            fallback ??= crest;
            if (crest is HornetHunterCrest)
            {
                hunter = crest;
            }

            if (!string.IsNullOrEmpty(ActiveCrestId)
                && string.Equals(crest.Id.Entry, ActiveCrestId, StringComparison.Ordinal))
            {
                _cachedActiveCrest = crest;
                _cachedActiveCrestId = ActiveCrestId;
                return crest;
            }
        }

        HornetCrestRelic? resolved = hunter ?? fallback;
        _cachedActiveCrest = resolved;
        _cachedActiveCrestId = ActiveCrestId;
        return resolved;
    }

    /// <summary>当前激活纹章类型：优先按 <see cref="ActiveCrestId"/> 在玩家持有的纹章遗物中解析，失效时回退猎手纹章。</summary>
    public Type ActiveCrestType
    {
        get
        {
            if (string.IsNullOrEmpty(ActiveCrestId) || !base.IsMutable)
            {
                return typeof(HornetHunterCrest);
            }

            Player? owner = base.Owner;
            if (owner != null)
            {
                foreach (RelicModel relic in owner.Relics)
                {
                    if (relic is HornetCrestRelic && string.Equals(relic.Id.Entry, ActiveCrestId, StringComparison.Ordinal))
                    {
                        return relic.GetType();
                    }
                }
            }

            return typeof(HornetHunterCrest);
        }
    }

    // ===== 纹章灰槽解锁统计（忆境纪念盒 / 伊娃）=====

    /// <summary>
    /// 本局大黄蜂累计解锁的灰槽数量：取织者纺锤记录值与所有已持有纹章相对默认解锁数的额外解锁数之和的较大值。
    /// </summary>
    public static int GetTotalUnlockedGreySlots(Player? player)
    {
        if (player == null)
        {
            return 0;
        }

        WeaverSpindle? spindle = player.GetRelic<WeaverSpindle>();
        int spindleCount = spindle?.TotalUnlockedGreySlots ?? 0;
        int crestExtraCount = player.Relics
            .OfType<HornetCrestRelic>()
            .Sum(crest => crest.GetExtraUnlockedSlotCount());
        return Math.Max(spindleCount, crestExtraCount);
    }

    /// <summary>指定玩家是否仍持有至少一枚含锁定灰槽的纹章。</summary>
    public static bool HasAnyLockedCrestSlot(Player? player)
    {
        return player != null
               && player.Relics.OfType<HornetCrestRelic>().Any(crest => crest.HasLockedSlots());
    }

    /// <summary>读取指定玩家本回合是否打出过任意工具牌（红/蓝/黄，由角色驱动器维护）。</summary>
    public static bool HasPlayedToolThisTurn(Player? player)
    {
        return HornetCharacterCombatDriver.HasPlayedToolThisTurn(player);
    }

    /// <summary>由角色驱动器在战斗结束时调用的非战斗战后奖励调度入口。</summary>
    internal void RunPostCombatRewards(CombatRoom? room)
    {
        TryGrantBossCrestReward(room);
        TryGrantBossMemoryLocketReward(room);
        TryGrantFirstCombatTwistedBudReward(room);
        TryGrantPostCombatCollectionRewards(room);
    }

    /// <summary>
    /// 整局第 1 场战斗结束固定可选遗物【畸芽】：
    /// 当 <see cref="TwistedBudOffered"/> 为 false 且本次战斗满足 <c>room.Encounter.ShouldGiveRewards</c> 时，
    /// 立即置位 <see cref="TwistedBudOffered"/> = true，并通过 <see cref="CombatRoom.AddExtraReward"/> 追加 1 个
    /// <see cref="RelicReward"/>（玩家可在奖励界面自由选择拿或不拿；不拿也不会再次掉落）。
    /// </summary>
    private void TryGrantFirstCombatTwistedBudReward(CombatRoom? room)
    {
        if (EventsDisabledInRun
            || HornetCrestRules.AreHornetEventsDisabled(base.Owner?.RunState)
            || TwistedBudOffered
            || room == null
            || base.Owner == null
            || room.Encounter == null
            || !room.Encounter.ShouldGiveRewards)
        {
            return;
        }

        TwistedBudOffered = true;
        RelicModel bud = ModelDb.Relic<HornetTwistedBudRelic>().ToMutable();
        room.AddExtraReward(base.Owner, new RelicReward(bud, base.Owner));
    }

    /// <summary>
    /// 第 1 / 2 层 Boss 战后随机掉落尚未持有的 Boss 纹章：
    /// 建筑师纹章改为第 2 层事件「建筑师教堂」免费获取、萨满纹章改为第 2 层事件「萨满教堂」免费获取，
    /// 二者均已移出 Boss 掉落池，当前候选仅保留 [远航者]；
    /// 使用确定性 RNG（<c>Player.PlayerRng.Rewards</c>）抽取 1 个，
    /// 并通过原版 <see cref="RelicReward"/> 指定遗物构造函数追加到 Boss 战后额外奖励。
    /// </summary>
    private void TryGrantBossCrestReward(CombatRoom? room)
    {
        if (room == null
            || base.Owner == null
            || room.RoomType != RoomType.Boss
            || !room.Encounter.ShouldGiveRewards
            || base.Owner.RunState.CurrentActIndex is not (0 or 1))
        {
            return;
        }

        List<RelicModel> missingCrests = [];
        if (base.Owner.GetRelic<HornetSeafarerCrest>() == null)
        {
            missingCrests.Add(ModelDb.Relic<HornetSeafarerCrest>().ToMutable());
        }

        if (missingCrests.Count == 0)
        {
            return;
        }

        RelicModel? chosen = base.Owner.PlayerRng.Rewards.NextItem(missingCrests);
        if (chosen == null)
        {
            return;
        }

        room.AddExtraReward(base.Owner, new RelicReward(chosen, base.Owner));
    }

    /// <summary>
    /// 第 1 / 2 层 Boss 战后固定掉落【忆境纪念盒】：
    /// 当玩家仍持有含锁定灰槽的纹章且本次 Boss 战正常给予奖励时，
    /// 通过 <see cref="CombatRoom.AddExtraReward"/> 固定追加 1 个指定遗物 <see cref="RelicReward"/>。
    /// </summary>
    private void TryGrantBossMemoryLocketReward(CombatRoom? room)
    {
        if (room == null
            || base.Owner == null
            || room.RoomType != RoomType.Boss
            || room.Encounter == null
            || !room.Encounter.ShouldGiveRewards
            || !HasAnyLockedCrestSlot(base.Owner))
        {
            return;
        }

        RelicModel locket = ModelDb.Relic<HornetMemoryLocketRelic>().ToMutable();
        room.AddExtraReward(base.Owner, new RelicReward(locket, base.Owner));
    }

    /// <summary>
    /// 战后收集体系掉落调度（确定性 RNG：<c>Owner.PlayerRng.Rewards</c>）：
    /// - 【面具碎片】：普通/事件战 0.50、精英/Boss 2.00（必掉 2）；持有未融化【寻宝仪】额外 +0.35 概率；
    /// - 【丝轴碎片】：普通/事件战 0.35、精英/Boss 1.00（必掉 1）；持有【寻宝仪】额外 +0.35 概率；
    /// - 【丝之心】（仅精英/Boss 且未满 3 层）：精英战 0.10（持有【寻宝仪】0.25）、Boss 战 1.00；
    /// 概率通过 floor 必掉部分 + 余数概率一次 <c>NextFloat()</c> 判定转换为掉落个数，
    /// 受各收集遗物剩余收集缺口截断；每掉 1 个追加 1 个 <see cref="RelicReward"/>（逐次获知时自动吸收入同一单格计数）。
    /// 若持有【寻宝仪】且其加成确实产生了额外掉落，调用其 <c>Flash()</c>。
    /// </summary>
    private void TryGrantPostCombatCollectionRewards(CombatRoom? room)
    {
        if (room == null
            || base.Owner == null
            || room.Encounter == null
            || !room.Encounter.ShouldGiveRewards)
        {
            return;
        }

        RoomType roomType = room.RoomType;
        bool isElite = roomType == RoomType.Elite;
        bool isBoss = roomType == RoomType.Boss;
        bool isNormalOrEvent = roomType is RoomType.Monster or RoomType.Event;
        if (!isElite && !isBoss && !isNormalOrEvent)
        {
            return;
        }

        HornetTreasureTrackerRelic? tracker = base.Owner.GetRelic<HornetTreasureTrackerRelic>();
        bool hasTracker = tracker != null && !tracker.IsMelted;
        Rng rng = base.Owner.PlayerRng.Rewards;
        bool trackerYieldedExtra = false;

        // 1) 面具碎片（上限 20，未满时掉落，受剩余缺口截断）
        int maskCount = HornetMaskShardRelic.GetCollectedCount(base.Owner);
        if (maskCount < HornetMaskShardRelic.MaxCollected)
        {
            float baseChance = isElite || isBoss ? 2.00f : 0.50f;
            float chance = baseChance + (hasTracker ? 0.35f : 0f);
            int rolled = RollCollectionDropCount(rng, chance);
            int drops = Math.Min(rolled, HornetMaskShardRelic.MaxCollected - maskCount);
            if (hasTracker && drops > (int)Math.Floor(baseChance))
            {
                trackerYieldedExtra = true;
            }

            for (int i = 0; i < drops; i++)
            {
                room.AddExtraReward(
                    base.Owner,
                    new RelicReward(ModelDb.Relic<HornetMaskShardRelic>().ToMutable(), base.Owner));
            }
        }

        // 2) 丝轴碎片（上限 12，未满时掉落，受剩余缺口截断）
        int spoolCount = HornetSpoolFragmentRelic.GetCollectedCount(base.Owner);
        if (spoolCount < HornetSpoolFragmentRelic.MaxCollected)
        {
            float baseChance = isElite || isBoss ? 1.00f : 0.35f;
            float chance = baseChance + (hasTracker ? 0.35f : 0f);
            int rolled = RollCollectionDropCount(rng, chance);
            int drops = Math.Min(rolled, HornetSpoolFragmentRelic.MaxCollected - spoolCount);
            if (hasTracker && drops > (int)Math.Floor(baseChance))
            {
                trackerYieldedExtra = true;
            }

            for (int i = 0; i < drops; i++)
            {
                room.AddExtraReward(
                    base.Owner,
                    new RelicReward(ModelDb.Relic<HornetSpoolFragmentRelic>().ToMutable(), base.Owner));
            }
        }

        // 3) 丝之心（上限 3 层，仅精英/Boss 战）
        int heartCount = HornetSilkHeartRelic.GetCollectedCount(base.Owner);
        if (heartCount < HornetSilkHeartRelic.MaxStacks && (isElite || isBoss))
        {
            float baseChance = isBoss ? 1.00f : 0.10f;
            float chance = isBoss ? 1.00f : (hasTracker ? 0.25f : 0.10f);
            int rolled = RollCollectionDropCount(rng, chance);
            int drops = Math.Min(rolled, HornetSilkHeartRelic.MaxStacks - heartCount);
            if (drops > 0)
            {
                if (hasTracker && chance > baseChance)
                {
                    trackerYieldedExtra = true;
                }

                for (int i = 0; i < drops; i++)
                {
                    room.AddExtraReward(
                        base.Owner,
                        new RelicReward(ModelDb.Relic<HornetSilkHeartRelic>().ToMutable(), base.Owner));
                }
            }
        }

        if (hasTracker && trackerYieldedExtra)
        {
            tracker!.Flash();
        }
    }

    /// <summary>
    /// 将小数概率转换为必掉整数 + 余数一次判定：<c>guaranteed = floor(chance)</c>，
    /// 余数 <c>rem &gt; 0</c> 时以 <c>rng.NextFloat() &lt; rem</c> 追加 1 个。
    /// </summary>
    private static int RollCollectionDropCount(Rng rng, float chance)
    {
        float safeChance = Math.Max(0f, chance);
        int guaranteed = (int)Math.Floor(safeChance);
        float remainder = safeChance - guaranteed;
        if (remainder > 0f && rng.NextFloat() < remainder)
        {
            guaranteed++;
        }

        return guaranteed;
    }

    // ===== 纹章切换与非战斗右键菜单 =====

    public bool CanSwitchCrestNow => !CombatManager.Instance.IsInProgress;

    /// <summary>右键本地快速筛选：仅本遗物响应；战斗中给出轻提示并返回 false。</summary>
    public bool CanHandleRightClickLocal(ModRightClickContext context)
    {
        if (!ReferenceEquals(context.Model, this))
        {
            return false;
        }

        if (CombatManager.Instance.IsInProgress)
        {
            HornetCrestMenu.ShowCombatBlockedToast();
            return false;
        }

        return true;
    }

    /// <summary>右键同步执行前校验：非战斗时间且属于大黄蜂玩家。</summary>
    public bool CanExecuteRightClick(ModRightClickExecutionContext context)
    {
        return !CombatManager.Instance.IsInProgress
               && context.Player != null
               && HornetCrestRules.IsHornetPlayer(context.Player);
    }

    /// <summary>右键点击：仅在本地玩家端打开纹章切换与四色插槽管理弹窗。</summary>
    public Task OnRightClick(ModRightClickExecutionContext context)
    {
        if (context.Player == null
            || !LocalContext.IsMe(context.Player)
            || CombatManager.Instance.IsInProgress)
        {
            return Task.CompletedTask;
        }

        HornetCrestMenu.Open(context.Player);
        return Task.CompletedTask;
    }

    /// <summary>
    /// 事件 E1 · 织巢礼拜堂高优先触发：
    /// 反编译核实原版事件池无逐事件权重，章节生成房间时仅对 AllEvents 做一次 UnstableShuffle，
    /// 事件按序提供并通过 EnsureNextEventIsValid 跳过不允许/已访问事件；
    /// 因此在 Hook.ModifyNextEvent 中，当处于第 1 层、本局尚未访问过织巢礼拜堂且队伍中存在
    /// 未集齐 3 个礼拜堂纹章的大黄蜂玩家时，将本层首个合格事件直接定向为织巢礼拜堂，确保优先出现。
    /// </summary>
    public override EventModel ModifyNextEvent(EventModel currentEvent)
    {
        if (EventsDisabledInRun
            || HornetCrestRules.AreHornetEventsDisabled(base.Owner?.RunState))
        {
            return currentEvent;
        }

        if (base.Owner == null)
        {
            return currentEvent;
        }

        if (base.Owner.RunState is not RunState runState)
        {
            return currentEvent;
        }

        // 1) 事件 E1 · 织巢礼拜堂：第 1 层、尚未访问且队伍中存在未集齐礼拜堂纹章的大黄蜂玩家时必遇。
        if (runState.CurrentActIndex == 0 && HornetWeaverChapelEvent.ShouldOfferFor(runState))
        {
            HornetWeaverChapelEvent chapelEvent = ModelDb.Event<HornetWeaverChapelEvent>();
            if (!runState.VisitedEventIds.Contains(chapelEvent.Id))
            {
                return chapelEvent;
            }
        }

        // 2) 事件 E2 · 重生仪式（接取）：位于三教堂判断之后、寄生手术判断之前。
        //    持有【畸芽】、尚未持有女巫纹章、牌库尚无【寄生诅咒】，且本局已访问过织巢礼拜堂时，
        //    优先将下一个合格 ? 事件定向为「重生仪式」。
        if (HornetParasiteCurseEvent.HasVisitedWeaverChapel(runState)
            && HornetParasiteCurseEvent.IsEligibleHornet(base.Owner))
        {
            HornetParasiteCurseEvent rebirthEvent = ModelDb.Event<HornetParasiteCurseEvent>();
            if (!runState.VisitedEventIds.Contains(rebirthEvent.Id))
            {
                return rebirthEvent;
            }
        }

        // 3) 事件 E2 · 寄生手术（交付）：若当前大黄蜂牌库仍携带【寄生诅咒】且尚未持有女巫纹章，
        //    直接把下一个合格 ? 事件定向为寄生手术（全层生效；即使曾因金币不足/选择不理他而访问过，
        //    只要诅咒仍在且未获得女巫纹章就继续保底重定向，避免任务链卡死）。
        if (HornetParasitePurifyEvent.IsEligibleHornet(base.Owner))
        {
            return ModelDb.Event<HornetParasitePurifyEvent>();
        }

        // 3.5) 事件 E3 · 阿特拉织巢·伊娃：累计解锁灰槽 >= 3 且本局尚未访问时，
        //      排在寄生手术之后、建筑师/萨满教堂之前定向。
        if (HornetEvaAtlaEvent.IsEligibleHornet(base.Owner))
        {
            HornetEvaAtlaEvent evaEvent = ModelDb.Event<HornetEvaAtlaEvent>();
            if (!runState.VisitedEventIds.Contains(evaEvent.Id))
            {
                return evaEvent;
            }
        }

        // 4) 事件 E4 · 建筑师教堂：第 2 层、尚未访问且当前大黄蜂未持有建筑师纹章时优先定向
        //    （优先级排在寄生手术之后，避免卡住女巫任务链）。
        if (runState.CurrentActIndex == 1
            && HornetArchitectChapelEvent.IsEligibleHornet(base.Owner))
        {
            HornetArchitectChapelEvent architectEvent = ModelDb.Event<HornetArchitectChapelEvent>();
            if (!runState.VisitedEventIds.Contains(architectEvent.Id))
            {
                return architectEvent;
            }
        }

        // 5) 事件 E5 · 萨满教堂：第 2 层、尚未访问且当前大黄蜂未持有萨满纹章时优先定向
        //    （优先级排在寄生手术与建筑师教堂之后）。
        if (runState.CurrentActIndex == 1
            && HornetShamanChapelEvent.IsEligibleHornet(base.Owner))
        {
            HornetShamanChapelEvent shamanEvent = ModelDb.Event<HornetShamanChapelEvent>();
            if (!runState.VisitedEventIds.Contains(shamanEvent.Id))
            {
                return shamanEvent;
            }
        }

        return currentEvent;
    }

    /// <summary>
    /// 入牌库即对齐当前纹章：当任意蓄力斩（如镜子/控制台获取）被加入牌库且类型不是当前激活纹章的蓄力斩形态时，
    /// 自动替换为当前激活纹章的 <c>ChargeAttackCardType</c>，并完整继承升级等级与原版附魔。
    /// 蓄力斩已移出全部随机池，此钩子仅负责外部获取时的形态对齐。
    /// </summary>
    public override bool TryModifyCardBeingAddedToDeck(CardModel card, out CardModel? newCard)
    {
        newCard = null;
        if (card == null || base.Owner == null || card.Owner != base.Owner)
        {
            return false;
        }

        if (card is not HornetCrestChargeSlashCard)
        {
            return false;
        }

        HornetCrestRelic? activeCrest = ResolveActiveCrestCached(base.Owner);
        Type? targetType = activeCrest?.ChargeAttackCardType;
        if (targetType == null || card.GetType() == targetType)
        {
            return false;
        }

        CardModel? replacement = BuildChargeSlashReplacement(base.Owner, card, targetType);
        if (replacement == null)
        {
            return false;
        }

        card.RemoveFromState();
        base.Owner.RunState.RemoveCard(card);
        newCard = replacement;
        return true;
    }

    /// <summary>
    /// 战后奖励卡展示前替换钩子（反编译核实：<c>CardFactory.CreateForReward</c> 在完成升级掷骰后、
    /// 返回奖励列表前调用 <c>Hook.TryModifyCardRewardOptions</c>，会依次分发
    /// <c>TryModifyCardRewardOptions</c> 与 <c>TryModifyCardRewardOptionsLate</c>；
    /// <c>CardReward.Populate</c> 手动指定卡组分支同样走该 Hook）。
    /// 在展示给玩家前把奖励里的任意 <see cref="HornetCrestChargeSlashCard"/> 替换为当前激活纹章对应蓄力斩，
    /// 并保留升级等级与附魔；蓄力斩已彻底移出随机池，此钩子仅作无害兼容保留，不会将蓄力斩塞回奖励池。
    /// </summary>
    public override bool TryModifyCardRewardOptionsLate(
        Player player,
        List<CardCreationResult> cardRewardOptions,
        CardCreationOptions creationOptions)
    {
        if (base.Owner == null
            || player != base.Owner
            || cardRewardOptions == null
            || cardRewardOptions.Count == 0)
        {
            return false;
        }

        bool modified = false;
        foreach (CardCreationResult result in cardRewardOptions)
        {
            if (TryAlignChargeSlashForDisplay(player, result))
            {
                modified = true;
            }
        }

        return modified;
    }

    /// <summary>
    /// 商店卡牌展示前替换钩子（反编译核实：<c>MerchantCardEntry.Populate</c> / <c>UpdateEntry</c> 在
    /// <c>CardFactory.CreateForMerchant</c> 生成并掷升级后调用 <c>Hook.ModifyMerchantCardCreationResults</c>，
    /// 传入的列表元素与 <c>CreationResult</c> 为同一 <see cref="CardCreationResult"/> 实例，
    /// 调用 <see cref="CardCreationResult.ModifyCard(CardModel, RelicModel)"/> 后商店显示、标价与购买均使用替换后的卡牌）。
    /// </summary>
    public override void ModifyMerchantCardCreationResults(Player player, List<CardCreationResult> cards)
    {
        if (base.Owner == null
            || player != base.Owner
            || cards == null
            || cards.Count == 0)
        {
            return;
        }

        foreach (CardCreationResult result in cards)
        {
            TryAlignChargeSlashForDisplay(player, result);
        }
    }

    /// <summary>把单个奖励/商店卡牌结果中的蓄力斩按当前激活纹章替换（保留升级等级与附魔）。</summary>
    private bool TryAlignChargeSlashForDisplay(Player player, CardCreationResult? result)
    {
        if (result == null || base.Owner == null || player != base.Owner)
        {
            return false;
        }

        CardModel? oldCard = result.Card;
        if (oldCard == null
            || oldCard is not HornetCrestChargeSlashCard
            || !oldCard.IsMutable
            || oldCard.Owner != player)
        {
            return false;
        }

        HornetCrestRelic? activeCrest = ResolveActiveCrestCached(player);
        Type? targetType = activeCrest?.ChargeAttackCardType;
        if (targetType == null || oldCard.GetType() == targetType)
        {
            return false;
        }

        CardModel? replacement = BuildChargeSlashReplacement(player, oldCard, targetType);
        if (replacement == null)
        {
            return false;
        }

        oldCard.RemoveFromState();
        player.RunState.RemoveCard(oldCard);
        result.ModifyCard(replacement, this);
        return true;
    }

    /// <summary>按目标纹章蓄力斩原型创建替换牌，并完整继承原牌的升级等级与附魔。</summary>
    private static CardModel? BuildChargeSlashReplacement(Player owner, CardModel oldCard, Type targetType)
    {
        CardModel? canonical = HornetCrestRules.GetCanonicalCardForType(targetType);
        if (canonical == null)
        {
            return null;
        }

        CardModel replacement = owner.RunState.CreateCard(canonical, owner);
        int upgradeLevel = oldCard.CurrentUpgradeLevel;
        for (int i = 0; i < upgradeLevel; i++)
        {
            replacement.UpgradeInternal();
        }

        EnchantmentModel? oldEnchantment = oldCard.Enchantment;
        if (oldEnchantment != null)
        {
            EnchantmentModel clonedEnchantment = (EnchantmentModel)oldEnchantment.ClonePreservingMutability();
            replacement.EnchantInternal(clonedEnchantment, oldEnchantment.Amount);
            clonedEnchantment.ModifyCard();
        }

        return replacement;
    }

    /// <summary>
    /// 非战斗切换激活纹章：
    /// - 跨纹章时把牌组中旧纹章核心牌（攻击/缚丝/未来蓄力斩）替换为新纹章对应牌（继承升级与附魔）；
    /// - 不清空旧纹章槽位记录（分纹章独立记忆），切回时自动恢复并清理已无副本的 ModelId。
    /// </summary>
    public bool TrySwitchActiveCrest(Player? owner, HornetCrestRelic? target)
    {
        if (!CanSwitchCrestNow || owner == null || target == null || !owner.Relics.Contains(this))
        {
            return false;
        }

        HornetCrestRelic? current = HornetCrestRules.GetActiveCrest(owner);
        if (current != null && !ReferenceEquals(current, target))
        {
            HornetCrestRules.ReplaceCrestDeckCards(owner, current, target);
        }

        ActiveCrestId = target.Id.Entry;
        InvalidateActiveCrestCache();
        HornetCrestRules.SyncPlayerCrestState(owner);
        return true;
    }
}
