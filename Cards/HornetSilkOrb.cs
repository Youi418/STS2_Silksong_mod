using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 衍生牌「灵丝球」（Token，不进常规奖励/商店/战斗随机生成/修饰符池）：
/// 1 费，技能，抽 2 张牌（升级 2 → 3），消耗；仅由收割者缚丝/收割者蓄力斩在战斗中生成入手牌。
/// 反编译核实：<see cref="CardRarity.Token"/> 不会出现在常规奖励稀有度回绕（Common/Uncommon/Rare）
/// 与所有带稀有度过滤的 Uniform 奖励中；同时覆写 <c>CanBeGeneratedInCombat</c> / <c>CanBeGeneratedByModifiers</c> 为 false
/// 以排除战斗内随机生成与修饰符生成，且变换选项仅接受 Common/Uncommon/Rare 候选。
/// </summary>
public sealed class HornetSilkOrb : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_silk_orb";

    public HornetSilkOrb()
        : base(1, CardType.Skill, CardRarity.Token, TargetType.Self, false)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override bool CanBeGeneratedInCombat => false;

    public override bool CanBeGeneratedByModifiers => false;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Exhaust
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CardsVar(2)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, base.Owner);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Cards.UpgradeValueBy(1m);
    }
}
