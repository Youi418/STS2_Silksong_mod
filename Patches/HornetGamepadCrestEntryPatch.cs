using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using SilksongMod.UI;
using SilksongMod.UI.CrestMenu;
using STS2RitsuLib.Patching.Models;
using STS2RitsuLib.Ui.Shell;

namespace SilksongMod.Patches;

/// <summary>
/// 【手柄入口 A · 顶栏遗物聚焦直接打开纹章界面】：
/// 前置查证：顶栏遗物节点实际为 <see cref="NRelicInventoryHolder"/>（继承 <see cref="NButton"/> → <see cref="NClickableControl"/>），
/// 原版基类 <see cref="NClickableControl._GuiInput"/> 由 <c>MegaInput.select</c>（A / ×）触发点击。
/// 当本地大黄蜂玩家把焦点移到【织者纺锤】（含升级版 <see cref="HornetUpgradedWeaverSpindle"/>）或【忆境纪念盒】
/// 的顶栏遗物节点并按 A / ×（<c>ui_accept</c>/<c>ui_select</c>）或副键 X / □ 时：
/// - 非战斗：直接打开可视化纹章界面（纪念盒入口自动高亮锁定灰槽）；
/// - 战斗中：<see cref="HornetCrestMenu.Open"/> 内部弹出既有“战斗中无法打开纹章界面”Toast；
/// - 无论战斗与否均吞掉原事件，避免再触发原版遗物详情查看界面。
/// </summary>
public sealed class HornetGamepadRelicEntryPatch : IPatchMethod
{
    public static string PatchId => "hornet_gamepad_topbar_relic_crest_entry";

    public static bool IsCritical => false;

    public static string Description =>
        "Open Hornet Crest menu via gamepad A/ui_accept or X on focused top-bar WeaverSpindle / MemoryLocket relic holders";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NClickableControl), "_GuiInput", [typeof(InputEvent)])
        ];
    }

    public static bool Prefix(NClickableControl __instance, InputEvent __0)
    {
        try
        {
            if (!TryHandleTopBarRelicGamepadInput(__instance, __0))
            {
                return true;
            }

            __instance.GetViewport()?.SetInputAsHandled();
            return false;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 顶栏遗物手柄打开纹章界面失败（已忽略）: {ex.Message}");
            return true;
        }
    }

    /// <summary>
    /// 处理顶栏目标遗物上的手柄确认 / 副键输入（按压时打开，松开时一并吞掉避免触发原版点击）。
    /// 同时兼容原始 Joypad 事件与 Steam Input 合成的 controller_* / 二次转换 ui_select 动作。
    /// </summary>
    internal static bool TryHandleTopBarRelicGamepadInput(NClickableControl holder, InputEvent @event)
    {
        if (!TryDecodeEntryGamepadAction(@event, out HornetGamepadAction action, out bool pressed))
        {
            return false;
        }

        if (action != HornetGamepadAction.Confirm)
        {
            return false;
        }

        HornetGamepadSupport.NotifyInput(@event);
        if (!TryResolveTargetRelicHolder(holder, out RelicModel? model, out Player? player))
        {
            return false;
        }

        if (pressed)
        {
            HornetCrestMenu.Open(
                player,
                highlightLockedSlots: model is HornetMemoryLocketRelic);
        }

        return true;
    }

    private static bool TryDecodeEntryGamepadAction(
        InputEvent @event,
        out HornetGamepadAction action,
        out bool pressed)
    {
        if (HornetGamepadSupport.TryDecodeGamepadAction(@event, out action, out pressed))
        {
            return true;
        }

        action = HornetGamepadAction.None;
        pressed = false;
        if (@event is InputEventAction actionEvent && HornetGamepadSupport.IsGamepadActive)
        {
            string actionName = actionEvent.Action.ToString();
            if (actionName is "ui_select" or "ui_accept" or "ui_confirm")
            {
                action = HornetGamepadAction.Confirm;
                pressed = actionEvent.Pressed;
                return true;
            }
        }

        return false;
    }

    private static bool TryResolveTargetRelicHolder(
        NClickableControl holder,
        out RelicModel? model,
        out Player? player)
    {
        model = null;
        player = null;
        if (holder == null
            || !GodotObject.IsInstanceValid(holder)
            || !holder.IsInsideTree()
            || !holder.HasFocus())
        {
            return false;
        }

        NRelic? relicNode = holder switch
        {
            NRelicInventoryHolder inventoryHolder => inventoryHolder.Relic,
            NRelicBasicHolder basicHolder => basicHolder.Relic,
            _ => null,
        };
        if (relicNode == null || !GodotObject.IsInstanceValid(relicNode))
        {
            return false;
        }

        model = relicNode.Model;
        if (model is not (WeaverSpindle or HornetMemoryLocketRelic) || !model.IsMutable)
        {
            return false;
        }

        player = model.Owner;
        if (player == null
            || !LocalContext.IsMe(player)
            || !HornetCrestRules.IsHornetPlayer(player))
        {
            return false;
        }

        return true;
    }
}

