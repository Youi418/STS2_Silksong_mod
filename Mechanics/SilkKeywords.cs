using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Content;
using STS2RitsuLib.Keywords;

namespace SilksongMod.Mechanics;

/// <summary>
/// 大黄蜂专属卡牌关键词/标记的统一入口：
/// - 【织针】：大黄蜂攻击牌携带的专属关键词；
/// - 【强制真实伤害】：伤害无视格挡/减伤/无形/锁血等直接结算；
/// - 【佩戴】：先古升级版【织者圣纺锤】赋予纹章缚丝的常驻回手词条（按大黄蜂 10 张手牌上限）；
/// - 【预见】：罗盘等牌的查看抽牌堆顶并选取 1 张加入手牌关键词；
/// - 【系丝】：蛛丝弦绑定的两张牌互相牵引（抽到时自动拽入伙伴）。
/// 通过 RitsuLib 的模组关键词系统注册，卡面描述与悬停提示由 RitsuLib 自动注入。
/// </summary>
public static class SilkKeywords
{
    /// <summary>
    /// 大黄蜂专属【织针】的模组内局部词干；限定 ID 为 SILKSONG_MOD_KEYWORD_NEEDLE。
    /// </summary>
    public const string NeedleStem = "NEEDLE";

    /// <summary>【强制真实伤害】的模组内局部词干；限定 ID 为 SILKSONG_MOD_KEYWORD_FORCED_TRUE_DAMAGE。</summary>
    public const string ForcedTrueDamageStem = "FORCED_TRUE_DAMAGE";

    /// <summary>【佩戴】的模组内局部词干；限定 ID 为 SILKSONG_MOD_KEYWORD_WORN。</summary>
    public const string WornStem = "WORN";

    /// <summary>【预见】的模组内局部词干；限定 ID 为 SILKSONG_MOD_KEYWORD_FORESEE。</summary>
    public const string ForeseeStem = "FORESEE";

    /// <summary>【系丝】的模组内局部词干；限定 ID 为 SILKSONG_MOD_KEYWORD_SILK_TIED。</summary>
    public const string SilkTiedStem = "SILK_TIED";

    /// <summary>大黄蜂专属【织针】的限定关键词 ID（SILKSONG_MOD_KEYWORD_NEEDLE）。</summary>
    public static string NeedleId =>
        ModContentRegistry.GetQualifiedKeywordId(SilksongModInitializer.ModId, NeedleStem);

    /// <summary>【强制真实伤害】的限定关键词 ID（对应 card_keywords 本地化键前缀）。</summary>
    public static string ForcedTrueDamageId =>
        ModContentRegistry.GetQualifiedKeywordId(SilksongModInitializer.ModId, ForcedTrueDamageStem);

    /// <summary>【佩戴】的限定关键词 ID（对应 card_keywords 本地化键前缀）。</summary>
    public static string WornId =>
        ModContentRegistry.GetQualifiedKeywordId(SilksongModInitializer.ModId, WornStem);

    /// <summary>【预见】的限定关键词 ID（对应 card_keywords 本地化键前缀）。</summary>
    public static string ForeseeId =>
        ModContentRegistry.GetQualifiedKeywordId(SilksongModInitializer.ModId, ForeseeStem);

    /// <summary>【系丝】的限定关键词 ID（对应 card_keywords 本地化键前缀）。</summary>
    public static string SilkTiedId =>
        ModContentRegistry.GetQualifiedKeywordId(SilksongModInitializer.ModId, SilkTiedStem);

    /// <summary>大黄蜂专属【织针】对应的确定性 <see cref="CardKeyword"/> 枚举值。</summary>
    public static CardKeyword NeedleKeyword => ModKeywordRegistry.GetCardKeyword(NeedleId);

    /// <summary>【强制真实伤害】对应的 <see cref="CardKeyword"/> 枚举值。</summary>
    public static CardKeyword ForcedTrueDamageKeyword => ModKeywordRegistry.GetCardKeyword(ForcedTrueDamageId);

    /// <summary>【佩戴】对应的 <see cref="CardKeyword"/> 枚举值。</summary>
    public static CardKeyword WornKeyword => ModKeywordRegistry.GetCardKeyword(WornId);

    /// <summary>【预见】对应的 <see cref="CardKeyword"/> 枚举值。</summary>
    public static CardKeyword ForeseeKeyword => ModKeywordRegistry.GetCardKeyword(ForeseeId);

    /// <summary>【系丝】对应的 <see cref="CardKeyword"/> 枚举值。</summary>
    public static CardKeyword SilkTiedKeyword => ModKeywordRegistry.GetCardKeyword(SilkTiedId);

    /// <summary>判断一张卡牌是否带有大黄蜂专属【织针】关键词（运行时关键词集合，含动态附加）。</summary>
    public static bool IsHornetNeedle(CardModel? card)
    {
        return card != null && card.Keywords.Contains(NeedleKeyword);
    }

    /// <summary>判断一张卡牌是否带有【佩戴】关键词（运行时关键词集合，含动态附加）。</summary>
    public static bool HasWorn(CardModel? card)
    {
        return card != null && card.Keywords.Contains(WornKeyword);
    }

    /// <summary>判断一张卡牌是否带有【系丝】关键词（运行时关键词集合，含动态附加）。</summary>
    public static bool HasSilkTied(CardModel? card)
    {
        return card != null && card.Keywords.Contains(SilkTiedKeyword);
    }
}
