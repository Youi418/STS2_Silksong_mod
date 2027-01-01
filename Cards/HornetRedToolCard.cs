using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂（Hornet）红卡池「红色工具」统一抽象基类：
/// - 实现 <see cref="IHornetSlotCard"/>（<see cref="SlotColor"/> 固定为红）与 <see cref="IHornetAmmoToolCard"/>，
///   天然可织入红槽并与建筑师缚丝补弹/拉回手牌零耦合联动；
/// - 【弹药 / 空匣】机制（反编译核实 <c>CardModel.IsPlayable</c> 为 virtual 且被 <c>CanPlay</c> 计入
///   <c>UnplayableReason.BlockedByCardLogic</c>；<c>CardPile.Cards</c> 正常循环且不消耗、不占手牌上限）：
///   1. 子类声明 <see cref="BaseAmmo"/> 与 <see cref="UpgradeAmmoDelta"/>；
///   2. <see cref="MaxAmmo"/> = 基础弹药（含升级增量）+ 已织入当前激活纹章红槽时的 +1；
///   3. 战斗内按 <c>ICombatState</c> 实例延迟初始化为 <see cref="MaxAmmo"/>（战斗外预览显示 <see cref="MaxAmmo"/>）；
///   4. 每次打出结算完毕消耗 1 发弹药，<see cref="CurrentAmmo"/> 归零后 <see cref="IsPlayable"/> 为 false（空匣）；
///   5. 卡面通过自定义 <see cref="DynamicVar"/> 动态显示 <c>{Ammo}/{MaxAmmo}</c>；
/// - 弧爪/曲镰回手：覆写 <see cref="ReturnsToHandWhileAmmoRemains"/> 即可在 <see cref="AfterCardPlayed"/> 中
///   于引擎默认归堆（<c>OnPlayWrapper</c> 在 <c>Hook.AfterCardPlayed</c> 之后才把 Play 堆卡牌送入结果堆）之前
///   将仍在 Play 堆的本牌拉回手牌，并受每回合 2 次配额限制（以 <c>PlayerCombatState.TurnNumber</c> 重置）；
/// - 全局铁律「红色工具伤害不受力量加成」：
///   反编译核实 <c>ValueProp.Unpowered</c> 会使 <c>ValuePropExtensions.IsPoweredAttack()</c> 返回 false，
///   除力量外还会连带跳过 <c>VulnerablePower</c> / <c>WeakPower</c> 等修正，与工单要求
///   「不吃力量但正常与格挡/易伤结算」冲突。因此卡片攻击伤害使用 <see cref="ValueProp.Move"/>，
///   由 <c>HornetCharacterCombatDriver.ModifyDamageAdditive</c> 抵消 <c>StrengthPower</c> 对本类卡牌的加成；
///   卡面预览与实际结算共用同一 Hook，保持一致。Power / 技能衍生的红工具伤害仍按工单使用 <see cref="ValueProp.Unpowered"/>。
/// </summary>
public abstract class HornetRedToolCard : ModCardTemplate, IHornetSlotCard, IHornetAmmoToolCard
{
    public const string AmmoVarName = "Ammo";
    public const string MaxAmmoVarName = "MaxAmmo";

    /// <summary>每次打出消耗的弹药数。</summary>
    protected const int AmmoCostPerPlay = 1;

    protected const int WovenInRedBonusAmmo = 1;

    /// <summary>快放模式的节奏等待比例（无头/快放时按正常时长的 65% 结算）。</summary>
    protected const float FastWaitRatio = 0.65f;

    /// <summary>标准红色工具投掷本体动作 ToolThrow Q 与帧率（8 帧 @40 FPS = 0.200s，第 2 帧 0.050s 出手）。</summary>
    protected const string ToolThrowAnimName = "tool_throw";
    protected const float ToolThrowFps = SilksongMod.Characters.HornetCreatureVisuals.ToolThrowFps;

