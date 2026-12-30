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
/// - 承接大黄蜂全局战斗钩子：
///   1. 【织针】产丝（含重放）、猎手专注叠层（【织针】攻击与【蓄力斩】）、缚丝双倍专注消费、黄槽【织入】额外抽 1；
///   2. 穿盾受击底线：单段 20 上限 + 单敌单行动第 4 段起穿盾免疫；
///   3. 任意来源实际掉血 &gt; 0 清零猎手专注；
///   4. 白槽【织入】能量费 -1（最低 0）与灵丝费 -1（最低 1，经 RitsuLib 次级资源费用钩子统一作用于卡面角标/可打出判定/实际扣丝）；
///   5. 蓝槽【织入】：能力牌获得【固有】，技能/攻击牌获得【保留】；
/// - 战斗开始/结束重置灵丝、清理追踪计数并同步纹章状态与猎手专注 Power；
/// - 贴图优先 silksong_mod_relic_weaver_spindle.png，缺图时回退复用现有 silksong_mod_relic_hornet_starter_relic.png（零复制）。
/// </summary>
public class WeaverSpindle : ModRelicTemplate, IHornetProtectedRelic, IModRightClickableRelic, ISecondaryResourceHookListener
{
    private const string AssetFileStem = "silksong_mod_relic_weaver_spindle";

    /// <summary>玩家 NetId → 本回合是否打出过任意工具牌（红/蓝/黄，供【取消后摇】判定；回合初/战斗起止清空）。</summary>
    private static readonly Dictionary<ulong, bool> PlayedToolThisTurn = new();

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

    // 受击演出聚合标记：仅战斗内临时使用，绝不 [SavedProperty]；战斗起止时清零。
    private bool _inIncomingEnemyAttack;
    private bool _pendingHurtPresentation;

    private const float HurtPhysicalSfxGainOffsetDb = -2f;
    private const float HurtVoiceSfxGainOffsetDb = -4f;
    private const ulong HurtPresentationAudioThrottleMs = 80;
    private int _nextHurtVoiceIndex;
    private ulong _lastHurtPresentationAudioTicksMs;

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

    // ===== 全局战斗钩子 =====

    /// <summary>
    /// 出牌后结算：
    /// - 【织针】攻击牌获得 1 点灵丝（含重放；多段按牌计）；
    /// - 猎手纹章激活时，每打出 1 张【织针】攻击牌或【蓄力斩】专注 +1 并同步 Power；
    /// - 猎手缚丝赋予的“下张【织针】攻击或【蓄力斩】双倍专注倍率”在完整打出整张符合条件牌后消耗（跨回合保留）；
    /// - 黄槽【织入】牌额外抽 1 张牌。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null || cardPlay?.Card == null || cardPlay.Player != base.Owner)
        {
            return;
        }

        CardModel card = cardPlay.Card;
        if (card is HornetRedToolCard or HornetBlueToolCard or HornetYellowToolCard)
        {
            PlayedToolThisTurn[base.Owner.NetId] = true;
        }

        bool isNeedleAttack = card.Type == CardType.Attack && SilkKeywords.IsHornetNeedle(card);

        if (isNeedleAttack)
        {
            await SilkResource.GainSilk(base.Owner, SilkResource.NeedleAttackSilkGain, card);
        }

        if ((isNeedleAttack || card is HornetCrestChargeSlashCard)
            && HornetHunterFocusRules.GetActiveHunterCrest(base.Owner) != null)
        {
            await HornetHunterFocusRules.AddFocusHitAsync(base.Owner, card);
        }

        bool isFocusBoostedCard = isNeedleAttack || card is HornetCrestChargeSlashCard;
        if (isFocusBoostedCard
            && cardPlay.IsLastInSeries
            && HornetHunterFocusRules.IsDoubleFocusPending(base.Owner))
        {
            HornetHunterFocusRules.ConsumeDoubleFocus(base.Owner);
        }

