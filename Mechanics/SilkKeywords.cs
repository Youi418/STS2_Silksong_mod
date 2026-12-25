using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Content;
using STS2RitsuLib.Keywords;

namespace SilksongMod.Mechanics;

/// <summary>
/// 大黄蜂专属卡牌关键词/标记的统一入口：
/// - 【织针】：大黄蜂攻击牌携带的专属关键词；
/// - 【强制真实伤害】：伤害无视格挡/减伤/无形/锁血等直接结算。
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

    /// <summary>大黄蜂专属【织针】的限定关键词 ID（SILKSONG_MOD_KEYWORD_NEEDLE）。</summary>
    public static string NeedleId =>
        ModContentRegistry.GetQualifiedKeywordId(SilksongModInitializer.ModId, NeedleStem);

    /// <summary>【强制真实伤害】的限定关键词 ID（对应 card_keywords 本地化键前缀）。</summary>
    public static string ForcedTrueDamageId =>
        ModContentRegistry.GetQualifiedKeywordId(SilksongModInitializer.ModId, ForcedTrueDamageStem);

    /// <summary>大黄蜂专属【织针】对应的确定性 <see cref="CardKeyword"/> 枚举值。</summary>
    public static CardKeyword NeedleKeyword => ModKeywordRegistry.GetCardKeyword(NeedleId);

    /// <summary>【强制真实伤害】对应的 <see cref="CardKeyword"/> 枚举值。</summary>
    public static CardKeyword ForcedTrueDamageKeyword => ModKeywordRegistry.GetCardKeyword(ForcedTrueDamageId);

    /// <summary>判断一张卡牌是否带有大黄蜂专属【织针】关键词（运行时关键词集合，含动态附加）。</summary>
    public static bool IsHornetNeedle(CardModel? card)
    {
        return card != null && card.Keywords.Contains(NeedleKeyword);
    }
}
