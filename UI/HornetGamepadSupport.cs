using System;
using System.Collections.Generic;
using Godot;

namespace SilksongMod.UI;

/// <summary>手柄按键符号风格（按当前连接/使用的手柄自动切换）。</summary>
public enum HornetGamepadGlyphStyle
{
    Xbox,
    PlayStation,
}

/// <summary>从原始 Joypad 事件或原版 Steam Input 合成的 controller_* 动作中解码出的逻辑按键。</summary>
public enum HornetGamepadAction
{
    None,
    Up,
    Down,
    Left,
    Right,
    Confirm,
    Cancel,
    Unequip,
    PrevCrest,
    NextCrest,
    Shortcut,
}

/// <summary>
/// 大黄蜂模组通用手柄辅助（纯静态、不持有任何 Godot 节点或 Texture 强引用，零泄漏风险）：
/// - 自动检测当前输入设备是手柄还是鼠标，并识别 Xbox / PlayStation（DualSense / DualShock）手柄名称；
/// - 提供 Xbox / PlayStation 双风格按键文字符号；
/// - 提供基于控件全局中心点的四向空间最近邻焦点查找，用于纹章界面自绘焦点导航。
/// </summary>
public static class HornetGamepadSupport
{
    private const float JoyMotionDeadzone = 0.45f;
    private const float MouseMotionThresholdSq = 16f;

    private static readonly string[] PlayStationNameKeywords =
    [
        "playstation",
        "dualshock",
        "dualsense",
        "ps4",
        "ps5",
        "sony",
        "wireless controller",
    ];

    /// <summary>当前最近一次有效输入是否来自手柄。</summary>
    public static bool IsGamepadActive { get; private set; }

    /// <summary>当前手柄符号风格；首次检测到手柄前默认 Xbox。</summary>
    public static HornetGamepadGlyphStyle CurrentGlyphStyle { get; private set; } = HornetGamepadGlyphStyle.Xbox;

    /// <summary>确认 / 织入 / 长按解锁符号（Xbox A / PlayStation ×）。</summary>
    public static string ConfirmGlyph => CurrentGlyphStyle == HornetGamepadGlyphStyle.PlayStation ? "×" : "A";

    /// <summary>取消 / 返回符号（Xbox B / PlayStation ○）。</summary>
    public static string CancelGlyph => CurrentGlyphStyle == HornetGamepadGlyphStyle.PlayStation ? "○" : "B";

    /// <summary>卸下符号（Xbox X / PlayStation □）。</summary>
    public static string UnequipGlyph => CurrentGlyphStyle == HornetGamepadGlyphStyle.PlayStation ? "□" : "X";

    /// <summary>切换上/下一纹章肩键符号（Xbox LB / RB / PlayStation L1 / R1）。</summary>
    public static string PrevNextCrestGlyph => CurrentGlyphStyle == HornetGamepadGlyphStyle.PlayStation ? "L1 / R1" : "LB / RB";

    /// <summary>
    /// 全局开关纹章界面的非战斗快捷键符号：PlayStation 显示 R3，Xbox 显示 RS（右摇杆按下）。
    /// </summary>
    public static string ShortcutGlyph => CurrentGlyphStyle == HornetGamepadGlyphStyle.PlayStation ? "R3" : "RS";

    /// <summary>
    /// 接收任意输入事件并刷新输入设备模式 / 手柄类型。
    /// 手柄按键、原版 Steam Input 合成的 controller_* 动作，或越过 0.45 死区的手柄摇杆输入 → 手柄模式；
    /// 鼠标点击或相对位移 ≥ 4px 的鼠标移动 → 鼠标模式。
    /// </summary>
    public static void NotifyInput(InputEvent? @event)
    {
        switch (@event)
        {
            case InputEventJoypadButton joypadButton:
                IsGamepadActive = true;
                RefreshGlyphStyle(joypadButton.Device);
                break;
            case InputEventJoypadMotion joypadMotion:
                if (Mathf.Abs(joypadMotion.AxisValue) >= JoyMotionDeadzone)
                {
                    IsGamepadActive = true;
                    RefreshGlyphStyle(joypadMotion.Device);
                }
                break;
            case InputEventAction actionEvent:
                if (IsControllerActionName(actionEvent.Action))
                {
                    IsGamepadActive = true;
                    RefreshGlyphStyle(actionEvent.Device);
                }
                break;
            case InputEventMouseButton:
                IsGamepadActive = false;
                break;
            case InputEventMouseMotion mouseMotion:
                if (mouseMotion.Relative.LengthSquared() >= MouseMotionThresholdSq)
                {
                    IsGamepadActive = false;
                }
                break;
        }
    }

    /// <summary>判断动作名是否属于原版手柄物理动作（controller_* / PS 触控板动作）。</summary>
    public static bool IsControllerActionName(StringName action)
    {
        string text = action.ToString();
        return text.StartsWith("controller_", StringComparison.Ordinal)
               || string.Equals(text, "ui_controller_touch_pad", StringComparison.Ordinal);
    }

