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
/// 纹章专属普通攻击牌抽象基类（各纹章子类继承，如「猎手攻击」）：
/// - 统一【佩戴】与【织针攻击】词条、2 费、基础伤害 6、灵丝悬停提示；
/// - 统一蓄力禁用判断（<see cref="LittleHornetRules.IsCharging"/>）；
/// - 统一【织针攻击】结算（<see cref="LittleHornetRules.ExecuteNeedleAttackAsync"/>：回丝 / 专注 / 射程空挥），
///   结算后调用 <see cref="OnCrestAttackResolvedAsync"/> 供具体纹章追加专属效果（如拼刀）；
/// - 不带【滞空】：空中可打出，打出后由 AirbornePower 正常触发落地。
/// </summary>
public abstract class LittleHornetCrestAttackCard : LittleHornetInitialCardTemplate
{
    /// <summary>所有纹章普通攻击牌的基础伤害默认值（亦作为蓄力攻击伤害计算的兜底基准）。</summary>
    public const decimal DefaultBaseDamage = 6m;

    protected LittleHornetCrestAttackCard()
        : base(2, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy, true)
    {
    }

    protected abstract string AssetEntry { get; }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<CardKeyword> InitialKeywords =>
    [
        SilkKeywords.NeedleAttackKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected virtual decimal BaseDamage => DefaultBaseDamage;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move)
    ];

    /// <summary>蓄力期间禁用普通攻击；空中可打出（无【滞空】，打出后立即落地）。</summary>
    protected override bool IsPlayableInCurrentState()
    {
        return base.Owner == null || !LittleHornetRules.IsCharging(base.Owner);
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");
        int landedHits = await LittleHornetRules.ExecuteNeedleAttackAsync(
            choiceContext,
            base.Owner,
            this,
            cardPlay,
            cardPlay.Target,
            base.DynamicVars.Damage.BaseValue);

        await OnCrestAttackResolvedAsync(choiceContext, cardPlay, landedHits);
    }

    /// <summary>【织针攻击】实际命中结算后的纹章专属扩展点（空挥时 landedHits = 0）。</summary>
    protected virtual Task OnCrestAttackResolvedAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        int landedHits)
    {
        return Task.CompletedTask;
    }
}