/// <summary>
/// 【手柄入口 B · 全局非战斗 R3 快捷开关纹章界面 + 全局输入模式识别】：
/// 前置查证：原版 <c>Controller.AllControllerInputs</c> 与 <c>project.godot</c> 均未绑定
/// <see cref="JoyButton.RightStick"/>（RightStick / R3，按键索引 8；原版仅占用 L3 为 Peek），
/// 因此选用 R3 作为非战斗全局开关纹章界面的无冲突快捷键：
/// - 界面已打开：再按 R3 关闭界面；
/// - 未打开：仅在运行进行中、本地玩家为大黄蜂、无暂停菜单 / 模态弹窗 / 原版遮罩 / 地图 /
///   顶栏子菜单阻塞时打开；战斗中弹既有 Toast 提示；
/// - 仅在本地端调用 UI <see cref="HornetCrestMenu.Open"/>，不直接改任何游戏状态，联机安全。
/// 同时在每个输入事件上同步 <see cref="HornetGamepadSupport"/> 输入设备检测。
/// </summary>
public sealed partial class HornetGamepadGlobalInputPatch : IPatchMethod
{
    private const string PollerNodeName = "HornetGamepadR3Poller";
    private const ulong ShortcutDebounceMs = 150;
    private static ulong _lastShortcutTriggerMs;

    public static string PatchId => "hornet_gamepad_global_input_and_crest_shortcut";

    public static bool IsCritical => false;