    /// <summary>
    /// 将原始 <see cref="InputEventJoypadButton"/> 或原版 Steam Input 合成的
    /// <see cref="InputEventAction"/>（controller_*）统一解码为逻辑按键及按下/松开状态。
    /// 其它事件返回 false。
    /// </summary>
    public static bool TryDecodeGamepadAction(
        InputEvent? @event,
        out HornetGamepadAction action,
        out bool pressed)
    {
        action = HornetGamepadAction.None;
        pressed = false;

        if (@event is InputEventJoypadButton joypadButton)
        {
            pressed = joypadButton.Pressed;
            action = joypadButton.ButtonIndex switch
            {
                JoyButton.A => HornetGamepadAction.Confirm,
                JoyButton.B => HornetGamepadAction.Cancel,
                JoyButton.X => HornetGamepadAction.Unequip,
                JoyButton.DpadUp => HornetGamepadAction.Up,
                JoyButton.DpadDown => HornetGamepadAction.Down,
                JoyButton.DpadLeft => HornetGamepadAction.Left,
                JoyButton.DpadRight => HornetGamepadAction.Right,
                JoyButton.LeftShoulder => HornetGamepadAction.PrevCrest,
                JoyButton.RightShoulder => HornetGamepadAction.NextCrest,
                JoyButton.RightStick => HornetGamepadAction.Shortcut,
                _ => HornetGamepadAction.None,
            };
            return action != HornetGamepadAction.None;
        }

        if (@event is InputEventAction actionEvent && IsControllerActionName(actionEvent.Action))
        {
            pressed = actionEvent.Pressed;
            action = actionEvent.Action.ToString() switch
            {
                "controller_face_button_south" => HornetGamepadAction.Confirm,
                "controller_face_button_east" => HornetGamepadAction.Cancel,
                "controller_face_button_west" => HornetGamepadAction.Unequip,
                "controller_d_pad_up" => HornetGamepadAction.Up,
                "controller_d_pad_down" => HornetGamepadAction.Down,
                "controller_d_pad_left" => HornetGamepadAction.Left,
                "controller_d_pad_right" => HornetGamepadAction.Right,
                "controller_left_bumper" => HornetGamepadAction.PrevCrest,
                "controller_right_bumper" => HornetGamepadAction.NextCrest,
                "controller_right_stick" => HornetGamepadAction.Shortcut,
                _ => HornetGamepadAction.None,
            };
            return action != HornetGamepadAction.None;
        }

        return false;
    }

    private static void RefreshGlyphStyle(int device)
    {
        string joyName;
        try
        {
            joyName = Input.GetJoyName(device) ?? string.Empty;
        }
        catch (Exception)
        {
            joyName = string.Empty;
        }

        string lower = joyName.ToLowerInvariant();
        for (int i = 0; i < PlayStationNameKeywords.Length; i++)
        {
            if (lower.Contains(PlayStationNameKeywords[i], StringComparison.Ordinal))
            {
                CurrentGlyphStyle = HornetGamepadGlyphStyle.PlayStation;
                return;
            }
        }

        // 原版 Steam Input 合成动作的 Device 可能为 -1/0 且名称不完整，再用原版手柄布局类型兜底。
        try
        {
            if (MegaCrit.Sts2.Core.Nodes.CommonUi.NControllerManager.Instance?.ControllerMappingType
                == MegaCrit.Sts2.Core.ControllerInput.ControllerMappingType.Playstation)
            {
                CurrentGlyphStyle = HornetGamepadGlyphStyle.PlayStation;
                return;
            }
        }
        catch (Exception)
        {
            // 忽略初始化期不可用。
        }

        CurrentGlyphStyle = HornetGamepadGlyphStyle.Xbox;
    }

    /// <summary>
    /// 在候选控件中查找沿 <paramref name="direction"/> 方向的空间最近邻：
    /// 先过滤无效 / 不可见 / 自身，要求主轴投影 primary &gt; 4；
    /// 优先选择夹角合理（垂直分量 &lt;= primary * 2.2）且 score = primary + |perpendicular| * 2 最小的候选；
    /// 若无合理夹角候选，则在所有 primary &gt; 4 的候选中取最小 score。
    /// </summary>
    public static Control? FindBestSpatialNeighbor(Control current, IEnumerable<Control> candidates, Vector2 direction)
    {
        if (current == null
            || !GodotObject.IsInstanceValid(current)
            || !current.IsInsideTree()
            || candidates == null)
        {
            return null;
        }

        Vector2 dir = direction.LengthSquared() > 0.0001f
            ? direction.Normalized()
            : Vector2.Right;
        Vector2 perpendicularAxis = new(-dir.Y, dir.X);
        Vector2 currentCenter = current.GetGlobalRect().GetCenter();

        Control? bestInCone = null;
        float bestConeScore = float.MaxValue;
        Control? bestFallback = null;
        float bestFallbackScore = float.MaxValue;

        foreach (Control? candidate in candidates)
        {
            if (candidate == null
                || ReferenceEquals(candidate, current)
                || !GodotObject.IsInstanceValid(candidate)
                || !candidate.IsInsideTree()
                || !candidate.Visible
                || !candidate.IsVisibleInTree())
            {
                continue;
            }

            Vector2 delta = candidate.GetGlobalRect().GetCenter() - currentCenter;
            float primary = delta.Dot(dir);
            if (primary <= 4f)
            {
                continue;
            }

            float perpendicular = Mathf.Abs(delta.Dot(perpendicularAxis));
            float score = primary + perpendicular * 2.0f;

            if (score < bestFallbackScore)
            {
                bestFallbackScore = score;
                bestFallback = candidate;
            }

            if (perpendicular <= primary * 2.2f && score < bestConeScore)
            {
                bestConeScore = score;
                bestInCone = candidate;
            }
        }

        return bestInCone ?? bestFallback;
    }
}
