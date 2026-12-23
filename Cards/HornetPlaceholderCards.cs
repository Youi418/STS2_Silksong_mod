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
/// 临时占位卡基类：用于在正式卡池内容补齐前，保证大黄蜂的战后卡牌奖励与商店具备必要的稀有度/类型兜底。
/// 当前仅保留尚未被正式卡覆盖的 3 个桶（Common Power 与 Rare Attack/Skill；Rare Power 已由「遥观仪」覆盖）：
/// Rare 桶为空时，部分按稀有度硬过滤的奖励来源（如 <c>CardFactory.CreateForReward</c> + 稀有度过滤）
/// 会因可选列表为空抛 <c>InvalidOperationException</c>；正式卡补齐后整组移除。
/// 卡图统一走 ExistsOrPlaceholder（回退原版 BETA 占位图）。
/// </summary>
public abstract class HornetPlaceholderCard : ModCardTemplate
{
    protected HornetPlaceholderCard(int cost, CardType type, CardRarity rarity, TargetType target)
        : base(cost, type, rarity, target, false)
    {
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
        System.ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");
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

