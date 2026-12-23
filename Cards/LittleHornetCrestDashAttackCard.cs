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
/// 纹章专属冲刺攻击牌抽象基类（由「冲刺」将手牌中的纹章普通攻击牌原地替换得到）：
/// - Token 稀有度且不进随机池，不显示于卡牌图鉴，与本体共用【佩戴】逻辑槽位；
/// - 统一 2 费、基础伤害 6、蓄力禁用、【织针攻击】结算与灵丝提示；
/// - 命中结算后调用 <see cref="OnCrestDashAttackResolvedAsync"/> 供具体纹章追加专属效果；
/// - 打出后由基类统一变回当前激活纹章的普通攻击牌；
/// - 实现 <see cref="ILittleHornetAirborneSource"/>，空中打出时不会误触发落地。
/// </summary>
public abstract class LittleHornetCrestDashAttackCard : LittleHornetInitialCardTemplate, ILittleHornetAirborneSource
{
    protected LittleHornetCrestDashAttackCard()
        : base(2, CardType.Attack, CardRarity.Token, TargetType.AnyEnemy, false)
    {
    }

    protected abstract string AssetEntry { get; }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override bool CanBeGeneratedInCombat => false;

    public override bool CanBeGeneratedByModifiers => false;

    protected override IEnumerable<CardKeyword> InitialKeywords =>
    [
        SilkKeywords.NeedleAttackKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected virtual decimal BaseDamage => LittleHornetCrestAttackCard.DefaultBaseDamage;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move)
    ];

    /// <summary>蓄力期间禁用（由攻击牌在蓄力期间替换而来，与本体同享禁用态）。</summary>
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

        await OnCrestDashAttackResolvedAsync(choiceContext, cardPlay, landedHits);

        // 打出后变回当前激活纹章的普通攻击牌（由 OnPlayWrapper 在结算后执行 Transform 并强制回手）。
        if (base.Owner != null && base.CombatState != null)
        {
            base.TransformIntoAfterPlay = LittleHornetCrestRules.CreateActiveCrestCard(
                base.CombatState,
                base.Owner,
                LittleHornetCrestCardKind.Attack);
        }
    }

    /// <summary>【织针攻击】实际命中结算后的纹章专属扩展点（空挥时 landedHits = 0）。</summary>
    protected virtual Task OnCrestDashAttackResolvedAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        int landedHits)
    {
        return Task.CompletedTask;
    }
}
