using System.Collections.Generic;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂（Hornet）白卡池「灵丝技能」统一抽象基类：
/// - 实现 <see cref="IHornetSlotCard"/> 且 <see cref="SlotColor"/> 固定为白色，天然可织入白槽；
///   织入白槽后由 <see cref="Relics.WeaverSpindle"/> 自动生效：灵丝消耗 4→3、能量消耗 -1（最低 0）；
/// - 统一挂载灵丝副资源费用（RitsuLib SecondaryCosts，接入卡面角标 / 可打出判定 / 实际扣丝；
///   默认 4 点，丝之矛为 3 点，白槽织入后各 -1 最低 1）；
/// - 默认附加【灵丝】副资源悬停提示；
/// - <see cref="HornetCrestRules.IsSilkSkillCard"/> 为后续萨满 +40%、伏特丝、蚤母卵、符文之怒引爆提供统一判定入口。
/// </summary>
public abstract class HornetSilkSkillCard : ModCardTemplate, IHornetSlotCard
{
    /// <summary>多数灵丝技能的基础灵丝消耗（白槽织入后 -1；丝之矛单独为 3）。</summary>
    public const int BaseSilkCost = 4;

    private readonly string _assetEntry;

    protected HornetSilkSkillCard(
        int cost,
        CardType type,
        CardRarity rarity,
        TargetType target,
        string assetEntry,
        int silkCost = BaseSilkCost)
        : base(cost, type, rarity, target, true)
    {
        _assetEntry = assetEntry;
        // 附加卡牌第二费用（灵丝）：由 RitsuLib 统一接入 CanPlay / SpendResources / 卡面角标 / 联机历史
        this.SecondaryCosts().Set(SilkResource.Id, silkCost);
    }

    /// <summary>白卡池灵丝技能固定属于白槽（后续可由 WeaverSpindle 按白槽【织入】减费）。</summary>
    public HornetSlotColor SlotColor => HornetSlotColor.White;

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(_assetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];
}
