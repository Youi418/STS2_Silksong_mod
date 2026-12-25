using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.Relics;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 【大黄蜂 · 敌人行动段数重置】：
/// 敌人每次开始行动（<c>MonsterModel.PerformMove</c>）时，清空该敌人在所有大黄蜂玩家上的穿盾扣血段数计数，
/// 使「单只敌人的单次多段攻击中至多承受 3 段穿盾扣血」按每次行动独立结算。
/// </summary>
public sealed class HornetEnemyMoveSegmentResetPatch : IPatchMethod
{
    public static string PatchId => "hornet_enemy_move_segment_reset";

    public static bool IsCritical => false;

    public static string Description =>
        "Reset per-enemy unblocked HP-loss segment counter for Hornet at the start of MonsterModel.PerformMove";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(MonsterModel), nameof(MonsterModel.PerformMove))
        ];
    }

    public static void Prefix(MonsterModel __instance)
    {
        HornetCombatRules.BeginEnemyMove(__instance);
    }
}

/// <summary>【受保护遗物 · 熔毁拦截】：拦截针对织者纺锤 / 大黄蜂纹章的 <c>RelicCmd.Melt</c>。</summary>
public sealed class HornetProtectedRelicMeltPatch : IPatchMethod
{
    public static string PatchId => "hornet_protected_relic_block_melt";

    public static bool IsCritical => false;

    public static string Description => "Block RelicCmd.Melt for protected Hornet relics (Weaver Spindle and crests)";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(RelicCmd), nameof(RelicCmd.Melt), [typeof(RelicModel)])
        ];
    }

    public static bool Prefix(RelicModel relic, ref Task __result)
    {
        if (!HornetCrestRules.IsProtectedRelic(relic))
        {
            return true;
        }

        __result = Task.CompletedTask;
        return false;
    }
}

/// <summary>【受保护遗物 · 移除拦截】：拦截针对织者纺锤 / 大黄蜂纹章的 <c>RelicCmd.Remove</c>。</summary>
public sealed class HornetProtectedRelicRemovePatch : IPatchMethod
{
    public static string PatchId => "hornet_protected_relic_block_remove";

    public static bool IsCritical => false;

    public static string Description => "Block RelicCmd.Remove for protected Hornet relics";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(RelicCmd), nameof(RelicCmd.Remove), [typeof(RelicModel)])
        ];
    }

    public static bool Prefix(RelicModel relic, ref Task __result)
    {
        if (!HornetCrestRules.IsProtectedRelic(relic))
        {
            return true;
        }

        __result = Task.CompletedTask;
        return false;
    }
}

/// <summary>【受保护遗物 · 替换拦截】：拦截针对织者纺锤 / 大黄蜂纹章的 <c>RelicCmd.Replace</c>，返回原遗物。</summary>
public sealed class HornetProtectedRelicReplacePatch : IPatchMethod
{
    public static string PatchId => "hornet_protected_relic_block_replace";

    public static bool IsCritical => false;

    public static string Description => "Block RelicCmd.Replace for protected Hornet relics";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(RelicCmd), nameof(RelicCmd.Replace), [typeof(RelicModel), typeof(RelicModel)])
        ];
    }

    public static bool Prefix(RelicModel original, ref Task<RelicModel> __result)
    {
        if (!HornetCrestRules.IsProtectedRelic(original))
        {
            return true;
        }

        __result = Task.FromResult(original);
        return false;
    }
}

/// <summary>【受保护遗物 · 不可交易】：将受保护遗物的 <c>IsTradable</c> 折为 false，避免进入遗物交易候选。</summary>
public sealed class HornetProtectedRelicTradablePatch : IPatchMethod
{
    public static string PatchId => "hornet_protected_relic_not_tradable";

    public static bool IsCritical => false;

    public static string Description => "Mark protected Hornet relics as non-tradable";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(RelicModel), "get_IsTradable")
        ];
    }

    public static void Postfix(RelicModel __instance, ref bool __result)
    {
        if (__result && HornetCrestRules.IsProtectedRelic(__instance))
        {
            __result = false;
        }
    }
}

