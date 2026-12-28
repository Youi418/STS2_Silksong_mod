using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂（Hornet）纹章专属 `[纹章]缚丝` 抽象基类：
/// - 0 费 + 默认 5 灵丝（子类可重写 <see cref="BindSilkCost"/>，如野兽 4 丝、远航者 6 丝），
///   RitsuLib SecondaryCosts 自动接入卡面耗丝角标 / 可打出判定 / 实际扣丝；
/// - 技能，不实现 <see cref="IHornetSlotCard"/>，天然不可插入白槽；
/// - <b>单次出牌两层架构</b>：
///   1) 出牌级：进入循环前一次性快照回血配额（走配额的纹章），循环结束后触发 1 次
///      <see cref="HornetBindRules.NotifyBindCardPlayedAsync"/>（护佑钟 / 注丝套针）；
///   2) 执行级：按 <c>totalCount = max(1, BaseBindExecutionCount) + (多重缚丝器 ? 1 : 0)</c>
///      循环执行单段核心效果与纹章专属效果，并在每段触发 1 次
///      <see cref="HornetBindRules.NotifyBindExecutedAsync"/>（爪镜 / 锯齿环）；
/// - 允许子类通过 <see cref="UsesStandardBindCore"/>、<see cref="UsesStandardBindHealQuota"/>
///   替换基础格挡/回血（野兽 / 建筑师 / 女巫），并通过 <see cref="OnAfterStandardBindAsync"/> 追加每段纹章效果；
/// - 猎手专属的抽 1 牌与双倍专注激活已迁回 <see cref="HornetHunterBind"/>。
/// </summary>
public abstract class HornetCrestBindCard : ModCardTemplate
{
    public const string BindAnimName = "hunter_bind";
    public const string BindVfxName = "hunter_bind_vfx";

    /// <summary>相邻两段缚丝执行之间的最短间隔（快速 / 标准），避免多段结算的特效与跳字叠在一起。</summary>
    private const float BindExecutionIntervalFast = 0.12f;
    private const float BindExecutionIntervalNormal = 0.16f;

    private readonly string _assetEntry;

    /// <summary>【储备缚丝】临时生成的缚丝实例标记：避免被【佩戴】回手逻辑当成本体常驻缚丝处理，也便于清理。</summary>
    internal bool IsReserveBindTemp { get; set; }

    protected HornetCrestBindCard(string assetEntry)
        : base(0, CardType.Skill, CardRarity.Basic, TargetType.Self, true)
    {
        _assetEntry = assetEntry;
        // 附加卡牌第二费用（灵丝）：由 RitsuLib 统一接入 CanPlay / SpendResources / 卡面角标 / 联机历史
        this.SecondaryCosts().Set(SilkResource.Id, BindSilkCost);
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(_assetEntry);

    public override bool GainsBlock => true;

    /// <summary>本纹章缚丝的灵丝费用（默认 5；野兽纹章重写为 4，远航者重写为 6）。</summary>
    protected virtual int BindSilkCost => HornetBindRules.StandardBindSilkCost;

    /// <summary>单次出牌的基础执行次数（常规纹章 1 次，远航者 3 次；多重缚丝器生效时额外 +1）。</summary>
    protected virtual int BaseBindExecutionCount => 1;

    /// <summary>是否在每段执行中结算标准基础格挡/回血（野兽 / 建筑师 / 女巫完整替换基础效果时覆写为 false）。</summary>
    protected virtual bool UsesStandardBindCore => true;

    /// <summary>本次出牌是否参与每战回血配额（野兽 / 建筑师 / 女巫不消耗配额时覆写为 false）。</summary>
    protected virtual bool UsesStandardBindHealQuota => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Retain
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            new IHoverTip[]
            {
                SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
                HornetHoverTips.Bind()
            });

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(HornetBindRules.StandardBindBaseBlock, ValueProp.Move),
        new HealVar(HornetBindRules.StandardBindBaseHeal)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        if (owner?.Creature == null)
        {
            return;
        }

