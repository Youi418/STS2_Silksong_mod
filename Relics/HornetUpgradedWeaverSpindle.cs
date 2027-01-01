using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Cards;
using SilksongMod.Mechanics;

namespace SilksongMod.Relics;

/// <summary>
/// 先古之民升级版初始遗物【织者圣纺锤】（<see cref="WeaverSpindle"/> 的继承子类）：
/// - 仅作为遗物数据、贴图与非战斗牌组【佩戴】关键词维护入口（全仓 <c>GetRelic&lt;WeaverSpindle&gt;()</c> 自动兼容）；
/// - 全部战斗内【佩戴】效果（战斗内临时附加【固有】+【保留】+【佩戴】、打出后回手、离手拉回与满手牌腾位）
///   均已迁至角色本体级非遗物驱动器 <see cref="HornetCharacterCombatDriver"/>：
///   只要玩家拥有本遗物，无论其是否被 Boss 禁用/融化，佩戴机制均 100% 正常生效。
/// </summary>
public sealed class HornetUpgradedWeaverSpindle : WeaverSpindle
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromKeyword(SilkKeywords.WornKeyword),
            HornetHoverTips.Bind());

    /// <summary>获得【织者圣纺锤】时立即同步牌组中所有纹章缚丝的【佩戴】关键词（战斗外看牌组即刻可见）。</summary>
    public override Task AfterObtained()
    {
        if (base.Owner != null)
        {
            ApplyWornKeywordsToDeckBinds(base.Owner);
        }

        return base.AfterObtained();
    }

    /// <summary>
    /// 幂等为指定玩家牌组中所有纹章缚丝补齐【佩戴】关键词，并清除旧存档可能残留的持久【固有】关键词。
    /// 严禁向持久牌组写入 <see cref="CardKeyword.Innate"/>：【固有】仅在战斗中由全端确定性的
    /// <see cref="HornetCharacterCombatDriver.TryModifyKeywordsInCombat"/> 临时附加，否则会参与联机 <c>SerializableCard</c> 校验并导致 State Divergence。
    /// </summary>
    internal static void ApplyWornKeywordsToDeckBinds(MegaCrit.Sts2.Core.Entities.Players.Player? player)
    {
        if (player?.Deck?.Cards == null)
        {
            return;
        }

        foreach (CardModel card in player.Deck.Cards)
        {
            if (card is not HornetCrestBindCard || !card.IsMutable)
            {
                continue;
            }

            if (!card.Keywords.Contains(SilkKeywords.WornKeyword))
            {
                card.AddKeyword(SilkKeywords.WornKeyword);
            }

            if (card.Keywords.Contains(CardKeyword.Innate))
            {
                card.RemoveKeyword(CardKeyword.Innate);
            }
        }
    }
}