/// <summary>
/// 【锁定牌组卡 · 不可删除】：`[纹章]缚丝`（<see cref="IHornetLockedDeckCard"/>）的 <c>CardModel.IsRemovable</c> 折为 false，
/// 使其自动从删牌/变形界面隐藏且不可被选为目标。
/// </summary>
public sealed class HornetLockedDeckCardRemovablePatch : IPatchMethod
{
    public static string PatchId => "hornet_locked_deck_card_not_removable";

    public static bool IsCritical => false;

    public static string Description => "Treat Hornet locked deck cards (crest Bind cards) as non-removable";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(CardModel), "get_IsRemovable")
        ];
    }

    public static void Postfix(CardModel __instance, ref bool __result)
    {
        if (__result && HornetCrestRules.IsLockedDeckCard(__instance))
        {
            __result = false;
        }
    }
}

/// <summary>
/// 【锁定牌组卡 · 不可变形】：`[纹章]缚丝` 的 <c>CardModel.IsTransformable</c> 折为 false
/// （内部切换纹章白名单期间放行）。
/// </summary>
public sealed class HornetLockedDeckCardTransformablePatch : IPatchMethod
{
    public static string PatchId => "hornet_locked_deck_card_not_transformable";

    public static bool IsCritical => false;

    public static string Description => "Treat Hornet locked deck cards (crest Bind cards) as non-transformable";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(CardModel), "get_IsTransformable")
        ];
    }

    public static void Postfix(CardModel __instance, ref bool __result)
    {
        if (__result
            && HornetCrestRules.IsLockedDeckCard(__instance)
            && !HornetCrestRules.IsInternalCrestDeckSwapActive)
        {
            __result = false;
        }
    }
}

/// <summary>
/// 【锁定牌组卡 · 删牌底层拦截】：拦截 <c>CardPileCmd.RemoveFromDeck</c>，把锁定牌从删除列表中滤除
/// （内部切换纹章白名单期间放行；全部被拦截时直接跳过原方法）。
/// </summary>
public sealed class HornetLockedDeckCardRemoveGuardPatch : IPatchMethod
{
    public static string PatchId => "hornet_locked_deck_card_block_remove_from_deck";

    public static bool IsCritical => false;

    public static string Description => "Filter Hornet locked deck cards out of CardPileCmd.RemoveFromDeck";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(CardPileCmd),
                nameof(CardPileCmd.RemoveFromDeck),
                [typeof(IReadOnlyList<CardModel>), typeof(bool)])
        ];
    }

    public static bool Prefix(ref IReadOnlyList<CardModel> cards, ref Task __result)
    {
        if (HornetCrestRules.IsInternalCrestDeckSwapActive || cards == null || cards.Count == 0)
        {
            return true;
        }

        List<CardModel>? allowed = null;
        bool blockedAny = false;
        foreach (CardModel card in cards)
        {
            if (card != null && HornetCrestRules.IsLockedDeckCard(card))
            {
                blockedAny = true;
                continue;
            }

            allowed ??= [];
            if (card != null)
            {
                allowed.Add(card);
            }
        }

        if (!blockedAny)
        {
            return true;
        }

        if (allowed == null || allowed.Count == 0)
        {
            __result = Task.CompletedTask;
            return false;
        }

        cards = allowed;
        return true;
    }
}

/// <summary>
/// 【锁定牌组卡 · 外部变形拦截】：补丁 <c>CardCmd.Transform</c> 最终入口，拦截针对锁定牌的外部变形
/// （内部切换纹章白名单期间放行）；全部被拦截时返回 success=false 的占位结果，避免调用方空序列异常。
/// </summary>
public sealed class HornetLockedDeckCardTransformGuardPatch : IPatchMethod
{
    public static string PatchId => "hornet_locked_deck_card_block_external_transform";

