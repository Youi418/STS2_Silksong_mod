using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂（Hornet）蓝卡池「蓝色工具」统一抽象基类：
/// - 继承 <see cref="ModCardTemplate"/>，实现 <see cref="IHornetSlotCard"/> 且
///   <see cref="SlotColor"/> 固定为 <see cref="HornetSlotColor.Blue"/>；
/// - 织入蓝槽后由 <see cref="Relics.WeaverSpindle"/> 自动生效：
///   能力牌获得【固有】，技能/攻击牌获得【保留】；
/// - 延续全卡池统一命名：<c>AssetEntry</c> 小写下划线，ModelId 为
///   <c>SILKSONG_MOD_CARD_&lt;类名大写下划线&gt;</c>（供伏特丝 / 电枢球 / 花芯囊等跨牌联动精确匹配）。
/// </summary>
public abstract class HornetBlueToolCard : ModCardTemplate, IHornetSlotCard
{
    private readonly string _assetEntry;

    protected HornetBlueToolCard(
        int cost,
        CardType type,
        CardRarity rarity,
        TargetType target,
        string assetEntry)
        : base(cost, type, rarity, target, true)
    {
        _assetEntry = assetEntry;
    }

    /// <summary>蓝色工具固定属于蓝槽（可织入蓝槽获得能力牌固有 / 技能攻击牌保留）。</summary>
    public HornetSlotColor SlotColor => HornetSlotColor.Blue;

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(_assetEntry);
}
