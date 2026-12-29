using System;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using SilksongMod.Mechanics;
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

    /// <summary>当前是否存在仍处于打开状态的纹章全屏界面（用于全局 R3 快捷键与顶栏入口防重复触发）。</summary>
    public static bool IsOpen => FindOpenOverlay() is { IsOpen: true };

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

        if (FindOpenOverlay() != null)
        {
            return;
        }

        try
        {
            HornetCrestRules.RefreshPlayerCrestVisuals(player);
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