    public static bool IsCritical => false;

    public static string Description => "Block external CardCmd.Transform calls on Hornet locked deck cards";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(CardCmd),
                nameof(CardCmd.Transform),
                [typeof(IEnumerable<CardTransformation>), typeof(Rng), typeof(CardPreviewStyle)])
        ];
    }

    public static bool Prefix(
        ref IEnumerable<CardTransformation> transformations,
        ref Task<IEnumerable<CardPileAddResult>> __result)
    {
        if (HornetCrestRules.IsInternalCrestDeckSwapActive || transformations == null)
        {
            return true;
        }

        List<CardTransformation> all = transformations as List<CardTransformation> ?? transformations.ToList();
        transformations = all;

        List<CardTransformation>? allowed = null;
        List<CardPileAddResult>? blocked = null;
        foreach (CardTransformation transformation in all)
        {
            CardModel original = transformation.Original;
            if (HornetCrestRules.IsLockedDeckCard(original))
            {
                blocked ??= [];
                blocked.Add(new CardPileAddResult
                {
                    success = false,
                    cardAdded = original,
                    oldPile = original.Pile,
                    targetPile = original.Pile?.Type ?? PileType.None,
                    modifyingModels = null,
                });
                continue;
            }

            allowed ??= [];
            allowed.Add(transformation);
        }

        if (blocked == null)
        {
            return true;
        }

        if (allowed == null || allowed.Count == 0)
        {
            __result = Task.FromResult<IEnumerable<CardPileAddResult>>(blocked);
            return false;
        }

        transformations = allowed;
        return true;
    }
}

/// <summary>
/// 【大黄蜂纹章状态读档同步】：
/// 在 <see cref="NRelicInventory.Initialize(RunState)"/> 之后同步大黄蜂纹章高亮/变灰状态，
/// 并清理槽位记录中牌组已无任何副本的 ModelId。
/// </summary>
public sealed class HornetCrestInventorySyncPatch : IPatchMethod
{
    public static string PatchId => "hornet_crest_inventory_sync";

    public static bool IsCritical => false;

    public static string Description => "Sync Hornet crest relic highlight/disabled state and prune missing deck cards after NRelicInventory.Initialize";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NRelicInventory), nameof(NRelicInventory.Initialize), [typeof(RunState)])
        ];
    }

    public static void Postfix(RunState runState)
    {
        if (runState == null)
        {
            return;
        }

        foreach (Player player in runState.Players)
        {
            if (player != null && HornetCrestRules.IsHornetPlayer(player))
            {
                HornetCrestRules.SyncPlayerCrestState(player);
            }
        }
    }
}

/// <summary>
/// 【远航者缚丝 · 全攻击强制真实伤害】：
/// 拦截 <c>CreatureCmd.Damage(PlayerChoiceContext, IEnumerable&lt;DamageTargetData&gt;?, decimal, ValueProp, Creature?, CardModel?, CardPlay?, ModifyDamageHookType)</c>：
/// 当伤害来源是持有【远航者缚丝】（<see cref="HornetSeafarerBindPower"/>）的玩家打出的攻击牌时，
/// 改由 <see cref="HornetTrueDamageRules.DealForcedTrueDamageAsync"/> 逐目标结算强制真实伤害
/// （绕过格挡、减伤、无形与本模组穿盾上限，直接扣血并正常触发事后伤害钩子），并回传 DamageResult 供攻击命令汇总。
/// </summary>
public sealed class HornetSeafarerTrueDamagePatch : IPatchMethod
{
    public static string PatchId => "hornet_seafarer_bind_forced_true_damage_attacks";

    public static bool IsCritical => false;

