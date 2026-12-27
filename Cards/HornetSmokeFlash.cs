using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底技能牌「烟闪」（Smoke Flash）：罕见，1 费，技能，全体敌人，无消耗。
/// 对全体存活敌人施加 2(3) 层【虚弱】；随后从当前手牌中选择任意张牌（可跳过，可弃置空匣红工具）弃置，
/// 再抽取“实际弃置张数 + 1（仅升级版）”张牌（升级版选 0 张仍抽 1 张）。
/// 原版演出：特罗比奥展翼武魂真身 → 十字绯红舞台强光 + 粉红闪光烟雾粒子。
/// </summary>
public sealed class HornetSmokeFlash : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_smoke_flash";
    private const string WeakVarName = "Weak";
    private const decimal BaseWeak = 2m;

    public HornetSmokeFlash()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.AllEnemies, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromPower<WeakPower>());

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(WeakVarName, BaseWeak)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner?.Creature == null || combatState == null || owner.Creature.IsDead)
        {
            return;
        }

        HornetCombatVfx.PlayTrobbioSmokeFlashAvatar(owner.Creature, combatState);

        // 1) 对全体存活敌人施加虚弱（必须先于后续弃牌/抽牌结算）。
        decimal weakAmount = base.DynamicVars[WeakVarName].BaseValue;
        List<Creature> enemies = [];
        IReadOnlyList<Creature>? hittable = combatState.HittableEnemies;
        if (hittable != null)
        {
            for (int i = 0; i < hittable.Count; i++)
            {
                Creature? enemy = hittable[i];
                if (enemy != null && !enemy.IsDead)
                {
                    enemies.Add(enemy);
                }
            }
        }

        for (int i = 0; i < enemies.Count; i++)
        {
            Creature enemy = enemies[i];
            if (owner.Creature.IsDead || enemy.IsDead)
            {
                continue;
            }

            if (enemy.CanReceivePowers)
            {
                await PowerCmd.Apply<WeakPower>(
                    choiceContext,
                    enemy,
                    weakAmount,
                    owner.Creature,
                    this);
            }
        }

        if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        // 2) 从当前手牌选择任意张（可 0 张，包含空匣红工具）弃置。
        int discarded = 0;
        CardPile? hand = CardPile.Get(PileType.Hand, owner);
        int maxSelect = hand?.Cards.Count ?? 0;
        if (maxSelect > 0)
        {
            IEnumerable<CardModel> selected = await CardSelectCmd.FromHand(
                choiceContext,
                owner,
                new CardSelectorPrefs(base.SelectionScreenPrompt, 0, maxSelect),
                filter: card => card != null
                                && card.IsMutable
                                && ReferenceEquals(card.Owner, owner)
                                && !ReferenceEquals(card, this),
                source: this);

            List<CardModel> toDiscard = [];
            foreach (CardModel card in selected)
            {
                if (card == null
                    || !card.IsMutable
                    || !ReferenceEquals(card.Owner, owner)
                    || ReferenceEquals(card, this)
                    || card.Pile?.Type != PileType.Hand)
                {
                    continue;
                }

                toDiscard.Add(card);
            }

            for (int i = 0; i < toDiscard.Count; i++)
            {
                if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
                {
                    break;
                }

                CardModel card = toDiscard[i];
                if (card.Pile?.Type != PileType.Hand)
                {
                    continue;
                }

                await CardCmd.Discard(choiceContext, card);
                discarded++;
            }
        }

        // 3) 抽取 实际弃置张数 + 升级版额外 1 张。
        int drawCount = discarded + (base.IsUpgraded ? 1 : 0);
        if (drawCount > 0
            && !owner.Creature.IsDead
            && CombatManager.Instance.IsInProgress
            && !CombatManager.Instance.IsOverOrEnding)
        {
            await CardPileCmd.Draw(choiceContext, drawCount, owner);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[WeakVarName].UpgradeValueBy(1m);
    }
}
