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
using SilksongMod.Relics;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底牌「飞针冲刺」：普通，0 费 + 1 灵丝，攻击，带【织针】；
/// 造成 3 点伤害并抽 1(2) 张牌（升级不再增加伤害，改为抽牌 +1）；演出复用基础攻击的 9 帧猎手突刺动作与前冲归位。
/// </summary>
public sealed class HornetSwiftNeedleDash : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_swift_needle_dash";

    public HornetSwiftNeedleDash()
        : base(0, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, true)
    {
        // 附加卡牌第二费用（灵丝 1 点）：需至少 1 丝打出，打出后由【织针】自动回 1 丝。
        this.SecondaryCosts().Set(SilkResource.Id, 1);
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
        new DamageVar(3m, ValueProp.Move),
        new CardsVar(1),
        new WandererBonusHitVar(1)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        int hits = Math.Max(1, 1 + HornetWandererCrest.GetBonusHitCount(base.Owner));
        await HornetCrestAttackCard.ExecuteHunterAttackAsync(
            this,
            choiceContext,
            cardPlay,
            base.DynamicVars.Damage.BaseValue,
            hitCount: hits);

        if (base.Owner == null)
        {
            return;
        }

        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, base.Owner);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Cards.UpgradeValueBy(1m);
    }
}