    public static string Description =>
        "Redirect owner's Attack card damage to HornetTrueDamageRules while HornetSeafarerBindPower is active";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(CreatureCmd),
                nameof(CreatureCmd.Damage),
                [
                    typeof(PlayerChoiceContext),
                    typeof(IEnumerable<DamageTargetData>),
                    typeof(decimal),
                    typeof(ValueProp),
                    typeof(Creature),
                    typeof(CardModel),
                    typeof(CardPlay),
                    typeof(ModifyDamageHookType)
                ])
        ];
    }

    public static bool Prefix(
        PlayerChoiceContext __0,
        IEnumerable<DamageTargetData>? __1,
        decimal __2,
        ValueProp __3,
        Creature? __4,
        CardModel? __5,
        CardPlay? __6,
        ModifyDamageHookType __7,
        ref Task<IEnumerable<DamageResult>> __result)
    {
        if (!CombatManager.Instance.IsInProgress
            || __1 == null
            || __2 <= 0m
            || __4 == null
            || __5 == null
            || __7 != ModifyDamageHookType.All
            || !__3.HasFlag(ValueProp.Move)
            || !__4.HasPower<HornetSeafarerBindPower>())
        {
            return true;
        }

        Player? player = __4.Player;
        if (player == null
            || !__5.IsMutable
            || __5.Owner != player
            || __5.Type != CardType.Attack)
        {
            return true;
        }

        List<DamageTargetData> targets = __1.ToList();
        if (targets.Count == 0)
        {
            return true;
        }

        __result = DealForcedAttackAsync(__0, targets, __2, __4, __5);
        return false;
    }

    private static async Task<IEnumerable<DamageResult>> DealForcedAttackAsync(
        PlayerChoiceContext choiceContext,
        List<DamageTargetData> targets,
        decimal amount,
        Creature dealer,
        CardModel cardSource)
    {
        List<DamageResult> results = [];
        foreach (DamageTargetData data in targets)
        {
            Creature? target = data.target;
            if (target == null || target.IsDead)
            {
                continue;
            }

            DamageResult? result = await HornetTrueDamageRules.DealForcedTrueDamageAsync(
                choiceContext,
                target,
                amount,
                dealer,
                cardSource,
                data.hitVfx);
            if (result != null)
            {
                results.Add(result);
            }
        }

        return results;
    }
}

/// <summary>
/// 【负重环带 · 敌方塞牌拦截】：
/// 拦截 <c>CardPileCmd.AddGeneratedCardsToCombat(IEnumerable&lt;CardModel&gt;, PileType, Player?, CardPilePosition)</c>
/// （单张 <c>AddGeneratedCardToCombat</c> 与 <c>AddToCombatAndPreview&lt;T&gt;</c> 均汇入此入口）。
/// 反编译核实：全部怪物行动与敌方 Power（PersonalHivePower / AeonglassDominionPower / PainfulStabsPower /
/// WitheringPresencePower / SoulFyshDominion 等）向玩家牌堆塞入状态/诅咒牌时 <c>creator</c> 均为 <c>null</c>，
/// 而玩家自身卡牌/遗物/药水生成的衍生牌均传入所属玩家作为 creator（如 EnnuiPower 传 player）。
/// 仅当以下条件全部满足时过滤该批卡牌：
/// 1. 卡牌类型为 <see cref="CardType.Status"/> 或 <see cref="CardType.Curse"/>；
/// 2. 来源为敌方（<c>creator == null</c>，或当前为敌方回合且 creator 非卡牌所属玩家）；
/// 3. 卡牌所属玩家当前持有生效中的 <see cref="HornetWeightedBeltPower"/>（<c>Amount &gt; 0</c>）。
/// 反编译核实 <c>AddGeneratedCardToCombat</c> 直接取 <c>(await AddGeneratedCardsToCombat(...))[0]</c>，
/// <c>AddToCombatAndPreview&lt;T&gt;</c> 预分配 <c>CardPileAddResult[count]</c> 并逐张写入结果，
/// 因此返回值必须与入参数量严格一致：被拦截的每张牌返回
/// <c>new CardPileAddResult { success = false, cardAdded = card, oldPile = card.Pile, targetPile = pileType }</c>
/// （<c>CardCmd.PreviewCardPileAdd</c> 会先检查 <c>result.success</c>，失败项自动跳过飞牌预览，不抛异常）；
/// 全部被拦截直接返回失败占位集合并触发持有者 Power Flash；部分被拦截经 async 合并保持原顺序与长度。
/// </summary>
public sealed class HornetWeightedBeltBlockGeneratedCardsPatch : IPatchMethod
{
    public static string PatchId => "hornet_weighted_belt_block_enemy_generated_status";

