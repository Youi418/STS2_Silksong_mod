using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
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
/// - 0 费 + 默认 6 灵丝（子类可重写 <see cref="BindSilkCost"/>，如野兽 4 丝），
///   RitsuLib SecondaryCosts 自动接入卡面耗丝角标 / 可打出判定 / 实际扣丝；
/// - 技能，不实现 <see cref="IHornetSlotCard"/>，天然不可插入白槽；
/// - 标准底座：播放 hunter_bind 动作/特效/音效 → 标准缚丝（8(12) 格挡 + 5(7) 回血，含每战配额与超额转格挡）→
///   调用 <see cref="OnAfterStandardBindAsync"/> 供各纹章追加专属效果（如施加回合缚丝 Power）；
/// - 允许子类直接重写 <see cref="OnPlay"/> 完整替换基础效果（如野兽缚丝）；
/// - 猎手专属的抽 1 牌与双倍专注激活已迁回 <see cref="HornetHunterBind"/>。
/// </summary>
public abstract class HornetCrestBindCard : ModCardTemplate
{
    public const string BindAnimName = "hunter_bind";
    public const string BindVfxName = "hunter_bind_vfx";

    private readonly string _assetEntry;

    protected HornetCrestBindCard(string assetEntry)
        : base(0, CardType.Skill, CardRarity.Basic, TargetType.Self, true)
    {
        _assetEntry = assetEntry;
        // 附加卡牌第二费用（灵丝）：由 RitsuLib 统一接入 CanPlay / SpendResources / 卡面角标 / 联机历史
        this.SecondaryCosts().Set(SilkResource.Id, BindSilkCost);
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(_assetEntry);

    public override bool GainsBlock => true;

    /// <summary>本纹章缚丝的灵丝费用（默认 6；野兽纹章重写为 4）。</summary>
    protected virtual int BindSilkCost => HornetBindRules.StandardBindSilkCost;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(HornetBindRules.StandardBindBaseBlock, ValueProp.Move),
        new HealVar(HornetBindRules.StandardBindBaseHeal)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner.Creature,
            BindAnimName,
            BindVfxName,
            SilksongAssetPaths.HunterBindSfx);

        // 灵丝已在 RitsuLib SpendResources 阶段自动校验并扣除，这里只结算格挡与回血（含超额转格挡）。
        await HornetBindRules.ExecuteStandardBindAsync(
            choiceContext,
            base.Owner,
            base.DynamicVars.Block.BaseValue,
            base.DynamicVars.Heal.BaseValue,
            this,
            cardPlay,
            countsTowardHealQuota: true);

        await OnAfterStandardBindAsync(choiceContext, cardPlay);
    }

    /// <summary>
    /// 【缚丝】统一后置联动入口：卡牌完整结算出牌后，将本次缚丝分发给持有者身上的
    /// <see cref="IHornetBindExecutedListener"/>（护佑钟 / 锯齿环 / 注丝套针等），
    /// 同时覆盖重写 OnPlay 的野兽 / 建筑师 / 女巫缚丝与重放。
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
            || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        await HornetBindRules.NotifyBindExecutedAsync(choiceContext, base.Owner, this);
    }

    /// <summary>标准缚丝结算完成后的纹章专属扩展点（默认无额外效果）。</summary>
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
