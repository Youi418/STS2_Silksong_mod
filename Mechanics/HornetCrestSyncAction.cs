using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Relics;
using SilksongMod.UI;

namespace SilksongMod.Mechanics;

/// <summary>【织者纺锤】纹章/槽位网络同步操作类型。</summary>
public enum HornetCrestSyncOp : byte
{
    SwitchCrest = 1,
    EquipCrestSlot = 2,
    UnequipCrestSlot = 3,
    EquipUniversalSlot = 4,
    UnequipUniversalSlot = 5,
    UnlockGreySlot = 6,
    PurchaseMemoryLocket = 7,
    ClaimStarterCrest = 8,
}

/// <summary>
/// 【织者纺锤】纹章与槽位同步网络动作（实现 <see cref="INetAction"/>，由 ActionTypes 自动反射扫入模组子类表）：
/// 宿主/客户端经 <see cref="ActionQueueSynchronizer.RequestEnqueue"/> 广播后，所有端以确定性顺序执行同一修改，
/// 避免仅本地修改导致离开房间/火堆/商店时 StateDivergence。
/// </summary>
public struct NetHornetCrestSyncAction : INetAction, IPacketSerializable
{
    public byte op;
    public string crestId;
    public byte slotColor;
    public string cardId;
    public int slotIndex;

    public GameAction ToGameAction(Player player)
    {
        return new HornetCrestSyncAction(
            player,
            (HornetCrestSyncOp)op,
            crestId ?? string.Empty,
            (HornetSlotColor)slotColor,
            cardId ?? string.Empty,
            slotIndex);
    }

    public void Serialize(PacketWriter writer)
    {
        writer.WriteByte(op);
        writer.WriteString(crestId ?? string.Empty);
        writer.WriteByte(slotColor);
        writer.WriteString(cardId ?? string.Empty);
        writer.WriteInt(slotIndex);
    }

    public void Deserialize(PacketReader reader)
    {
        op = reader.ReadByte();
        crestId = reader.ReadString() ?? string.Empty;
        slotColor = reader.ReadByte();
        cardId = reader.ReadString() ?? string.Empty;
        slotIndex = reader.ReadInt();
    }

    public override string ToString()
    {
        return $"NetHornetCrestSyncAction op={op} crest={crestId} slotColor={slotColor} card={cardId} slotIndex={slotIndex}";
    }
}

/// <summary>
/// 【织者纺锤】纹章切换 / 主纹章槽位织入与卸下 / 蜕形纹章通用槽织入与卸下 / 商店购买忆境纪念盒的联机同步动作。
/// 全端（Host + 全部 Client）在 <see cref="ExecuteAction"/> 中执行完全相同的确定性修改，
/// 完成后统一调用 <see cref="HornetCrestRules.SyncPlayerCrestState"/>。
/// </summary>
public sealed class HornetCrestSyncAction : GameAction
{
    private readonly record struct DispatchKey(
        ulong OwnerId,
        byte Op,
        string CrestId,
        byte SlotColor,
        string CardId,
        int SlotIndex);

    private static readonly object PendingLock = new();
    private static readonly Dictionary<DispatchKey, Queue<TaskCompletionSource<bool>>> PendingClientExecutions = new();

    private readonly Player _player;
    private readonly HornetCrestSyncOp _op;
    private readonly string _crestId;
    private readonly HornetSlotColor _slotColor;
    private readonly string _cardId;
    private readonly int _slotIndex;

    public HornetCrestSyncAction(
        Player player,
        HornetCrestSyncOp op,
        string crestId = "",
        HornetSlotColor slotColor = HornetSlotColor.White,
        string cardId = "",
        int slotIndex = -1)
    {
        _player = player;
        _op = op;
        _crestId = crestId ?? string.Empty;
        _slotColor = slotColor;
        _cardId = cardId ?? string.Empty;
        _slotIndex = slotIndex;
    }

    public override ulong OwnerId => _player.NetId;

    public override GameActionType ActionType => GameActionType.NonCombat;