    public static bool IsCritical => false;

    public static string Description =>
        "Filter enemy-generated Status/Curse cards out of CardPileCmd.AddGeneratedCardsToCombat for players with HornetWeightedBeltPower";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(CardPileCmd),
                nameof(CardPileCmd.AddGeneratedCardsToCombat),
                [typeof(IEnumerable<CardModel>), typeof(PileType), typeof(Player), typeof(CardPilePosition)])
        ];
    }

    public static bool Prefix(
        ref IEnumerable<CardModel> __0,
        PileType __1,
        Player? __2,
        CardPilePosition __3,
        ref Task<IReadOnlyList<CardPileAddResult>> __result)
    {
        if (__0 == null || !CombatManager.Instance.IsInProgress)
        {
            return true;
        }

        List<CardModel> original = __0 as List<CardModel> ?? __0.ToList();
        if (original.Count == 0)
        {
            return true;
        }

        bool[] blocked = new bool[original.Count];
        bool blockedAny = false;
        bool allBlocked = true;
        List<Player> flashPlayers = [];
        for (int i = 0; i < original.Count; i++)
        {
            CardModel? card = original[i];
            bool shouldBlock = card != null
                && (card.Type is CardType.Status or CardType.Curse)
                && IsEnemyInsertion(card, __2)
                && HornetWeightedBeltPower.HasBeltShield(card.Owner);
            if (shouldBlock)
            {
                blocked[i] = true;
                blockedAny = true;
                if (card!.Owner != null && !flashPlayers.Any(p => ReferenceEquals(p, card.Owner)))
                {
                    flashPlayers.Add(card.Owner);
                }
            }
            else
            {
                allBlocked = false;
            }
        }

        if (!blockedAny)
        {
            return true;
        }

        foreach (Player flashPlayer in flashPlayers)
        {
            HornetWeightedBeltPower.FlashShieldFor(flashPlayer);
        }

        if (allBlocked)
        {
            CardPileAddResult[] blockedResults = new CardPileAddResult[original.Count];
            for (int i = 0; i < original.Count; i++)
            {
                blockedResults[i] = CreateBlockedResult(original[i], __1);
            }

            __result = Task.FromResult<IReadOnlyList<CardPileAddResult>>(blockedResults);
            return false;
        }

        // 部分被拦截：仅把未拦截的牌交给原方法执行，再按原入参顺序合并失败占位结果（保持数量严格一致）。
        List<CardModel> allowed = [];
        for (int i = 0; i < original.Count; i++)
        {
            CardModel? card = original[i];
            if (!blocked[i] && card != null)
            {
                allowed.Add(card);
            }
        }

        __result = MergePartialResultsAsync(original, blocked, allowed, __1, __2, __3);
        return false;
    }

    private static async Task<IReadOnlyList<CardPileAddResult>> MergePartialResultsAsync(
        List<CardModel> original,
        bool[] blocked,
        List<CardModel> allowed,
        PileType pileType,
        Player? creator,
        CardPilePosition position)
    {
        IReadOnlyList<CardPileAddResult> allowedResults = allowed.Count > 0
            ? await CardPileCmd.AddGeneratedCardsToCombat(allowed, pileType, creator, position)
            : Array.Empty<CardPileAddResult>();

        CardPileAddResult[] merged = new CardPileAddResult[original.Count];
        int allowedIndex = 0;
        for (int i = 0; i < original.Count; i++)
        {
            CardModel? card = original[i];
            if (blocked[i])
            {
                merged[i] = CreateBlockedResult(card, pileType);
                continue;
            }

            if (allowedIndex < allowedResults.Count)
            {
                merged[i] = allowedResults[allowedIndex++];
            }
            else
            {
                merged[i] = CreateBlockedResult(card, pileType);
            }
        }

        return merged;
    }

    private static CardPileAddResult CreateBlockedResult(CardModel? card, PileType targetPile)
    {
        return new CardPileAddResult
        {
            success = false,
            cardAdded = card!,
            oldPile = card?.Pile,
            targetPile = targetPile,
            modifyingModels = null,
        };
    }

    private static bool IsEnemyInsertion(CardModel card, Player? creator)
    {
        if (creator == null)
        {
            return true;
        }

        ICombatState? combatState = card.Owner?.Creature?.CombatState;
        return combatState != null
               && combatState.CurrentSide == CombatSide.Enemy
               && !ReferenceEquals(creator, card.Owner);
    }
}

