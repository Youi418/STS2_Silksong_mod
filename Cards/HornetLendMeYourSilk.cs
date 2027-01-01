using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.Relics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底技能牌「借我点丝」（Lend Me Your Silk）：稀有，1(0) 费，技能，自身，<see cref="CardKeyword.Exhaust"/> 消耗。
/// 将当前灵丝精准补满至实际上限（不溢出、不触发丝轴延展器溢出抽牌），并施加本回合有效的
/// <see cref="HornetFreeSilkPower"/>：期间所有固定灵丝消耗牌视为消耗 0 点灵丝（排除 X 丝牌【编织者丝弹】）。
/// </summary>
public sealed class HornetLendMeYourSilk : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_lend_me_your_silk";

    public HornetLendMeYourSilk()
        : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Exhaust
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromPower<HornetFreeSilkPower>(),
            HoverTipFactory.FromKeyword(CardKeyword.Exhaust));

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        if (owner?.Creature == null || owner.Creature.IsDead)
        {
            return;
        }

        // 原版苍白之母武魂真身 + 纯白丝网强光 + 涌丝粒子流向大黄蜂与灵丝计数器。
        HornetCombatVfx.PlaySilkMotherAvatar(owner.Creature, base.CombatState);

        // 精准补满至当前动态上限（含丝轴碎片 / 丝轴延展器加成），缺失量恰等于 gap，溢出必为 0。
        // 收割者纹章激活时灵丝无上限，改按「名义上限或当前灵丝 +9」给出合理保底补丝，避免 int 上限异常。
        int maxSilk = SilkResource.GetMaxSilk(owner);
        if (SilkResource.IsUnlimitedMax(owner))
        {
            maxSilk = System.Math.Max(SilkResource.MaxSilk, SilkResource.GetSilk(owner) + 9);
        }

        int missing = System.Math.Max(0, maxSilk - SilkResource.GetSilk(owner));
        if (missing > 0)
        {
            await SilkResource.GainSilk(owner, missing, this);
        }

        if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        await PowerCmd.Apply<HornetFreeSilkPower>(
            choiceContext,
            owner.Creature,
            1m,
            owner.Creature,
            this);
        SilkResource.RefreshHandCardPreviews(owner);
    }

    protected override void OnUpgrade()
    {
        base.EnergyCost.UpgradeBy(-1);
    }
}
