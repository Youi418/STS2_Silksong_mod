using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底技能牌「虚空浪潮」（Void Tide）：稀有，1 费，技能，自身，<see cref="CardKeyword.Exhaust"/> 消耗。
/// 施放瞬间对当前手牌拍快照（排除自身、纹章缚丝、X 费牌），记为 <see cref="HornetVoidTidePower"/>：
/// 本回合快照牌能量费归 0 且打出后强制送入消耗堆（优先于丝弹/针徽自动回手）；
/// 本回合每打出 1 张牌（不含自身），随机对 1 名存活敌人造成 5(8) 点无视力量伤害并召唤虚空触须。
/// 回合结束自动清除快照，未打出的牌恢复原费用与非消耗属性。
/// 原版演出：大黄蜂身前失心蕾丝武魂真身 + 敌方阵地深渊黑潮与横扫浪带；每次出牌改为目标身上漆黑尖刺触须猛抽。
/// </summary>
public sealed class HornetVoidTide : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_void_tide";
    private const string DamageVarName = "Damage";
    private const decimal BaseDamage = 5m;

    public HornetVoidTide()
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
            HoverTipFactory.FromPower<HornetVoidTidePower>(),
            HoverTipFactory.FromKeyword(CardKeyword.Exhaust));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(DamageVarName, BaseDamage)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner?.Creature == null || combatState == null || owner.Creature.IsDead)
        {
            return;
        }

        // 1) 施放瞬间的手牌快照：排除自身、纹章缚丝、X 费牌。
        List<CardModel> snapshot = [];
        CardPile? hand = CardPile.Get(PileType.Hand, owner);
        if (hand != null)
        {
            for (int i = 0; i < hand.Cards.Count; i++)
            {
                CardModel? card = hand.Cards[i];
                if (card == null
                    || !card.IsMutable
                    || !ReferenceEquals(card.Owner, owner)
                    || ReferenceEquals(card, this)
                    || card is HornetVoidTide
                    || card is HornetCrestBindCard
                    || card.EnergyCost.CostsX)
                {
                    continue;
                }

                snapshot.Add(card);
            }
        }

        // 2) 原版失心蕾丝武魂真身（大黄蜂身前）+ 敌方阵地黑潮与横扫暗紫黑浪。
        Vector2? casterCenter = HornetCombatVfx.GetCreatureCenter(owner.Creature);
        HornetCombatVfx.PlayLostLaceVoidTideAvatar(casterCenter, combatState);
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.LostLaceTideSfx);

        // 3) 施加本回合虚空浪潮状态（0 费 + 强制消耗 + 每次出牌触须抽击）。
        await HornetVoidTidePower.ApplyVoidTideAsync(
            choiceContext,
            owner.Creature,
            snapshot,
            base.DynamicVars[DamageVarName].BaseValue,
            this);

        if (CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding)
        {
            await Cmd.CustomScaledWait(0.16f, 0.20f);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[DamageVarName].UpgradeValueBy(3m);
    }
}
