using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 漫游者纹章（织巢礼拜堂三选一获取，<see cref="RelicRarity.Event"/>，不进常规遗物池）：
/// - 槽位：白 1（开 1/锁 0）｜红 1（开 1/锁 0）｜蓝 2（开 0/锁 2）｜黄 3（开 2/锁 1）；
/// - 专属牌：`[漫游者]攻击` / `[漫游者]缚丝` / `[漫游者]蓄力斩`；
/// - 常驻被动【疾风连斩】（仅本纹章为当前激活纹章时生效）：
///   1. 本回合内每额外抽 3 张牌（不含回合开始自然摸牌；含弃牌堆召回手牌，不含 Play 区回手与衍生生成），
///      所有【织针】攻击与【蓄力斩】攻击段数 +1，并获得 1 次「免费快刀」：使下一张能量消耗 ≥ 1 的
///      【织针】攻击牌本回合能量消耗变为 0（不作用于【蓄力斩】/其他牌/0 费牌；重放不消耗次数）；
///      均可叠加，回合结束/战斗起止清零，遗物角标显示额外段数，悬停描述展示当前额外段数与剩余免费快刀；
///   2. 全局力敏免疫：定向抵消【力量】与【敏捷】的正负加算，不屏蔽虚弱/易伤/脆弱、燧石板、棘刺手环、盐袋等其他乘区。
/// </summary>
public sealed class HornetWandererCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_wanderer_crest";
    private const int ExtraDrawsPerBonusHit = 3;
    private const string BonusHitsVar = "BonusHits";
    private const string FreeNeedleChargesVar = "FreeNeedleCharges";

    private bool _inPlayerTurn;
    private int _extraDrawsThisTurn;
    private int _freeNeedleCharges;
    private bool _evaluatingOriginalCost;

    public override RelicRarity Rarity => RelicRarity.Event;

    public override int WhiteSlotTotal => 1;

    public override int RedSlotTotal => 1;

    public override int BlueSlotTotal => 2;

    public override int YellowSlotTotal => 3;

    public override int DefaultUnlockedWhite => 1;

    public override int DefaultUnlockedRed => 1;

    public override int DefaultUnlockedBlue => 0;

    public override int DefaultUnlockedYellow => 2;

    public override Type AttackCardType => typeof(HornetWandererAttack);

    public override Type BindCardType => typeof(HornetWandererBind);

    public override Type? ChargeAttackCardType => typeof(HornetWandererChargeSlash);

    /// <summary>本回合已累计额外抽牌 + 弃牌堆召回次数转换的额外攻击段数。</summary>
    public int BonusHitCount => _extraDrawsThisTurn / ExtraDrawsPerBonusHit;

    /// <summary>本回合剩余免费快刀次数（每额外抽满 3 张同步 +1，回合/战斗起止清零）。</summary>
    public int FreeNeedleCharges => _freeNeedleCharges;

    protected override IEnumerable<DynamicVar> CanonicalVars
    {
        get
        {
            foreach (DynamicVar variable in base.CanonicalVars)
            {
                yield return variable;
            }

            yield return new IntVar(BonusHitsVar, 0m);
            yield return new IntVar(FreeNeedleChargesVar, 0m);
        }
    }

    public override bool ShowCounter =>
        base.IsMutable
        && CombatManager.Instance.IsInProgress
        && ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this);

    public override int DisplayAmount => BonusHitCount;

    public override RelicAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicOutlineTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicIconOutlinePlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicBigIconPlaceholder));

    /// <summary>指定玩家当前激活纹章为漫游者纹章且战斗进行中时，返回本回合额外攻击段数；否则返回 0。</summary>
    public static int GetBonusHitCount(Player? player)
    {
        if (player == null || !CombatManager.Instance.IsInProgress)
        {
            return 0;
        }

        return HornetCrestRules.GetActiveCrest(player) is HornetWandererCrest crest
            ? crest.BonusHitCount
            : 0;
    }

    /// <summary>
    /// 动态减费：剩余免费快刀 > 0 时，将持有者手牌中能量消耗 ≥ 1 的【织针】攻击牌费用变为 0。
    /// 严格排除【蓄力斩】（无【织针】标签）、红/白/黄工具牌及已为 0 费的牌（如飞针冲刺）。
    /// </summary>
    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (_evaluatingOriginalCost
            || !base.IsMutable
            || base.Owner == null
            || _freeNeedleCharges <= 0
            || !CombatManager.Instance.IsInProgress
            || !ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this)
            || card == null
            || !card.IsMutable
            || card.Owner != base.Owner
            || card.Type != CardType.Attack
            || card.EnergyCost.CostsX
            || !SilkKeywords.IsHornetNeedle(card)
            || originalCost < 1m)
        {
            return false;
        }

        modifiedCost = 0m;
        return true;
    }

    /// <summary>
    /// 重入守卫下读取卡牌当前基础/其他减费后费用：调用 GetWithModifiers(All) 时屏蔽本纹章的免费快刀钩子，
    /// 供 AfterCardPlayed 校验本次出牌前费用确实 ≥ 1（0 费牌如飞针冲刺不扣免费快刀次数）。
    /// </summary>
    private bool HasBaseOrPreDiscountEnergyCost(CardModel card)
    {
        _evaluatingOriginalCost = true;
        try
        {
            return card.EnergyCost.GetWithModifiers(CostModifiers.All) >= 1;
        }
        finally
        {
            _evaluatingOriginalCost = false;
        }
    }

    /// <summary>
    /// 出牌后扣减免费快刀次数：仅正常首轮打出的【织针】攻击牌（PlayIndex == 0 且非自动打出）生效，
    /// 严格排除所有重放轮次与 0 费牌；扣次后立即刷新剩余手牌费用预览与遗物动态提示。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await base.AfterCardPlayed(choiceContext, cardPlay);

        if (!base.IsMutable
            || base.Owner == null
            || _freeNeedleCharges <= 0
            || cardPlay?.Card == null)
        {
            return;
        }

        CardModel card = cardPlay.Card;
        if (cardPlay.PlayIndex != 0
            || cardPlay.IsAutoPlay
            || cardPlay.Player != base.Owner
            || card.Type != CardType.Attack
            || card.EnergyCost.CostsX
            || !SilkKeywords.IsHornetNeedle(card)
            || !card.IsMutable
            || card.Owner != base.Owner
            || !CombatManager.Instance.IsInProgress
            || !ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this)
            || !HasBaseOrPreDiscountEnergyCost(card))
        {
            return;
        }

        _freeNeedleCharges--;
        SyncWandererDynamicVars();
        InvokeDisplayAmountChanged();
        RefreshHandCardPreviews(base.Owner);
    }

    /// <summary>全局力敏免疫之一：定向抵消持有者攻击受到的【力量】加算。
    /// 红色工具的力量抵消已由 <see cref="WeaverSpindle.ModifyDamageAdditive"/> 负责，此处必须跳过避免双抵消。
    /// </summary>
    public override decimal ModifyDamageAdditive(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (base.Owner?.Creature == null
            || !ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this)
            || dealer != base.Owner.Creature
            || !props.IsPoweredAttack()
            || cardSource is HornetRedToolCard)
        {
            return 0m;
        }

        StrengthPower? strength = dealer.GetPower<StrengthPower>();
        return strength != null && strength.Amount != 0 ? -strength.Amount : 0m;
    }

    /// <summary>全局力敏免疫之二：定向抵消持有者卡牌/怪物行动格挡受到的【敏捷】加算。</summary>
    public override decimal ModifyBlockAdditive(
        Creature target,
        decimal amount,
        ValueProp props,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (base.Owner?.Creature == null
            || !ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this)
            || target != base.Owner.Creature
            || !props.IsPoweredCardOrMonsterMoveBlock())
        {
            return 0m;
        }

        DexterityPower? dexterity = target.GetPower<DexterityPower>();
        return dexterity != null && dexterity.Amount != 0 ? -dexterity.Amount : 0m;
    }

    public override Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && base.IsMutable)
        {
            _extraDrawsThisTurn = 0;
            _freeNeedleCharges = 0;
            _inPlayerTurn = true;
            SyncWandererDynamicVars();
            InvokeDisplayAmountChanged();
            RefreshHandCardPreviews(base.Owner);
        }

        return Task.CompletedTask;
    }

    public override Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && base.IsMutable)
        {
            _extraDrawsThisTurn = 0;
            _freeNeedleCharges = 0;
            _inPlayerTurn = false;
            SyncWandererDynamicVars();
            InvokeDisplayAmountChanged();
            RefreshHandCardPreviews(base.Owner);
        }

        return Task.CompletedTask;
    }

    /// <summary>常规额外抽牌（排除回合开始自然摸牌 fromHandDraw=true）计入过牌段数。</summary>
    public override Task AfterCardDrawn(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw)
    {
        if (!base.IsMutable
            || base.Owner == null
            || card == null
            || card.Owner != base.Owner
            || !_inPlayerTurn
            || fromHandDraw
            || !CombatManager.Instance.IsInProgress
            || !ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this))
        {
            return Task.CompletedTask;
        }

        CountExtraDraw();
        return Task.CompletedTask;
    }

    /// <summary>弃牌堆召回手牌（如蛛攀术+）计入过牌段数；天然排除 Play 区回手与衍生生成牌。</summary>
    public override Task AfterCardChangedPiles(CardModel card, PileType oldPileType, AbstractModel? clonedBy)
    {
        if (!base.IsMutable
            || base.Owner == null
            || card == null
            || card.Owner != base.Owner
            || !_inPlayerTurn
            || !CombatManager.Instance.IsInProgress
            || oldPileType != PileType.Discard
            || card.Pile?.Type != PileType.Hand
            || clonedBy != null
            || !ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this))
        {
            return Task.CompletedTask;
        }

        CountExtraDraw();
        return Task.CompletedTask;
    }

    public override Task BeforeCombatStart()
    {
        _extraDrawsThisTurn = 0;
        _freeNeedleCharges = 0;
        _inPlayerTurn = false;
        SyncWandererDynamicVars();
        InvokeDisplayAmountChanged();
        RefreshHandCardPreviews(base.Owner);
        return base.BeforeCombatStart();
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        _extraDrawsThisTurn = 0;
        _freeNeedleCharges = 0;
        _inPlayerTurn = false;
        SyncWandererDynamicVars();
        InvokeDisplayAmountChanged();
        RefreshHandCardPreviews(base.Owner);
        return base.AfterCombatEnd(room);
    }

    private void CountExtraDraw()
    {
        _extraDrawsThisTurn++;
        if (_extraDrawsThisTurn % ExtraDrawsPerBonusHit == 0)
        {
            _freeNeedleCharges++;
        }

        SyncWandererDynamicVars();
        InvokeDisplayAmountChanged();
        RefreshHandCardPreviews(base.Owner);
    }

    /// <summary>同步遗物悬停描述的动态变量（当前额外段数与剩余免费快刀）。</summary>
    private void SyncWandererDynamicVars()
    {
        if (!base.IsMutable)
        {
            return;
        }

        DynamicVarSet variables = DynamicVars;
        variables[BonusHitsVar].BaseValue = BonusHitCount;
        variables[FreeNeedleChargesVar].BaseValue = _freeNeedleCharges;
    }

    /// <summary>纯表现层：刷新本地手牌中受额外段数影响的卡牌预览（段数变量在 UpdateCardPreview 中动态读取）。</summary>
    private void RefreshHandCardPreviews(Player? owner)
    {
        if (owner == null
            || !base.IsMutable
            || !LocalContext.IsMe(owner)
            || !CombatManager.Instance.IsInProgress)
        {
            return;
        }

        CardPile? hand = CardPile.Get(PileType.Hand, owner);
        if (hand == null)
        {
            return;
        }

        for (int i = 0; i < hand.Cards.Count; i++)
        {
            CardModel card = hand.Cards[i];
            if (card == null
                || !card.IsMutable
                || card.Owner != owner
                || !NeedsWandererPreviewRefresh(card))
            {
                continue;
            }

            NCard? node = NCard.FindOnTable(card, PileType.Hand);
            if (node != null && GodotObject.IsInstanceValid(node))
            {
                node.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
            }
        }
    }

    /// <summary>所有手牌中的【织针】攻击牌（额外段数/免费快刀费用预览）与全部【蓄力斩】需刷新预览。</summary>
    private static bool NeedsWandererPreviewRefresh(CardModel card)
    {
        return (card.Type == CardType.Attack && SilkKeywords.IsHornetNeedle(card))
               || card is HornetCrestAttackCard
               || card is HornetSwiftNeedleDash
               || card is HornetCrestChargeSlashCard;
    }
}