    /// <summary>投线器专属本体动作 Linecaster Throw（9 帧 @12 FPS = 0.75s，第 3 帧 0.25s 甩出钩针）。</summary>
    protected const string LinecasterThrowAnimName = "linecaster_throw";
    protected const float LinecasterThrowFps = SilksongMod.Characters.HornetCreatureVisuals.LinecasterThrowFps;

    /// <summary>侧面特殊投掷本体动作 ToolThrowAlt Q（8 帧 @40 FPS = 0.200s，第 2 帧 0.050s 出手）。</summary>
    protected const string ToolThrowAltAnimName = "tool_throw_alt";
    protected const float ToolThrowAltFps = SilksongMod.Characters.HornetCreatureVisuals.ToolThrowAltFps;

    /// <summary>编织者丝弹专属蓄力开火动作（9 帧 @15 FPS = 0.60s，0.44s 开火）。</summary>
    protected const string WebShotWeaverAnimName = "webshot_fire_weaver";
    protected const float WebShotWeaverFps = SilksongMod.Characters.HornetCreatureVisuals.WebShotWeaverFps;

    /// <summary>熔炉之女 / 建筑师丝弹 1 帧抬枪速射动作（3 帧 @12 FPS = 0.25s，0.08s 开火）。</summary>
    protected const string WebShotQuickAnimName = "webshot_fire_quick";
    protected const float WebShotQuickFps = SilksongMod.Characters.HornetCreatureVisuals.WebShotQuickFps;

    /// <summary>常规投掷工具交替动画计数（仅纯表现层，不参与任何战斗逻辑 / 联机同步）。</summary>
    private static int _toolThrowVisualCounter;

    /// <summary>纯表现层作用域：当前正在播放的红色工具出牌所归属的大黄蜂生物（用于花芯囊投射物紫毒染色）。</summary>
    private static readonly AsyncLocal<Creature?> ActiveVisualOwner = new();

    /// <summary>当前红工具出牌作用域内的持有者是否激活【花芯囊】紫毒染色（纯表现层）。</summary>
    internal static bool IsPollipVisualTintActive =>
        ActiveVisualOwner.Value is Creature owner && HornetPollipPouchPower.IsActiveFor(owner);

    /// <summary>
    /// 按 HeroAnimationController.cs:629 交替返回 ToolThrow Q / ToolThrowAlt Q：
    /// 第 1 次为 tool_throw（计数奇数），第 2 次为 tool_throw_alt（计数偶数），仅作纯表现层轮换。
    /// </summary>
    protected static string NextRegularToolThrowAnimName()
    {
        int count = System.Threading.Interlocked.Increment(ref _toolThrowVisualCounter);
        return (count % 2 == 0) ? ToolThrowAltAnimName : ToolThrowAnimName;
    }

    private readonly string _assetEntry;

    private ICombatState? _trackedCombatState;
    private bool _ammoInitialized;
    private int _currentAmmo;

    private int _returnTurnNumber = -1;
    private int _returnsThisTurn;

    protected HornetRedToolCard(
        int cost,
        CardType type,
        CardRarity rarity,
        TargetType target,
        string assetEntry)
        : base(cost, type, rarity, target, true)
    {
        _assetEntry = assetEntry;
    }

    /// <summary>红色工具固定属于红槽（可织入红槽获得初始弹药 +1 与洗牌装填）。</summary>
    public HornetSlotColor SlotColor => HornetSlotColor.Red;

    /// <summary>红色工具卡面资源条目名（如 silksong_mod_card_hornet_longpin），供花芯囊毒染立绘路径拼接。</summary>
    internal string AssetEntryName => _assetEntry;

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(_assetEntry);

    /// <summary>红色工具统一显示【弹药】提示，再合并子类专属附加提示并去重。</summary>
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(new IHoverTip[] { HornetHoverTips.Ammo() }, ExtraRedToolHoverTips);

    /// <summary>红色工具子类专属附加悬停提示；【弹药】由基类统一追加，不会丢失。</summary>
    protected virtual IEnumerable<IHoverTip> ExtraRedToolHoverTips => [];

    /// <summary>子类声明的基础弹药（未计算升级增量与红槽织入 +1）。</summary>
    protected abstract int BaseAmmo { get; }

