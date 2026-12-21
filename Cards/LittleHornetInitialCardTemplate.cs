using System.Collections.Generic;
using MegaCrit.Sts2.Core.Entities.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂初始牌抽象基类（攻击 / 冲刺 / 跳跃 / 下劈 / 缚丝 / 蓄力攻击及临时衍生形态「冲刺攻击」）：
/// - 统一附加专属关键词【佩戴】（永久常驻手牌：战斗开始直接置入手牌、打出后强制回手、
///   回合结束由 ShouldRetainThisTurn 补丁原生留手、局外不可删除/不可变形），不再叠加原版【保留】；
/// - 统一实现【限空】关键词的可打出性：带有【限空】且当前不处于空中状态时禁止打出；
/// - 子类通过 <see cref="InitialKeywords"/> 声明各自词条，通过 <see cref="IsPlayableInCurrentState"/> 追加专属限制。
/// </summary>
public abstract class LittleHornetInitialCardTemplate : ModCardTemplate, ILittleHornetInitialCard
{
    protected LittleHornetInitialCardTemplate(
        int baseCost,
        CardType type,
        CardRarity rarity,
        TargetType target,
        bool showInCardLibrary = true)
        : base(baseCost, type, rarity, target, showInCardLibrary)
    {
    }

    /// <summary>子类声明的初始牌词条（基类会自动追加【佩戴】关键词）。</summary>
    protected virtual IEnumerable<CardKeyword> InitialKeywords => [];

    public sealed override IEnumerable<CardKeyword> CanonicalKeywords => [.. InitialKeywords, SilkKeywords.WornKeyword];

    protected override bool IsPlayable
    {
        get
        {
            if (SilkKeywords.HasAirborneOnly(this)
                && base.Owner != null
                && !LittleHornetRules.IsAirborne(base.Owner))
            {
                return false;
            }

            return IsPlayableInCurrentState();
        }
    }

    /// <summary>子类可覆写此方法追加额外可打出条件（例如「攻击」在空中禁用）。</summary>
    protected virtual bool IsPlayableInCurrentState()
    {
        return true;
    }
}
