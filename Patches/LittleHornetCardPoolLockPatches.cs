using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Mechanics;
using SilksongMod.Pools;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 卡池锁定（上游过滤 · 奖励候选池）：<see cref="CardCreationOptions.GetPossibleCards(Player)"/> 的最终结果
/// 对大黄蜂玩家强制限定为 LittleHornetCardPool 内的卡牌（诅咒/状态除外）。
/// 覆盖战后卡牌奖励（含棱镜碎片/CharacterCards 等扩展池）、事件/遗物发牌与直接调用此方法的入口。
/// </summary>
public sealed class LittleHornetCardPoolLockRewardOptionsPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_card_pool_lock_get_possible_cards";

    public static bool IsCritical => false;

    public static string Description => "Restrict CardCreationOptions.GetPossibleCards to LittleHornetCardPool for Hornet players";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(CardCreationOptions), nameof(CardCreationOptions.GetPossibleCards), [typeof(Player)])
        ];
    }

    public static void Postfix(Player __0, ref IEnumerable<CardModel> __result)
    {
        if (!LittleHornetRules.IsLittleHornetPlayer(__0) || __result == null)
        {
            return;
        }

        __result = __result.Where(c => SilkResource.IsCardGeneratableForLittleHornet(__0, c)).ToList();
    }
}

/// <summary>
/// 卡池锁定（上游过滤 · 商店）：在 <see cref="Hook.ModifyMerchantCardPool"/> 所有钩子（含 CharacterCards 等修饰符）
/// 执行完毕后，对大黄蜂玩家强制筛选为 LittleHornetCardPool 卡牌；若筛选后为空（如无色池入口），回退为 LittleHornetCardPool 可解锁卡牌，
/// 避免商店生成空池异常。
/// </summary>
public sealed class LittleHornetCardPoolLockMerchantPoolPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_card_pool_lock_merchant_pool";

    public static bool IsCritical => false;

    public static string Description => "Restrict merchant card pool hooks to LittleHornetCardPool for Hornet players";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(Hook),
                nameof(Hook.ModifyMerchantCardPool),
                [typeof(IRunState), typeof(Player), typeof(IEnumerable<CardModel>)])
        ];
    }

    public static void Postfix(Player __1, ref IEnumerable<CardModel> __result)
    {
        if (!LittleHornetRules.IsLittleHornetPlayer(__1))
        {
            return;
        }

        List<CardModel> filtered = (__result ?? Array.Empty<CardModel>())
            .Where(c => SilkResource.IsCardGeneratableForLittleHornet(__1, c))
            .ToList();
        __result = filtered.Count > 0 ? filtered : GetFallbackHornetPoolCards(__1);
    }

    internal static List<CardModel> GetFallbackHornetPoolCards(Player player)
    {
        if (player?.RunState == null || player.UnlockState == null)
        {
            return [];
        }

        List<CardModel> all = ModelDb.CardPool<LittleHornetCardPool>()
            .GetUnlockedCards(player.UnlockState, player.RunState.CardMultiplayerConstraint)
            .Where(SilkResource.IsCardAllowedForLittleHornet)
            .ToList();

        // 已持有同名卡/Token 全部过滤；仅在卡池彻底耗尽（无任何未持有牌）时回退到非 Token 池
        // （仅用于避免空池导致商店 UI 崩溃；实际入堆仍会被底层唯一性拦截，无法获得副本）。
        List<CardModel> generatable = all.Where(c => SilkResource.IsCardGeneratableForLittleHornet(player, c)).ToList();
        if (generatable.Count > 0)
        {
            return generatable;
        }

        return all.Where(c => c.Rarity != CardRarity.Token).ToList();
    }
}

