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
///   2. 【缚丝】效果现正常受【力量】与【敏捷】的正负面加成影响（不再免疫力敏）。
/// - 本遗物仅保留槽位/动态变量/角标展示与手牌预览刷新；全部战斗钩子与回合状态已迁至角色本体级驱动器
///   <see cref="HornetCharacterCombatDriver"/>，即使遗物被 Boss 禁用/融化也照常生效。
/// </summary>
public sealed class HornetWandererCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_wanderer_crest";
    internal const int ExtraDrawsPerBonusHit = 3;
    private const string BonusHitsVar = "BonusHits";
    private const string FreeNeedleChargesVar = "FreeNeedleCharges";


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

    /// <summary>本回合已累计额外抽牌 + 弃牌堆召回次数转换的额外攻击段数（由角色驱动器维护）。</summary>
    public int BonusHitCount => HornetCharacterCombatDriver.GetWandererBonusHitCount(base.IsMutable ? base.Owner : null);

    /// <summary>本回合剩余免费快刀次数（每额外抽满 3 张同步 +1，回合/战斗起止清零；由角色驱动器维护）。</summary>
    public int FreeNeedleCharges => HornetCharacterCombatDriver.GetWandererFreeNeedleCharges(base.IsMutable ? base.Owner : null);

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

        return HornetCrestRules.GetActiveCrest(player) is HornetWandererCrest
            ? HornetCharacterCombatDriver.GetWandererBonusHitCount(player)
            : 0;
    }

    /// <summary>由角色驱动器刷新遗物悬停动态变量、角标与本地手牌预览（仅表现层）。</summary>
    internal void SyncCombatDisplay()
    {
        if (!base.IsMutable)
        {
            return;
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
        variables[FreeNeedleChargesVar].BaseValue = FreeNeedleCharges;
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