/// <summary>
/// 【负重环带 · 敌方强制弃牌拦截】：
/// 拦截 <c>CardCmd.DiscardAndDraw(PlayerChoiceContext, IEnumerable&lt;CardModel&gt;, int)</c>
/// （<c>CardCmd.Discard</c> 全部重载均汇入此入口）。
/// 反编译核实：当前版本原版所有 <c>CardCmd.Discard</c> 调用均来自玩家卡牌/玩家 Power（如迅捷脊锁、Prepared、Survivor、
/// ToolsOfTheTrade）/药水/遗物，均在玩家回合发生；若敌方行动（<c>CombatState.CurrentSide == CombatSide.Enemy</c>）
/// 调用弃牌，则把属于持有 <see cref="HornetWeightedBeltPower"/> 玩家的手牌从弃牌列表中滤除（完全拦截时直接跳过原方法，
/// 不弃牌也不触发后续抽牌；部分拦截时仅弃置未被保护的手牌）。
/// </summary>
public sealed class HornetWeightedBeltBlockEnemyDiscardPatch : IPatchMethod
{
    public static string PatchId => "hornet_weighted_belt_block_enemy_forced_discard";

    public static bool IsCritical => false;

    public static string Description =>
        "Filter player hand cards out of enemy-turn CardCmd.DiscardAndDraw for players with HornetWeightedBeltPower";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(CardCmd),
                nameof(CardCmd.DiscardAndDraw),
                [typeof(PlayerChoiceContext), typeof(IEnumerable<CardModel>), typeof(int)])
        ];
    }

    public static bool Prefix(
        PlayerChoiceContext __0,
        ref IEnumerable<CardModel> __1,
        int __2,
        ref Task __result)
    {
        if (__1 == null || !CombatManager.Instance.IsInProgress)
        {
            return true;
        }

        List<CardModel> cards = __1 as List<CardModel> ?? __1.ToList();
        if (cards.Count == 0)
        {
            return true;
        }

        ICombatState? combatState = null;
        foreach (CardModel card in cards)
        {
            combatState = card?.Owner?.Creature?.CombatState;
            if (combatState != null)
            {
                break;
            }
        }

        if (combatState == null || combatState.CurrentSide != CombatSide.Enemy)
        {
            return true;
        }

        List<CardModel>? allowed = null;
        bool blockedAny = false;
        List<Player> flashPlayers = [];
        foreach (CardModel card in cards)
        {
            if (card != null
                && card.Pile?.Type == PileType.Hand
                && HornetWeightedBeltPower.HasBeltShield(card.Owner))
            {
                blockedAny = true;
                if (card.Owner != null && !flashPlayers.Any(p => ReferenceEquals(p, card.Owner)))
                {
                    flashPlayers.Add(card.Owner);
                }

                continue;
            }

            allowed ??= [];
            if (card != null)
            {
                allowed.Add(card);
            }
        }

        if (!blockedAny)
        {
            return true;
        }

        foreach (Player flashPlayer in flashPlayers)
        {
            HornetWeightedBeltPower.FlashShieldFor(flashPlayer);
        }

        if (allowed == null || allowed.Count == 0)
        {
            __result = Task.CompletedTask;
            return false;
        }

        __1 = allowed;
        return true;
    }
}

