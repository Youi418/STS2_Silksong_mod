using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 临时占位卡基类：用于在正式卡池内容补齐前，保证大黄蜂的战后卡牌奖励（3 选 1）与商店（含 Attack/Skill/Power）
/// 具备 Common / Uncommon / Rare 三种稀有度，不会因空池导致 <c>CardFactory.CreateForReward</c> 抛异常卡死。
/// 卡图统一走 ExistsOrPlaceholder（回退原版 BETA 占位图）。正式内容完成后整组移除即可。
/// </summary>
public abstract class HornetPlaceholderCard : ModCardTemplate
{
    protected HornetPlaceholderCard(int cost, CardType type, CardRarity rarity, TargetType target)
        : base(cost, type, rarity, target, false)
    {
    }
}

/// <summary>[占位] 普通攻击：1 费，造成 6 点伤害。</summary>
public sealed class HornetPlaceholderCommonAttack : HornetPlaceholderCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_placeholder_common_attack";

    public HornetPlaceholderCommonAttack()
        : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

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

/// <summary>[占位] 普通技能：1 费，抽 1 张牌。</summary>
public sealed class HornetPlaceholderCommonSkill : HornetPlaceholderCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_placeholder_common_skill";

    public HornetPlaceholderCommonSkill()
        : base(1, CardType.Skill, CardRarity.Common, TargetType.Self)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CardsVar(1)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, base.Owner);
    }
}

/// <summary>[占位] 普通能力：1 费，获得 1 点力量。</summary>
public sealed class HornetPlaceholderCommonPower : HornetPlaceholderCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_placeholder_common_power";

    public HornetPlaceholderCommonPower()
        : base(1, CardType.Power, CardRarity.Common, TargetType.Self)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromPower<StrengthPower>()
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<StrengthPower>(1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<StrengthPower>(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars["StrengthPower"].BaseValue,
            base.Owner.Creature,
            this);
    }
}

/// <summary>[占位] 罕见攻击：1 费，造成 9 点伤害。</summary>
public sealed class HornetPlaceholderUncommonAttack : HornetPlaceholderCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_placeholder_uncommon_attack";

    public HornetPlaceholderUncommonAttack()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(9m, ValueProp.Move)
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

/// <summary>[占位] 罕见技能：1 费，抽 2 张牌。</summary>
public sealed class HornetPlaceholderUncommonSkill : HornetPlaceholderCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_placeholder_uncommon_skill";

    public HornetPlaceholderUncommonSkill()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CardsVar(2)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, base.Owner);
    }
}

/// <summary>[占位] 罕见能力：1 费，获得 2 点力量。</summary>
public sealed class HornetPlaceholderUncommonPower : HornetPlaceholderCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_placeholder_uncommon_power";

    public HornetPlaceholderUncommonPower()
        : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromPower<StrengthPower>()
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<StrengthPower>(2m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<StrengthPower>(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars["StrengthPower"].BaseValue,
            base.Owner.Creature,
            this);
    }
}

/// <summary>[占位] 稀有攻击：1 费，造成 13 点伤害。</summary>
public sealed class HornetPlaceholderRareAttack : HornetPlaceholderCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_placeholder_rare_attack";

    public HornetPlaceholderRareAttack()
        : base(1, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(13m, ValueProp.Move)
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

/// <summary>[占位] 稀有技能：1 费，抽 3 张牌。</summary>
public sealed class HornetPlaceholderRareSkill : HornetPlaceholderCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_placeholder_rare_skill";

    public HornetPlaceholderRareSkill()
        : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CardsVar(3)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, base.Owner);
    }
}

/// <summary>[占位] 稀有能力：1 费，获得 3 点力量。</summary>
public sealed class HornetPlaceholderRarePower : HornetPlaceholderCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_placeholder_rare_power";

    public HornetPlaceholderRarePower()
        : base(1, CardType.Power, CardRarity.Rare, TargetType.Self)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromPower<StrengthPower>()
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<StrengthPower>(3m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<StrengthPower>(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars["StrengthPower"].BaseValue,
            base.Owner.Creature,
            this);
    }
}
