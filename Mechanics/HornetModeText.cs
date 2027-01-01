using System;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Cards;
using SilksongMod.Relics;

namespace SilksongMod.Mechanics;

/// <summary>
/// 「高上限模式」双模式文本辅助：
/// - 卡牌/遗物统一提供 <c>.description_standard</c> 本地化键（高上限沿用现行 <c>.description</c>）；
/// - 通过轻量描述补丁在读取描述时按 <see cref="SilksongModSettings.HighCeilingMode"/> 动态选取。
/// </summary>
public static class HornetModeText
{
    public static bool HighCeiling => SilksongModSettings.HighCeilingMode;

    public static bool UsesStandardCardDescription(CardModel? card)
    {
        return card is HornetBeastBind
            or HornetWandererBind
            or HornetSilkSpear
            or HornetCrossStitch
            or HornetRuneRage
            or HornetSilkStorm
            or HornetSilkBladeDash
            or HornetCogworkFlier
            or HornetSawtoothCirclet
            or HornetWispfireLantern
            or HornetSeafarerChargeSlash;
    }

    /// <summary>高上限模式才带【强制真实伤害】关键词的白卡。</summary>
    public static bool GainsForcedTrueKeywordInHighCeiling(CardModel? card)
    {
        return card is HornetSilkSpear
            or HornetCrossStitch
            or HornetRuneRage
            or HornetSilkStorm
            or HornetSilkBladeDash;
    }

    /// <summary>标准模式才带【强制真实伤害】关键词的卡牌（远航者蓄力斩）。</summary>
    public static bool HasForcedTrueKeywordInStandardMode(CardModel? card)
    {
        return card is HornetSeafarerChargeSlash;
    }

    public static bool UsesStandardRelicDescription(RelicModel? relic)
    {
        return relic is HornetHunterCrest
            or HornetReaperCrest
            or HornetWandererCrest
            or HornetBeastCrest
            or HornetArchitectCrest
            or HornetShamanCrest
            or HornetSeafarerCrest;
    }
}
