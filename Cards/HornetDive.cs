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
/// 初始牌「下劈」（阶段二基础版）：
/// 1 费，【织针攻击】，造成 6 点伤害（打出后由 HornetStarterRelic.AfterCardPlayed 统一回复 1 点灵丝，上限 9）。
/// TODO（后续阶段）：
/// - 【限空】：仅在空中状态解除禁用（阶段二暂允许随时打出）；【滞空】关键词；
/// - 费用递增：每打出一次费用 +1，落地后重置为 1 费；
/// - 猎手纹章：下劈后身位变化 1；击中怪物一次后再打出，身位不再变化，落地时重置该锁定；
/// - 空中状态抽牌时优先抽取【限空】牌。
/// </summary>
public sealed class HornetDive : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_dive";

    public HornetDive()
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
