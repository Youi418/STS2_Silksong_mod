using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using SilksongMod.UI.CrestMenu;
using STS2RitsuLib.Ui.Shell;
using STS2RitsuLib.Ui.Toast;

namespace SilksongMod.UI;

/// <summary>
/// 【织者纺锤】非战斗右键菜单入口：「纹章切换与四色【织入】插槽管理」：
/// - 打开全屏可视化纹章界面 <see cref="HornetCrestOverlay"/>（不再使用 RitsuModalHost 窄弹窗）；
/// - 战斗与事件战斗中严禁打开（由右键筛选、菜单内部与 Toast 三重拦截）；
/// - 右键【忆境纪念盒】时以 <c>highlightLockedSlots = true</c> 打开同一套可视化纹章界面，
///   所有锁定灰槽呈现温和金色脉冲呼吸提示，按 Esc / 关闭绝不消耗纪念盒。
/// </summary>
public static class HornetCrestMenu
{
    private const string LocTable = "relics";
    private const string KeyPrefix = "SILKSONG_MOD_UI_HORNET_CREST_MENU.";
    private const string StarterPickerPrefix = "SILKSONG_MOD_UI_HORNET_STARTER_CREST_PICKER.";

    private static IRunState? _starterToastRunState;
    private static readonly HashSet<ulong> StarterToastShownPlayerIds = [];

    /// <summary>当前是否存在仍处于打开状态的纹章全屏界面（主纹章界面或开局纹章自由多选面板）。</summary>
    public static bool IsOpen => FindOpenOverlay() is { IsOpen: true }
                                 || FindOpenStarterPicker() is { IsOpen: true };

    /// <summary>查找当前挂载在运行界面下的纹章全屏界面节点（含关闭渐隐中的节点）。</summary>
    internal static HornetCrestOverlay? FindOpenOverlay()
    {
        Node? parent = (Node?)NRun.Instance?.GlobalUi ?? (Node?)NRun.Instance ?? (Node?)NGame.Instance;
        if (parent == null || !GodotObject.IsInstanceValid(parent))
        {
            return null;
        }

        HornetCrestOverlay? overlay = parent.GetNodeOrNull<HornetCrestOverlay>(HornetCrestOverlay.NodeName);
        return overlay != null && GodotObject.IsInstanceValid(overlay) ? overlay : null;
    }

    /// <summary>查找当前挂载在运行界面下的「开局纹章自由多选」面板节点（含关闭渐隐中的节点）。</summary>
    internal static HornetStarterCrestPickerOverlay? FindOpenStarterPicker()
    {
        Node? parent = (Node?)NRun.Instance?.GlobalUi ?? (Node?)NRun.Instance ?? (Node?)NGame.Instance;
        if (parent == null || !GodotObject.IsInstanceValid(parent))
        {
            return null;
        }

        HornetStarterCrestPickerOverlay? picker = parent.GetNodeOrNull<HornetStarterCrestPickerOverlay>(
            HornetStarterCrestPickerOverlay.NodeName);
        return picker != null && GodotObject.IsInstanceValid(picker) ? picker : null;
    }

