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
/// 初始牌「攻击」：
/// 1 费，【织针攻击】【佩戴】，造成 6 点伤害（打出后由 HornetStarterRelic.AfterCardPlayed 统一回复 1 点灵丝，上限 9）。
/// 空中状态下禁止打出（<see cref="IsPlayableInCurrentState"/>）。
/// TODO（后续阶段）：
/// - 处于敌人正面时 3% 概率触发拼刀，本回合降低该敌人 1 点攻击（需使用游戏确定性随机数）；
/// - 猎手纹章专注倍率与六身位攻击范围结算。
/// </summary>
public sealed class HornetAttack : HornetInitialCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_attack";

    /// <summary>「攻击」基础伤害（亦作为蓄力攻击 1.4 倍结算的兜底基准值）。</summary>
    public const decimal BaseDamage = 6m;

    public HornetAttack()
        : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy, true)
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

    /// <summary>空中状态下禁用初始牌「攻击」。</summary>
    protected override bool IsPlayableInCurrentState()
    {
        return base.Owner == null || !HornetRules.IsAirborne(base.Owner);
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");
        await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .Targeting(cardPlay.Target)
            .WithHitFx("vfx/vfx_attack_slash")
            .Execute(choiceContext);
        // 【织针攻击】的 +1 灵丝由 HornetStarterRelic.AfterCardPlayed 统一结算，不在单张牌里重复计算。
    }
}