        if (HornetCrestRules.IsCardWovenInColor(base.Owner, card, HornetSlotColor.Yellow))
        {
            await CardPileCmd.Draw(choiceContext, 1m, base.Owner);
        }
    }

    /// <summary>读取指定玩家本回合是否打出过任意工具牌（红/蓝/黄）。</summary>
    public static bool HasPlayedToolThisTurn(Player? player)
    {
        return player != null
               && PlayedToolThisTurn.TryGetValue(player.NetId, out bool played)
               && played;
    }

    /// <summary>玩家回合开始：清空本回合工具牌追踪。</summary>
    public override Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && base.Owner != null)
        {
            PlayedToolThisTurn.Remove(base.Owner.NetId);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 红槽【织入】洗牌自动装填 1 发：
    /// 反编译核实 <see cref="AbstractModel.AfterShuffle"/> 签名为 <c>(PlayerChoiceContext, Player shuffler)</c>，
    /// 由 <c>CardPileCmd.Shuffle</c> 在洗牌完成后经 <c>Hook.AfterShuffle</c> 分发。
    /// 每次该玩家洗牌时遍历手牌 / 抽牌堆 / 弃牌堆中已织入当前激活纹章红槽的
    /// <see cref="HornetRedToolCard"/>，各调用 <c>ReloadAmmo(1)</c>（不超过 <c>MaxAmmo</c>）。
    /// </summary>
    public override Task AfterShuffle(PlayerChoiceContext choiceContext, Player shuffler)
    {
        if (base.Owner == null
            || shuffler != base.Owner
            || !CombatManager.Instance.IsInProgress
            || base.Owner.Creature == null)
        {
            return Task.CompletedTask;
        }

        PlayerCombatState? combatState = base.Owner.PlayerCombatState;
        HornetCrestRelic? activeCrest = ResolveActiveCrestCached(base.Owner);
        if (combatState == null || activeCrest == null)
        {
            return Task.CompletedTask;
        }

        ReloadWovenRedToolsFromPile(base.Owner, activeCrest, combatState.Hand);
        ReloadWovenRedToolsFromPile(base.Owner, activeCrest, combatState.DrawPile);
        ReloadWovenRedToolsFromPile(base.Owner, activeCrest, combatState.DiscardPile);
        return Task.CompletedTask;
    }

    private static void ReloadWovenRedToolsFromPile(Player owner, HornetCrestRelic activeCrest, CardPile pile)
    {
        foreach (CardModel card in pile.Cards)
        {
            if (card is not HornetRedToolCard tool
                || !tool.IsMutable
                || tool.Owner != owner
                || !tool.AllowRedSlotShuffleReload
                || !activeCrest.IsModelWoven(HornetSlotColor.Red, card.Id.Entry))
            {
                continue;
            }

            if (tool.CurrentAmmo < tool.MaxAmmo)
            {
                tool.ReloadAmmo(1);
            }
        }
    }

    /// <summary>
    /// 全局铁律：所有红色工具造成的伤害不受力量（Strength）加成影响。
    /// 反编译核实：<c>ValueProp.Unpowered</c> 会使 <c>ValuePropExtensions.IsPoweredAttack()</c> 返回 false，
    /// 同时跳过力量、易伤与虚弱修正；为满足「不吃力量但正常与格挡/易伤结算」，
    /// 红色工具攻击牌使用 <c>ValueProp.Move</c>，在此钩子中精确抵消 <c>StrengthPower</c> 提供的加算值，
    /// 卡面伤害预览与实际结算共用同一 Hook，保持一致。
    /// </summary>
    public override decimal ModifyDamageAdditive(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (base.Owner?.Creature == null
            || dealer != base.Owner.Creature
            || !props.IsPoweredAttack()
            || cardSource is not HornetRedToolCard redTool
            || !redTool.IsMutable
            || redTool.Owner != base.Owner)
        {
            return 0m;
        }

        StrengthPower? strength = dealer.GetPower<StrengthPower>();
        if (strength == null || strength.Amount == 0)
        {
            return 0m;
        }

        // 加算类钩子按求和生效：返回力量加算的相反数即可精确抵消（负力量同样抵消）。
        return -strength.Amount;
    }

    /// <summary>
    /// 每次实际进入受击结算（非伤害预览）且目标为持有者时，清空上一段伤害的【生质护甲】吸收追踪，
    /// 防止上一击扣甲后下一击被完全格挡时残留旧记录误触发「失去生命」效果。
    /// </summary>
    public override decimal ModifyHpLostBeforeOsty(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        if (timing == DamagePreviewTiming.None
            && base.Owner?.Creature != null
            && ReferenceEquals(target, base.Owner.Creature))
        {
            HornetPlasmiumRules.ClearLastHitAbsorbed(target);
        }

        return amount;
    }

    /// <summary>
    /// 穿盾受击底线（纯只读，不修改任何状态）：
    /// 先正常结算格挡，仅对实际穿盾待扣生命值生效；
    /// 敌方攻击伤害中，该敌人本次行动已造成 3 段穿盾扣血后，第 4 段起返回 0（免疫）；
    /// 否则单段穿盾掉血至多 20 点。战斗外事件扣血不封顶。
    /// </summary>
    public override decimal ModifyHpLostAfterOstyLate(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        if (!CombatManager.Instance.IsInProgress
            || base.Owner?.Creature == null
            || target != base.Owner.Creature
            || amount <= 0m)
        {
            return amount;
        }

        if (HornetCombatRules.IsEnemyAttackDamage(dealer, props)
            && HornetCombatRules.GetEnemyUnblockedHitCount(base.Owner, dealer) >= HornetCombatRules.MaxEnemyUnblockedHitsPerMove)
        {
            return 0m;
        }

        return Math.Min(amount, HornetCombatRules.MaxUnblockedHpLossPerHit);
    }

    /// <summary>
    /// 整次敌方攻击开始（多段攻击仅在全部伤害前调用一次）：
    /// 当攻击发起者为敌方且目标集合包含本地织者纺锤持有者时，进入“敌方攻击中”状态并清空待播标记。
    /// </summary>
    public override Task BeforeAttack(AttackCommand command)
    {
        if (base.Owner?.Creature == null
            || command == null
            || command.Attacker == null
            || command.Attacker.Side == base.Owner.Creature.Side)
        {
            return Task.CompletedTask;
        }

        bool targetsOwner = ReferenceEquals(command.SingleTarget, base.Owner.Creature)
                            || command.TargetSide == base.Owner.Creature.Side
                            || (command.IsRandomlyTargeted
                                && command.Attacker.Side != base.Owner.Creature.Side);
        if (!targetsOwner)
        {
            return Task.CompletedTask;
        }

        _inIncomingEnemyAttack = true;
        _pendingHurtPresentation = false;
        return Task.CompletedTask;
    }

    /// <summary>
    /// 整次敌方攻击结束（全部多段伤害结算完成后调用一次）：
    /// 若本此次攻击中有任意一段实际掉血/扣生质护甲，则在最后一段结算完后仅播放 1 次受击动作与音效。
    /// </summary>
    public override Task AfterAttack(PlayerChoiceContext choiceContext, AttackCommand command)
    {
        if (!_inIncomingEnemyAttack
            || base.Owner?.Creature == null
            || command?.Attacker == null
            || command.Attacker.Side == base.Owner.Creature.Side)
        {
            return Task.CompletedTask;
        }

        _inIncomingEnemyAttack = false;
        if (!_pendingHurtPresentation)
        {
            return Task.CompletedTask;
        }

        _pendingHurtPresentation = false;
        Creature? ownerCreature = base.Owner?.Creature;
        if (ownerCreature != null
            && !ownerCreature.IsDead
            && !CombatManager.Instance.IsOverOrEnding)
        {
            PlayHornetHurtPresentation(ownerCreature);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 播放一次原版受击演出：受击动作 <c>hornet_hurt</c> + 真实 takeHit 物理音（hero_damage_less_harsh）
    /// + 按固定循环索引轮换的 1 条原版 Wound Hornet Voice 受击人声（纯表现层，不使用战斗随机数）。
    /// 极短间隔（80ms）内连续触发时允许动作重播，但物理音与人声成对节流，避免叠音破音。
    /// </summary>
    private void PlayHornetHurtPresentation(Creature target)
    {
        if (target == null
            || target.IsDead
            || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        ulong now = Godot.Time.GetTicksMsec();
        bool allowAudio = _lastHurtPresentationAudioTicksMs == 0
                          || now - _lastHurtPresentationAudioTicksMs >= HurtPresentationAudioThrottleMs;
        if (allowAudio)
        {
            _lastHurtPresentationAudioTicksMs = now;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            target,
            HornetCreatureVisuals.HurtAnimName,
            vfxName: null,
            sfxPath: allowAudio ? SilksongAssetPaths.HornetHurtSfx : null,
            fps: HornetCreatureVisuals.HurtAnimFps,
            loop: false,
            sfxGainOffsetDb: HurtPhysicalSfxGainOffsetDb);

        if (!allowAudio)
        {
            return;
        }

        string voicePath = NextHurtVoiceSfxPath();
        if (!string.IsNullOrEmpty(voicePath))
        {
            HornetCombatAudio.PlaySfxIfExists(voicePath, HurtVoiceSfxGainOffsetDb);
        }
    }

    private string NextHurtVoiceSfxPath()
    {
        string[] paths = SilksongAssetPaths.HornetHurtVoiceSfxPaths;
        if (paths.Length == 0)
        {
            return string.Empty;
        }

        int index = _nextHurtVoiceIndex % paths.Length;
        if (index < 0)
        {
            index = 0;
        }

        _nextHurtVoiceIndex = (index + 1) % paths.Length;
        return paths[index];
    }

    /// <summary>
    /// 实际受到伤害后：
    /// - 敌方攻击造成实际穿盾扣血，或本段由【生质护甲】吸收蓝血时登记 1 段穿盾计数；
    /// - 任意来源实际掉血（含【生质护甲】被扣除）立即清零猎手专注并移除可见 Power（无血量阈值）；
    ///   被格挡 / 【虚化】 / 【缓冲】完全抵消时不触发。
    /// </summary>
    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (base.Owner?.Creature == null
            || target != base.Owner.Creature
            || result == null
            || !HornetPlasmiumRules.DidLoseHpOrPlasmiumArmor(target, result))
        {
            return Task.CompletedTask;
        }

        // 受击演出聚合：敌方攻击（单段/多段）只标记待播，整次 AfterAttack 结束后统一播 1 次；
        // 非攻击掉血（自伤/中毒/荆棘等）立刻播 1 次。格挡/虚化/缓冲/弹反/裂痕面具完全抵消已在守卫处拦截。
        if (_inIncomingEnemyAttack && HornetCombatRules.IsEnemyAttackDamage(dealer, props))
        {
            _pendingHurtPresentation = true;
        }
        else if (!target.IsDead && !CombatManager.Instance.IsOverOrEnding)
        {
            PlayHornetHurtPresentation(target);
        }

        if (HornetCombatRules.IsEnemyAttackDamage(dealer, props))
        {
            HornetCombatRules.RecordEnemyUnblockedHit(base.Owner, dealer);
        }

        return HornetHunterFocusRules.HalveFocusAsync(base.Owner, cardSource);
    }

    /// <summary>白槽【织入】：战斗内能量消耗 -1（最低 0）。</summary>
    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (base.Owner == null
            || card == null
            || card.Owner != base.Owner
            || originalCost <= 0m)
        {
            return false;
        }

        HornetCrestRelic? activeCrest = ResolveActiveCrestCached(base.Owner);
        if (activeCrest == null || !activeCrest.IsModelWoven(HornetSlotColor.White, card.Id.Entry))
        {
            return false;
        }

        decimal reduced = Math.Max(0m, originalCost - 1m);
        if (reduced == originalCost)
        {
            return false;
        }

        modifiedCost = reduced;
        return true;
    }

    /// <summary>
    /// 白槽【织入】灵丝消耗 -1（最低 1），并与【蚤母卵】达标后的灵丝技能耗丝 -1 叠加（最低仍为 1）：
    /// 通过 RitsuLib <see cref="ISecondaryResourceHookListener.ModifySecondaryResourceCost"/> 统一接入次级资源费用计算，
    /// 卡面角标、可打出判定与实际扣丝三者一致。
    /// </summary>
    public decimal ModifySecondaryResourceCost(SecondaryResourceCostContext context, decimal cost)
    {
        if (base.Owner == null
            || context.Card == null
            || context.Definition == null
            || !string.Equals(context.Definition.Id, SilkResource.Id, StringComparison.Ordinal)
            || context.Player != base.Owner)
        {
            return cost;
        }

        // 【借我点丝】本回合免耗：所有固定灵丝消耗牌费用归 0（卡面角标 / 可打出校验 / 实际扣丝统一走此钩子）；
        // 明确排除 X 灵丝牌（编织者丝弹），其仍保持 X 并消耗全部灵丝。
        if (context.Card is not IHornetVariableSilkCostCard
            && HornetFreeSilkPower.IsActiveFor(base.Owner.Creature))
        {
            return 0m;
        }

        if (cost <= 1m)
        {
            return cost;
        }

        decimal reduced = cost;
        HornetCrestRelic? activeCrest = ResolveActiveCrestCached(base.Owner);
        if (activeCrest != null && activeCrest.IsModelWoven(HornetSlotColor.White, context.Card.Id.Entry))
        {
            reduced = Math.Max(1m, reduced - 1m);
        }

        // 【蚤母卵】：生命值达到阈值时，所有灵丝技能耗丝再 -1（最低 1），可与白槽减费叠加。
        if (reduced > 1m
            && HornetCrestRules.IsSilkSkillCard(context.Card)
            && HornetEggOfFlealiaPower.IsThresholdMet(base.Owner.Creature))
        {
            reduced = Math.Max(1m, reduced - 1m);
        }

        return reduced;
    }

    /// <summary>
    /// 任务诅咒牌【寄生诅咒】在手时的灵丝上限动态修正（RitsuLib <c>ModifyMaxSecondaryResource</c>）：
    /// 反编译 / RitsuLib 源码核实：<c>SecondaryResourceStateStore.GetMaxAmount</c> 每次查询上限都会经
    /// <c>SecondaryResourceHook.ModifyMaxAmount</c> 动态计算（不缓存），因此手牌中一旦包含
    /// <see cref="HornetParasiteCurse"/>，上限立即变为 3；该牌离手后手牌判定失效，上限立即恢复为原值（9 或延展值）。
    /// 同时因为灵丝定义 <c>ClampToMaxAmount = true</c>，在手期间任何获得 / 设置操作都会被自动夹紧到 3。
    /// </summary>
    public decimal ModifyMaxSecondaryResource(SecondaryResourceMaxContext context, decimal amount)
    {
        if (base.Owner == null
            || context.Player != base.Owner
            || context.Definition == null
            || !string.Equals(context.Definition.Id, SilkResource.Id, StringComparison.Ordinal))
        {
            return amount;
        }

        if (HornetParasiteCurse.IsInHand(base.Owner))
        {
            return Math.Min(amount, HornetParasiteCurse.SilkMaxWhileInHand);
        }

        // 【丝轴碎片】：位于寄生诅咒压制判断之后，持有且未融化时按已收集碎片数永久提高灵丝上限（每 2 个 +1，最高 +6）。
        amount += HornetSpoolFragmentRelic.GetBonusMaxSilk(base.Owner);

        // 【丝轴延展器】：在非寄生诅咒压制时累加灵丝上限（突破 9，最高由硬上限保护）。
        HornetSpoolExtenderPower? spoolExtender = base.Owner.Creature?.GetPower<HornetSpoolExtenderPower>();
        if (spoolExtender != null && spoolExtender.Amount > 0)
        {
            amount += spoolExtender.Amount;
        }

        return amount;
    }

    /// <summary>
    /// 抽牌后：
    /// - 当【寄生诅咒】抽入手牌时，若当前灵丝超过 3 点立即截断至 3，
    ///   并通知灵丝计数器刷新「当前/上限」显示（上限由 <see cref="ModifyMaxSecondaryResource"/> 动态计算）；
    /// - 转发【系丝】实例标签联动（<see cref="HornetSilkTiedRules.HandleCardDrawnAsync"/>）：
    ///   抽到已【系丝】卡牌时自动把其位于抽牌堆 / 弃牌堆的伙伴拽进手牌（带递归守卫）。
    /// </summary>
    public override async Task AfterCardDrawn(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw)
    {
        if (base.Owner == null
            || card == null
            || card.Owner != base.Owner
            || !CombatManager.Instance.IsInProgress)
        {
            return;
        }

        if (card is HornetParasiteCurse)
        {
            await ClampSilkAndRefreshAsync();
        }

        await HornetSilkTiedRules.HandleCardDrawnAsync(choiceContext, base.Owner, card);
    }

    /// <summary>
    /// 卡牌换堆后：当【寄生诅咒】进入手牌时截断超额灵丝；当其离开手牌（弃置、消耗、回合末清手、洗回或战斗结束清手）时，
    /// 上限已由动态钩子即时恢复，这里额外通知灵丝计数器立即刷新显示最大值（纯表现层）。
    /// </summary>
    public override async Task AfterCardChangedPiles(CardModel card, PileType oldPileType, AbstractModel? clonedBy)
    {
        if (base.Owner == null
            || card is not HornetParasiteCurse
            || card.Owner != base.Owner
            || !CombatManager.Instance.IsInProgress)
        {
            return;
        }

        bool touchedHand = oldPileType == PileType.Hand || card.Pile?.Type == PileType.Hand;
        if (!touchedHand)
        {
            return;
        }

        await ClampSilkAndRefreshAsync();
    }

    private async Task ClampSilkAndRefreshAsync()
    {
        if (base.Owner == null)
        {
            return;
        }

        await SecondaryResourceCmd.ClampToMax(base.Owner, SilkResource.Id, this);
        SilkResource.NotifyMaxAmountChanged(base.Owner);
    }

    /// <summary>蓝槽【织入】：能力牌获得【固有】，技能/攻击牌获得【保留】。</summary>
    public override bool TryModifyKeywordsInCombat(CardModel card, ISet<CardKeyword> keywords)
    {
        if (base.Owner == null
            || card == null
            || card.Owner != base.Owner)
        {
            return false;
        }

        if (!HornetCrestRules.IsCardWovenInColor(base.Owner, card, HornetSlotColor.Blue))
        {
            return false;
        }

        if (card.Type == CardType.Power)
        {
            return keywords.Add(CardKeyword.Innate);
        }

        if (card.Type is CardType.Skill or CardType.Attack)
        {
            return keywords.Add(CardKeyword.Retain);
        }

        return false;
    }

    /// <summary>
    /// 玩家回合结束时（敌方出手前）：驱动独立驻场随从【齿轮蜂】依次冲向随机存活敌人（确定性 RNG）结算伤害。
    /// 猎手双倍专注跨回合保留，不在回合结束时清理（仅在战斗开始/结束清理）。
    /// </summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player)
        {
            return;
        }

        if (base.Owner != null)
        {
            PlayedToolThisTurn.Remove(base.Owner.NetId);
            await HornetCogflyManager.ExecuteTurnEndAsync(choiceContext, base.Owner);
        }
    }

    /// <summary>战斗开始：重置灵丝、清理战斗追踪与常驻标记、同步纹章状态、按当前牌组轻预热动效并同步猎手专注 Power。</summary>
    public override async Task BeforeCombatStart()
    {
        InvalidateActiveCrestCache();
        _inIncomingEnemyAttack = false;
        _pendingHurtPresentation = false;
        _nextHurtVoiceIndex = 0;
        _lastHurtPresentationAudioTicksMs = 0;
        SilkResource.ResetSilk(base.Owner, this);
        HornetCombatRules.ClearCombatTracking(base.Owner);
        HornetHunterFocusRules.ClearTurnState(base.Owner);
        HornetSeafarerAttack.ResetCombatCounter(base.Owner);
        HornetThiefsMarkPower.ClearCombatGoldTracking(base.Owner);
        HornetCogflyManager.ClearForPlayer(base.Owner);
        HornetPlasmiumRules.ClearForPlayer(base.Owner);
        HornetSilkTiedRules.ClearForPlayer(base.Owner);
        SilksongMod.Vfx.HornetCombatVfx.ClearAllPersistentMarkers();
        if (base.Owner != null)
        {
            PlayedToolThisTurn.Remove(base.Owner.NetId);
        }

        HornetCrestRules.SyncPlayerCrestState(base.Owner);
        SilksongMod.Characters.HornetCreatureVisuals.PreloadForPlayerDeck(base.Owner);
        await HornetHunterFocusRules.SyncFocusPowerAsync(base.Owner);
    }

    /// <summary>战斗结束：清零灵丝、清理追踪计数与常驻标记、释放战斗静态资源缓存并同步纹章状态。</summary>
    public override Task AfterCombatEnd(CombatRoom room)
    {
        InvalidateActiveCrestCache();
        _inIncomingEnemyAttack = false;
        _pendingHurtPresentation = false;
        _nextHurtVoiceIndex = 0;
        _lastHurtPresentationAudioTicksMs = 0;
        HornetAbyssalDivePower.RestoreVisualFor(base.Owner?.Creature);
        SilkResource.ResetSilk(base.Owner, this);
        HornetCombatRules.ClearCombatTracking(base.Owner);
        HornetHunterFocusRules.ClearTurnState(base.Owner);
        HornetSeafarerAttack.ResetCombatCounter(base.Owner);
        HornetThiefsMarkPower.ClearCombatGoldTracking(base.Owner);
        HornetCogflyManager.ClearForPlayer(base.Owner);
        HornetCogflyManager.ReleaseCachedAssets();
        HornetPlasmiumRules.ClearForPlayer(base.Owner);
        HornetSilkTiedRules.ClearForPlayer(base.Owner);
        SilksongMod.Vfx.HornetCombatVfx.ReleaseCachedResources();
        SilksongMod.Characters.HornetCreatureVisuals.ReleaseCachedAssets();
        SilksongMod.Audio.HornetCombatAudio.ReleaseCachedStreams();
        SilksongMod.Patches.HornetCardVisuals.RefreshPollipTintsForPlayer(base.Owner);
        if (base.Owner != null)
        {
            PlayedToolThisTurn.Remove(base.Owner.NetId);
        }

        HornetCrestRules.SyncPlayerCrestState(base.Owner);
        TryGrantBossCrestReward(room);
        TryGrantBossMemoryLocketReward(room);
        TryGrantFirstCombatTwistedBudReward(room);
        TryGrantPostCombatCollectionRewards(room);
        return Task.CompletedTask;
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
