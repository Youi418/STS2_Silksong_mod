using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂（Hornet）黄卡池「黄色工具」统一抽象基类：
/// - 继承 <see cref="ModCardTemplate"/>，实现 <see cref="IHornetSlotCard"/> 且
///   <see cref="SlotColor"/> 固定为 <see cref="HornetSlotColor.Yellow"/>；
/// - 织入黄槽后由本基类自身钩子直接生效（不依赖 <see cref="Relics.WeaverSpindle"/> 是否被禁用）：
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

    /// <summary>
    /// 黄槽【织入】额外抽 1 张牌：
    /// 在本人出牌后的 <see cref="AfterCardPlayed"/> 统一结算，确保先完成本牌（含【登极握爪】回抽牌堆顶等）效果，
    /// 再额外抽牌，且不依赖织者纺锤遗物是否被禁用。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await base.AfterCardPlayed(choiceContext, cardPlay);

        if (!base.IsMutable
            || base.Owner == null
            || cardPlay == null
            || !ReferenceEquals(cardPlay.Card, this)
            || cardPlay.Player != base.Owner
            || base.Owner.Creature == null
            || base.Owner.Creature.IsDead
            || !CombatManager.Instance.IsInProgress
            || CombatManager.Instance.IsOverOrEnding
            || !HornetCrestRules.IsCardWovenInColor(base.Owner, this, HornetSlotColor.Yellow))
        {
            return;
        }

        await CardPileCmd.Draw(choiceContext, 1m, base.Owner);
    }
}
