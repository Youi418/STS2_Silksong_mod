using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂战后收集遗物【丝之心】（<see cref="RelicRarity.Event"/>，不进常规/商店池）：
/// - 单格叠加吸收机制（<see cref="IsStackable"/> = true、<see cref="ShowCounter"/> = true、
///   <see cref="DisplayAmount"/> = <see cref="CollectedCount"/>）；最多叠 <see cref="MaxStacks"/>（3）层；
/// - 每回合开始（<see cref="BeforeSideTurnStart"/>，<c>side == CombatSide.Player</c> 且持有者参与、战斗进行中）：
///   检查当前灵丝是否低于「已收集丝之心层数 + 织光仪层数」，若低于则 <see cref="SilkResource.GainSilk"/>
///   统一补足至目标值并 <c>Flash()</c>（首回合同样生效；与织光仪统一结算一次，避免重复补丝）。
/// </summary>
public sealed class HornetSilkHeartRelic : ModRelicTemplate
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_silk_heart";

    public const int MaxStacks = 3;

    [SavedProperty]
    public int CollectedCount { get; set; } = 1;

    public override RelicRarity Rarity => RelicRarity.Event;

    public override bool IsStackable => true;

    public override bool ShowCounter => true;

    public override int DisplayAmount => CollectedCount;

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

    public override async Task AfterObtained()
    {
        Player? owner = base.IsMutable ? base.Owner : null;
        if (owner == null)
        {
            return;
        }

        HornetSilkHeartRelic? existing = null;
        foreach (RelicModel relic in owner.Relics)
        {
            if (!ReferenceEquals(relic, this) && relic is HornetSilkHeartRelic other)
            {
                existing = other;
                break;
            }
        }

        if (existing != null)
        {
            await existing.AbsorbOneAsync();
            await RelicCmd.Remove(this);
            return;
        }

        InvokeDisplayAmountChanged();
    }

    /// <summary>在已有实例上吸收 1 个同名丝之心（上限 3 层），并刷新遗物角标。</summary>
    public async Task AbsorbOneAsync()
    {
        if (CollectedCount < MaxStacks)
        {
            CollectedCount++;
        }

        InvokeDisplayAmountChanged();
        Flash();
        await Task.CompletedTask;
    }

    /// <summary>每回合开始（含首回合）：若当前灵丝低于层数，自动补至等于层数。</summary>
    public override async Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player || !CombatManager.Instance.IsInProgress)
        {
            return;
        }

        Player? owner = base.IsMutable ? base.Owner : null;
        if (owner?.Creature == null || owner.Creature.IsDead || !ContainsParticipant(participants, owner.Creature))
        {
            return;
        }

        // 统一结算目标值：丝之心层数 + 织光仪层数（0 个丝之心时由织光仪 Power 自身负责补丝）。
        int target = Math.Min(MaxStacks, CollectedCount) + HornetWeavelightPower.GetBonusTargetFor(owner);
        if (target <= 0)
        {
            return;
        }

        int current = SilkResource.GetSilk(owner);
        if (current >= target)
        {
            return;
        }

        await SilkResource.GainSilk(owner, target - current, null);
        Flash();
    }

    /// <summary>指定玩家当前已收集的丝之心层数（未持有或已融化返回 0）。</summary>
    public static int GetCollectedCount(Player? player)
    {
        return player?.GetRelic<HornetSilkHeartRelic>() is { IsMelted: false } relic ? relic.CollectedCount : 0;
    }

    /// <summary>指定玩家是否已达叠加上限（3 层）。</summary>
    public static bool IsMaxed(Player? player)
    {
        return GetCollectedCount(player) >= MaxStacks;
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
