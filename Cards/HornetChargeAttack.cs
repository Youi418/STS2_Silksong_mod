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
/// 初始牌「蓄力攻击」（阶段二基础版）：
/// 1 费，【织针攻击】，当前阶段先即时造成 6 点伤害（打出后由 HornetStarterRelic.AfterCardPlayed 统一回复 1 点灵丝，上限 9）。
/// TODO（后续阶段）：
/// - 改为「于下回合造成伤害」的延后结算；
/// - 猎手效果：下回合造成 2 段伤害（触发 2 次【织针攻击】，共回复 2 点灵丝），每段为当前普通「攻击」牌伤害的 1.4 倍；
/// - 其他纹章对蓄力攻击的差异化效果。
/// </summary>
public sealed class HornetChargeAttack : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_charge_attack";

    public HornetChargeAttack()
        : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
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

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");
        await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .Targeting(cardPlay.Target)
            .WithHitFx("vfx/vfx_attack_slash")
            .Execute(choiceContext);
    }
}