        int totalCount = HornetBindRules.GetTotalBindExecutionCount(owner, BaseBindExecutionCount);
        bool canHealThisPlay = UsesStandardBindHealQuota
                               && HornetBindRules.TryConsumeBindHealQuotaForPlay(owner);

        await PlayBindPresentationAsync(owner, choiceContext, cardPlay, totalCount, canHealThisPlay);

        if (owner.Creature != null
            && !owner.Creature.IsDead
            && !CombatManager.Instance.IsOverOrEnding)
        {
            // 出牌级总线固定只触发 1 次（护佑钟 / 注丝套针），无论本次出牌执行了多少段。
            await HornetBindRules.NotifyBindCardPlayedAsync(choiceContext, owner, this);
        }
    }

    /// <summary>
    /// 缚丝视觉与执行编排入口：默认播放通用原地 hunter_bind 动作/白丝刀光/音效并顺序执行各段结算。
    /// 女巫等特殊纹章可覆写本方法，在专属演出（突进 / 蓄力 / 爆裂 / 撤回）前后包裹
    /// <see cref="ExecuteBindSegmentsAsync"/>，同时保持两层监听与回血配额快照语义不变。
    /// </summary>
    protected virtual async Task PlayBindPresentationAsync(
        Player owner,
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        int totalCount,
        bool canHealThisPlay)
    {
        // 灵丝已在 RitsuLib SpendResources 阶段自动校验并扣除；整张牌只播一次本体动作/刀光/音效，
        // 多段执行由间隔等待区分，避免重复重启动画导致闪烁糊在一起。
        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            BindAnimName,
            BindVfxName,
            SilksongAssetPaths.HunterBindSfx);

        await ExecuteBindSegmentsAsync(owner, choiceContext, cardPlay, totalCount, canHealThisPlay);
    }

    /// <summary>
    /// 执行单次缚丝的 totalCount 段结算与执行级监听（多重缚丝器 / 纹章专属效果 / 钩子），
    /// 每段之间以短间隔错开；出牌级监听由 <see cref="OnPlay"/> 在表现流程结束后固定触发一次。
    /// </summary>
    protected async Task ExecuteBindSegmentsAsync(
        Player owner,
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        int totalCount,
        bool canHealThisPlay)
    {
        for (int i = 0; i < totalCount; i++)
        {
            if (owner.Creature == null
                || owner.Creature.IsDead
                || CombatManager.Instance.IsOverOrEnding)
            {
                break;
            }

            if (UsesStandardBindCore)
            {
                await HornetBindRules.ExecuteStandardBindAsync(
                    choiceContext,
                    owner,
                    base.DynamicVars.Block.BaseValue,
                    base.DynamicVars.Heal.BaseValue,
                    cardPlay,
                    canHealThisPlay);
            }

            if (owner.Creature == null
                || owner.Creature.IsDead
                || CombatManager.Instance.IsOverOrEnding)
            {
                break;
            }

            await OnAfterStandardBindAsync(choiceContext, cardPlay);

            if (owner.Creature == null
                || owner.Creature.IsDead
                || CombatManager.Instance.IsOverOrEnding)
            {
                break;
            }

            await HornetBindRules.NotifyBindExecutedAsync(choiceContext, owner, this);

            if (i + 1 < totalCount)
            {
                await Cmd.CustomScaledWait(BindExecutionIntervalFast, BindExecutionIntervalNormal);
            }
        }
    }

    /// <summary>
    /// 单段【缚丝】执行的标准结算之后的纹章专属扩展点（每次执行循环调用一次，默认无额外效果）。
    /// 野兽 / 建筑师 / 女巫等完整替换基础效果的纹章也在本钩子内完成每段专属结算。
    /// </summary>
    protected virtual Task OnAfterStandardBindAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        return Task.CompletedTask;
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(HornetBindRules.StandardBindUpgradeBlock);
        base.DynamicVars.Heal.UpgradeValueBy(HornetBindRules.StandardBindUpgradeHeal);
    }
}
