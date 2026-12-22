using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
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