/// <summary>
/// 卡池锁定（上游过滤 · 商店无色槽位）：原版商店固定有 2 个无色牌槽位（Uncommon / Rare），
/// 且商店 UI 的横向导航要求这 2 个槽位都必须持有已填充的 MerchantCardEntry（直接返回空列表会导致
/// NMerchantInventory.Initialize -> UpdateHorizontalNavigation 空引用异常）。
/// 因此保留 2 个槽位结构不变，但把候选池替换为 LittleHornetCardPool 可解锁卡牌（按 Uncommon / Rare 抽取），
/// 既不让无色牌出现，也不破坏商店 UI。
/// </summary>
public sealed class LittleHornetCardPoolLockMerchantColorlessPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_card_pool_lock_merchant_colorless_entries";

    public static bool IsCritical => false;

    public static string Description => "Keep the 2 vanilla merchant secondary slots for Hornet but fill them from LittleHornetCardPool instead of Colorless";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(MerchantInventory), "GetDefaultColorlessCardEntries", [typeof(Player)])
        ];
    }

    public static bool Prefix(Player __0, ref List<MerchantCardEntry> __result)
    {
        if (!LittleHornetRules.IsLittleHornetPlayer(__0))
        {
            return true;
        }

        List<CardModel> hornetPool = LittleHornetCardPoolLockMerchantPoolPatch.GetFallbackHornetPoolCards(__0);
        __result =
        [
            new MerchantCardEntry(__0, hornetPool, CardRarity.Uncommon),
            new MerchantCardEntry(__0, hornetPool, CardRarity.Rare),
        ];
        return false;
    }
}

/// <summary>
/// 卡池锁定（上游过滤 · 战斗内随机发现）：<see cref="CardFactory.GetDistinctForCombat"/> 的候选卡牌
/// 对大黄蜂强制筛选为 LittleHornetCardPool 卡牌；若原候选全为外部池（如无色药水/无色发现），回退到 HornetCardPool。
/// </summary>
public sealed class LittleHornetCardPoolLockDistinctCombatPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_card_pool_lock_get_distinct_for_combat";

    public static bool IsCritical => false;

    public static string Description => "Restrict CardFactory.GetDistinctForCombat candidates to LittleHornetCardPool for Hornet players";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(CardFactory),
                nameof(CardFactory.GetDistinctForCombat),
                [typeof(Player), typeof(IEnumerable<CardModel>), typeof(int), typeof(Rng)])
        ];
    }

    public static void Prefix(Player __0, ref IEnumerable<CardModel> __1)
    {
        if (LittleHornetRules.IsLittleHornetPlayer(__0) && __1 != null)
        {
            __1 = FilterOrFallback(__0, __1);
        }
    }

    internal static List<CardModel> FilterOrFallback(Player player, IEnumerable<CardModel> cards)
    {
        List<CardModel> filtered = cards.Where(c => SilkResource.IsCardGeneratableForLittleHornet(player, c)).ToList();
        return filtered.Count > 0 ? filtered : LittleHornetCardPoolLockMerchantPoolPatch.GetFallbackHornetPoolCards(player);
    }
}

/// <summary>
/// 卡池锁定（上游过滤 · 战斗内随机生成）：<see cref="CardFactory.GetForCombat"/> 同 <see cref="LittleHornetCardPoolLockDistinctCombatPatch"/>。
/// </summary>
public sealed class LittleHornetCardPoolLockForCombatPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_card_pool_lock_get_for_combat";

    public static bool IsCritical => false;

    public static string Description => "Restrict CardFactory.GetForCombat candidates to LittleHornetCardPool for Hornet players";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(CardFactory),
                nameof(CardFactory.GetForCombat),
                [typeof(Player), typeof(IEnumerable<CardModel>), typeof(int), typeof(Rng)])
        ];
    }

    public static void Prefix(Player __0, ref IEnumerable<CardModel> __1)
    {
        if (LittleHornetRules.IsLittleHornetPlayer(__0) && __1 != null)
        {
            __1 = LittleHornetCardPoolLockDistinctCombatPatch.FilterOrFallback(__0, __1);
        }
    }
}

