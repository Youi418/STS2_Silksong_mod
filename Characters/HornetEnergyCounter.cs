using System;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace SilksongMod.Characters;

/// <summary>
/// 大黄蜂战斗左下角能量计数器（当前 5/5，数字由基类按实际能量/上限刷新）根脚本。
/// 玩法逻辑（能量显示、0 能量变暗/图层切换、出场动画）全部沿用原版 <see cref="NEnergyCounter"/>；
/// 本类只接管数字配色：
/// 基类 <c>NEnergyCounter.RefreshLabel()</c> 会在 _Ready 与 StateTracker.CombatStateChanged 中调用
/// AddThemeColorOverride 覆盖 font_color / font_outline_color，因此本类在 _EnterTree 中排在基类之后
/// 订阅同一事件，并在 _Ready（基类初始化之后）再次应用，确保配色不会被覆盖回原版奶油白/系统红。
/// </summary>
public partial class HornetEnergyCounter : NEnergyCounter
{
    // ---- 能量数字配色常量（后续可直接微调）----

    /// <summary>非 0 状态（能量 &gt; 0，亦用于灵丝 &gt; 0 与卡面可支付费用）：纯白字体 #FFFFFF。</summary>
    public static readonly Color ActiveEnergyFontColor = new("FFFFFF");

    /// <summary>非 0 状态描边：纯黑 #000000。</summary>
    public static readonly Color ActiveEnergyOutlineColor = new("000000");

    /// <summary>为 0 状态（能量 = 0，亦用于灵丝 = 0 与卡面费用不足）：红色字体 #FF4545。</summary>
    public static readonly Color ZeroEnergyFontColor = new("FF4545");

    /// <summary>为 0 状态描边：纯黑 #000000。</summary>
    public static readonly Color ZeroEnergyOutlineColor = new("000000");

    private const int LabelOutlineSize = 20;
    private const int LabelShadowOutlineSize = 20;
    private const int LabelShadowOffsetX = 3;
    private const int LabelShadowOffsetY = 2;

    private MegaLabel? _hornetLabel;

    public override void _EnterTree()
    {
        // 先让基类订阅自己的 OnCombatStateChanged(RefreshLabel)，再订阅本类，
        // 保证同一事件内基类先写入原版颜色、本类随后覆盖为霍妮特配色。
        base._EnterTree();
        CombatManager.Instance.StateTracker.CombatStateChanged += OnHornetCombatStateChanged;
    }

    public override void _ExitTree()
    {
        CombatManager.Instance.StateTracker.CombatStateChanged -= OnHornetCombatStateChanged;
        base._ExitTree();
    }

    public override void _Ready()
    {
        base._Ready();
        ApplyHornetLabelStyle();
    }

    private void OnHornetCombatStateChanged(CombatState combatState)
    {
        ApplyHornetLabelStyle();
    }

    private MegaLabel? ResolveLabel()
    {
        if (_hornetLabel != null && GodotObject.IsInstanceValid(_hornetLabel))
        {
            return _hornetLabel;
        }

        _hornetLabel = GetNodeOrNull<MegaLabel>("Label");
        return _hornetLabel;
    }

    /// <summary>
    /// 根据当前能量（基类 RefreshLabel 已把数字同步为 "能量/上限"）应用有能量/无能量两套配色，
    /// 同时确保描边与阴影宽度在白色徽记原图上清晰可读。
    /// </summary>
    private void ApplyHornetLabelStyle()
    {
        MegaLabel? label = ResolveLabel();
        if (label == null)
        {
            return;
        }

        bool isZero = IsZeroEnergy(label.Text);
        Color fontColor = isZero ? ZeroEnergyFontColor : ActiveEnergyFontColor;
        Color outlineColor = isZero ? ZeroEnergyOutlineColor : ActiveEnergyOutlineColor;

        if (label.GetThemeColor(ThemeConstants.Label.FontColor, "Label") != fontColor)
        {
            label.AddThemeColorOverride(ThemeConstants.Label.FontColor, fontColor);
        }

        if (label.GetThemeColor(ThemeConstants.Label.FontOutlineColor, "Label") != outlineColor)
        {
            label.AddThemeColorOverride(ThemeConstants.Label.FontOutlineColor, outlineColor);
        }

        // 描边/阴影参数：原版 36 号字默认描边 16；白色线条徽记背景较花，加粗到 20 并用深黑阴影提升分离度。
        if (label.GetThemeConstant(ThemeConstants.Label.OutlineSize, "Label") != LabelOutlineSize)
        {
            label.AddThemeConstantOverride(ThemeConstants.Label.OutlineSize, LabelOutlineSize);
        }

        if (label.GetThemeConstant("shadow_outline_size", "Label") != LabelShadowOutlineSize)
        {
            label.AddThemeConstantOverride("shadow_outline_size", LabelShadowOutlineSize);
        }

        if (label.GetThemeConstant("shadow_offset_x", "Label") != LabelShadowOffsetX)
        {
            label.AddThemeConstantOverride("shadow_offset_x", LabelShadowOffsetX);
        }

        if (label.GetThemeConstant("shadow_offset_y", "Label") != LabelShadowOffsetY)
        {
            label.AddThemeConstantOverride("shadow_offset_y", LabelShadowOffsetY);
        }
    }

    private static bool IsZeroEnergy(string text)
    {
        int slashIndex = text.IndexOf('/');
        return slashIndex > 0
               && int.TryParse(text.AsSpan(0, slashIndex), out int energy)
               && energy == 0;
    }
}
