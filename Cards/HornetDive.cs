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
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 初始牌「下劈」：
/// 1 费（递增），【织针攻击】【滞空】【限空】【佩戴】；仅能在空中状态打出（由 HornetInitialCardTemplate 的【限空】检查统一拦截）。
/// 造成 6 点伤害（打出后由 HornetStarterRelic.AfterCardPlayed 统一回复 1 点灵丝，上限 9）。
/// 每次打出后本牌能量费用 +1（写入本牌基础费用），落地时由 AirbornePower.AfterRemoved 重置回 1 费。
/// TODO（后续阶段 · 猎手纹章）：
/// - 下劈后身位变化 1；击中怪物一次后再打出，身位不再变化；落地时重置该锁定；
/// - 六身位锁定与攻击范围结算。
/// </summary>
public sealed class HornetDive : HornetInitialCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_dive";

    public HornetDive()
        : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<CardKeyword> InitialKeywords =>
    [
        SilkKeywords.NeedleAttackKeyword,
        SilkKeywords.StayAirborneKeyword,
        SilkKeywords.AirborneOnlyKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip()
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(6m, ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");
        await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .Targeting(cardPlay.Target)
            .WithHitFx("vfx/vfx_attack_slash")
            .Execute(choiceContext);

        // 空中每打出一次「下劈」费用 +1（落地时由 AirbornePower.AfterRemoved → HornetRules.ResetDiveCosts 重置回 1 费）。
        int nextBaseCost = base.EnergyCost.GetWithModifiers(CostModifiers.None) + 1;
        base.EnergyCost.SetCustomBaseCost(nextBaseCost);
    }
}
