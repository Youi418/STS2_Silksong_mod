using System.Collections.Generic;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Mechanics;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 【大黄蜂角色驱动器 · 战斗钩子注入】：
/// 在 <see cref="CombatState.IterateHookListeners"/> 的 Postfix 末尾追加每名大黄蜂玩家的
/// <see cref="HornetCharacterCombatDriver"/>。
/// - 完全绕过遗物禁用/融化过滤（敌人禁用全部遗物时，角色本体驱动器仍被引擎全部战斗 Hook 调用）；
/// - RitsuLib 的次级资源分发（<c>SecondaryResourceHook.IterateListeners</c>）内部同样调用
///   <c>combatState.IterateHookListeners()</c> 并按 <c>ISecondaryResourceHookListener</c> 过滤，
///   因此本 Postfix 同时把驱动器注入 RitsuLib 副资源钩子监听列表，无需额外注册全局监听器，避免双倍分发。
/// </summary>
public sealed class HornetCombatDriverInjectionPatch : IPatchMethod
{
    public static string PatchId => "hornet_combat_driver_injection";

    public static bool IsCritical => true;

    public static string Description =>
        "Inject HornetCharacterCombatDriver into CombatState hook listeners (also picked up by RitsuLib secondary resources)";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(CombatState), nameof(CombatState.IterateHookListeners))
        ];
    }

    public static void Postfix(ref IEnumerable<AbstractModel> __result, CombatState __instance)
    {
        __result = AppendCombatDrivers(__result, __instance);
    }

    private static IEnumerable<AbstractModel> AppendCombatDrivers(
        IEnumerable<AbstractModel> source,
        CombatState combatState)
    {
        foreach (AbstractModel model in source)
        {
            yield return model;
        }

        foreach (HornetCharacterCombatDriver driver in HornetCharacterCombatDriver.GetForCombat(combatState))
        {
            yield return driver;
        }
    }
}

/// <summary>
/// 【大黄蜂角色驱动器 · 局内钩子注入】：
/// 在 <see cref="RunState.IterateHookListeners"/>（仅 <c>childCombatState == null</c> 的局外/非战斗场景）末尾追加
/// 每名大黄蜂玩家的驱动器，用于建筑师金币 ×1.3 等局外也能触发的被动；
/// 战斗内查询统一由子 <c>combatState.IterateHookListeners()</c> 的 Postfix 注入，避免重复调用。
/// </summary>
public sealed class HornetRunDriverInjectionPatch : IPatchMethod
{
    public static string PatchId => "hornet_run_driver_injection";

    public static bool IsCritical => true;

    public static string Description =>
        "Inject HornetCharacterCombatDriver into RunState hook listeners outside combat";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(RunState), nameof(RunState.IterateHookListeners))
        ];
    }

    public static void Postfix(
        ref IEnumerable<AbstractModel> __result,
        RunState __instance,
        ICombatState? childCombatState)
    {
        __result = AppendRunDrivers(__result, __instance, childCombatState);
    }

    private static IEnumerable<AbstractModel> AppendRunDrivers(
        IEnumerable<AbstractModel> source,
        RunState runState,
        ICombatState? childCombatState)
    {
        foreach (AbstractModel model in source)
        {
            yield return model;
        }

        if (childCombatState != null)
        {
            yield break;
        }

        foreach (HornetCharacterCombatDriver driver in HornetCharacterCombatDriver.GetForRun(runState))
        {
            yield return driver;
        }
    }
}
