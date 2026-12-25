using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂专属遗物【飘泊者披风】（<see cref="RelicRarity.Uncommon"/>，进入 HornetRelicPool 常规池）：
/// - 战斗内显示计数器 0..4（本回合已打出的牌数，封顶 4；距第 4 张牌也可读为 4 - 计数）；
/// - <see cref="AfterCardPlayed"/>：当 <c>cardPlay.Player == Owner</c> 时计数 +1；
///   在计数恰好等于 4（每回合仅第 4 张牌触发一次）时：<c>Flash()</c>，
///   获得 6 点格挡（<see cref="ValueProp.Unpowered"/>）与 1 点灵丝（<see cref="SilkResource.GainSilk"/>）；
/// - 每回合开始（<see cref="BeforeSideTurnStart"/>，玩家方且持有者参与）及战斗开始/结束时重置为 0。
/// </summary>
public sealed class HornetDriftersCloakRelic : ModRelicTemplate
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_drifters_cloak";
    private const int TriggerCardCount = 4;
    private const decimal BlockGain = 6m;
    private const int SilkGain = 1;

    private int _cardsPlayedThisTurn;

    public override RelicRarity Rarity => RelicRarity.Uncommon;

    public override bool ShowCounter => CombatManager.Instance.IsInProgress;

    public override int DisplayAmount => Math.Min(TriggerCardCount, _cardsPlayedThisTurn);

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

    public override Task BeforeCombatStart()
    {
        ResetCounter();
        return Task.CompletedTask;
    }

    public override Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        Creature? ownerCreature = base.IsMutable ? base.Owner?.Creature : null;
        if (side == CombatSide.Player && ownerCreature != null && ContainsParticipant(participants, ownerCreature))
        {
            ResetCounter();
        }

        return Task.CompletedTask;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.IsMutable ? base.Owner : null;
        if (owner == null
            || cardPlay?.Card == null
            || cardPlay.Player != owner)
        {
            return;
        }

        _cardsPlayedThisTurn++;
        InvokeDisplayAmountChanged();
        if (_cardsPlayedThisTurn != TriggerCardCount)
        {
            return;
        }

        Flash();
        Creature? creature = owner.Creature;
        if (creature != null && !creature.IsDead)
        {
            await CreatureCmd.GainBlock(creature, BlockGain, ValueProp.Unpowered, null);
        }

        if (creature != null && !creature.IsDead)
        {
            await SilkResource.GainSilk(owner, SilkGain, null);
        }
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        ResetCounter();
        return Task.CompletedTask;
    }

    private void ResetCounter()
    {
        if (_cardsPlayedThisTurn == 0)
        {
            return;
        }

        _cardsPlayedThisTurn = 0;
        InvokeDisplayAmountChanged();
    }

    private static bool ContainsParticipant(IReadOnlyList<Creature>? participants, Creature ownerCreature)
    {
        if (participants == null)
        {
            return false;
        }

        for (int i = 0; i < participants.Count; i++)
        {
            if (ReferenceEquals(participants[i], ownerCreature))
            {
                return true;
            }
        }

        return false;
    }
}