    public static string Description =>
        "Track gamepad input mode globally and handle non-combat R3/RS shortcut to toggle Hornet Crest overlay";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NControllerManager), "_Input", [typeof(InputEvent)])
        ];
    }

    public static void Postfix(NControllerManager __instance, InputEvent __0)
    {
        if (__0 == null)
        {
            return;
        }

        try
        {
            EnsureR3PollerAttached(__instance);
            HornetGamepadSupport.NotifyInput(__0);

            Viewport? viewport = __instance?.GetViewport();
            if (viewport?.GuiGetFocusOwner() is NClickableControl focusedHolder
                && HornetGamepadRelicEntryPatch.TryHandleTopBarRelicGamepadInput(focusedHolder, __0))
            {
                viewport.SetInputAsHandled();
                return;
            }

            if (HornetGamepadSupport.TryDecodeGamepadAction(__0, out HornetGamepadAction action, out bool pressed)
                && action == HornetGamepadAction.Shortcut
                && pressed
                && TryHandleShortcutDebounced("input"))
            {
                viewport?.SetInputAsHandled();
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 处理手柄全局输入失败（已忽略）: {ex.Message}");
        }
    }

    private static void EnsureR3PollerAttached(NControllerManager? manager)
    {
        if (manager == null
            || !GodotObject.IsInstanceValid(manager)
            || !manager.IsInsideTree()
            || manager.GetNodeOrNull<Node>(PollerNodeName) != null)
        {
            return;
        }

        HornetGamepadR3Poller poller = new()
        {
            Name = PollerNodeName,
            ProcessMode = Node.ProcessModeEnum.Always,
        };
        manager.AddChild(poller);
    }

    internal static bool TryHandleShortcutDebounced(string source)
    {
        ulong now = Time.GetTicksMsec();
        if (now >= _lastShortcutTriggerMs && now - _lastShortcutTriggerMs < ShortcutDebounceMs)
        {
            return false;
        }

        if (!TryHandleShortcut(source))
        {
            return false;
        }

        _lastShortcutTriggerMs = now;
        return true;
    }

    private static bool TryHandleShortcut(string source)
    {
        HornetCrestOverlay? overlay = HornetCrestMenu.FindOpenOverlay();
        if (overlay != null)
        {
            if (overlay.IsOpen)
            {
                overlay.RequestClose();
            }

            return true;
        }

        if (RunManager.Instance == null || !RunManager.Instance.IsInProgress)
        {
            return false;
        }

        Player? localPlayer = TryGetLocalPlayer();
        if (localPlayer == null || !HornetCrestRules.IsHornetPlayer(localPlayer))
        {
            return false;
        }

        if (IsSystemUiBlocking())
        {
            Log.Info($"[SilksongMod] R3/RS({source}) 被系统弹窗/子菜单拦截。");
            return true;
        }

        if (CombatManager.Instance != null && CombatManager.Instance.IsInProgress)
        {
            HornetCrestMenu.ShowCombatBlockedToast();
            return true;
        }

        HornetCrestMenu.Open(localPlayer);
        return true;
    }

    /// <summary>
    /// 极轻常驻轮询节点：在 Steam Input 接管手柄未向 _Input 派发 R3/RS 动作时，
    /// 直接轮询 Godot 连接手柄的 JoyButton.RightStick 上升沿作为兜底。
    /// </summary>
    private sealed partial class HornetGamepadR3Poller : Node
    {
        private bool _wasRightStickPressed;

        public override void _Process(double delta)
        {
            Godot.Collections.Array<int> joypads = Input.GetConnectedJoypads();
            bool pressedNow = false;
            int activeDevice = -1;
            for (int i = 0; i < joypads.Count; i++)
            {
                int dev = joypads[i];
                if (Input.IsJoyButtonPressed(dev, JoyButton.RightStick))
                {
                    pressedNow = true;
                    activeDevice = dev;
                    break;
                }
            }

            if (pressedNow && !_wasRightStickPressed)
            {
                InputEventJoypadButton synthetic = new()
                {
                    Device = activeDevice,
                    ButtonIndex = JoyButton.RightStick,
                    Pressed = true,
                };
                HornetGamepadSupport.NotifyInput(synthetic);
                TryHandleShortcutDebounced("poller");
            }

            _wasRightStickPressed = pressedNow;
        }
    }

    private static Player? TryGetLocalPlayer()
    {
        RunState? state = RunManager.Instance?.DebugOnlyGetState();
        if (state == null)
        {
            return null;
        }

        IReadOnlyList<Player> players = state.Players;
        if (players == null)
        {
            return null;
        }

        for (int i = 0; i < players.Count; i++)
        {
            Player player = players[i];
            if (player != null && LocalContext.IsMe(player))
            {
                return player;
            }
        }

        return null;
    }

    private static bool IsSystemUiBlocking()
    {
        if (RunManager.Instance == null
            || RunManager.Instance.IsPaused
            || RunManager.Instance.IsCleaningUp
            || RunManager.Instance.HasRunEnded)
        {
            return true;
        }

        if (NModalContainer.Instance != null && NModalContainer.Instance.OpenModal != null)
        {
            return true;
        }

        if (NRun.Instance?.GlobalUi?.SubmenuStack?.Stack?.SubmenusOpen == true)
        {
            return true;
        }

        Viewport? viewport = (NRun.Instance?.GlobalUi)?.GetViewport() ?? (NGame.Instance as Node)?.GetViewport();
        if (viewport != null && RitsuModalHost.HasActiveModal(viewport))
        {
            return true;
        }

        return false;
    }
}
