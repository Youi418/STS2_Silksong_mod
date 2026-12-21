using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Mechanics;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 【全局禁升级 · 上游过滤】：
/// 反编译源码中 <c>CardModel.IsUpgradable</c> 为 <c>CurrentUpgradeLevel &lt; MaxUpgradeLevel</c>，
/// 营火 <c>SmithRestSiteOption.IsEnabled</c>（Deck.UpgradableCardCount）、
/// 选牌器 <c>CardSelectCmd.FromDeckForUpgrade</c>、遗物（磨刀石/战纹涂料/蛋类等）与事件全部以 IsUpgradable 过滤；
/// 对大黄蜂玩家的卡牌一律折为 false，使大黄蜂卡牌在任何场景都不会被列为可升级目标。
/// </summary>
public sealed class LittleHornetNoUpgradeCardPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_no_upgrade_is_upgradable";

    public static bool IsCritical => false;

    public static string Description =>
        "Mark all cards owned by Hornet players as non-upgradable (IsUpgradable = false)";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(CardModel), "get_IsUpgradable")
        ];
    }

    public static void Postfix(CardModel __instance, ref bool __result)
    {
        if (__result && LittleHornetRules.IsLittleHornetOwnedCard(__instance))
        {
            __result = false;
        }
    }
}

/// <summary>
/// 【全局禁升级 · 底层兜底】：
/// 补丁 <c>CardModel.UpgradeInternal(bool)</c>（CardCmd.Upgrade 与任何直接升级路径最终都会走到这里）。
/// 大黄蜂玩家拥有的卡牌直接跳过升级，确保即使绕过 IsUpgradable 检查也不会被升级。
/// </summary>
public sealed class LittleHornetNoUpgradeInternalPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_no_upgrade_internal";

    public static bool IsCritical => false;

    public static string Description =>
        "Skip CardModel.UpgradeInternal for cards owned by Hornet players";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(CardModel), nameof(CardModel.UpgradeInternal), [typeof(bool)])
        ];
    }

    public static bool Prefix(CardModel __instance)
    {
        return !LittleHornetRules.IsLittleHornetOwnedCard(__instance);
    }
}

/// <summary>
/// 【不可丢失/不可替换遗物 · 熔毁拦截】：
/// 任何针对受保护遗物（大黄蜂遗物与所有纹章本体遗物）的 <see cref="RelicCmd.Melt"/> 一律跳过。
/// </summary>
public sealed class LittleHornetProtectedRelicMeltPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_protected_relic_block_melt";

    public static bool IsCritical => false;

    public static string Description =>
        "Block RelicCmd.Melt for protected Hornet relics";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(RelicCmd), nameof(RelicCmd.Melt), [typeof(RelicModel)])
        ];
    }

    public static bool Prefix(RelicModel relic, ref Task __result)
    {
        if (!LittleHornetCrestRules.IsProtectedRelic(relic))
        {
            return true;
        }

        __result = Task.CompletedTask;
        return false;
    }
}

/// <summary>
/// 【不可丢失/不可替换遗物 · 移除拦截】：
/// 事件（RelicTrader 交易、RanwidTheElder 等）与任何机制调用 <see cref="RelicCmd.Remove"/> 移除受保护遗物时直接跳过。
/// </summary>
public sealed class LittleHornetProtectedRelicRemovePatch : IPatchMethod
{
    public static string PatchId => "little_hornet_protected_relic_block_remove";

    public static bool IsCritical => false;

    public static string Description =>
        "Block RelicCmd.Remove for protected Hornet relics";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(RelicCmd), nameof(RelicCmd.Remove), [typeof(RelicModel)])
        ];
    }

    public static bool Prefix(RelicModel relic, ref Task __result)
    {
        if (!LittleHornetCrestRules.IsProtectedRelic(relic))
        {
            return true;
        }

        __result = Task.CompletedTask;
        return false;
    }
}

/// <summary>
/// 【不可丢失/不可替换遗物 · 替换拦截】：
/// 事件/遗物效果调用 <see cref="RelicCmd.Replace"/> 替换受保护遗物时直接跳过并返回原遗物。
/// </summary>
public sealed class LittleHornetProtectedRelicReplacePatch : IPatchMethod
{
    public static string PatchId => "little_hornet_protected_relic_block_replace";

    public static bool IsCritical => false;

    public static string Description =>
        "Block RelicCmd.Replace for protected Hornet relics";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(RelicCmd), nameof(RelicCmd.Replace), [typeof(RelicModel), typeof(RelicModel)])
        ];
    }

    public static bool Prefix(RelicModel original, ref Task<RelicModel> __result)
    {
        if (!LittleHornetCrestRules.IsProtectedRelic(original))
        {
            return true;
        }

        __result = Task.FromResult(original);
        return false;
    }
}

/// <summary>
/// 【不可丢失/不可替换遗物 · 交易列表过滤】：
/// 将受保护遗物的 <c>RelicModel.IsTradable</c> 折为 false，使其不会出现在遗物交易/替换候选列表中。
/// </summary>
public sealed class LittleHornetProtectedRelicTradablePatch : IPatchMethod
{
    public static string PatchId => "little_hornet_protected_relic_not_tradable";

    public static bool IsCritical => false;

    public static string Description =>
        "Mark protected Hornet relics as non-tradable";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(RelicModel), "get_IsTradable")
        ];
    }

    public static void Postfix(RelicModel __instance, ref bool __result)
    {
        if (__result && LittleHornetCrestRules.IsProtectedRelic(__instance))
        {
            __result = false;
        }
    }
}

/// <summary>
/// 【纹章状态读档同步】：
/// 在 <see cref="NRelicInventory.Initialize(RunState)"/> 之后（新建/读档进入局内时），
/// 同步大黄蜂玩家所有纹章遗物的激活/禁用灰态与当前激活纹章已装备牌的【佩戴】动态关键词
/// （原版存档不保存卡牌动态关键词与遗物 Status）。
/// </summary>
public sealed class LittleHornetCrestInventorySyncPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_crest_inventory_sync";

    public static bool IsCritical => false;

    public static string Description =>
        "Sync Hornet crest relic status and Worn keywords after NRelicInventory.Initialize";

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
            if (player != null && LittleHornetRules.IsLittleHornetPlayer(player))
            {
                LittleHornetCrestRules.SyncPlayerCrestState(player);
            }
        }
    }
}
