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
using SilksongMod.Powers;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 初始牌「蓄力攻击」：
/// 1 费，【织针攻击】【佩戴】。打出当回合不造成伤害、不回丝，向目标挂起「下回合开始时结算」的延后伤害
/// （通过 <see cref="ChargeAttackPendingPower"/> 记录目标）。
/// 默认猎手纹章：下回合造成 2 段伤害（每段为当前普通「攻击」牌伤害的 1.4 倍），每段命中触发 1 次【织针攻击】
/// （共回复 2 点灵丝）；目标已死亡时安全跳过。
/// 注意：本牌虽带有【织针攻击】关键词，但打出当回合由 HornetStarterRelic.AfterCardPlayed 特别跳过回丝，
/// 改由延后结算命中时回丝，避免当回合与结算回合重复回丝。
/// TODO（后续阶段）：其他纹章的蓄力攻击差异化效果。
/// </summary>
public sealed class HornetChargeAttack : HornetInitialCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_charge_attack";

    public HornetChargeAttack()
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
        new DamageVar(HornetAttack.BaseDamage, ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");

        ChargeAttackPendingPower? power = base.Owner.Creature.GetPower<ChargeAttackPendingPower>();
        if (power == null)
        {
            power = await PowerCmd.Apply<ChargeAttackPendingPower>(
                choiceContext,
                base.Owner.Creature,
                1m,
                base.Owner.Creature,
                this);
        }

        power?.AddPendingCharge(cardPlay.Target.CombatId);
    }
}
