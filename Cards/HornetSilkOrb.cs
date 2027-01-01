using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

using MegaCrit.Sts2.Core.HoverTips;
namespace SilksongMod.Cards;

/// <summary>
/// 衍生牌「灵丝球」（Token，不进常规奖励/商店/战斗随机生成/修饰符池）：
/// 0 费，技能，消耗；获得 1 点灵丝并抽 1(2) 张牌；仅由收割者缚丝/灵魂收割/收割者蓄力斩在战斗中生成入手牌。
/// 反编译核实：<see cref="CardRarity.Token"/> 不会出现在常规奖励与带稀有度过滤的奖励中；
/// 覆写 <c>CanBeGeneratedInCombat</c> / <c>CanBeGeneratedByModifiers</c> 为 false 排除随机生成，且变换选项仅接受普通奖励候选。
/// </summary>
public sealed class HornetSilkOrb : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_silk_orb";
    private const string SilkVar = "Silk";

    public HornetSilkOrb()
        : base(0, CardType.Skill, CardRarity.Token, TargetType.Self, false)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null));

    public override bool CanBeGeneratedInCombat => false;

    public override bool CanBeGeneratedByModifiers => false;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        SilksongModSettings.HighCeilingMode
            ? [CardKeyword.Exhaust]
            : [CardKeyword.Exhaust, CardKeyword.Ethereal];

    /// <summary>动态关键词兜底：标准模式保留【虚无】，高上限模式移除【虚无】（兼容中途切换设置）。</summary>
    public override bool TryModifyKeywordsInCombat(CardModel card, ISet<CardKeyword> keywords)
    {
        if (!ReferenceEquals(card, this) || !card.IsMutable)
        {
            return false;
        }

        if (SilksongModSettings.HighCeilingMode)
        {
            return keywords.Remove(CardKeyword.Ethereal);
        }

        return keywords.Add(CardKeyword.Ethereal);
    }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(SilkVar, 1m),
        new CardsVar(1)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        await SilkResource.GainSilk(base.Owner, (int)base.DynamicVars[SilkVar].BaseValue, this);

        if (base.Owner.Creature != null && !base.Owner.Creature.IsDead)
        {
            await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, base.Owner);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Cards.UpgradeValueBy(1m);
    }
}
