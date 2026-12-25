using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Powers;
using SilksongMod.Vfx;

namespace SilksongMod.Mechanics;

/// <summary>
/// 独立驻场随从【齿轮蜂】管理器：
/// - 每名玩家最多同时驻场 <see cref="MaxCogfliesPerPlayer"/>（4）只，每只均为独立 <see cref="HornetCogflyMinion"/> 视觉实体；
/// - 召唤时若新蜂伤害更高（升级 8 伤覆盖未升级 5 伤），先把已有低伤齿轮蜂升级为高伤，再补足至上限 4 只；
/// - 玩家回合结束由 WeaverSpindle.AfterSideTurnEnd 调用 <see cref="ExecuteTurnEndAsync"/>：
///   每只存活齿轮蜂依次冲向随机存活敌人（确定性 <c>RunState.Rng.CombatTargets.NextItem</c>）：
///   charge 蓄力 0.15s → dash 高速冲撞 + tool_cogfly_dash.ogg → burst 爆裂火花并造成 5(8) 点
///   <see cref="ValueProp.Unpowered"/> 伤害 → 飞回切回 fly 盘旋；
/// - 每次命中后触发静态事件 <see cref="OnCogflyDamagedEnemy"/>，供 Phase 4【花芯囊】零耦合挂接施加花毒；
/// - 战后由 <see cref="ClearForPlayer"/> 按玩家销毁实体，全部玩家清空后由 <see cref="ReleaseCachedAssets"/> 释放帧缓存。
/// </summary>
public static class HornetCogflyManager
{
    public const int MaxCogfliesPerPlayer = 4;
    public const int SummonCountPerPlay = 2;

    /// <summary>
    /// 猩红机械齿轮蜂完整 5 段动画表（文件名 `cogfly/{Prefix}_{i:00}.png`）：
    /// spawn 6 帧 @16 FPS → fly 6 帧 @16 FPS（循环）→ charge 4 帧 @18 FPS → dash 1 帧 → burst 6 帧 @18 FPS。
    /// </summary>
    private static readonly (string Name, string Prefix, int Count, float Fps, bool Loop)[] CogflyAnimations =
    [
        ("spawn", "spawn", 6, HornetCogflyMinion.SpawnFps, false),
        ("fly", "fly", 6, HornetCogflyMinion.FlyFps, true),
        ("charge", "charge", 4, HornetCogflyMinion.ChargeFps, false),
        ("dash", "dash", 1, HornetCogflyMinion.DashFps, false),
        ("burst", "burst", 6, HornetCogflyMinion.BurstFps, false),
    ];

    private sealed class Entry
    {
        public HornetCogflyMinion? Visual;
        public int Damage;
        public int SlotIndex;
    }

    private static readonly Dictionary<Player, List<Entry>> Active = new();
    private static readonly List<Texture2D> CachedTextures = [];
    private static SpriteFrames? _sharedFrames;

    /// <summary>齿轮蜂对敌人造成伤害后触发（PlayerChoiceContext、目标敌人、持有者大黄蜂、本次伤害值）。供【花芯囊】挂接施加花毒。</summary>
    public static event Func<PlayerChoiceContext, Creature, Creature, int, Task>? OnCogflyDamagedEnemy;

    /// <summary>当前玩家驻场的齿轮蜂数量。</summary>
    public static int GetCogflyCount(Player? owner)
    {
        return owner != null && Active.TryGetValue(owner, out List<Entry>? list) ? list.Count : 0;
    }

    /// <summary>按牌组轻预热门控：加载猩红齿轮蜂全部 5 段动画序列帧（CacheMode.Reuse，统一在战后释放）。</summary>
    public static void PreloadAssets()
    {
        EnsureSharedFrames();
    }

    private static SpriteFrames? EnsureSharedFrames()
    {
        if (_sharedFrames != null && GodotObject.IsInstanceValid(_sharedFrames))
        {
            return _sharedFrames;
        }

        var frames = new SpriteFrames();
        CachedTextures.Clear();
        int totalLoaded = 0;
        foreach ((string name, string prefix, int count, float fps, bool loop) in CogflyAnimations)
        {
            StringName key = new(name);
            frames.AddAnimation(key);
            frames.SetAnimationSpeed(key, fps);
            frames.SetAnimationLoop(key, loop);

            int loaded = 0;
            for (int i = 0; i < count; i++)
            {
                string path = SilksongAssetPaths.ToolVfxTexture($"cogfly/{prefix}_{i:00}.png");
                if (!ResourceLoader.Exists(path))
                {
                    break;
                }

                try
                {
                    Texture2D? texture = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
                    if (texture == null)
                    {
                        break;
                    }

                    CachedTextures.Add(texture);
                    frames.AddFrame(key, texture, 1.0f);
                    loaded++;
                }
                catch (Exception ex)
                {
                    Log.Warn($"[SilksongMod] 加载齿轮蜂序列帧失败（已忽略） {path}: {ex.Message}");
                    break;
                }
            }

            // 单帧 dash 也计为有效帧；全部动画均无帧时视为缺图。
            totalLoaded += loaded;
        }

        if (totalLoaded == 0)
        {
            _sharedFrames = null;
            return null;
        }

        _sharedFrames = frames;
        return _sharedFrames;
    }

