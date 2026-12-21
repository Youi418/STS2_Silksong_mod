using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 衍生初始形态牌「冲刺攻击」（由「冲刺」将手牌中的「攻击」原地替换得到，共用 1 个牌位；
/// 令牌稀有度且不显示于卡牌库，不进入随机卡池/奖励池）：
/// 2 费，【织针攻击】【佩戴】，造成 6 点伤害（实际命中结算 1 段含被格挡时回复 1 点灵丝并 +1 专注）；
/// 猎手纹章（默认）：仅 2～5 号位可命中，实际命中敌人（含被格挡）后进入空中状态；
/// 1/6 号位空挥（0 伤、不回丝、不叠专注、不进入空中）但仍按原规则变回「攻击」；
/// 蓄力期间随「攻击」一并处于禁用状态；
/// 打出后变回「攻击」（<see cref="CardModel.TransformIntoAfterPlay"/>）并按初始牌规则强制回手。
/// TODO（后续阶段）：六身位位移/绕背表现；其他纹章下冲刺攻击的差异化效果。
/// </summary>
public sealed class HornetDashAttack : HornetInitialCardTemplate, IHornetAirborneSource
{
    private const string AssetEntry = "silksong_mod_card_hornet_dash_attack";

    public HornetDashAttack()
        : base(2, CardType.Attack, CardRarity.Token, TargetType.AnyEnemy, false)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override bool CanBeGeneratedInCombat => false;

    public override bool CanBeGeneratedByModifiers => false;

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
        new DamageVar(6m, ValueProp.Move)
    ];

    /// <summary>蓄力期间禁用（由「攻击」在蓄力期间替换而来，与「攻击」同享禁用态）。</summary>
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

        // 猎手纹章：2～5 号位实际命中敌人（含被完全格挡）后进入空中状态；1/6 号位空挥返回 0 段，不进入空中。
        if (landedHits > 0 && HornetRules.IsHunterCrestActive(base.Owner))
        {
            await HornetRules.EnterAirborneAsync(choiceContext, base.Owner, this);
        }

        // 打出后变回「攻击」；OnPlayWrapper 会在出牌结算后执行 Transform，随后按初始牌规则回手。
        // TODO(六身位): 冲刺攻击位移/绕背效果。
        base.TransformIntoAfterPlay = base.CombatState?.CreateCard<HornetAttack>(base.Owner);
    }
}
