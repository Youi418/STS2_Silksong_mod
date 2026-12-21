using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// [测试] 限空抽牌测试：0 费攻击（令牌稀有度、非初始牌），带【限空】，造成 4 点伤害并抽 1 张牌。
/// 普通非初始牌：打出后正常进入弃牌堆，回合结束正常弃置，洗牌后回到抽牌堆。
/// 用于实机验证：
/// 1. 处于空中状态抽牌时，若抽牌堆存在带【限空】的牌（如下劈 / 本牌），优先将其抽上手；
/// 2. 空中打出本牌（不带【滞空】）结算后立刻落地，并重置下劈费用。
/// 阶段验收用测试牌，后续可直接从初始牌组与注册表中移除。
/// </summary>
public sealed class HornetTestAirborneDraw : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_test_airborne_draw";

    public HornetTestAirborneDraw()
        : base(0, CardType.Attack, CardRarity.Token, TargetType.AnyEnemy, false)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        SilkKeywords.AirborneOnlyKeyword
    ];

    /// <summary>【限空】：仅在处于空中状态时可打出。</summary>
    protected override bool IsPlayable =>
        base.Owner != null && (!SilkKeywords.HasAirborneOnly(this) || HornetRules.IsAirborne(base.Owner));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(4m, ValueProp.Move),
        new CardsVar(1)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");
        await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .Targeting(cardPlay.Target)
            .WithHitFx("vfx/vfx_attack_slash")
            .Execute(choiceContext);
        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, base.Owner);
    }
}