    /// <summary>
    /// 召唤齿轮蜂（每次打出召唤 2 只，总上限 4 只）。
    /// 若为新升级版 8 伤，先升级已有低伤齿轮蜂，再补足数量。
    /// </summary>
    public static Task SummonAsync(
        PlayerChoiceContext choiceContext,
        Player owner,
        int count,
        int damage,
        CardModel? cardSource)
    {
        if (owner == null || owner.Creature == null || owner.Creature.IsDead || count <= 0 || damage <= 0)
        {
            return Task.CompletedTask;
        }

        List<Entry> list = GetOrCreateList(owner);

        // 高伤版本优先覆盖升级已有低伤个体（保留高伤），不会把高伤降级。
        foreach (Entry existing in list)
        {
            if (existing.Damage < damage)
            {
                existing.Damage = damage;
                if (existing.Visual != null && GodotObject.IsInstanceValid(existing.Visual))
                {
                    existing.Visual.SetDamageLabel(damage);
                }
            }
        }

        int room = MaxCogfliesPerPlayer - list.Count;
        int toAdd = Math.Min(count, Math.Max(0, room));
        if (toAdd <= 0)
        {
            return Task.CompletedTask;
        }

        SpriteFrames? frames = EnsureSharedFrames();
        Control? container = HornetCombatVfx.GetCombatVfxContainer();
        bool pollipTinted = HornetPollipPouchPower.IsActiveFor(owner.Creature);
        for (int i = 0; i < toAdd; i++)
        {
            int slot = FindFreeSlot(list);
            HornetCogflyMinion? minion = null;
            if (container != null && frames != null)
            {
                minion = new HornetCogflyMinion
                {
                    Name = $"HornetCogfly_{owner.NetId}_{slot}",
                };
                minion.Configure(owner.Creature, slot, damage, frames, pollipTinted);
                container.AddChildSafely(minion);
                if (!GodotObject.IsInstanceValid(minion) || minion.GetParent() == null)
                {
                    if (GodotObject.IsInstanceValid(minion))
                    {
                        minion.QueueFree();
                    }

                    minion = null;
                }
            }

            list.Add(new Entry
            {
                Visual = minion,
                Damage = damage,
                SlotIndex = slot,
            });
        }

        return Task.CompletedTask;
    }