    /// <summary>升级增加的弹药上限（默认 +1）。</summary>
    protected virtual int UpgradeAmmoDelta => 1;

    /// <summary>为 true 时，打出结算后若仍有弹药则自动返回手牌（熔炉之女丝弹启用）。</summary>
    protected virtual bool ReturnsToHandWhileAmmoRemains => false;

    /// <summary>
    /// 为 true 时，打出结算后若仍有弹药，在本张牌本次出牌最后一轮收尾时直接从 Play 堆置入抽牌堆顶
    /// （不进弃牌堆；与 <see cref="ReturnsToHandWhileAmmoRemains"/> 互斥，弧爪启用）。
    /// </summary>
    protected virtual bool PutOnTopOfDrawPileWhileAmmoRemains => false;

    /// <summary>为 false 时，红槽【织入】洗牌自动装填跳过本牌（织入红槽仍给予初始弹药 +1；跳蚤秘酿启用例外）。</summary>
    public virtual bool AllowRedSlotShuffleReload => true;

    /// <summary>每回合允许自动返回手牌的最大次数。</summary>
    protected virtual int MaxReturnsPerTurn => 2;

    /// <summary>最大弹药：基础弹药（含升级增量）+ 已织入当前激活纹章红槽时的 +1。</summary>
    public int MaxAmmo => GetMaxAmmo(upgradePreview: false);

    /// <summary>当前弹药：战斗内使用实例字段追踪；战斗外 / 不可变原型预览一律显示 <see cref="MaxAmmo"/>。</summary>
    public int CurrentAmmo
    {
        get
        {
            ICombatState? combatState = base.CombatState;
            if (!base.IsMutable || base.Owner == null || combatState == null)
            {
                return MaxAmmo;
            }

            EnsureAmmoInitialized(combatState);
            return _currentAmmo;
        }
    }

    public bool NeedsReload => CurrentAmmo < MaxAmmo;

    /// <summary>空匣（弹药为 0）时不可打出；引擎将其计入 BlockedByCardLogic 显示灰化禁用状态。</summary>
    protected override bool IsPlayable => CurrentAmmo > 0;

    protected override sealed IEnumerable<DynamicVar> CanonicalVars => EnumerateCanonicalVars();

    /// <summary>子类在此声明各自的基础动态变量（伤害 / 格挡 / 抽牌等），基类会自动追加弹药变量。</summary>
    protected virtual IEnumerable<DynamicVar> RedToolVars => [];

    protected IEnumerable<DynamicVar> EnumerateCanonicalVars()
    {
        yield return new RedToolAmmoVar(AmmoVarName, isMax: false, initialValue: BaseAmmo);
        yield return new RedToolAmmoVar(MaxAmmoVarName, isMax: true, initialValue: BaseAmmo);
        foreach (DynamicVar dynamicVar in RedToolVars)
        {
            yield return dynamicVar;
        }
    }

