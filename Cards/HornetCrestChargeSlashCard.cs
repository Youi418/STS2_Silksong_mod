using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂「蓄力斩」抽象基类（3 费，攻击，保留，<b>不带【织针】标签</b>）：
/// - 全部 8 个纹章形态统一为初始牌稀有度（<see cref="CardRarity.Basic"/>，灰白初始稀有度横幅）；
/// - 初始牌定位：可自由删除/变形，不进入战后奖励池、商店池、随机生成/发现池与变形候选池：
///   * <see cref="CanBeGeneratedInCombat"/> 与 <see cref="CanBeGeneratedByModifiers"/> 固定返回 false；
///   * 由 <see cref="Pools.HornetCardPool.FilterThroughEpochs"/> 从 <c>CardPoolModel.GetUnlockedCards</c>
///     候选中彻底过滤（反编译核实：<c>CardCreationOptions.GetPossibleCards</c>、
///     <c>MerchantInventory.GetDefaultCharacterCardEntries</c>、<c>CardFactory.GetDefaultTransformationOptions</c>
///     以及所有战斗生成药水/卡牌均经此入口取池）；
///   * 仅由初始牌组 / 切纹章替换 / 入牌库与镜子·控制台获取对齐钩子生成，且保留升级等级与原版附魔；
/// - 不触发【织针】默认 +1 丝与「疾风步」额外产丝（可正常触发猎手【专注】增伤与叠层）；
/// - 默认单体目标，子类可通过构造参数传入其它 <see cref="TargetType"/>（如女巫全体形态）；
/// - 通用保留降费：每在手牌中保留 1 回合，本场战斗费用 -1，最多减至 0 费（3 → 2 → 1 → 0）。
/// 通过覆写 <see cref="AbstractModel.AfterFlush"/> 检测本牌是否出现在本回合被保留的牌集合中。
/// </summary>
public abstract class HornetCrestChargeSlashCard : ModCardTemplate
{
    private readonly string _assetEntry;

    /// <summary>本牌当前由保留降费累计减免的费用点（仅追踪本牌自身，打出后撤销并重置为 3 费）。</summary>
    private int _retainCostReduction;

    protected HornetCrestChargeSlashCard(
        string assetEntry,
        TargetType targetType = TargetType.AnyEnemy,
        CardRarity rarity = CardRarity.Basic)
        : base(3, CardType.Attack, rarity, targetType, rarity != CardRarity.Token)
    {
        _assetEntry = assetEntry;
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(_assetEntry);

    /// <summary>快速模式等待倍率（保留约 80% 关键演出时长）。</summary>
    protected const float FastWaitRatio = 0.8f;

    /// <summary>按秒级演出节奏等待（快速模式按 <see cref="FastWaitRatio"/> 提速；结算仍完整 await）。</summary>
    protected static Task WaitForAsync(float normalSeconds) =>
        Cmd.CustomScaledWait(normalSeconds * FastWaitRatio, normalSeconds);

    /// <summary>播放蓄力斩专属本体动作（不触碰 %WeaponVfx，独立特效统一走 <c>HornetCombatVfx</c>）。</summary>
    protected static void PlayChargeBody(Creature? ownerCreature, string animName, float fps, string? sfxPath)
    {
        HornetCreatureVisuals.TryPlayForCreature(
            ownerCreature,
            animName,
            vfxName: null,
            sfxPath: sfxPath,
            fps: fps);
    }

    /// <summary>初始牌不参与战斗内随机生成（反编译 <c>CardFactory.FilterForCombat</c> 按此过滤）。</summary>
    public override bool CanBeGeneratedInCombat => false;

    /// <summary>初始牌不参与修饰符/随机生成（反编译 <c>CardFactory</c> 等按此过滤）。</summary>
    public override bool CanBeGeneratedByModifiers => false;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Retain,
        .. ExtraCanonicalKeywords
    ];

    /// <summary>子类附加关键词（例如远航者蓄力斩的【强制真实伤害】），基类已统一提供【保留】。</summary>
    protected virtual IEnumerable<CardKeyword> ExtraCanonicalKeywords => [];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            new IHoverTip[]
            {
                SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
                HornetHoverTips.ChargeSlash()
            });

    /// <summary>
    /// 回合结束清手时检测：若本牌本回合被保留，则本场战斗费用 -1（每回合均可触发，最低减至 0 费）。
    /// </summary>
    public override Task AfterFlush(
        PlayerChoiceContext choiceContext,
        Player player,
        IReadOnlyCollection<CardModel> flushedCards,
        IReadOnlyCollection<CardModel> retainedCards)
    {
        if (!base.IsMutable || base.Owner == null || player != base.Owner)
        {
            return Task.CompletedTask;
        }

        bool wasRetained = false;
        foreach (CardModel card in retainedCards)
        {
            if (ReferenceEquals(card, this))
            {
                wasRetained = true;
                break;
            }
        }

        if (!wasRetained)
        {
            return Task.CompletedTask;
        }

        if (base.EnergyCost.GetWithModifiers(CostModifiers.Local) <= 0)
        {
            return Task.CompletedTask;
        }

        _retainCostReduction++;
        base.EnergyCost.AddThisCombat(-1, reduceOnly: true);
        return Task.CompletedTask;
    }

    /// <summary>
    /// 打出后撤销本牌累计的保留减费并重置回 3 费（无论正常进弃牌堆还是被【针徽】强制返回手牌，
    /// 下次使用都需重新逐回合保留减费）；仅撤销本牌自身的减费记录，不影响其他费用来源。
    /// </summary>
    public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.IsMutable && cardPlay != null && ReferenceEquals(cardPlay.Card, this) && _retainCostReduction > 0)
        {
            int restored = _retainCostReduction;
            _retainCostReduction = 0;
            base.EnergyCost.AddThisCombat(restored);
        }

        return base.AfterCardPlayed(choiceContext, cardPlay!);
    }
}
