using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底攻击牌「取消后摇」（Cancel Recovery）：罕见，1 费，攻击，单体，带【织针】。
/// 造成 9(12) 点伤害（接入漫游者额外段数）；若本回合打出过任意工具牌（红/蓝/黄），
/// 回复 1 点能量并额外获得 1 点灵丝（与织针默认 1 丝合计共获 2 丝）。
/// </summary>
public sealed class HornetCancelRecovery : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_cancel_recovery";

    public HornetCancelRecovery()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        SilkKeywords.NeedleKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(9m, ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        if (owner?.Creature == null || cardPlay.Target == null)
        {
            return;
        }

        bool playedTool = WeaverSpindle.HasPlayedToolThisTurn(owner);
        int hits = 1 + HornetWandererCrest.GetBonusHitCount(owner);

        await HornetCrestAttackCard.ExecuteHunterAttackAsync(
            this,
            choiceContext,
            cardPlay,
            base.DynamicVars.Damage.BaseValue,
            hitCount: hits);

        if (playedTool && !owner.Creature.IsDead)
        {
            await PlayerCmd.GainEnergy(1m, owner);
            await SilkResource.GainSilk(owner, 1, this);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(3m);
    }
}
