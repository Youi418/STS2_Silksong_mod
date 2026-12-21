using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 初始牌「攻击」：
/// 2 费，【织针攻击】【佩戴】，造成 6 点伤害（实际命中结算 1 段含被格挡时回复 1 点灵丝并 +1 专注）。
/// 猎手纹章：仅 2～5 号位可命中；1/6 号位空挥（0 伤、不回丝、不叠专注、不触发拼刀）。
/// 处于敌人正面且实际命中（含被格挡）时 3% 概率触发拼刀（确定性随机数，本回合降低该敌人 1 点临时力量）。
/// 空中可打出（因不带【滞空】，打出后由 AirbornePower 在 AfterCardPlayed 正常触发落地）；蓄力期间禁止打出。
/// TODO（后续阶段）：六身位完整结算与猎手专注倍率界面细化。
/// </summary>
public sealed class HornetAttack : HornetInitialCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_attack";

    /// <summary>「攻击」基础伤害（亦作为蓄力攻击 1.4 倍结算的兜底基准值）。</summary>
    public const decimal BaseDamage = 6m;

    public HornetAttack()
        : base(2, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<CardKeyword> InitialKeywords =>
    [
        SilkKeywords.NeedleAttackKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip()
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move)
    ];

    /// <summary>蓄力期间禁用初始牌「攻击」；空中可打出（无【滞空】，打出后立即落地）。</summary>
    protected override bool IsPlayableInCurrentState()
    {
        return base.Owner == null || !HornetRules.IsCharging(base.Owner);
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");
        int landedHits = await HornetRules.ExecuteNeedleAttackAsync(
            choiceContext,
            base.Owner,
            this,
            cardPlay,
            cardPlay.Target,
            base.DynamicVars.Damage.BaseValue);

        // 仅处于敌人正面且实际命中（含被格挡；1/6 空挥 landedHits=0）时 3% 拼刀。
        await HunterFocusRules.TryTriggerParryAsync(
            choiceContext,
            base.Owner,
            cardPlay.Target,
            this,
            requireEnemyFront: true,
            landedHits);
    }
}
