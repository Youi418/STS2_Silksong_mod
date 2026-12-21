using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 【完全无格挡 · 全局硬拦截（命令层）】
/// 补丁原版格挡获取的统一命令入口 <see cref="CreatureCmd.GainBlock(Creature, decimal, ValueProp, CardPlay?, bool)"/>
/// （<c>GainBlock(Creature, BlockVar, CardPlay?, bool)</c> 重载内部也会转到此重载）。
/// 大黄蜂玩家（角色为大黄蜂或持有【大黄蜂遗物】）直接短路返回 0：
/// 跳过格挡加成钩子、格挡获得特效/音效与战斗历史记录，任何来源（卡牌、药水、遗物、测试牌）都不生效。
/// 其他原版角色与联机队友不受影响。
/// </summary>
public sealed class LittleHornetBlockBanCommandPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_block_ban_creature_cmd_gain_block";

    public static bool IsCritical => false;

    public static string Description => "Skip all block gain for Hornet players (zero-block hard rule) at CreatureCmd.GainBlock";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(CreatureCmd),
                nameof(CreatureCmd.GainBlock),
                [typeof(Creature), typeof(decimal), typeof(ValueProp), typeof(CardPlay), typeof(bool)])
        ];
    }

    public static bool Prefix(Creature creature, ref Task<decimal> __result)
    {
        if (!SilkRuleChecks.IsLittleHornetPlayableCreature(creature))
        {
            return true;
        }

        __result = Task.FromResult(0m);
        return false;
    }
}

/// <summary>
/// 【完全无格挡 · 全局硬拦截（底层兜底）】
/// 补丁 <see cref="Creature.GainBlockInternal(decimal)"/> —— 反编译源码中所有格挡获取最终写入 Creature.Block 的唯一底层入口
/// （Creature.Block 的 setter 为 private，仅 GainBlockInternal / LoseBlockInternal / 清空格挡会写入）。
/// 即使未来出现绕过 CreatureCmd.GainBlock 直接写入格挡的逻辑，大黄蜂也一律跳过。
/// </summary>
public sealed class LittleHornetBlockBanInternalPatch : IPatchMethod
{
    public static string PatchId => "little_hornet_block_ban_gain_block_internal";

    public static bool IsCritical => false;

    public static string Description => "Skip Creature.GainBlockInternal for Hornet players as a defensive low-level zero-block guard";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(Creature), nameof(Creature.GainBlockInternal), [typeof(decimal)])
        ];
    }

    public static bool Prefix(Creature __instance)
    {
        return !SilkRuleChecks.IsLittleHornetPlayableCreature(__instance);
    }
}

/// <summary>
/// 补丁参数校验辅助：确保 creature 非空且属于大黄蜂规则范围。
/// </summary>
internal static class SilkRuleChecks
{
    public static bool IsLittleHornetPlayableCreature(Creature? creature)
    {
        return creature != null && !creature.IsDead && LittleHornetRules.IsLittleHornetCreature(creature);
    }
}
