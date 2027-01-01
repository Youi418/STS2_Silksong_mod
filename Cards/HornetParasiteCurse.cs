using System.Collections.Generic;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 事件 E2 任务诅咒牌【寄生诅咒】（<see cref="CardType.Curse"/> / <see cref="CardRarity.Curse"/>）：
/// - 注册进原版 <c>CurseCardPool</c> 以便 <c>ModelDb</c> 正常索引，但覆写
///   <see cref="CardModel.CanBeGeneratedByModifiers"/> = false 与 <see cref="CardModel.CanBeGeneratedInCombat"/> = false，
///   反编译核实原版全部随机诅咒来源（CursedRun / MuseumOfTorture / DistinguishedCape / NeowsBones / BlitzMerchant）
///   都会以 <c>CanBeGeneratedByModifiers</c> 过滤 CurseCardPool，因此本牌绝不会被随机塞入牌库；
/// - 关键词 <see cref="CardKeyword.Unplayable"/> + <see cref="CardKeyword.Eternal"/>（不可打出 / 不可被商店或常规删牌移除，
///   仅事件 E2 的净化交付会通过 <c>CardPileCmd.RemoveFromDeck</c> 定向移除）；
/// - 在手牌中时通过 <see cref="HornetCharacterCombatDriver"/> 的 RitsuLib <c>ModifyMaxSecondaryResource</c> 钩子
///   将灵丝上限临时压为 <see cref="SilkMaxWhileInHand"/>（3 点），离手后动态恢复；
///   抽入手牌时由织者纺锤调用 <c>SecondaryResourceCmd.ClampToMax</c> 将超额灵丝截断至 3。
/// </summary>
public sealed class HornetParasiteCurse : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_parasite_curse";

    /// <summary>在手牌中时的灵丝上限硬限。</summary>
    public const int SilkMaxWhileInHand = 3;

    public HornetParasiteCurse()
        : base(-1, CardType.Curse, CardRarity.Curse, TargetType.None, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    /// <summary>禁止战斗内随机生成/复制来源产出本任务诅咒。</summary>
    public override bool CanBeGeneratedInCombat => false;

    /// <summary>禁止任何修饰符/随机诅咒池产出本任务诅咒（原版全部随机诅咒入口均检查此属性）。</summary>
    public override bool CanBeGeneratedByModifiers => false;

    public override int MaxUpgradeLevel => 0;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Unplayable,
        CardKeyword.Eternal
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    /// <summary>指定玩家当前战斗手牌中是否包含至少 1 张【寄生诅咒】（非战斗或未初始化时返回 false）。</summary>
    public static bool IsInHand(Player? player)
    {
        if (player == null)
        {
            return false;
        }

        CardPile? hand = CardPile.Get(PileType.Hand, player);
        if (hand == null)
        {
            return false;
        }

        foreach (CardModel card in hand.Cards)
        {
            if (card is HornetParasiteCurse)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>指定玩家牌库中是否包含至少 1 张【寄生诅咒】。</summary>
    public static bool IsInDeck(Player? player)
    {
        if (player == null)
        {
            return false;
        }

        foreach (CardModel card in player.Deck.Cards)
        {
            if (card is HornetParasiteCurse)
            {
                return true;
            }
        }

        return false;
    }
}
