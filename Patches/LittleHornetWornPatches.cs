using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Random;
using SilksongMod.Mechanics;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 【佩戴】原生留手：
/// 反编译源码中 <c>CardModel.ShouldRetainThisTurn</c> 是非虚属性（仅检查 Retain 关键词与单回合保留标记），
/// 由 <c>CombatManager.FlushPlayerHand</c> 读取决定回合结束是否留手。
/// 这里对其 getter 做 Postfix：带有【佩戴】的牌无需再叠加原版【保留】关键词即可原生留手。
/// </summary>
public sealed class LittleHornetWornRetainPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_worn_native_retain";

    public static bool IsCritical => false;

    public static string Description => "Make cards with the Worn keyword retain at end of turn without the Retain keyword";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(CardModel), "get_ShouldRetainThisTurn")
        ];
    }

    public static void Postfix(CardModel __instance, ref bool __result)
    {
        if (!__result && LittleHornetWornRules.IsWorn(__instance))
        {
            __result = true;
        }
    }
}

/// <summary>
/// 【佩戴】局外不可删除 / 不可变形：
/// 反编译源码中：
/// - <c>CardModel.IsRemovable =&gt; !Keywords.Contains(CardKeyword.Eternal)</c>
/// - <c>CardModel.IsTransformable</c> 在 !IsRemovable 且牌位于牌组（Deck）时返回 false
/// - <c>CardSelectCmd.FromDeckForRemoval</c> / <c>FromDeckForTransformation</c>、商店删牌/变形、
///   事件删牌/变形及各类遗物选牌过滤器均通过 <c>IsRemovable</c> / <c>IsTransformable</c> 过滤。
/// 将 IsRemovable 对【佩戴】牌折为 false 后：牌组中的【佩戴】牌自动从删牌/变形界面隐藏且不可被选为目标；
/// 初始 6 张牌永久带【佩戴】故永久不可删；未来白/红/蓝/黄牌装备获得【佩戴】即自动受保护，卸下解除后恢复。
/// 战斗内手牌/结算区中的【佩戴】牌 IsTransformable 仍为 true 以允许内部白名单「攻击 ↔ 冲刺攻击」变形，
/// 外部变形由 <see cref="LittleHornetWornTransformGuardPatch"/> 拦截。
/// </summary>
public sealed class LittleHornetWornRemovablePatch : IPatchMethod
{
    public static string PatchId => "little_hornet_worn_not_removable";

    public static bool IsCritical => false;

    public static string Description => "Treat cards with the Worn keyword as non-removable (hidden from deck removal and deck transformation)";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(CardModel), "get_IsRemovable")
        ];
    }

    public static void Postfix(CardModel __instance, ref bool __result)
    {
        if (__result && LittleHornetWornRules.IsWorn(__instance))
        {
            __result = false;
        }
    }
}

/// <summary>
/// 【佩戴】局外不可变形（显式兜底）：
/// 在 <see cref="LittleHornetWornRemovablePatch"/> 之外再对 CardModel.IsTransformable 做 Postfix，
/// 保证牌组（Deck）中的【佩戴】牌一律不可变形；战斗内手牌/结算区保持可变形以支持内部白名单「攻击 ↔ 冲刺攻击」。
/// </summary>
public sealed class LittleHornetWornDeckTransformablePatch : IPatchMethod
{
    public static string PatchId => "little_hornet_worn_deck_not_transformable";

    public static bool IsCritical => false;

    public static string Description => "Explicitly mark Worn cards in the deck as non-transformable";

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
            && LittleHornetWornRules.IsWorn(__instance)
            && __instance.Pile?.Type == PileType.Deck)
        {
            __result = false;
        }
    }
}

