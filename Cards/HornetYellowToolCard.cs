using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂（Hornet）黄卡池「黄色工具」统一抽象基类：
/// - 继承 <see cref="ModCardTemplate"/>，实现 <see cref="IHornetSlotCard"/> 且
///   <see cref="SlotColor"/> 固定为 <see cref="HornetSlotColor.Yellow"/>；
/// - 织入黄槽后由 <see cref="Relics.WeaverSpindle"/> 自动生效：
///   每当你打出已织入当前激活纹章黄槽的卡牌时，额外抽 1 张牌；
/// - 延续全卡池统一命名：<c>AssetEntry</c> 小写下划线，ModelId 为
///   <c>SILKSONG_MOD_CARD_&lt;类名大写下划线&gt;</c>。
/// </summary>
public abstract class HornetYellowToolCard : ModCardTemplate, IHornetSlotCard
{
    private readonly string _assetEntry;

    protected HornetYellowToolCard(
        int cost,
        CardType type,
        CardRarity rarity,
        TargetType target,
        string assetEntry)
        : base(cost, type, rarity, target, true)
    {
        _assetEntry = assetEntry;
    }

    /// <summary>黄色工具固定属于黄槽（可织入黄槽，打出时触发黄槽额外抽 1 张牌）。</summary>
    public HornetSlotColor SlotColor => HornetSlotColor.Yellow;

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(_assetEntry);
}