    /// <summary>玩家回合结束时，所有存活齿轮蜂依次冲向随机存活敌人并造成伤害。</summary>
    public static async Task ExecuteTurnEndAsync(PlayerChoiceContext choiceContext, Player owner)
    {
        if (owner == null || owner.Creature == null || owner.Creature.IsDead)
        {
            return;
        }

        if (!Active.TryGetValue(owner, out List<Entry>? list) || list.Count == 0)
        {
            return;
        }

        ICombatState? combatState = owner.Creature.CombatState;
        if (combatState == null)
        {
            return;
        }

        Entry[] snapshot = list.ToArray();
        foreach (Entry entry in snapshot)
        {
            if (owner.Creature.IsDead)
            {
                break;
            }

            List<Creature> aliveEnemies = SnapshotAliveEnemies(combatState);
            if (aliveEnemies.Count == 0)
            {
                break;
            }

            Creature? target = owner.RunState.Rng.CombatTargets.NextItem(aliveEnemies);
            if (target == null || target.IsDead)
            {
                continue;
            }

            int damage = entry.Damage;
            Vector2? targetCenter = HornetCombatVfx.GetCreatureCenter(target);
            HornetCogflyMinion? visual = entry.Visual;
            bool hasVisual = visual != null && GodotObject.IsInstanceValid(visual);

            // 1) charge 蓄力 0.15s（4 帧 @18 FPS）。
            if (hasVisual)
            {
                visual!.BeginCharge();
            }

            await Cmd.CustomScaledWait(0.10f, 0.15f);

            // 2) dash 高速冲撞（1 帧）+ tool_cogfly_dash.ogg。
            if (hasVisual && targetCenter.HasValue)
            {
                visual!.BeginDash(targetCenter.Value + new Vector2(-14f, -8f), 0.12f);
            }

            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolCogflyDashSfx);
            await Cmd.CustomScaledWait(0.08f, 0.12f);

            // 3) 命中瞬间播 burst 爆裂火花（6 帧 @18 FPS）并结算伤害。
            if (hasVisual)
            {
                visual!.PlayBurst();
            }

            if (!owner.Creature.IsDead && !target.IsDead && damage > 0)
            {
                await CreatureCmd.Damage(
                    choiceContext,
                    target,
                    damage,
                    ValueProp.Unpowered,
                    owner.Creature,
                    null,
                    null);
                await InvokeCogflyDamagedEnemyAsync(choiceContext, target, owner.Creature, damage);
            }

            // 4) 飞回盘旋位，抵达后切回 fly 盘旋循环。
            if (hasVisual)
            {
                visual!.BeginReturn(0.16f);
            }

            await Cmd.CustomScaledWait(0.10f, 0.16f);
        }
    }

    /// <summary>销毁并清理指定玩家的全部齿轮蜂实体。</summary>
    public static void ClearForPlayer(Player? owner)
    {
        if (owner == null || !Active.TryGetValue(owner, out List<Entry>? list))
        {
            return;
        }

        foreach (Entry entry in list)
        {
            FreeEntryVisual(entry);
        }

        list.Clear();
        Active.Remove(owner);
    }

    /// <summary>销毁并清理全部玩家齿轮蜂实体与追踪表。</summary>
    public static void ClearAll()
    {
        foreach (List<Entry> list in Active.Values)
        {
            foreach (Entry entry in list)
            {
                FreeEntryVisual(entry);
            }
        }

        Active.Clear();
    }

    /// <summary>
    /// 战后 / 退出时释放盘旋帧缓存（配合 CacheMode.Reuse 防 RID 泄漏）；
    /// 仅在没有任何玩家仍持有驻场齿轮蜂（<c>Active.Count == 0</c>）时释放，绝不误清其他玩家的活动列表。
    /// </summary>
    public static void ReleaseCachedAssets()
    {
        if (Active.Count > 0)
        {
            return;
        }

        _sharedFrames = null;
        CachedTextures.Clear();
    }

    private static void FreeEntryVisual(Entry entry)
    {
        if (entry?.Visual != null && GodotObject.IsInstanceValid(entry.Visual))
        {
            if (!entry.Visual.IsQueuedForDeletion())
            {
                entry.Visual.QueueFree();
            }
        }

        if (entry != null)
        {
            entry.Visual = null;
        }
    }

    private static List<Entry> GetOrCreateList(Player owner)
    {
        if (!Active.TryGetValue(owner, out List<Entry>? list))
        {
            list = [];
            Active[owner] = list;
        }

        return list;
    }

    private static int FindFreeSlot(List<Entry> list)
    {
        bool[] used = new bool[MaxCogfliesPerPlayer];
        foreach (Entry entry in list)
        {
            if (entry.SlotIndex >= 0 && entry.SlotIndex < used.Length)
            {
                used[entry.SlotIndex] = true;
            }
        }

        for (int i = 0; i < used.Length; i++)
        {
            if (!used[i])
            {
                return i;
            }
        }

        return 0;
    }

    private static List<Creature> SnapshotAliveEnemies(ICombatState combatState)
    {
        List<Creature> alive = [];
        IReadOnlyList<Creature>? hittable = combatState.HittableEnemies;
        if (hittable == null)
        {
            return alive;
        }

        foreach (Creature enemy in hittable)
        {
            if (enemy != null && !enemy.IsDead)
            {
                alive.Add(enemy);
            }
        }

        return alive;
    }

    /// <summary>刷新指定玩家全部驻场齿轮蜂的花芯囊紫毒染色（纯表现层）。</summary>
    public static void RefreshPollipTints(Player? owner)
    {
        if (owner == null || !Active.TryGetValue(owner, out List<Entry>? list))
        {
            return;
        }

        bool tinted = HornetPollipPouchPower.IsActiveFor(owner.Creature);
        foreach (Entry entry in list)
        {
            if (entry.Visual != null && GodotObject.IsInstanceValid(entry.Visual))
            {
                entry.Visual.SetPollipTint(tinted);
            }
        }
    }

    private static async Task InvokeCogflyDamagedEnemyAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        Creature owner,
        int damage)
    {
        Func<PlayerChoiceContext, Creature, Creature, int, Task>? handler = OnCogflyDamagedEnemy;
        if (handler == null)
        {
            return;
        }

        try
        {
            foreach (Func<PlayerChoiceContext, Creature, Creature, int, Task> callback in handler.GetInvocationList())
            {
                await callback(choiceContext, target, owner, damage);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 齿轮蜂联动事件处理失败（已忽略）: {ex.Message}");
        }
    }
}