    /// <summary>
    /// 统一出牌入口：先执行子类效果，结算完毕后再消耗 1 发弹药（不低于 0）。
    /// </summary>
    protected override sealed async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Creature? previousOwner = ActiveVisualOwner.Value;
        ActiveVisualOwner.Value = base.IsMutable ? base.Owner?.Creature : null;
        try
        {
            await OnPlayRedToolAsync(choiceContext, cardPlay);
            // 每一轮出牌（含【速射索】重放轮次）都正常消耗 1 发弹药（双倍消耗 2 发）。
            ConsumeAmmo(AmmoCostPerPlay);
        }
        finally
        {
            ActiveVisualOwner.Value = previousOwner;
        }
    }

    protected abstract Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay);

    /// <summary>升级时由基类统一收尾同步弹药变量，子类只负责自身数值升级。</summary>
    protected override sealed void OnUpgrade()
    {
        OnUpgradeRedTool();
        SyncAmmoVars();
    }

    protected virtual void OnUpgradeRedTool()
    {
    }

    /// <summary>
    /// 红色工具专用攻击结算（原地投掷，不前冲，带 <c>.WithNoAttackerAnim()</c>）：
    /// 始终在当前出牌流程内完整 await 执行全部段数（支持多段一次原子结算），
    /// 避免自定义动作/特效结束时漏结算或被下一张牌打断。
    /// </summary>
    protected static async Task ExecuteRedToolAttackAsync(
        CardModel card,
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        decimal damage,
        int hitCount = 1)
    {
        if (cardPlay == null)
        {
            throw new ArgumentNullException(nameof(cardPlay));
        }

        Creature target = cardPlay.Target ?? throw new ArgumentNullException(nameof(cardPlay), "cardPlay.Target");
        var attack = DamageCmd.Attack(damage)
            .FromCard(card, cardPlay)
            .WithHitCount(Math.Max(1, hitCount))
            .WithNoAttackerAnim()
            .Targeting(target);
        await attack.Execute(choiceContext);
    }

    /// <summary>
    /// 红色工具多段 / 随机目标攻击的单段结算：
    /// 与 <see cref="ExecuteRedToolAttackAsync"/> 同样走 <c>.WithNoAttackerAnim()</c> 与 <c>.FromCard</c>，
    /// 从而沿用 <c>HornetCharacterCombatDriver.ModifyDamageAdditive</c> 对力量的抵消，并正常与格挡/易伤结算。
    /// </summary>
    protected static async Task ExecuteRedToolHitAsync(
        CardModel card,
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        Creature target,
        decimal damage)
    {
        var attack = DamageCmd.Attack(damage)
            .FromCard(card, cardPlay)
            .WithNoAttackerAnim()
            .Targeting(target);
        await attack.Execute(choiceContext);
    }

    /// <summary>
    /// 红色工具节奏等待：正常模式按 <paramref name="normalSeconds"/> 时长播放，
    /// 快放模式按 <see cref="FastWaitRatio"/>（65%）自动提速；所有结算仍在 OnPlay 内完整 await。
    /// </summary>
    protected static Task WaitToolTimingAsync(float normalSeconds)
    {
        float normal = Mathf.Max(0.01f, normalSeconds);
        return Cmd.CustomScaledWait(normal * FastWaitRatio, normal);
    }

    /// <summary>实时快照当前存活敌人列表（过滤死亡目标；确定性顺序来自战斗状态）。</summary>
    protected static List<Creature> SnapshotAliveEnemies(ICombatState? combatState)
    {
        List<Creature> alive = [];
        IReadOnlyList<Creature>? hittable = combatState?.HittableEnemies;
        if (hittable == null)
        {
            return alive;
        }

        foreach (Creature enemy in hittable)
        {
            if (enemy != null && !enemy.IsDead)
            {
                alive.Add(enemy);
            }
        }

        return alive;
    }

    /// <summary>红色工具出手点（大黄蜂躯干中心偏前上方的持械位置）；视觉缺失时返回 null。</summary>
    protected static Vector2? GetToolCastOrigin(Creature? owner)
    {
        Vector2? center = HornetCombatVfx.GetCreatureCenter(owner);
        return center.HasValue ? center.Value + new Vector2(78f, -22f) : null;
    }

    /// <summary>按相对躯干中心的偏移解析前场落点（半空/地面）；视觉缺失时返回 null。</summary>
    protected static Vector2? GetToolFrontPoint(Creature? owner, Vector2 offsetFromCenter)
    {
        Vector2? center = HornetCombatVfx.GetCreatureCenter(owner);
        return center.HasValue ? center.Value + offsetFromCenter : null;
    }

    /// <summary>消耗弹药（不低于 0）。仅在战斗内生效。</summary>
    public void ConsumeAmmo(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        ICombatState? combatState = base.CombatState;
        if (!base.IsMutable || base.Owner == null || combatState == null)
        {
            return;
        }

        EnsureAmmoInitialized(combatState);
        _currentAmmo = Math.Max(0, _currentAmmo - amount);
        SyncAmmoVars();
        RefreshInHandCardVisual();
    }

    /// <summary>装填弹药（上限为 <see cref="MaxAmmo"/>）。仅在战斗内生效。</summary>
    public void ReloadAmmo(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        ICombatState? combatState = base.CombatState;
        if (!base.IsMutable || base.Owner == null || combatState == null)
        {
            return;
        }

        EnsureAmmoInitialized(combatState);
        _currentAmmo = Math.Min(MaxAmmo, _currentAmmo + amount);
        SyncAmmoVars();
        RefreshInHandCardVisual();
    }

    /// <summary>将弹药回满至 <see cref="MaxAmmo"/>（建筑师缚丝补弹接口）。</summary>
    public void RefillAmmoFull()
    {
        ICombatState? combatState = base.CombatState;
        if (!base.IsMutable || base.Owner == null || combatState == null)
        {
            return;
        }

        EnsureAmmoInitialized(combatState);
        _currentAmmo = MaxAmmo;
        SyncAmmoVars();
        RefreshInHandCardVisual();
    }

    /// <summary>
    /// 红槽【织入】洗牌自动装填 1 发（<see cref="AllowRedSlotShuffleReload"/> 为 false 的跳蚤秘酿除外）：
    /// 引擎在洗牌完成后对全部战斗监听器分发 <c>Hook.AfterShuffle</c>，卡牌自身直接监听并仅装填自己，
    /// 覆盖手牌 / 抽牌堆 / 弃牌堆中的本牌，不依赖织者纺锤遗物是否被禁用，且不会重复触发。
    /// </summary>
    public override Task AfterShuffle(PlayerChoiceContext choiceContext, Player shuffler)
    {
        if (!base.IsMutable
            || base.Owner == null
            || shuffler != base.Owner
            || !AllowRedSlotShuffleReload
            || !CombatManager.Instance.IsInProgress
            || base.Owner.Creature == null
            || base.Pile?.Type is not (PileType.Hand or PileType.Draw or PileType.Discard)
            || !HornetCrestRules.IsCardWovenInColor(base.Owner, this, HornetSlotColor.Red))
        {
            return Task.CompletedTask;
        }

        if (CurrentAmmo < MaxAmmo)
        {
            ReloadAmmo(1);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 出牌后钩子（均在引擎把 Play 堆卡牌送入弃牌堆之前执行）：
    /// - <see cref="ReturnsToHandWhileAmmoRemains"/>：仍有弹药且本回合未达回手上限时拉回手牌；
    /// - <see cref="PutOnTopOfDrawPileWhileAmmoRemains"/>：仅在本次出牌最后一轮（<see cref="CardPlay.IsLastInSeries"/>）
    ///   且仍有弹药时，直接把本牌从 Play 堆置入抽牌堆顶（不进弃牌堆；【速射索】重放期间不会提前移出 Play 堆）。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await base.AfterCardPlayed(choiceContext, cardPlay);

        if (cardPlay == null
            || !ReferenceEquals(cardPlay.Card, this)
            || !base.IsMutable
            || base.Owner == null
            || cardPlay.Player != base.Owner
            || base.Owner.Creature == null
            || base.Owner.Creature.IsDead
            || CombatManager.Instance.IsOverOrEnding
            || base.Pile?.Type != PileType.Play)
        {
            return;
        }

        // 【虚空浪潮】强制消耗优先于丝弹的自动回手 / 回顶：留在 Play 堆由引擎结果堆送入消耗堆。
        if (HornetVoidTidePower.ShouldForceExhaust(base.Owner.Creature, this))
        {
            return;
        }

        if (ReturnsToHandWhileAmmoRemains)
        {
            if (CurrentAmmo <= 0 || !CanReturnThisTurn())
            {
                return;
            }

            await CardPileCmd.Add(this, PileType.Hand, CardPilePosition.Bottom);
            if (base.Pile?.Type == PileType.Hand)
            {
                MarkReturnUsedThisTurn();
            }

            return;
        }

        if (PutOnTopOfDrawPileWhileAmmoRemains)
        {
            if (CurrentAmmo <= 0 || !cardPlay.IsLastInSeries)
            {
                return;
            }

            await CardPileCmd.Add(this, PileType.Draw, CardPilePosition.Top);
        }
    }

    /// <summary>
    /// 供卡面预览使用的最大弹药：基础弹药（含升级增量）+ 红槽织入 +1。
    /// </summary>
    internal int GetMaxAmmo(bool upgradePreview)
    {
        int max = Math.Max(0, BaseAmmo + ((base.IsUpgraded || upgradePreview) ? UpgradeAmmoDelta : 0));
        Player? owner = base.IsMutable ? base.Owner : null;
        if (owner != null && HornetCrestRules.IsCardWovenInColor(owner, this, HornetSlotColor.Red))
        {
            max += WovenInRedBonusAmmo;
        }

        return max;
    }

    /// <summary>供卡面预览使用的当前弹药：战斗外显示（升级预览）最大弹药。</summary>
    internal int GetCurrentAmmoForPreview(bool upgradePreview)
    {
        if (!base.IsMutable || base.Owner == null || base.CombatState == null)
        {
            return GetMaxAmmo(upgradePreview);
        }

        return CurrentAmmo;
    }

    private void EnsureAmmoInitialized(ICombatState combatState)
    {
        if (_ammoInitialized && ReferenceEquals(_trackedCombatState, combatState))
        {
            return;
        }

        _trackedCombatState = combatState;
        _ammoInitialized = true;
        _currentAmmo = MaxAmmo;
    }

    private void SyncAmmoVars()
    {
        if (!base.IsMutable)
        {
            return;
        }

        if (base.DynamicVars.TryGetValue(AmmoVarName, out DynamicVar? ammoVar))
        {
            ammoVar.BaseValue = CurrentAmmo;
        }

        if (base.DynamicVars.TryGetValue(MaxAmmoVarName, out DynamicVar? maxAmmoVar))
        {
            maxAmmoVar.BaseValue = MaxAmmo;
        }
    }

    /// <summary>
    /// 当弹药变化时刷新本地手牌中的卡面文本（例如建筑师缚丝在手牌中直接回满弹药）。
    /// 仅纯表现层、且仅在本地玩家手牌中调用。
    /// </summary>
    private void RefreshInHandCardVisual()
    {
        if (!base.IsMutable
            || base.Pile?.Type != PileType.Hand
            || base.Owner == null
            || !LocalContext.IsMe(base.Owner)
            || !CombatManager.Instance.IsInProgress)
        {
            return;
        }

        NCard? node = NCard.FindOnTable(this, PileType.Hand);
        if (node != null && GodotObject.IsInstanceValid(node))
        {
            node.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
        }
    }

    private void SyncReturnTurn()
    {
        Player? owner = base.IsMutable ? base.Owner : null;
        int turnNumber = owner?.PlayerCombatState?.TurnNumber ?? -1;
        if (turnNumber != _returnTurnNumber)
        {
            _returnTurnNumber = turnNumber;
            _returnsThisTurn = 0;
        }
    }

    private bool CanReturnThisTurn()
    {
        if (MaxReturnsPerTurn <= 0)
        {
            return false;
        }

        SyncReturnTurn();
        return _returnsThisTurn < MaxReturnsPerTurn;
    }

    private void MarkReturnUsedThisTurn()
    {
        SyncReturnTurn();
        _returnsThisTurn++;
    }

    /// <summary>
    /// 卡面动态弹药变量：每次渲染预览时按卡牌实例实时读取 <see cref="CurrentAmmo"/> / <see cref="MaxAmmo"/>，
    /// 确保手牌、奖励预览与空匣/回弹/升级后显示一致。
    /// </summary>
    private sealed class RedToolAmmoVar : DynamicVar
    {
        private readonly bool _isMax;

        public RedToolAmmoVar(string name, bool isMax, int initialValue)
            : base(name, initialValue)
        {
            _isMax = isMax;
        }

        public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
        {
            if (card is not HornetRedToolCard tool)
            {
                return;
            }

            bool upgradePreview = previewMode == CardPreviewMode.Upgrade;
            BaseValue = _isMax
                ? tool.GetMaxAmmo(upgradePreview)
                : tool.GetCurrentAmmoForPreview(upgradePreview);
        }
    }
}
