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
/// - 全部 8 个纹章形态统一为罕见（<see cref="CardRarity.Uncommon"/>，蓝色稀有度横幅）；
/// - 池代表机制：仅 <see cref="HornetHunterChargeSlash"/> 重写 <see cref="IsPoolRepresentative"/> 为 true，
///   作为 <see cref="Pools.HornetCardPool"/> 中唯一进入奖励 / 商店 / 随机生成 / 变形池的蓄力斩（池权重严格 1×）；
///   其余 7 张纹章形态的 <see cref="IsPoolRepresentative"/> 为 false：
///   * 覆写 <see cref="CanBeGeneratedInCombat"/> / <see cref="CanBeGeneratedByModifiers"/> 为 false，排除战斗随机生成与修饰符池；
///   * 由 <see cref="Pools.HornetCardPool.FilterThroughEpochs"/> 统一从 <c>CardPoolModel.GetUnlockedCards</c> 候选中剔除
///     （反编译核实：<c>CardCreationOptions.GetPossibleCards</c>、<c>MerchantInventory.GetDefaultCharacterCardEntries</c>、
///     <c>CardFactory.GetDefaultTransformationOptions</c> 以及所有战斗生成药水/卡牌均经此入口取池）；
///   * 仅由切纹章替换 / 入牌库对齐 / 奖励与商店展示钩子按当前激活纹章生成，且保留升级等级与原版附魔；
/// - 不触发【织针】默认 +1 丝、猎手专注叠层与「疾风步」额外产丝；
/// - 默认单体目标，子类可通过构造参数传入其它 <see cref="TargetType"/>（如女巫全体形态）；
/// - 通用保留降费：首次在手牌中保留 1 回合后，本场战斗费用 -1（最多减 1 费，3 → 2；配「针徽」为 2 → 1）。
/// 通过覆写 <see cref="AbstractModel.AfterFlush"/> 检测本牌是否出现在本回合被保留的牌集合中。
/// </summary>
public abstract class HornetCrestChargeSlashCard : ModCardTemplate
{
    private readonly string _assetEntry;
    private bool _retainDiscountApplied;

    protected HornetCrestChargeSlashCard(
        string assetEntry,
        TargetType targetType = TargetType.AnyEnemy,
        CardRarity rarity = CardRarity.Uncommon)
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

    /// <summary>
    /// 是否为进入常规卡池的唯一代表形态：默认 false（非猎手 7 张蓄力斩仅由切纹章/展示对齐生成）；
    /// 仅 <see cref="HornetHunterChargeSlash"/> 重写为 true，确保整个卡池中蓄力斩权重严格等于 1 张罕见牌。
    /// </summary>
    public virtual bool IsPoolRepresentative => false;

    /// <summary>非池代表形态不参与战斗内随机生成（反编译 <c>CardFactory.FilterForCombat</c> 按此过滤）。</summary>
    public override bool CanBeGeneratedInCombat => IsPoolRepresentative;

    /// <summary>非池代表形态不参与修饰符/随机生成（反编译 <c>CardFactory</c> 等按此过滤）。</summary>
    public override bool CanBeGeneratedByModifiers => IsPoolRepresentative;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Retain
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    /// <summary>
    /// 回合结束清手时检测：若本牌本回合被保留且尚未触发过降费，
    /// 置位并永久（本场战斗）降低 1 点费用；后续再保留不再重复减费。
    /// </summary>
    public override Task AfterFlush(
        PlayerChoiceContext choiceContext,
        Player player,
        IReadOnlyCollection<CardModel> flushedCards,
        IReadOnlyCollection<CardModel> retainedCards)
    {
        if (_retainDiscountApplied || !base.IsMutable || base.Owner == null || player != base.Owner)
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

        _retainDiscountApplied = true;
        base.EnergyCost.AddThisCombat(-1);
        return Task.CompletedTask;
    }
}
