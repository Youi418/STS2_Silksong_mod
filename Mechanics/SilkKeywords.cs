using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Content;
using STS2RitsuLib.Keywords;

namespace SilksongMod.Mechanics;

/// <summary>
/// 大黄蜂专属卡牌关键词/标记的统一入口。
/// - 【织针攻击】：打出带有该关键词的卡牌时，由 <see cref="Relics.LittleHornetStarterRelic.AfterCardPlayed"/> 统一为大黄蜂增加灵丝；
/// - 【滞空】：处于空中状态时，打出带有该词条的卡牌不会落地；
/// - 【限空】：仅能在空中状态打出；空中状态抽牌时优先抽取带有该词条的卡牌；
/// - 【佩戴】：大黄蜂体系一等核心词条。带有该词条的牌在战斗中强制常驻手牌（期望清单对账），
///   且局外不可删除、不可变形；初始 6 张牌（含「冲刺攻击」形态）永久带有【佩戴】，
///   白/红/蓝/黄牌装备进纹章槽位时获得【佩戴】，卸下后解除。
/// 通过 RitsuLib 的模组关键词系统注册，卡面描述与悬停提示由 RitsuLib 自动注入。
/// </summary>
public static class SilkKeywords
{
    /// <summary>
    /// 大黄蜂专属【织针】的模组内局部词干；限定 ID 为 SILKSONG_MOD_KEYWORD_NEEDLE。
    /// 与【织针攻击】（<see cref="NeedleAttackStem"/>，SILKSONG_MOD_KEYWORD_NEEDLE_ATTACK）相互独立。
    /// </summary>
    public const string NeedleStem = "NEEDLE";

    /// <summary>【织针攻击】的模组内局部词干；限定 ID 为 SILKSONG_MOD_KEYWORD_NEEDLE_ATTACK。</summary>
    public const string NeedleAttackStem = "NEEDLE_ATTACK";

    /// <summary>【滞空】的模组内局部词干；限定 ID 为 SILKSONG_MOD_KEYWORD_STAY_AIRBORNE。</summary>
    public const string StayAirborneStem = "STAY_AIRBORNE";

    /// <summary>【限空】的模组内局部词干；限定 ID 为 SILKSONG_MOD_KEYWORD_AIRBORNE_ONLY。</summary>
    public const string AirborneOnlyStem = "AIRBORNE_ONLY";

    /// <summary>【佩戴】的模组内局部词干；限定 ID 为 SILKSONG_MOD_KEYWORD_WORN。</summary>
    public const string WornStem = "WORN";

    /// <summary>【强制真实伤害】的模组内局部词干；限定 ID 为 SILKSONG_MOD_KEYWORD_FORCED_TRUE_DAMAGE。</summary>
    public const string ForcedTrueDamageStem = "FORCED_TRUE_DAMAGE";

    /// <summary>大黄蜂专属【织针】的限定关键词 ID（SILKSONG_MOD_KEYWORD_NEEDLE）。</summary>
    public static string NeedleId =>
        ModContentRegistry.GetQualifiedKeywordId(SilksongModInitializer.ModId, NeedleStem);

    /// <summary>【织针攻击】的限定关键词 ID（对应 card_keywords 本地化键前缀）。</summary>
    public static string NeedleAttackId =>
        ModContentRegistry.GetQualifiedKeywordId(SilksongModInitializer.ModId, NeedleAttackStem);

    /// <summary>【滞空】的限定关键词 ID（对应 card_keywords 本地化键前缀）。</summary>
    public static string StayAirborneId =>
        ModContentRegistry.GetQualifiedKeywordId(SilksongModInitializer.ModId, StayAirborneStem);

    /// <summary>【限空】的限定关键词 ID（对应 card_keywords 本地化键前缀）。</summary>
    public static string AirborneOnlyId =>
        ModContentRegistry.GetQualifiedKeywordId(SilksongModInitializer.ModId, AirborneOnlyStem);

    /// <summary>【佩戴】的限定关键词 ID（对应 card_keywords 本地化键前缀）。</summary>
    public static string WornId =>
        ModContentRegistry.GetQualifiedKeywordId(SilksongModInitializer.ModId, WornStem);

    /// <summary>【强制真实伤害】的限定关键词 ID（对应 card_keywords 本地化键前缀）。</summary>
    public static string ForcedTrueDamageId =>
        ModContentRegistry.GetQualifiedKeywordId(SilksongModInitializer.ModId, ForcedTrueDamageStem);

    /// <summary>大黄蜂专属【织针】对应的确定性 <see cref="CardKeyword"/> 枚举值。</summary>
    public static CardKeyword NeedleKeyword => ModKeywordRegistry.GetCardKeyword(NeedleId);

    /// <summary>
    /// 【织针攻击】对应的确定性 <see cref="CardKeyword"/> 枚举值，
    /// 卡牌通过重写 <see cref="CardModel.CanonicalKeywords"/> 携带此关键词。
    /// </summary>
    public static CardKeyword NeedleAttackKeyword => ModKeywordRegistry.GetCardKeyword(NeedleAttackId);

    /// <summary>【滞空】对应的 <see cref="CardKeyword"/> 枚举值。</summary>
    public static CardKeyword StayAirborneKeyword => ModKeywordRegistry.GetCardKeyword(StayAirborneId);

    /// <summary>【限空】对应的 <see cref="CardKeyword"/> 枚举值。</summary>
    public static CardKeyword AirborneOnlyKeyword => ModKeywordRegistry.GetCardKeyword(AirborneOnlyId);

    /// <summary>【佩戴】对应的 <see cref="CardKeyword"/> 枚举值。</summary>
    public static CardKeyword WornKeyword => ModKeywordRegistry.GetCardKeyword(WornId);

    /// <summary>【强制真实伤害】对应的 <see cref="CardKeyword"/> 枚举值。</summary>
    public static CardKeyword ForcedTrueDamageKeyword => ModKeywordRegistry.GetCardKeyword(ForcedTrueDamageId);

    /// <summary>判断一张卡牌是否带有大黄蜂专属【织针】关键词（运行时关键词集合，含动态附加）。</summary>
    public static bool IsHornetNeedle(CardModel? card)
    {
        return card != null && card.Keywords.Contains(NeedleKeyword);
    }

    /// <summary>判断一张卡牌是否带有【织针攻击】关键词（运行时关键词集合，含动态附加）。</summary>
    public static bool IsNeedleAttack(CardModel? card)
    {
        return card != null && card.Keywords.Contains(NeedleAttackKeyword);
    }

    /// <summary>判断一张卡牌是否带有【滞空】关键词。</summary>
    public static bool HasStayAirborne(CardModel? card)
    {
        return card != null && card.Keywords.Contains(StayAirborneKeyword);
    }

    /// <summary>判断一张卡牌是否带有【限空】关键词。</summary>
    public static bool HasAirborneOnly(CardModel? card)
    {
        return card != null && card.Keywords.Contains(AirborneOnlyKeyword);
    }

    /// <summary>【限空】语义：只能在空中状态打出。</summary>
    public static bool IsAirborneOnly(CardModel? card)
    {
        return HasAirborneOnly(card);
    }

    /// <summary>判断一张卡牌是否带有【佩戴】关键词（初始牌为常驻自带；槽位牌在装备后动态添加、卸下后移除）。</summary>
    public static bool HasWorn(CardModel? card)
    {
        return card != null && card.Keywords.Contains(WornKeyword);
    }
}
