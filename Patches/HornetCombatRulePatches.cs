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
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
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
        if (!HornetCrestRules.IsProtectedRelic(relic)
            || HornetCrestRules.IsInternalAncientUpgradeActive)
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

    public static bool Prefix(RelicModel original, RelicModel replace, ref Task<RelicModel> __result)
    {
        if (!HornetCrestRules.IsProtectedRelic(original))
        {
            return true;
        }

        // 先古之民升级替换：织者纺锤 → 织者圣纺锤，迁移全部 [SavedProperty] 进度后由本补丁手动完成
        // 受保护 Remove（守卫放行）与 Obtain，避免原 Replace 内部的 Remove 再次被保护补丁拦截造成双遗物残留。
        if (original.GetType() == typeof(WeaverSpindle)
            && original is WeaverSpindle sourceSpindle
            && replace is HornetUpgradedWeaverSpindle upgradedSpindle)
        {
            upgradedSpindle.ActiveCrestId = sourceSpindle.ActiveCrestId;
            upgradedSpindle.TwistedBudOffered = sourceSpindle.TwistedBudOffered;
            upgradedSpindle.TotalUnlockedGreySlots = sourceSpindle.TotalUnlockedGreySlots;
            upgradedSpindle.AllCrestSlotsUnlockedByEva = sourceSpindle.AllCrestSlotsUnlockedByEva;
            upgradedSpindle.EventsDisabledInRun = sourceSpindle.EventsDisabledInRun;
            upgradedSpindle.PendingStarterCrestChoice = sourceSpindle.PendingStarterCrestChoice;
            __result = ReplaceWeaverSpindleWithUpgradedAsync(original, replace);
            return false;
        }

        __result = Task.FromResult(original);
        return false;
    }

    private static async Task<RelicModel> ReplaceWeaverSpindleWithUpgradedAsync(
        RelicModel original,
        RelicModel replace)
    {
        Player? player = original.Owner;
        int index = -1;
        if (player != null)
        {
            IReadOnlyList<RelicModel> relics = player.Relics;
            for (int i = 0; i < relics.Count; i++)
            {
                if (ReferenceEquals(relics[i], original))
                {
                    index = i;
                    break;
                }
            }
        }
        HornetCrestRules.SetInternalAncientUpgradeActive(true);
        try
        {
            await RelicCmd.Remove(original);
            if (player == null)
            {
                return replace;
            }

            return await RelicCmd.Obtain(replace, player, index);
        }
        finally
        {
            HornetCrestRules.SetInternalAncientUpgradeActive(false);
        }
    }
}

/// <summary>
/// 【先古升级初始遗物 · 织者圣纺锤】：
/// 反编译核实 <see cref="TouchOfOrobas"/> 的 <c>GetUpgradedStarterRelic</c> 使用硬编码的 6 组原版初始遗物映射表
/// （未命中回退 Circlet）；在此 Postfix 中为织者纺锤返回 <see cref="HornetUpgradedWeaverSpindle"/>，
/// 随后 <c>TouchOfOrobas.AfterObtained</c> 经 <c>RelicCmd.Replace</c> 完成替换，由
/// <see cref="HornetProtectedRelicReplacePatch"/> 放行并迁移已保存的纹章与灰槽解锁进度。
/// </summary>
public sealed class HornetAncientStarterRelicUpgradePatch : IPatchMethod
{
    public static string PatchId => "hornet_ancient_starter_relic_upgrade";

    public static bool IsCritical => false;

    public static string Description => "Map Weaver Spindle to HornetUpgradedWeaverSpindle in TouchOfOrobas.GetUpgradedStarterRelic";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(TouchOfOrobas), nameof(TouchOfOrobas.GetUpgradedStarterRelic))
        ];
    }

    public static void Postfix(RelicModel starterRelic, ref RelicModel __result)
    {
        if (starterRelic is WeaverSpindle)
        {
            __result = ModelDb.Relic<HornetUpgradedWeaverSpindle>();
        }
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
                SilksongMod.UI.HornetCrestMenu.NotifyStarterCrestChoiceIfNeeded(player);
            }
        }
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

/// <summary>
/// 【系丝 · 动态伙伴悬停提示】：
/// <see cref="CardModel.HoverTips"/> 的 Postfix。对非可变或未系丝卡牌在第一行直接返回（零分配、零开销）；
/// 对已系丝的卡牌，读取 <see cref="HornetSilkTiedRules.GetActivePartners"/>，把通用【系丝】关键词提示替换为
/// 显示具体伙伴卡名的动态提示（中文以“、”连接，其余语言以“, ”连接）；若原提示列表中未找到通用关键词提示，
/// 则追加到末尾。
/// </summary>
public sealed class HornetSilkTiedHoverTipPatch : IPatchMethod
{
    public static string PatchId => "hornet_silk_tied_hover_tip";

    public static bool IsCritical => false;

    public static string Description =>
        "Replace the generic Silk-Tied keyword hover tip with a dynamic partner-name hover tip on tied cards";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(CardModel), "get_HoverTips")
        ];
    }

    public static void Postfix(CardModel __instance, ref IEnumerable<IHoverTip> __result)
    {
        if (__instance == null || !__instance.IsMutable || !HornetSilkTiedRules.IsTied(__instance))
        {
            return;
        }

        IReadOnlyList<CardModel> partners = HornetSilkTiedRules.GetActivePartners(__instance);
        if (partners.Count == 0)
        {
            return;
        }

        List<string> names = [];
        foreach (CardModel partner in partners)
        {
            string title = partner.Title;
            if (!string.IsNullOrWhiteSpace(title))
            {
                names.Add(title);
            }
        }

        if (names.Count == 0)
        {
            return;
        }

        bool useChinese = LocManager.Instance != null
            && LocManager.Instance.Language.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        string separator = useChinese ? "、" : ", ";

        LocString tipTitle = new("static_hover_tips", "SILKSONG_MOD_TIP_SILK_TIED_PARTNER.title");
        LocString tipDescription = new("static_hover_tips", "SILKSONG_MOD_TIP_SILK_TIED_PARTNER.description");
        tipDescription.Add("Partners", string.Join(separator, names));
        IHoverTip dynamicTip = new HoverTip(tipTitle, tipDescription);

        string genericTipId = HoverTipFactory.FromKeyword(SilkKeywords.SilkTiedKeyword).Id;
        List<IHoverTip> tips = __result != null ? __result.ToList() : [];
        int replaceIndex = -1;
        for (int i = 0; i < tips.Count; i++)
        {
            if (tips[i] != null && string.Equals(tips[i].Id, genericTipId, StringComparison.Ordinal))
            {
                replaceIndex = i;
                break;
            }
        }

        if (replaceIndex >= 0)
        {
            tips[replaceIndex] = dynamicTip;
        }
        else
        {
            tips.Add(dynamicTip);
        }

        __result = tips;
    }
}
