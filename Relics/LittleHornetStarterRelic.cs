using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Pools;
using SilksongMod.UI;
using STS2RitsuLib.Combat.HandSize;
using STS2RitsuLib.Interactions.RightClick;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂初始遗物「大黄蜂遗物」（暂定名，不可丢失/不可替换）：
/// - 【佩戴】期望清单强制对账（<see cref="LittleHornetWornRules"/>）：初始 6 张牌（含「冲刺攻击」「蓄力攻击」临时形态）
///   永久带有【佩戴】；战斗开始时全部【佩戴】牌直接置入手牌（不占用第一回合常规抽牌）；
///   战斗中任意时刻缺失都会被事件驱动对账拉回原实例或按原型重建；
///   回合结束由 ShouldRetainThisTurn 补丁原生留手；
///   若【佩戴】牌回手时手牌已达 14 张上限，将手牌中「最后获得的非【佩戴】牌」送回抽牌堆顶端。
/// - 形态还原：下一张打出的牌不是「冲刺攻击」或回合结束时，将手牌中的「冲刺攻击」还原为「攻击」；
///   「蓄力 ↔ 蓄力攻击」由 <see cref="ChargingPower"/> 与 <see cref="LittleHornetChargeRules"/> 管理。
/// - 灵丝系统：使用 RitsuLib 次级战斗资源（<see cref="SilkResource"/>）独立存储，初始 0、上限 9、无回合开始保底回丝；
///   每张【织针攻击】按实际命中结算段数回复灵丝（由 LittleHornetRules.ExecuteNeedleAttackAsync 统一结算），
///   每场战斗结束与开始时清零重置。
/// - 手牌上限：持有本遗物的玩家手牌上限突破至 14 张（通过 RitsuLib 的 <see cref="IMaxHandSizeModifier"/>
///   按玩家计算，不影响其他原版角色与联机队友）。
/// - 卡池锁定与牌组唯一性：持有本遗物的玩家只能获得 LittleHornetCardPool 内且牌组中尚不存在的非 Token 卡牌
///   （诅咒牌 Curse、状态牌 Status 除外），通过奖励选项钩子与补丁（Patches/HornetCardPoolLockPatches.cs）多层拦截。
/// - 纹章管理：非战斗时间右键点击本遗物打开「纹章切换与四色插槽管理」弹窗（战斗与事件战斗中严格禁止）。
/// </summary>
public sealed class LittleHornetStarterRelic : ModRelicTemplate, IMaxHandSizeModifier, ILittleHornetProtectedRelic, IModRightClickableRelic
{
    /// <summary>
    /// 对应 ModelId：SILKSONG_MOD_RELIC_HORNET_STARTER_RELIC；资源文件名使用其全小写形式。
    /// </summary>
    private const string AssetFileStem = "silksong_mod_relic_hornet_starter_relic";

    public override RelicRarity Rarity => RelicRarity.Starter;

