using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// [测试] 耗丝重击：0 费攻击，消耗 3 点灵丝，造成 15 点伤害；灵丝不足 3 点时不可打出。
/// 灵丝费用通过 RitsuLib 次级资源卡牌费用系统挂接（<c>SecondaryCosts().Set</c>），
/// 不足时自动禁止打出，打出时自动扣丝。阶段二验收入口，后续可移除。
/// </summary>
public sealed class HornetTestSilkStrike : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_test_silk_strike";

    /// <summary>灵丝消耗量。</summary>
    public const int SilkCost = 3;

    public HornetTestSilkStrike()
        : base(0, CardType.Attack, CardRarity.Token, TargetType.AnyEnemy, false)
    {
        this.SecondaryCosts().Set(SilkResource.Id, SilkCost);
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip()
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(15m, ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");
        // 灵丝已在 SpendResources 阶段由 RitsuLib 自动校验并扣除。
        await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .Targeting(cardPlay.Target)
            .WithHitFx("vfx/vfx_attack_blunt", null, "blunt_attack.mp3")
            .Execute(choiceContext);
    }
}
