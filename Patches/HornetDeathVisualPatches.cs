using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Save;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Characters;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 【大黄蜂 · 死亡演出核心触发入口】：
/// 在 <see cref="NCreature.StartDeathAnim(bool)"/> 后置补丁中直接调用 <see cref="HornetCreatureVisuals.StartDeathSequence"/>，
/// 与 <c>Creature.Died</c> 事件形成双保险；内部 <c>_deathSequenceActive</c> 幂等守卫确保同一场死亡只播放一次。
/// 同时把死亡等待时长抬高到完整演出时长 3.60s（原版非 Spine 路径返回 0f 会导致失败结算过早弹出）。
/// </summary>
public sealed class HornetDeathAnimStartPatch : IPatchMethod
{
    /// <summary>完整死亡演出（吐丝 → 爆裂 → 化茧悬停）等待时长。</summary>
    public const float HornetDeathWaitSeconds = 3.60f;

    private static ulong _localHornetDeathEndTicksMs;

    public static string PatchId => "hornet_death_anim_start";

    public static bool IsCritical => false;

    public static string Description =>
        "Trigger Hornet death presentation (T=0.40s Blow -> T=2.25s Explode/Death Flash -> T=2.50s Cocoon) and raise StartDeathAnim wait duration to 3.60s";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NCreature), nameof(NCreature.StartDeathAnim))
        ];
    }

    public static void Postfix(NCreature __instance, bool shouldRemove, ref float __result)
    {
        if (__instance?.Visuals is not HornetCreatureVisuals visuals
            || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        visuals.StartDeathSequence();

        ulong now = Time.GetTicksMsec();
        if (__instance.Entity?.Player != null
            && LocalContext.IsMe(__instance.Entity)
            && _localHornetDeathEndTicksMs <= now)
        {
            _localHornetDeathEndTicksMs = now + (ulong)(HornetDeathWaitSeconds * 1000f);
        }

        if (__result < HornetDeathWaitSeconds)
        {
            __result = HornetDeathWaitSeconds;
        }
    }

    /// <summary>返回本地大黄蜂本次死亡演出距离 3.60s 结束还剩多少秒（无演出时返回 0）。</summary>
    public static float GetRemainingLocalDeathWaitSeconds()
    {
        ulong now = Time.GetTicksMsec();
        if (_localHornetDeathEndTicksMs <= now)
        {
            return 0f;
        }

        return (_localHornetDeathEndTicksMs - now) / 1000f;
    }
}

/// <summary>
/// 【大黄蜂 · 单人死亡失败结算延迟】：
/// 实测反编译 v0.115.0 的 <c>CreatureCmd.Kill</c> 仅将 <c>StartDeathAnim</c> 返回值传给 <c>Hook.AfterDeath</c>，
/// 同帧末尾会直接调用 <c>NRun.ShowGameOverScreen</c>；本补丁在单人死亡且本地大黄蜂死亡演出仍在进行时，
/// 将失败结算界面延后到 3.60s 演出完整播完后再弹出，避免黑幕盖住吐丝 / 化茧悬停。
/// </summary>
public sealed class HornetGameOverDelayPatch : IPatchMethod
{
    private static bool _bypassDelay;
    private static bool _delayScheduled;

    public static string PatchId => "hornet_game_over_delay";

    public static bool IsCritical => false;

    public static string Description =>
        "Delay singleplayer Game Over overlay for Hornet until the 3.60s death presentation completes";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NRun), nameof(NRun.ShowGameOverScreen))
        ];
    }

    public static bool Prefix(NRun __instance, PostRunProgressUpdateResult result)
    {
        if (_bypassDelay)
        {
            _bypassDelay = false;
            return true;
        }

        if (__instance == null
            || !GodotObject.IsInstanceValid(__instance)
            || !RunManager.Instance.IsSingleplayerOrFakeMultiplayer
            || _delayScheduled)
        {
            return true;
        }

        float remaining = HornetDeathAnimStartPatch.GetRemainingLocalDeathWaitSeconds();
        if (remaining <= 0.05f)
        {
            return true;
        }

        _delayScheduled = true;
        Tween? delayTween = __instance.CreateTween();
        if (delayTween == null)
        {
            _delayScheduled = false;
            return true;
        }

        delayTween.TweenInterval(remaining);
        delayTween.TweenCallback(Callable.From(() =>
        {
            _delayScheduled = false;
            if (!GodotObject.IsInstanceValid(__instance))
            {
                return;
            }

            _bypassDelay = true;
            __instance.ShowGameOverScreen(result);
        }));
        return false;
    }
}

/// <summary>
/// 【大黄蜂 · 复活视觉恢复】：
/// 原版 <c>NCreature.StartReviveAnim</c> 对非 Spine 视觉不会重建 AnimatedSprite2D 状态；
/// 在其后置补丁中播放原版破茧复活演出（Break -> Core Dissolve -> 本体现身与 Idle），
/// 与 <c>Creature.Revived</c> 事件形成双保险；覆盖瓶中精灵、队友复活、<c>CreatureCmd.SetCurrentHp</c> 等全部复活路径。
/// </summary>
public sealed class HornetReviveVisualRestorePatch : IPatchMethod
{
    public static string PatchId => "hornet_revive_visual_restore";

    public static bool IsCritical => false;

    public static string Description =>
        "Restore Hornet death visuals via cocoon break/dissolve revive sequence after NCreature.StartReviveAnim";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NCreature), nameof(NCreature.StartReviveAnim))
        ];
    }

    public static void Postfix(NCreature __instance)
    {
        if (__instance?.Entity == null
            || __instance.Entity.IsDead
            || __instance.Visuals is not HornetCreatureVisuals visuals
            || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }

        visuals.PlayReviveFromCocoonSequence();
    }
}
