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
