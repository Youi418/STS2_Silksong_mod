using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂战后收集遗物【丝轴碎片】（<see cref="RelicRarity.Event"/>，不进常规/商店池）：
/// - 单格叠加吸收机制（<see cref="IsStackable"/> = true、<see cref="ShowCounter"/> = true、
///   <see cref="DisplayAmount"/> = <see cref="CollectedCount"/>）；
/// - 总上限 <see cref="MaxCollected"/>（12 个）；每集齐 2 个永久使灵丝上限 +1（至多 6 次，9 → 15）：
///   <see cref="BonusMaxSilk"/> = <c>Math.Min(6, CollectedCount / 2)</c>；
/// - 由 <see cref="HornetCharacterCombatDriver.ModifyMaxSecondaryResource"/> 在【寄生诅咒】压制判断之后累加，
///   保证寄生诅咒在手仍压至 3，平时与离手后永久生效。
/// </summary>
public sealed class HornetSpoolFragmentRelic : ModRelicTemplate
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_spool_fragment";

    public const int MaxCollected = 12;
    public const int MaxBonusMaxSilk = 6;
    public const int FragmentsPerBonus = 2;

    [SavedProperty]
    public int CollectedCount { get; set; } = 1;

    public override RelicRarity Rarity => RelicRarity.Event;

    public override bool IsStackable => true;

    public override bool ShowCounter => true;

    public override int DisplayAmount => CollectedCount;

    /// <summary>当前收集量提供的永久灵丝上限加成（0..6）。</summary>
    public int BonusMaxSilk => Math.Min(MaxBonusMaxSilk, CollectedCount / FragmentsPerBonus);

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

        HornetSpoolFragmentRelic? existing = null;
        foreach (RelicModel relic in owner.Relics)
        {
            if (!ReferenceEquals(relic, this) && relic is HornetSpoolFragmentRelic other)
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

    /// <summary>在已有实例上吸收 1 个同名碎片（上限 12），并刷新遗物角标。</summary>
    public async Task AbsorbOneAsync()
    {
        if (CollectedCount < MaxCollected)
        {
            CollectedCount++;
        }

        InvokeDisplayAmountChanged();
        Flash();
        await Task.CompletedTask;
    }

    /// <summary>指定玩家当前已收集的丝轴碎片数量（未持有或已融化返回 0）。</summary>
    public static int GetCollectedCount(Player? player)
    {
        return player?.GetRelic<HornetSpoolFragmentRelic>() is { IsMelted: false } relic ? relic.CollectedCount : 0;
    }

    /// <summary>指定玩家当前通过丝轴碎片获得的灵丝上限加成。</summary>
    public static int GetBonusMaxSilk(Player? player)
    {
        return player?.GetRelic<HornetSpoolFragmentRelic>() is { IsMelted: false } relic ? relic.BonusMaxSilk : 0;
    }

    /// <summary>指定玩家是否已达收集上限（12 个）。</summary>
    public static bool IsMaxed(Player? player)
    {
        return GetCollectedCount(player) >= MaxCollected;
    }
}
