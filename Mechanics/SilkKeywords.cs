using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Content;
using STS2RitsuLib.Keywords;

namespace SilksongMod.Mechanics;

/// <summary>
/// 大黄蜂专属卡牌关键词/标记的统一入口。
/// 目前定义【织针攻击】：打出带有该关键词的卡牌时，由 <see cref="Relics.HornetStarterRelic.AfterCardPlayed"/> 统一为大黄蜂增加灵丝。
/// 通过 RitsuLib 的模组关键词系统注册，卡面描述与悬停提示由 RitsuLib 自动注入。
/// </summary>
public static class SilkKeywords
{
    /// <summary>【织针攻击】的模组内局部词干；限定 ID 为 SILKSONG_MOD_KEYWORD_NEEDLE_ATTACK。</summary>
    public const string NeedleAttackStem = "NEEDLE_ATTACK";

    /// <summary>【织针攻击】的限定关键词 ID（对应 card_keywords 本地化键前缀）。</summary>
    public static string NeedleAttackId =>
        ModContentRegistry.GetQualifiedKeywordId(SilksongModInitializer.ModId, NeedleAttackStem);

    /// <summary>
    /// 【织针攻击】对应的确定性 <see cref="CardKeyword"/> 枚举值，
    /// 卡牌通过重写 <see cref="CardModel.CanonicalKeywords"/> 携带此关键词。
    /// </summary>
    public static CardKeyword NeedleAttackKeyword => ModKeywordRegistry.GetCardKeyword(NeedleAttackId);

    /// <summary>判断一张卡牌是否带有【织针攻击】关键词（运行时关键词集合，含动态附加）。</summary>
    public static bool IsNeedleAttack(CardModel? card)
    {
        return card != null && card.Keywords.Contains(NeedleAttackKeyword);
    }
}