/// <summary>
/// 卡池锁定（上游过滤 · 变化/变形）：<see cref="CardFactory"/> 的候选过滤私有方法
/// <c>GetFilteredTransformationOptions(CardModel original, IEnumerable&lt;CardModel&gt; originalOptions, bool isInCombat)</c>。
/// 对大黄蜂，在原有过滤之后再次限定为 LittleHornetCardPool 卡牌；若结果全为外部池卡牌，则回退为 LittleHornetCardPool 中满足
/// 「非原卡、战斗中可生成」的可解锁卡牌，避免变化效果产出外部卡牌或抛「无有效变化目标」。
/// </summary>
public sealed class LittleHornetCardPoolLockTransformationPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_card_pool_lock_transformation_options";

    public static bool IsCritical => false;

    public static string Description => "Restrict transformation options to LittleHornetCardPool for Hornet players";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(CardFactory),
                "GetFilteredTransformationOptions",
                [typeof(CardModel), typeof(IEnumerable<CardModel>), typeof(bool)])
        ];
    }

    public static void Postfix(CardModel __0, bool __2, ref CardModel[] __result)
    {
        if (__0 == null || __result == null || __result.Length == 0)
        {
            return;
        }

        Player? owner = __0.Owner;
        if (!LittleHornetRules.IsLittleHornetPlayer(owner) || owner == null)
        {
            return;
        }

        CardModel[] filtered = __result
            .Where(c => SilkResource.IsCardGeneratableForLittleHornet(owner, c) && c.Id != __0.Id)
            .ToArray();
        if (filtered.Length > 0)
        {
            __result = filtered;
            return;
        }

        bool isInCombat = __2;
        List<CardModel> fallback = ModelDb.CardPool<LittleHornetCardPool>()
            .GetUnlockedCards(owner.UnlockState, owner.RunState.CardMultiplayerConstraint)
            .Where(c => SilkResource.IsCardGeneratableForLittleHornet(owner, c)
                        && c.Id != __0.Id
                        && (!isInCombat || c.CanBeGeneratedInCombat))
            .ToList();
        if (fallback.Count > 0)
        {
            __result = fallback.ToArray();
        }
    }
}

/// <summary>
/// 卡池锁定（底层兜底 · 入牌库/入战斗牌堆统一入口）：
/// <see cref="CardPileCmd.Add(IEnumerable{CardModel}, CardPile, CardPilePosition, AbstractModel, bool, bool)"/>。
/// 只要卡牌属于大黄蜂玩家且不属于 LittleHornetCardPool 且非 Curse/Status，直接拦截跳过：
/// - 全部被拦截时：返回全部 success=false 的 <see cref="CardPileAddResult"/>，跳过原方法（不抛异常、不改牌堆）；
/// - 部分被拦截时：仅把允许的卡牌交给原方法处理。
/// 不影响其他原版角色与联机队友。
/// </summary>
public sealed class LittleHornetCardPoolLockPileAddPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_card_pool_lock_card_pile_add";

    public static bool IsCritical => false;

    public static string Description => "Block non-LittleHornetCardPool (non-Curse/Status) cards from being added to Hornet players' piles";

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
        Dictionary<Player, HashSet<string>> batchSeen = new();
        foreach (CardModel card in __0)
        {
            bool shouldBlock = false;
            if (card != null)
            {
                Player? owner = card.Owner;
                if (owner != null && LittleHornetRules.IsLittleHornetPlayer(owner))
                {
                    if (!SilkResource.IsCardAllowedForLittleHornet(card))
                    {
                        shouldBlock = true;
                    }
                    else if (card.Pile == null)
                    {
                        // 牌组唯一性底层兜底：新生成/克隆/事件/药水产出的新卡进入牌堆前，
                        // 若目标作用域内已存在同名（非诅咒/状态）卡牌则拦截，不产生副本；
                        // 同一批 Add 内出现的同名重复牌也一并拦截。
                        PileType targetType = __1 != null ? __1.Type : PileType.None;
                        bool duplicate = targetType == PileType.Deck
                            ? SilkResource.IsCardDuplicateInDeck(owner, card)
                            : SilkResource.IsCardDuplicateInCombat(owner, card);
                        if (!duplicate && card.Type is not (CardType.Curse or CardType.Status))
                        {
                            if (!batchSeen.TryGetValue(owner, out HashSet<string>? seen))
                            {
                                seen = new HashSet<string>(StringComparer.Ordinal);
                                batchSeen[owner] = seen;
                            }

                            duplicate = !seen.Add(card.Id.Entry);
                        }

                        if (duplicate)
                        {
                            shouldBlock = true;
                        }
                    }
                }
            }

            if (shouldBlock)
            {
                blocked ??= [];
                blocked.Add(new CardPileAddResult
                {
                    success = false,
                    cardAdded = card!,
                    oldPile = card!.Pile,
                    targetPile = __1 != null ? __1.Type : PileType.None,
                    modifyingModels = null,
                });
            }
            else
            {
                allowed ??= [];
                allowed.Add(card!);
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