    protected override async Task ExecuteAction()
    {
        DispatchKey key = BuildKey();
        try
        {
            if (CombatManager.Instance.IsInProgress || _player == null)
            {
                return;
            }

            switch (_op)
            {
                case HornetCrestSyncOp.SwitchCrest:
                {
                    HornetCrestRelic? targetCrest = FindCrest(_crestId);
                    WeaverSpindle? spindle = _player.GetRelic<WeaverSpindle>();
                    if (targetCrest != null && spindle != null)
                    {
                        spindle.TrySwitchActiveCrest(_player, targetCrest);
                    }

                    break;
                }
                case HornetCrestSyncOp.EquipCrestSlot:
                {
                    HornetCrestRelic? targetCrest = FindCrest(_crestId);
                    CardModel? deckCard = FindDeckCard(_cardId);
                    if (targetCrest != null && deckCard != null)
                    {
                        targetCrest.TryEquipCard(_player, _slotColor, deckCard, _slotIndex);
                    }

                    break;
                }
                case HornetCrestSyncOp.UnequipCrestSlot:
                {
                    HornetCrestRelic? targetCrest = FindCrest(_crestId);
                    if (targetCrest != null)
                    {
                        targetCrest.TryUnequipSlot(_player, _slotColor, _slotIndex);
                    }

                    break;
                }
                case HornetCrestSyncOp.EquipUniversalSlot:
                {
                    HornetVesticrestRelic? vesticrest = _player.GetRelic<HornetVesticrestRelic>();
                    CardModel? deckCard = FindDeckCard(_cardId);
                    if (vesticrest != null && deckCard != null)
                    {
                        vesticrest.TryEquipCard(_player, _slotColor, deckCard);
                    }

                    break;
                }
                case HornetCrestSyncOp.UnequipUniversalSlot:
                {
                    HornetVesticrestRelic? vesticrest = _player.GetRelic<HornetVesticrestRelic>();
                    if (vesticrest != null)
                    {
                        vesticrest.TryUnequipSlot(_slotColor);
                    }

                    break;
                }
                case HornetCrestSyncOp.PurchaseMemoryLocket:
                {
                    if (_player == null || !WeaverSpindle.HasAnyLockedCrestSlot(_player))
                    {
                        break;
                    }

                    int price = HornetMemoryLocketShopButton.GetEffectivePrice(_player);
                    if (_player.Gold < price)
                    {
                        break;
                    }

                    if (price > 0)
                    {
                        await PlayerCmd.LoseGold(price, _player, GoldLossType.Spent);
                    }

                    await RelicCmd.Obtain<HornetMemoryLocketRelic>(_player);
                    break;
                }
                case HornetCrestSyncOp.UnlockGreySlot:
                {
                    HornetMemoryLocketRelic? locket = _player.GetRelic<HornetMemoryLocketRelic>();
                    if (locket is not { IsMelted: false, StoredCount: > 0 })
                    {
                        return;
                    }

                    HornetCrestRelic? targetCrest = FindCrest(_crestId);
                    if (targetCrest == null || targetCrest.GetLockedCount(_slotColor) <= 0)
                    {
                        return;
                    }

                    if (!targetCrest.UnlockNextSlot(_slotColor))
                    {
                        return;
                    }

                    WeaverSpindle? spindle = _player.GetRelic<WeaverSpindle>();
                    if (spindle != null)
                    {
                        spindle.TotalUnlockedGreySlots++;
                    }

                    HornetCrestRules.SyncPlayerCrestState(_player);
                    await locket.ConsumeOneAsync();
                    return;
                }
                case HornetCrestSyncOp.ClaimStarterCrest:
                {
                    WeaverSpindle? spindle = _player.GetRelic<WeaverSpindle>();
                    if (spindle == null || !spindle.PendingStarterCrestChoice)
                    {
                        break;
                    }

                    // 空串/纯空白表示放弃领取（仅保留猎手）；其余按逗号拆分为 ModelId.Entry 列表。
                    // 严格白名单校验全部条目，任意非法条目则整体拒绝（不清理 Pending、不发放任何纹章）。
                    List<RelicModel> starterCrestsToClaim = [];
                    string rawCrestIds = _crestId ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(rawCrestIds))
                    {
                        string[] parts = rawCrestIds.Split(',');
                        bool containsInvalid = false;
                        foreach (string part in parts)
                        {
                            string crestEntry = part.Trim();
                            if (crestEntry.Length == 0)
                            {
                                continue;
                            }

                            RelicModel? canonical = ResolveStarterCrestCanonical(crestEntry);
                            if (canonical == null)
                            {
                                containsInvalid = true;
                                break;
                            }

                            bool duplicate = false;
                            foreach (RelicModel existing in starterCrestsToClaim)
                            {
                                if (string.Equals(existing.Id.Entry, canonical.Id.Entry, StringComparison.Ordinal))
                                {
                                    duplicate = true;
                                    break;
                                }
                            }

                            if (!duplicate)
                            {
                                starterCrestsToClaim.Add(canonical);
                            }
                        }

                        if (containsInvalid)
                        {
                            break;
                        }
                    }

                    spindle.PendingStarterCrestChoice = false;
                    HornetCrestRelic? firstChosenCrest = null;
                    foreach (RelicModel canonicalStarterCrest in starterCrestsToClaim)
                    {
                        string crestEntry = canonicalStarterCrest.Id.Entry;
                        HornetCrestRelic? chosenCrest = FindCrest(crestEntry);
                        if (chosenCrest == null)
                        {
                            RelicModel obtained = await RelicCmd.Obtain(canonicalStarterCrest.ToMutable(), _player);
                            chosenCrest = obtained as HornetCrestRelic ?? FindCrest(crestEntry);
                        }

                        if (firstChosenCrest == null && chosenCrest != null)
                        {
                            firstChosenCrest = chosenCrest;
                        }
                    }

                    if (firstChosenCrest != null)
                    {
                        spindle.TrySwitchActiveCrest(_player, firstChosenCrest);
                    }

                    HornetCrestRules.SyncPlayerCrestState(_player);
                    break;
                }
            }

            HornetCrestRules.SyncPlayerCrestState(_player);
        }
        finally
        {
            NotifyLocalExecution(key);
        }
    }

    public override INetAction ToNetAction()
    {
        return new NetHornetCrestSyncAction
        {
            op = (byte)_op,
            crestId = _crestId ?? string.Empty,
            slotColor = (byte)_slotColor,
            cardId = _cardId ?? string.Empty,
            slotIndex = _slotIndex,
        };
    }

    /// <summary>
    /// 静态派发入口：将动作交给原生 ActionQueueSynchronizer 广播，等待全端执行完毕（或客户端本地回传实例执行完毕）。
    /// 单人/宿主模式等待 <see cref="GameAction.CompletionTask"/>；客户端原实例不会本地入队，
    /// 由广播回传创建的同一数据动作执行时通过本地等待桥接完成，避免 UI 永久挂起。
    /// 客户端等待超过 8 秒未回传时清理等待项、记录警告并返回 <c>false</c>，避免界面流程死锁。
    /// </summary>
    public static async Task<bool> DispatchAsync(
        Player player,
        HornetCrestSyncOp op,
        string crestId = "",
        HornetSlotColor slotColor = HornetSlotColor.White,
        string cardId = "",
        int slotIndex = -1)
    {
        if (player == null)
        {
            return false;
        }

        RunManager? runManager = RunManager.Instance;
        ActionQueueSynchronizer? synchronizer = runManager?.ActionQueueSynchronizer;
        if (runManager == null || synchronizer == null)
        {
            return false;
        }

        string normalizedCrestId = crestId ?? string.Empty;
        string normalizedCardId = cardId ?? string.Empty;
        HornetCrestSyncAction action = new(
            player,
            op,
            normalizedCrestId,
            slotColor,
            normalizedCardId,
            slotIndex);

        bool isClient = runManager.NetService.Type == NetGameType.Client;
        DispatchKey key = new(
            player.NetId,
            (byte)op,
            normalizedCrestId,
            (byte)slotColor,
            normalizedCardId,
            slotIndex);
        TaskCompletionSource<bool>? clientWait = isClient ? RegisterClientWait(key) : null;
        try
        {
            synchronizer.RequestEnqueue(action);
            if (clientWait != null)
            {
                Task<bool> replyTask = clientWait.Task;
                Task timeoutTask = Task.Delay(TimeSpan.FromSeconds(8));
                Task completedTask = await Task.WhenAny(replyTask, timeoutTask);
                if (!ReferenceEquals(completedTask, replyTask))
                {
                    UnregisterClientWait(key, clientWait);
                    Log.Warn($"[SilksongMod] 纹章同步等待超时（8s）：op={op} crest={normalizedCrestId} color={slotColor} card={normalizedCardId} slotIndex={slotIndex}");
                    return false;
                }

                await replyTask;
                return true;
            }

            await action.CompletionTask;
            return true;
        }
        catch
        {
            if (clientWait != null)
            {
                UnregisterClientWait(key, clientWait);
            }

            throw;
        }
    }

    private DispatchKey BuildKey()
    {
        return new DispatchKey(
            _player?.NetId ?? 0UL,
            (byte)_op,
            _crestId ?? string.Empty,
            (byte)_slotColor,
            _cardId ?? string.Empty,
            _slotIndex);
    }

    /// <summary>
    /// 联机精简模式「开局纹章自由多选」合法候选（固定顺序）：收割者 / 漫游者 / 野兽 / 女巫 / 建筑师 / 萨满。
    /// </summary>
    private static RelicModel? ResolveStarterCrestCanonical(string? crestId)
    {
        if (string.IsNullOrEmpty(crestId))
        {
            return null;
        }

        RelicModel reaper = ModelDb.Relic<HornetReaperCrest>();
        if (string.Equals(crestId, reaper.Id.Entry, StringComparison.Ordinal))
        {
            return reaper;
        }

        RelicModel wanderer = ModelDb.Relic<HornetWandererCrest>();
        if (string.Equals(crestId, wanderer.Id.Entry, StringComparison.Ordinal))
        {
            return wanderer;
        }

        RelicModel beast = ModelDb.Relic<HornetBeastCrest>();
        if (string.Equals(crestId, beast.Id.Entry, StringComparison.Ordinal))
        {
            return beast;
        }

        RelicModel witch = ModelDb.Relic<HornetWitchCrest>();
        if (string.Equals(crestId, witch.Id.Entry, StringComparison.Ordinal))
        {
            return witch;
        }

        RelicModel architect = ModelDb.Relic<HornetArchitectCrest>();
        if (string.Equals(crestId, architect.Id.Entry, StringComparison.Ordinal))
        {
            return architect;
        }

        RelicModel shaman = ModelDb.Relic<HornetShamanCrest>();
        if (string.Equals(crestId, shaman.Id.Entry, StringComparison.Ordinal))
        {
            return shaman;
        }

        return null;
    }

    private HornetCrestRelic? FindCrest(string? crestId)
    {
        if (string.IsNullOrEmpty(crestId))
        {
            return null;
        }

        foreach (RelicModel relic in _player.Relics)
        {
            if (relic is HornetCrestRelic crest
                && string.Equals(crest.Id.Entry, crestId, StringComparison.Ordinal))
            {
                return crest;
            }
        }

        return null;
    }

    private CardModel? FindDeckCard(string? cardId)
    {
        if (string.IsNullOrEmpty(cardId))
        {
            return null;
        }

        foreach (CardModel card in _player.Deck.Cards)
        {
            if (card != null && string.Equals(card.Id.Entry, cardId, StringComparison.Ordinal))
            {
                return card;
            }
        }

        return null;
    }

    private static TaskCompletionSource<bool> RegisterClientWait(DispatchKey key)
    {
        TaskCompletionSource<bool> waiter = new();
        lock (PendingLock)
        {
            if (!PendingClientExecutions.TryGetValue(key, out Queue<TaskCompletionSource<bool>>? queue))
            {
                queue = new Queue<TaskCompletionSource<bool>>();
                PendingClientExecutions[key] = queue;
            }

            queue.Enqueue(waiter);
        }

        return waiter;
    }

    private static void UnregisterClientWait(DispatchKey key, TaskCompletionSource<bool> waiter)
    {
        lock (PendingLock)
        {
            if (!PendingClientExecutions.TryGetValue(key, out Queue<TaskCompletionSource<bool>>? queue))
            {
                return;
            }

            Queue<TaskCompletionSource<bool>> remaining = new();
            while (queue.Count > 0)
            {
                TaskCompletionSource<bool> item = queue.Dequeue();
                if (!ReferenceEquals(item, waiter))
                {
                    remaining.Enqueue(item);
                }
            }

            if (remaining.Count == 0)
            {
                PendingClientExecutions.Remove(key);
            }
            else
            {
                PendingClientExecutions[key] = remaining;
            }
        }
    }

    private static void NotifyLocalExecution(DispatchKey key)
    {
        TaskCompletionSource<bool>? waiter = null;
        lock (PendingLock)
        {
            if (PendingClientExecutions.TryGetValue(key, out Queue<TaskCompletionSource<bool>>? queue)
                && queue.Count > 0)
            {
                waiter = queue.Dequeue();
                if (queue.Count == 0)
                {
                    PendingClientExecutions.Remove(key);
                }
            }
        }

        waiter?.TrySetResult(true);
    }
}