/// <summary>
/// 【佩戴】防删牌底层兜底：拦截 CardPileCmd.RemoveFromDeck(IReadOnlyList&lt;CardModel&gt;, bool)。
/// 即使某些外部机制绕过选牌器直接调用删牌命令，也会把【佩戴】牌从删除列表中滤除；
/// 全部为【佩戴】牌时直接跳过原方法（不抛异常、不影响其他非【佩戴】牌）。
/// </summary>
public sealed class LittleHornetWornDeckRemoveGuardPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_worn_block_remove_from_deck";

    public static bool IsCritical => false;

    public static string Description => "Filter Worn cards out of CardPileCmd.RemoveFromDeck so they cannot be deleted from the deck";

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
        if (cards == null || cards.Count == 0)
        {
            return true;
        }

        List<CardModel>? allowed = null;
        bool blockedAny = false;
        foreach (CardModel card in cards)
        {
            if (card != null && LittleHornetWornRules.IsWorn(card))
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
/// 【佩戴】外部变形拦截：
/// 补丁 CardCmd.Transform(IEnumerable&lt;CardTransformation&gt;, Rng?, CardPreviewStyle)（所有 Transform / TransformTo / TransformToRandom 的最终入口）。
/// 仅放行内部白名单「攻击 → 冲刺攻击」与「冲刺攻击 → 攻击」（含 OnPlayWrapper 的 TransformIntoAfterPlay）；
/// 其余针对【佩戴】牌的外部变形全部拦截，不修改原牌。
/// 全部被拦截时返回 success=false 的占位结果（保持返回数量，避免调用方 .First() 抛异常）；部分被拦截时只把允许的变形交给原方法。
/// </summary>
public sealed class LittleHornetWornTransformGuardPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_worn_block_external_transform";

    public static bool IsCritical => false;

    public static string Description => "Block external CardCmd.Transform calls on Worn cards except the internal Attack <-> DashAttack whitelist";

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
        if (transformations == null)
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
            if (LittleHornetWornRules.IsWorn(original)
                && !LittleHornetWornRules.IsInternalWornTransform(original, transformation.Replacement))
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
/// 【佩戴】防重：拦截 CardPileCmd.Add(IEnumerable&lt;CardModel&gt;, CardPile, ...)。
/// 若某【佩戴】逻辑槽位当前已存在另一个存活实例（例如原实例被偷/删后已重建），
/// 外部机制归还旧牌或生成副本时将其拦截（success=false，不进入任何牌堆），避免产生重复副本。
/// 槽位活跃实例自身的正常移动（手牌/打出/回手/挤出）不受影响。
/// </summary>
public sealed class LittleHornetWornAddDuplicateGuardPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_worn_suppress_duplicate_add";

    public static bool IsCritical => false;

    public static string Description => "Suppress adding duplicate Worn card instances for a logical slot that already has a live instance";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(CardPileCmd),
                nameof(CardPileCmd.Add),
                [typeof(IEnumerable<CardModel>), typeof(CardPile), typeof(CardPilePosition), typeof(AbstractModel), typeof(bool), typeof(bool)])
        ];
    }

    public static bool Prefix(
        ref IEnumerable<CardModel> __0,
        CardPile __1,
        ref Task<IReadOnlyList<CardPileAddResult>> __result)
    {
        if (__0 == null)
        {
            return true;
        }

        List<CardModel>? allowed = null;
        List<CardPileAddResult>? blocked = null;
        foreach (CardModel card in __0)
        {
            if (card != null && LittleHornetWornRules.ShouldSuppressDuplicateWornAdd(card))
            {
                blocked ??= [];
                blocked.Add(new CardPileAddResult
                {
                    success = false,
                    cardAdded = card,
                    oldPile = card.Pile,
                    targetPile = __1 != null ? __1.Type : PileType.None,
                    modifyingModels = null,
                });
            }
            else if (card != null)
            {
                allowed ??= [];
                allowed.Add(card);
            }
        }

        if (blocked == null)
        {
            return true;
        }

        if (allowed == null || allowed.Count == 0)
        {
            __result = Task.FromResult<IReadOnlyList<CardPileAddResult>>(blocked);
            return false;
        }

        __0 = allowed;
        return true;
    }
}
