using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Pools;
using STS2RitsuLib.Combat.HandSize;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂初始遗物「大黄蜂遗物」（暂定名）。
/// 当前阶段承载的全局规则：
/// - 【佩戴】期望清单强制对账（<see cref="HornetWornRules"/>）：初始 6 张牌（含临时形态「冲刺攻击」）
///   永久带有【佩戴】；战斗开始时全部【佩戴】牌直接置入手牌（不占用第一回合常规抽牌）；
///   战斗中任意时刻缺失（打出、耗尽、强制弃牌、外部变形、Boss 删牌/偷牌等）都会被事件驱动对账拉回原实例或按原型重建；
///   回合结束由 ShouldRetainThisTurn 补丁原生留手（不再叠加原版【保留】关键词）；
///   若【佩戴】牌回手时手牌已达 14 张上限，将手牌中「最后获得的非【佩戴】牌」送回抽牌堆顶端。
/// - 冲刺形态：下一张打出的牌不是「冲刺攻击」或回合结束时，将手牌中的「冲刺攻击」还原为「攻击」。
/// - 灵丝系统：使用 RitsuLib 次级战斗资源（<see cref="SilkResource"/>）独立存储，初始 0、上限 9、无回合开始保底回丝；
///   每打出 1 张【织针攻击】卡牌，通过 <see cref="AfterCardPlayed"/> 回复 1 点灵丝（不超过 9）；
///   「蓄力攻击」打出当回合不回丝，改由延后结算的命中次数触发回丝。
/// - 手牌上限：持有本遗物的玩家手牌上限突破至 14 张（通过 RitsuLib 的 <see cref="IMaxHandSizeModifier"/>
///   按玩家计算，不影响其他原版角色与联机队友）。
/// - 卡池锁定：持有本遗物的玩家只能获得 HornetCardPool 内的卡牌（诅咒牌 Curse、状态牌 Status 除外），
///   通过奖励选项钩子与补丁（Patches/HornetCardPoolLockPatches.cs）双层拦截。
/// 纹章切换留待后续阶段接入。
/// </summary>
public sealed class HornetStarterRelic : ModRelicTemplate, IMaxHandSizeModifier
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
    /// 当前激活的纹章类型，默认指向游戏开局自带的【猎手纹章】。
    /// 后续纹章系统统一读写此状态字段（并接入存档持久化与联机同步），本轮仅作占位。
    /// </summary>
    public Type ActiveCrestType { get; private set; } = typeof(HunterCrest);

    // ===== 【佩戴】期望清单强制对账 / 留手 / 满手牌挤出 =====

    /// <summary>
    /// 战斗开始：NCombatRoom / NPlayerHand 与抽牌堆初始化完成后（Hook.BeforeCombatStart），
    /// 初始化本场【佩戴】台账并把抽牌堆中所有【佩戴】牌直接置入手牌，不占用第一回合常规抽牌数量。
    /// </summary>
    public override async Task BeforeCombatStart()
    {
        if (base.Owner?.PlayerCombatState != null)
        {
            await HornetWornRules.DeliverWornCardsToHandAtCombatStartAsync(base.Owner);
        }
    }

    /// <summary>回合开始（抽牌前）强制对账：确保所有【佩戴】牌已在手牌中。</summary>
    public override async Task BeforeHandDraw(Player player, PlayerChoiceContext choiceContext, ICombatState combatState)
    {
        if (player != base.Owner)
        {
            return;
        }

        await HornetWornRules.ReconcileWornCardsAsync(player);
    }

    /// <summary>
    /// 下一张打出的牌不是「冲刺攻击」时，立刻将手牌中的「冲刺攻击」还原回「攻击」。
    /// </summary>
    public override async Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay.Player != base.Owner || cardPlay.Card is HornetDashAttack)
        {
            return;
        }

        await HornetHandRules.RestoreAttackForm(base.Owner);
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

        await HornetHandRules.RestoreAttackForm(base.Owner);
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
            && HornetWornRules.IsWorn(card)
            && cardLocation.pileType is PileType.Discard or PileType.Exhaust)
        {
            return new CardLocation(base.Owner, PileType.Hand, CardPilePosition.Bottom);
        }

        return cardLocation;
    }

    // ===== 灵丝系统（阶段二 · RitsuLib 次级战斗资源）=====

    /// <summary>
    /// 出牌后结算：
    /// - 【织针攻击】回 1 灵丝（「蓄力攻击」打出当回合不回丝，改由延后结算命中时回丝）；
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

        if (SilkKeywords.IsNeedleAttack(cardPlay.Card) && cardPlay.Card is not HornetChargeAttack)
        {
            await SilkResource.GainSilk(base.Owner, SilkResource.NeedleAttackSilkGain, this);
        }

        if (cardPlay.Player == base.Owner
            && HornetWornRules.IsWorn(cardPlay.Card)
            && !CombatManager.Instance.IsOverOrEnding)
        {
            await HornetWornRules.EnsureHandRoomForWornAsync(base.Owner);
        }

        if (cardPlay.Player == base.Owner && !CombatManager.Instance.IsOverOrEnding)
        {
            await HornetWornRules.ReconcileWornCardsAsync(base.Owner);
        }
    }

    // ===== 【佩戴】事件驱动强制对账触发点 =====

    /// <summary>抽牌后（含起手抽牌逐张完成时）触发对账；整个起手抽完后的额外对账由 AfterPlayerTurnStart 收尾。</summary>
    public override async Task AfterCardDrawn(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw)
    {
        if (!fromHandDraw || card?.Owner != base.Owner)
        {
            return;
        }

        await HornetWornRules.ReconcileWornCardsAsync(base.Owner);
    }

    /// <summary>回合开始（SetupPlayerTurn 抽完起手牌后）触发对账。</summary>
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != base.Owner)
        {
            return;
        }

        await HornetWornRules.ReconcileWornCardsAsync(player);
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

        await HornetWornRules.ReconcileWornCardsAsync(base.Owner);
    }

    /// <summary>
    /// 牌堆变更监听（替代 CardPileCmd.Add / RemoveFromCombat 等异步命令无法可靠 Postfix 的问题）：
    /// - 【佩戴】牌进入 Hand / Play：同步台账活跃实例（含 攻击 ↔ 冲刺攻击 映射）；
    /// - 【佩戴】牌落入其他牌堆或被移出战斗（Pile 为空，如 Boss 强制删牌/偷牌）：立即强制对账。
    /// </summary>
    public override async Task AfterCardChangedPiles(CardModel card, PileType oldPileType, AbstractModel? clonedBy)
    {
        if (card == null || card.Owner != base.Owner || !HornetWornRules.IsWorn(card))
        {
            return;
        }

        PileType? pileType = card.Pile?.Type;
        if (pileType is PileType.Hand or PileType.Play)
        {
            HornetWornRules.NotifyWornCardInActivePile(base.Owner, card);
            return;
        }

        await HornetWornRules.ReconcileWornCardsAsync(base.Owner);
    }

    /// <summary>【佩戴】牌被消耗后立即对账拉回手牌（对应 CardCmd.Exhaust 链路）。</summary>
    public override async Task AfterCardExhausted(
        PlayerChoiceContext choiceContext,
        CardModel card,
        bool causedByEthereal)
    {
        if (card?.Owner != base.Owner || !HornetWornRules.IsWorn(card))
        {
            return;
        }

        await HornetWornRules.ReconcileWornCardsAsync(base.Owner);
    }

    /// <summary>【佩戴】牌被强制弃置后立即对账拉回手牌（对应 CardCmd.Discard 链路）。</summary>
    public override async Task AfterCardDiscarded(PlayerChoiceContext choiceContext, CardModel card)
    {
        if (card?.Owner != base.Owner || !HornetWornRules.IsWorn(card))
        {
            return;
        }

        await HornetWornRules.ReconcileWornCardsAsync(base.Owner);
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

        return currentMaxHandSize + (SilkResource.HornetMaxHandSize - SilkResource.VanillaMaxHandSize);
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

        return options.WithCardPools([ModelDb.CardPool<HornetCardPool>()]);
    }

    /// <summary>
    /// 奖励选项最终兜底：移除任何不属于 HornetCardPool 且非 Curse/Status 的奖励卡牌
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

        int removed = cardRewardOptions.RemoveAll(result => result.Card == null || !SilkResource.IsCardAllowedForHornet(result.Card));
        return removed > 0;
    }

    /// <summary>后期阶段不再额外修正手牌上限。</summary>
    public int ModifyMaxHandSizeLate(Player player, int currentMaxHandSize)
    {
        return currentMaxHandSize;
    }

    // ===== 扩展口：非战斗点击切换纹章 =====
    // 按设计总纲：仅在非战斗时间点击本遗物即可切换纹章，战斗中没有任何更换手段。
    // 已核对 RitsuLib 0.6.24 能力：提供 IModRightClickableRelic（右键 / 手柄取消键触发的同步交互），
    // 后续接入步骤：
    //   1. 让本类实现 IModRightClickableRelic，或在 Initialize 中用 RitsuLibFramework.RegisterRightClick 注册绑定；
    //   2. 在 CanExecuteRightClick 中用 !CombatManager.Instance.IsInProgress 拦截战斗内点击；
    //   3. 在 OnRightClick 中调用 TrySwitchActiveCrest，并同步刷新遗物状态与联机端。
    // 本轮暂不挂接任何点击事件，也不编写会抛错/空转的报错逻辑，保证骨架可安全运行。

    /// <summary>当前是否处于允许切换纹章的非战斗状态。</summary>
    public bool CanSwitchCrestNow => !CombatManager.Instance.IsInProgress;

    /// <summary>
    /// 纹章切换扩展口：仅在非战斗状态下校验纹章类型并更新 <see cref="ActiveCrestType"/>。
    /// 后续阶段补全“持有对应纹章遗物校验、遗物状态刷新与联机同步”。
    /// </summary>
    public bool TrySwitchActiveCrest(Type crestType)
    {
        if (!CanSwitchCrestNow
            || !typeof(RelicModel).IsAssignableFrom(crestType)
            || crestType == typeof(HornetStarterRelic))
        {
            return false;
        }

        ActiveCrestType = crestType;
        return true;
    }
}
