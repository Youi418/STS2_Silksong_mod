using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂战后收集遗物【面具碎片】（<see cref="RelicRarity.Event"/>，不进常规/商店池）：
/// - 单格叠加吸收机制（<see cref="IsStackable"/> = true、<see cref="ShowCounter"/> = true、
///   <see cref="DisplayAmount"/> = <see cref="CollectedCount"/>）：重复获得时不新增遗物格，
///   而是在已有实例上 <see cref="AbsorbOneAsync"/> 并把新实例 <c>RelicCmd.Remove</c>；
/// - 总上限 <see cref="MaxCollected"/>（20 个）；每当 <see cref="CollectedCount"/> 达到 4/8/12/16/20
///   （<see cref="CollectedCount"/> % 4 == 0）时，<c>CreatureCmd.GainMaxHp(Owner.Creature, 10)</c>
///   （内部自动同步回复 10 点生命），至多触发 5 次。
/// </summary>
public sealed class HornetMaskShardRelic : ModRelicTemplate
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_mask_shard";

    public const int MaxCollected = 20;
    public const int MilestoneStep = 4;
    public const decimal MilestoneMaxHpGain = 10m;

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

        HornetMaskShardRelic? existing = null;
        foreach (RelicModel relic in owner.Relics)
        {
            if (!ReferenceEquals(relic, this) && relic is HornetMaskShardRelic other)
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

    /// <summary>在已有实例上吸收 1 个同名碎片：计数 +1，达 4 的倍数时触发 +10 最大生命并回复 10 点生命。</summary>
    public async Task AbsorbOneAsync()
    {
        if (CollectedCount < MaxCollected)
        {
            CollectedCount++;
            if (CollectedCount % MilestoneStep == 0)
            {
                Creature? creature = base.IsMutable ? base.Owner?.Creature : null;
                if (creature != null && !creature.IsDead)
                {
                    await CreatureCmd.GainMaxHp(creature, MilestoneMaxHpGain);
                }
            }
        }

        InvokeDisplayAmountChanged();
        Flash();
    }

    /// <summary>指定玩家当前已收集的面具碎片数量（未持有或已融化返回 0）。</summary>
    public static int GetCollectedCount(Player? player)
    {
        return player?.GetRelic<HornetMaskShardRelic>() is { IsMelted: false } relic ? relic.CollectedCount : 0;
    }

    /// <summary>指定玩家是否已达收集上限（20 个）。</summary>
    public static bool IsMaxed(Player? player)
    {
        return GetCollectedCount(player) >= MaxCollected;
    }
}