    /// <summary>供全局 R3/RS 快捷键关闭当前打开的大黄蜂界面（优先开局自由多选面板，其次主纹章界面）。</summary>
    public static bool TryCloseAnyOpenOverlay()
    {
        HornetStarterCrestPickerOverlay? picker = FindOpenStarterPicker();
        if (picker != null)
        {
            if (picker.IsOpen)
            {
                picker.RequestClose();
            }

            return true;
        }

        HornetCrestOverlay? overlay = FindOpenOverlay();
        if (overlay != null)
        {
            if (overlay.IsOpen)
            {
                overlay.RequestClose();
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// 在进入第一层首次初始化顶栏遗物后调用：本地大黄蜂玩家若处于「待领取开局纹章自由多选」且非战斗，
    /// 每个新局仅弹出一次轻量 Toast 提示（不阻挡操作）。
    /// </summary>
    public static void NotifyStarterCrestChoiceIfNeeded(Player? player)
    {
        try
        {
            if (player == null
                || !HornetCrestRules.IsHornetPlayer(player)
                || !LocalContext.IsMe(player)
                || CombatManager.Instance.IsInProgress)
            {
                return;
            }

            WeaverSpindle? spindle = player.GetRelic<WeaverSpindle>();
            if (spindle is not { PendingStarterCrestChoice: true })
            {
                return;
            }

            IRunState? runState = player.RunState;
            if (!ReferenceEquals(_starterToastRunState, runState))
            {
                _starterToastRunState = runState;
                StarterToastShownPlayerIds.Clear();
            }

            if (!StarterToastShownPlayerIds.Add(player.NetId))
            {
                return;
            }

            RitsuToastService.ShowInfo(
                LocStarter("toast_body", "联机精简模式：右键【织者纺锤】（或按 RS/R3）自由任选任意数量的初始事件纹章（想拿几个拿几个）！"),
                LocStarter("toast_title", "联机精简模式"));
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 显示联机精简模式开局提示失败（已忽略）: {ex.Message}");
        }
    }

    public static void ShowCombatBlockedToast()
    {
        try
        {
            RitsuToastService.ShowWarning(
                Loc("combat_blocked_body"),
                Loc("combat_blocked_title"));
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 显示大黄蜂纹章菜单战斗禁用提示失败（已忽略）: {ex.Message}");
        }
    }

    public static void ShowNoLockedSlotToast()
    {
        try
        {
            RitsuToastService.ShowWarning(
                Loc("no_locked_slot_toast_body"),
                Loc("no_locked_slot_toast_title"));
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 显示暂无可解锁灰槽提示失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>
    /// 打开大黄蜂纹章切换与四色插槽管理全屏界面（仅本地玩家、非战斗时间）。
    /// <paramref name="highlightLockedSlots"/> 为 true 时（右键忆境纪念盒入口）高亮脉冲所有锁定灰槽。
    /// </summary>
    public static void Open(Player? player, bool highlightLockedSlots = false)
    {
        if (player == null || !HornetCrestRules.IsHornetPlayer(player))
        {
            return;
        }

        if (CombatManager.Instance.IsInProgress)
        {
            ShowCombatBlockedToast();
            return;
        }

        Node? parent = (Node?)NRun.Instance?.GlobalUi ?? (Node?)NRun.Instance ?? (Node?)NGame.Instance;
        if (parent == null || !GodotObject.IsInstanceValid(parent) || !parent.IsInsideTree())
        {
            return;
        }

        Viewport? viewport = parent.GetViewport();
        if (viewport == null || RitsuModalHost.HasActiveModal(viewport))
        {
            return;
        }

        if (FindOpenOverlay() != null || FindOpenStarterPicker() != null)
        {
            return;
        }

        try
        {
            HornetCrestRules.RefreshPlayerCrestVisuals(player);
            WeaverSpindle? spindle = player.GetRelic<WeaverSpindle>();
            if (spindle is { PendingStarterCrestChoice: true })
            {
                HornetStarterCrestPickerOverlay picker = new()
                {
                    Name = HornetStarterCrestPickerOverlay.NodeName,
                };
                parent.AddChild(picker);
                picker.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                picker.Begin(player);
                return;
            }

            HornetCrestOverlay overlay = new()
            {
                Name = HornetCrestOverlay.NodeName,
            };
            parent.AddChild(overlay);
            overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            overlay.Begin(player, highlightLockedSlots);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 打开大黄蜂纹章界面失败（不影响游戏流程）: {ex}");
        }
    }

    private static string LocStarter(string suffix, string fallback)
    {
        try
        {
            string? text = new LocString(LocTable, StarterPickerPrefix + suffix).GetFormattedText();
            return string.IsNullOrEmpty(text) || string.Equals(text, StarterPickerPrefix + suffix, StringComparison.Ordinal)
                ? fallback
                : text;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    private static string Loc(string suffix)
    {
        try
        {
            string? text = new LocString(LocTable, KeyPrefix + suffix).GetFormattedText();
            return string.IsNullOrEmpty(text) ? KeyPrefix + suffix : text;
        }
        catch (Exception)
        {
            return KeyPrefix + suffix;
        }
    }
}