/// <summary>
/// 【熔岩钟 · 免疫扣除最大生命值】：
/// 反编译核实 <c>CreatureCmd.LoseMaxHp(PlayerChoiceContext, Creature, decimal, CardModel?)</c> 不经过任何 Hook，
/// 因此在 Harmony Prefix 层精准拦截：当 <c>amount &gt; 0</c> 且目标玩家持有未融化的
/// <see cref="HornetMagmaBellRelic"/>（<c>IsMelted == false</c>）时，调用 <c>magmaBell.Flash()</c>
/// 并直接以 <c>Task.CompletedTask</c> 返回（跳过最大生命值扣除及其连带的超上限伤害）。
/// 不满足条件时完全放行原方法。
/// </summary>
public sealed class HornetMagmaBellPreventLoseMaxHpPatch : IPatchMethod
{
    public static string PatchId => "hornet_magma_bell_prevent_lose_max_hp";

    public static bool IsCritical => false;

    public static string Description =>
        "Block CreatureCmd.LoseMaxHp for players holding an un-melted HornetMagmaBellRelic";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(CreatureCmd),
                nameof(CreatureCmd.LoseMaxHp),
                [typeof(PlayerChoiceContext), typeof(Creature), typeof(decimal), typeof(CardModel)])
        ];
    }

    public static bool Prefix(
        PlayerChoiceContext __0,
        Creature? __1,
        decimal __2,
        CardModel? __3,
        ref Task __result)
    {
        if (__2 <= 0m || __1?.Player?.GetRelic<HornetMagmaBellRelic>() is not { IsMelted: false } magmaBell)
        {
            return true;
        }

        magmaBell.Flash();
        __result = Task.CompletedTask;
        return false;
    }
}

/// <summary>
/// 【战后收集遗物 · 领奖飞入动画重定向】：
/// <see cref="RelicCmd.Obtain"/> 触发 <c>AfterObtained()</c> 将同名收集遗物吸收并移除后，
/// <c>NRewardButton.GetReward()</c> 仍以已移除的 <c>relicReward.ClaimedRelic</c> 调用
/// <c>NRelicInventory.AnimateRelic</c>；原方法在 <c>_relicNodes.First(...)</c> 抛出
/// <c>InvalidOperationException</c> 被吞掉，导致后续 <c>EmitSignal(RewardClaimed)</c> 不执行、按钮永久卡死。
/// 本 Prefix 在遗物已移除时将动画重定向到玩家身上同类型且存活的实例；找不到则安全跳过动画。
/// </summary>
public sealed class HornetRelicInventoryAnimateRedirectPatch : IPatchMethod
{
    public static string PatchId => "hornet_relic_inventory_animate_redirect";

    public static bool IsCritical => false;

    public static string Description =>
        "Redirect NRelicInventory.AnimateRelic from an absorbed/removed relic to the existing same-type relic";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(NRelicInventory),
                nameof(NRelicInventory.AnimateRelic),
                [typeof(RelicModel), typeof(Godot.Vector2?), typeof(Godot.Vector2?)])
        ];
    }

    public static bool Prefix(ref RelicModel relic)
    {
        if (relic == null)
        {
            return false;
        }

        if (relic.HasBeenRemovedFromState)
        {
            RelicModel? existing = null;
            Player? owner = relic.IsMutable ? relic.Owner : null;
            if (owner != null)
            {
                foreach (RelicModel candidate in owner.Relics)
                {
                    if (!candidate.HasBeenRemovedFromState && candidate.GetType() == relic.GetType())
                    {
                        existing = candidate;
                        break;
                    }
                }
            }

            if (existing != null)
            {
                relic = existing;
                return true;
            }

            return false;
        }

        return true;
    }
}
