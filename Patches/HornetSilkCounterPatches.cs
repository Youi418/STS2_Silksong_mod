using System;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 挂载大黄蜂专属灵丝计数器（独立副资源 UI）：
/// 在 <see cref="NCombatUi.Activate(CombatState)"/> 之后（此时 EnergyCounterContainer 已加入本次战斗的 NEnergyCounter），
/// 若本地玩家属于大黄蜂（角色为大黄蜂或持有【大黄蜂遗物】），则把 <see cref="HornetSilkCounter"/>
/// 作为 NEnergyCounter 的子节点挂载在能量球右侧（本地坐标 (210, 8)，112×112），
/// 参照原版储君 NStarCounter 挂载方式随能量球 AnimIn / AnimOut 一起出场与退场。
/// 注意：大黄蜂能量球 Layer1 已放大为 256×256（占本地 [-64,192]），x=210 起与视觉右缘保持 18px 间距。
/// </summary>
public sealed class HornetSilkCounterAttachPatch : IPatchMethod
{
    public static string PatchId => "hornet_silk_counter_attach_on_combat_ui_activate";

    public static bool IsCritical => false;

    public static string Description => "Attach HornetSilkCounter to the energy counter on NCombatUi.Activate for Hornet players";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NCombatUi), nameof(NCombatUi.Activate), [typeof(CombatState)])
        ];
    }

    public static void Postfix(NCombatUi __instance, CombatState __0)
    {
        if (__instance == null || __0 == null)
        {
            return;
        }

        try
        {
            Player? localPlayer = LocalContext.GetMe(__0);
            if (localPlayer == null || !SilksongCharacterHelpers.UsesSilkResource(localPlayer))
            {
                return;
            }

            Control? container = __instance.EnergyCounterContainer;
            if (container == null)
            {
                Log.Warn("[SilksongMod] 挂载灵丝计数器失败: EnergyCounterContainer 为空");
                return;
            }

            NEnergyCounter? energyCounter = container.GetChildren()
                .OfType<NEnergyCounter>()
                .FirstOrDefault(node => node != null && GodotObject.IsInstanceValid(node));
            if (energyCounter == null)
            {
                Log.Warn("[SilksongMod] 挂载灵丝计数器失败: EnergyCounterContainer 下未找到 NEnergyCounter");
                return;
            }

            if (energyCounter.GetNodeOrNull<HornetSilkCounter>(HornetSilkCounter.NodeName) != null)
            {
                return;
            }

            var counter = new HornetSilkCounter
            {
                Name = HornetSilkCounter.NodeName,
            };
            energyCounter.AddChild(counter);
            counter.Position = HornetSilkCounter.CounterOffset;
            counter.Initialize(localPlayer);
            counter.LogRenderState("挂载");
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 挂载灵丝计数器失败（不影响战斗流程）: {ex}");
        }
    }
}
