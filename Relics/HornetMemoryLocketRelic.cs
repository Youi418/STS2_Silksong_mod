using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using SilksongMod.UI;
using STS2RitsuLib.Interactions.RightClick;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂商店 / Boss 奖励专属储存型遗物【忆境纪念盒】（<see cref="RelicRarity.Event"/>，不进原版随机商店池）：
/// - 单格叠加储存（<see cref="IsStackable"/> = true、<see cref="ShowCounter"/> = true、
///   <see cref="DisplayAmount"/> = <see cref="StoredCount"/>），重复获得不新增遗物格而是累加数量；
/// - 获得时不再强制弹窗消耗；非战斗时间右键点击遗物，直接打开可视化纹章界面并高亮所有锁定灰槽：
///   在界面中长按任意锁定灰槽 1.5 秒，经 <see cref="HornetCrestSyncAction"/> 全端同步解锁并消耗 1 个；
///   按 Esc / 关闭界面零消耗；
/// - 全部已持有纹章均无锁定灰槽时右键仅弹 Toast 提示且不消耗，可留存至获得新纹章后使用。
/// </summary>
public sealed class HornetMemoryLocketRelic : ModRelicTemplate, IModRightClickableRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_memory_locket";

    public override RelicRarity Rarity => RelicRarity.Event;

    public override int MerchantCost => 100;

    public override bool IsStackable => true;

    public override bool HasUponPickupEffect => false;

    public override bool ShowCounter => true;

    /// <summary>[SavedProperty] 当前单格内储存的【忆境纪念盒】数量。</summary>
    [SavedProperty]
    public int StoredCount { get; set; } = 1;

    public override int DisplayAmount => StoredCount;

    /// <summary>商店常驻购买入口由独立按钮承担，不再占用原版商店随机遗物槽。</summary>
    public override bool IsAllowedInShops => false;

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

    /// <summary>仅当队伍中存在仍有锁定灰槽的大黄蜂玩家时允许出现（全部解锁后商店不再刷新）。</summary>
    protected override bool IsAllowedInternal(IRunState runState)
    {
        if (runState == null)
        {
            return false;
        }

        IReadOnlyList<Player> players = runState.Players;
        if (players == null)
        {
            return false;
        }

        foreach (Player player in players)
        {
            if (player != null
                && HornetCrestRules.IsHornetPlayer(player)
                && WeaverSpindle.HasAnyLockedCrestSlot(player))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 获得时单格叠加吸收：若已存在另一枚纪念盒则数量 +1 并移除新实例；
    /// 否则首次获得保持至少 1 个并刷新计数显示。绝不在此处弹窗或消耗。
    /// </summary>
    public override async Task AfterObtained()
    {
        Player? owner = base.IsMutable ? base.Owner : null;
        if (owner == null)
        {
            return;
        }

        HornetMemoryLocketRelic? existing = null;
        foreach (RelicModel relic in owner.Relics)
        {
            if (!ReferenceEquals(relic, this) && relic is HornetMemoryLocketRelic other)
            {
                existing = other;
                break;
            }
        }

        if (existing != null)
        {
            existing.AddOne();
            await RelicCmd.Remove(this);
            return;
        }

        StoredCount = Math.Max(1, StoredCount);
        InvokeDisplayAmountChanged();
    }

    /// <summary>在已有单格实例上叠加 1 个纪念盒并刷新角标/闪光。</summary>
    public void AddOne()
    {
        StoredCount++;
        InvokeDisplayAmountChanged();
        Flash();
    }

    /// <summary>
    /// 消耗 1 个储存的纪念盒：数量减 1 并刷新角标；归零时移除本遗物，否则闪光提示。
    /// </summary>
    public async Task ConsumeOneAsync()
    {
        if (StoredCount <= 0)
        {
            return;
        }

        StoredCount--;
        InvokeDisplayAmountChanged();
        if (StoredCount <= 0)
        {
            await RelicCmd.Remove(this);
        }
        else
        {
            Flash();
        }
    }

    // ===== 非战斗右键交互 =====

    /// <summary>右键本地快速筛选：仅本遗物响应；战斗中给出轻提示并返回 false。</summary>
    public bool CanHandleRightClickLocal(ModRightClickContext context)
    {
        if (!ReferenceEquals(context.Model, this))
        {
            return false;
        }

        if (CombatManager.Instance.IsInProgress)
        {
            HornetCrestMenu.ShowCombatBlockedToast();
            return false;
        }

        return true;
    }

    /// <summary>右键同步执行前校验：非战斗时间、大黄蜂玩家且仍有储存数量。</summary>
    public bool CanExecuteRightClick(ModRightClickExecutionContext context)
    {
        return !CombatManager.Instance.IsInProgress
               && context.Player != null
               && HornetCrestRules.IsHornetPlayer(context.Player)
               && StoredCount > 0;
    }

    /// <summary>右键点击：本地玩家非战斗时间打开可视化纹章界面并高亮锁定灰槽；无锁定灰槽时仅 Toast 提示不消耗。</summary>
    public Task OnRightClick(ModRightClickExecutionContext context)
    {
        if (context.Player == null
            || !LocalContext.IsMe(context.Player)
            || CombatManager.Instance.IsInProgress
            || StoredCount <= 0)
        {
            return Task.CompletedTask;
        }

        if (!WeaverSpindle.HasAnyLockedCrestSlot(context.Player))
        {
            HornetCrestMenu.ShowNoLockedSlotToast();
            return Task.CompletedTask;
        }

        HornetCrestMenu.Open(context.Player, highlightLockedSlots: true);
        return Task.CompletedTask;
    }
}