    /// <summary>
    /// 目标贴图路径：
    /// 主图/大图 res://silksong_mod/images/relics/silksong_mod_relic_hornet_starter_relic.png（256×256）
    /// 轮廓图   res://silksong_mod/images/relics/silksong_mod_relic_hornet_starter_relic_outline.png（256×256）
    /// 未放置真图时通过 ExistsOrPlaceholder 自动回退原版燃烧之血占位资源，避免加载报错。
    /// </summary>
    public override RelicAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicOutlineTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicIconOutlinePlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicBigIconPlaceholder));

    /// <summary>
    /// [SavedProperty] 当前激活纹章遗物的 ModelId Entry。
    /// 空字符串表示初始默认【猎手纹章】；切换纹章时写入对应纹章遗物的 Id.Entry 并随存档持久化。
    /// </summary>
    [SavedProperty]
    public string ActiveCrestId { get; set; } = string.Empty;

    /// <summary>
    /// 当前激活的纹章类型：优先按 <see cref="ActiveCrestId"/> 在玩家持有的纹章遗物中解析；
    /// 未设置或无效时回退为开局默认的【猎手纹章】。
    /// </summary>
    public Type ActiveCrestType
    {
        get
        {
            if (string.IsNullOrEmpty(ActiveCrestId) || !base.IsMutable)
            {
                return typeof(HunterCrest);
            }

            Player? owner = base.Owner;
            if (owner != null)
            {
                foreach (RelicModel relic in owner.Relics)
                {
                    if (relic is LittleHornetCrestRelic && string.Equals(relic.Id.Entry, ActiveCrestId, StringComparison.Ordinal))
                    {
                        return relic.GetType();
                    }
                }
            }

            return typeof(HunterCrest);
        }
    }

    // ===== 【佩戴】期望清单强制对账 / 留手 / 满手牌挤出 =====

    /// <summary>
    /// 战斗开始：NCombatRoom / NPlayerHand 与抽牌堆初始化完成后（Hook.BeforeCombatStart），
    /// 先同步纹章状态与【佩戴】关键词，再初始化本场【佩戴】台账并把抽牌堆中所有【佩戴】牌直接置入手牌，
    /// 不占用第一回合常规抽牌数量。
    /// </summary>
    public override async Task BeforeCombatStart()
    {
        if (base.Owner == null)
        {
            return;
        }

        LittleHornetCrestRules.SyncPlayerCrestState(base.Owner);
        SilkResource.ResetSilk(base.Owner, this);
        HunterFocusRules.ResetParryTracking();
        // 阶段 A 六身位空间系统初始化：大黄蜂 1 号位默认朝右；所有初始敌人默认朝左。
        await LittleHornetSpatialRules.InitializeCombatSpatialStateAsync(base.Owner);
        // 阶段 B：将猎手纹章持久化的跨战斗专注同步为战斗可见 Power。
        await HunterFocusRules.SyncFocusPowerAsync(base.Owner);
        if (base.Owner.PlayerCombatState != null)
        {
            await LittleHornetWornRules.DeliverWornCardsToHandAtCombatStartAsync(base.Owner);
        }
    }

    // ===== 阶段 A：六身位空间系统 / 朝向 / 受击融合结算 =====

    /// <summary>
    /// 战斗中新召唤/新增敌人：继承当前场上其他存活敌人的朝向；若无其他存活敌人则默认面向大黄蜂。
    /// 不联动修改已有敌人朝向（避免破坏绕背状态）。
    /// </summary>
    public override Task AfterCreatureAddedToCombat(Creature creature)
    {
        if (base.Owner == null || creature == null)
        {
            return Task.CompletedTask;
        }

        return LittleHornetSpatialRules.OnCreatureAddedToCombatAsync(base.Owner, creature);
    }

    /// <summary>
    /// 敌人攻击指令（含全部段数）结束后的攻后转身与全场同步：仅攻击意图（Attack / DeathBlow）触发，
    /// 所有存活敌人同步转向面向大黄蜂。
    /// </summary>
    public override Task AfterAttack(PlayerChoiceContext choiceContext, AttackCommand command)
    {
        if (base.Owner == null || command?.Attacker == null || command.Attacker.Side != CombatSide.Enemy)
        {
            return Task.CompletedTask;
        }

        return LittleHornetSpatialRules.OnEnemyAttackCompletedAsync(base.Owner, command);
    }

    /// <summary>
    /// 大黄蜂受到伤害后的统一处理：
    /// - 专注清零：单次受到 ≥10 点生命伤害（任意来源，含碰撞）立即清零猎手专注；
    /// - 受击转向：仅受到敌人攻击伤害时，若背对中线敌人则自动转向面向敌人（碰撞/状态牌等不触发转向）。
    /// </summary>
    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (base.Owner?.Creature == null || target != base.Owner.Creature || result == null)
        {
            return;
        }

        if (result.UnblockedDamage >= HunterFocusRules.FocusResetDamageThreshold)
        {
            await HunterFocusRules.ResetFocusAsync(base.Owner);
        }

        if (dealer == null
            || dealer.Side != CombatSide.Enemy
            || !props.IsPoweredAttack()
            || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        await LittleHornetSpatialRules.TurnLittleHornetToFaceEnemiesIfNeededAsync(base.Owner);
    }

    /// <summary>回合开始（抽牌前）强制对账：确保所有【佩戴】牌已在手牌中。</summary>
    public override async Task BeforeHandDraw(Player player, PlayerChoiceContext choiceContext, ICombatState combatState)
    {
        if (player != base.Owner)
        {
            return;
        }

        await LittleHornetWornRules.ReconcileWornCardsAsync(player);
    }

    /// <summary>
    /// 下一张打出的牌不是「冲刺攻击」时，立刻将手牌中的「冲刺攻击」还原回「攻击」。
    /// </summary>
    public override async Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay.Player != base.Owner || cardPlay.Card is LittleHornetCrestDashAttackCard)
        {
            return;
        }

        await LittleHornetHandRules.RestoreAttackForm(base.Owner);
    }

    /// <summary>
    /// 回合结束弃牌前：将尚未打出的「冲刺攻击」还原回「攻击」（随后由【佩戴】原生留手）。
    /// </summary>
    public override async Task BeforeFlush(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != base.Owner)
        {
            return;
        }

        await LittleHornetHandRules.RestoreAttackForm(base.Owner);
    }

    /// <summary>
    /// 初始牌（及预留【佩戴】牌）打出后的去向改为手牌（覆盖原版 Discard / Exhaust）。
    /// </summary>
    public override CardLocation ModifyCardPlayResultLocation(
        CardModel card,
        bool isAutoPlay,
        ResourceInfo resources,
        CardLocation cardLocation)
    {
        if (card != null
            && card.Owner == base.Owner
            && cardLocation.player == base.Owner
            && LittleHornetWornRules.IsWorn(card)
            && cardLocation.pileType is PileType.Discard or PileType.Exhaust)
        {
            return new CardLocation(base.Owner, PileType.Hand, CardPilePosition.Bottom);
        }

        return cardLocation;
    }

    // ===== 灵丝系统（阶段二 · RitsuLib 次级战斗资源）=====

    /// <summary>
    /// 出牌后结算：
    /// - 【织针攻击】的灵丝回复已改为在伤害实际命中结算时逐段由
    ///   <see cref="LittleHornetRules.ExecuteNeedleAttackAsync"/> 结算（含被完全格挡、0 血情况）；
    /// - 【佩戴】牌回手前检查手牌是否达到 14 张上限，若已满则把最后获得的非【佩戴】牌送回抽牌堆顶；
    /// - 出牌结束后触发一次强制对账，补回任何缺失的【佩戴】槽位。
    /// 所有客户端按相同出牌顺序执行，灵丝变更经 SecondaryResourceCmd 记录到 RitsuLib 战斗历史，联机确定性安全。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner?.Creature != base.Owner.Creature)
        {
            return;
        }

        if (cardPlay.Player == base.Owner
            && LittleHornetWornRules.IsWorn(cardPlay.Card)
            && !CombatManager.Instance.IsOverOrEnding)
        {
            await LittleHornetWornRules.EnsureHandRoomForWornAsync(base.Owner);
        }

        if (cardPlay.Player == base.Owner && !CombatManager.Instance.IsOverOrEnding)
        {
            await LittleHornetWornRules.ReconcileWornCardsAsync(base.Owner);
        }
    }

    /// <summary>战斗结束时清零灵丝（每场战斗独立，不跨战斗保留）并清理空间系统与拼刀临时计数。</summary>
    public override Task AfterCombatEnd(CombatRoom room)
    {
        SilkResource.ResetSilk(base.Owner, this);
        LittleHornetSpatialRules.ClearCombatTracking();
        HunterFocusRules.ResetParryTracking();
        return Task.CompletedTask;
    }

    // ===== 【佩戴】事件驱动强制对账触发点 =====

    /// <summary>抽牌后（含起手抽牌逐张完成时）触发对账；整个起手抽完后的额外对账由 AfterPlayerTurnStart 收尾。</summary>
    public override async Task AfterCardDrawn(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw)
    {
        if (!fromHandDraw || card?.Owner != base.Owner)
        {
            return;
        }

        await LittleHornetWornRules.ReconcileWornCardsAsync(base.Owner);
    }

    /// <summary>回合开始（SetupPlayerTurn 抽完起手牌后）触发对账。</summary>
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != base.Owner)
        {
            return;
        }

        await LittleHornetWornRules.ReconcileWornCardsAsync(player);
    }

    /// <summary>玩家回合结束阶段（怪物行动前）触发对账，确保【佩戴】牌全部留在手牌。</summary>
    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player
            || participants == null
            || !participants.Contains(base.Owner.Creature))
        {
            return;
        }

        await LittleHornetWornRules.ReconcileWornCardsAsync(base.Owner);
        // 玩家回合结束（怪物行动前）：若大黄蜂背对敌人则自动转向面向敌人。
        if (!base.Owner.Creature.IsDead)
        {
            await LittleHornetSpatialRules.OnPlayerTurnEndAsync(base.Owner);
        }
    }

    /// <summary>
    /// 敌方回合结束：恢复本回合内因拼刀实际失去的全部力量，并清空拼刀临时追踪（不显示额外过渡 Buff）。
    /// </summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Enemy)
        {
            return;
        }

        await HunterFocusRules.RestoreParryStrengthAsync(choiceContext, side, participants);
    }

    /// <summary>
    /// 牌堆变更监听（替代 CardPileCmd.Add / RemoveFromCombat 等异步命令无法可靠 Postfix 的问题）：
    /// - 【佩戴】牌进入 Hand / Play：同步台账活跃实例（含 攻击 ↔ 冲刺攻击 映射）；
    /// - 【佩戴】牌落入其他牌堆或被移出战斗（Pile 为空，如 Boss 强制删牌/偷牌）：立即强制对账。
    /// </summary>
    public override async Task AfterCardChangedPiles(CardModel card, PileType oldPileType, AbstractModel? clonedBy)
    {
        if (card == null || card.Owner != base.Owner || !LittleHornetWornRules.IsWorn(card))
        {
            return;
        }

        PileType? pileType = card.Pile?.Type;
        if (pileType is PileType.Hand or PileType.Play)
        {
            LittleHornetWornRules.NotifyWornCardInActivePile(base.Owner, card);
            return;
        }

        await LittleHornetWornRules.ReconcileWornCardsAsync(base.Owner);
    }

    /// <summary>【佩戴】牌被消耗后立即对账拉回手牌（对应 CardCmd.Exhaust 链路）。</summary>
    public override async Task AfterCardExhausted(
        PlayerChoiceContext choiceContext,
        CardModel card,
        bool causedByEthereal)
    {
        if (card?.Owner != base.Owner || !LittleHornetWornRules.IsWorn(card))
        {
            return;
        }

        await LittleHornetWornRules.ReconcileWornCardsAsync(base.Owner);
    }

    /// <summary>【佩戴】牌被强制弃置后立即对账拉回手牌（对应 CardCmd.Discard 链路）。</summary>
    public override async Task AfterCardDiscarded(PlayerChoiceContext choiceContext, CardModel card)
    {
        if (card?.Owner != base.Owner || !LittleHornetWornRules.IsWorn(card))
        {
            return;
        }

        await LittleHornetWornRules.ReconcileWornCardsAsync(base.Owner);
    }

    // ===== 手牌上限突破至 14 张（阶段二）=====

    /// <summary>
    /// RitsuLib 手牌上限修改器：仅对本遗物持有者增加 (14 - 10) = 4 张手牌上限，
    /// 其他原版角色与联机队友仍按原版/各自修正计算。
    /// </summary>
    public int ModifyMaxHandSize(Player player, int currentMaxHandSize)
    {
        if (player != base.Owner)
        {
            return currentMaxHandSize;
        }

        return currentMaxHandSize + (SilkResource.LittleHornetMaxHandSize - SilkResource.VanillaMaxHandSize);
    }

    // ===== 卡池锁定（阶段二）=====

    /// <summary>
    /// 上游过滤（Late 阶段，晚于棱镜碎片/CharacterCards 等早期修改器）：
    /// 将本遗物持有者的卡牌奖励候选池强制限定为 HornetCardPool（即使持有棱镜碎片或特殊修饰符）。
    /// 保留原有 CardPoolFilter（例如按稀有度/类型过滤）。
    /// </summary>
    public override CardCreationOptions ModifyCardRewardCreationOptionsLate(Player player, CardCreationOptions options)
    {
        if (player != base.Owner)
        {
            return options;
        }

        return options.WithCardPools([ModelDb.CardPool<LittleHornetCardPool>()]);
    }

    /// <summary>
    /// 奖励选项最终兜底：移除任何不属于 LittleHornetCardPool 且非 Curse/Status 的奖励卡牌
    /// （防止其他遗物/修饰符在后期向奖励列表中注入他池卡牌）。
    /// </summary>
    public override bool TryModifyCardRewardOptionsLate(
        Player player,
        List<CardCreationResult> cardRewardOptions,
        CardCreationOptions creationOptions)
    {
        if (player != base.Owner || cardRewardOptions.Count == 0)
        {
            return false;
        }

        int removed = cardRewardOptions.RemoveAll(result =>
            result.Card == null || !SilkResource.IsCardGeneratableForLittleHornet(player, result.Card));
        return removed > 0;
    }

    /// <summary>后期阶段不再额外修正手牌上限。</summary>
    public int ModifyMaxHandSizeLate(Player player, int currentMaxHandSize)
    {
        return currentMaxHandSize;
    }

    // ===== 纹章切换与非战斗右键菜单 =====

    /// <summary>当前是否处于允许切换纹章/装卸插槽的非战斗状态（战斗与事件战斗中恒为 false）。</summary>
    public bool CanSwitchCrestNow => !CombatManager.Instance.IsInProgress;

    /// <summary>
    /// 右键本地快速筛选：仅本遗物响应。战斗中给出轻提示并返回 false（不打开菜单、不抛异常）。
    /// </summary>
    public bool CanHandleRightClickLocal(ModRightClickContext context)
    {
        if (!ReferenceEquals(context.Model, this))
        {
            return false;
        }

        if (CombatManager.Instance.IsInProgress)
        {
            LittleHornetCrestMenu.ShowCombatBlockedToast();
            return false;
        }

        return true;
    }

    /// <summary>右键同步执行前校验：非战斗时间且属于大黄蜂玩家。</summary>
    public bool CanExecuteRightClick(ModRightClickExecutionContext context)
    {
        return !CombatManager.Instance.IsInProgress
               && context.Player != null
               && LittleHornetRules.IsLittleHornetPlayer(context.Player);
    }

    /// <summary>右键点击：仅在本地玩家端打开「纹章切换与四色插槽管理」弹窗。</summary>
    public Task OnRightClick(ModRightClickExecutionContext context)
    {
        if (context.Player == null
            || !LocalContext.IsMe(context.Player)
            || CombatManager.Instance.IsInProgress)
        {
            return Task.CompletedTask;
        }

        LittleHornetCrestMenu.Open(context.Player);
        return Task.CompletedTask;
    }

    /// <summary>
    /// 切换激活纹章（仅非战斗时间；需已持有目标纹章遗物）。
    /// 从当前纹章切换到另一纹章时自动卸下旧纹章全部槽位卡牌（解除【佩戴】）；切换到当前纹章自身仅刷新状态，
    /// 不卸下卡牌（供「猎手 → 猎手」重新装卸槽位）。
    /// </summary>
    public bool TrySwitchActiveCrest(Type crestType)
    {
        if (!CanSwitchCrestNow || base.Owner == null || !typeof(LittleHornetCrestRelic).IsAssignableFrom(crestType))
        {
            return false;
        }

        return TrySwitchActiveCrest(base.Owner, crestType);
    }

    /// <summary>切换激活纹章到指定遗物实例。</summary>
    public bool TrySwitchActiveCrest(Player owner, LittleHornetCrestRelic target)
    {
        return target != null && TrySwitchActiveCrest(owner, target.GetType());
    }

    private bool TrySwitchActiveCrest(Player owner, Type crestType)
    {
        if (!CanSwitchCrestNow || owner == null || !owner.Relics.Contains(this))
        {
            return false;
        }

        LittleHornetCrestRelic? target = null;
        LittleHornetCrestRelic? current = null;
        foreach (RelicModel relic in owner.Relics)
        {
            if (relic is not LittleHornetCrestRelic crest)
            {
                continue;
            }

            if (crest.GetType() == crestType)
            {
                target = crest;
            }

            if (crest.GetType() == ActiveCrestType)
            {
                current = crest;
            }
        }

        if (target == null)
        {
            return false;
        }

        if (current != null && !ReferenceEquals(current, target))
        {
            // 切换纹章：自动卸下旧纹章槽位全部卡牌，解除【佩戴】；
            // 并在内部白名单守卫内同步替换牌组中的 3 张核心专属牌（攻击 / 下劈 / 缚丝）。
            current.UnequipAll(owner);
            LittleHornetCrestRules.ReplaceCrestCoreDeckCards(owner, current, target);
        }

        ActiveCrestId = target.Id.Entry;
        LittleHornetCrestRules.SyncPlayerCrestState(owner);
        return true;
    }
}
