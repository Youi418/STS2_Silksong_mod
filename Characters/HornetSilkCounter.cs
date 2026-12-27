using System;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Combat.SecondaryResources;

namespace SilksongMod.Characters;

/// <summary>
/// 大黄蜂专属「灵丝」战斗计数器（独立副资源 UI，不占用 Buff 栏）。
/// 参照原版储君 <see cref="MegaCrit.Sts2.Core.Nodes.Combat.NStarCounter"/> 的挂载方式：
/// 作为 NEnergyCounter 的子节点挂载在能量球正上方（水平居中；与 256×256 放大后的能量球视觉顶边保留约 16px 间距），
/// 避开 14 张手牌上限时手牌扇区对能量球右侧的遮挡；
/// 随能量球的 AnimIn / AnimOut 一起出场与退场；0/9 时也全程常驻可见。
/// 图标：silk_heart_inv_icon.png 原图，保持白色本体不染色（modulate = (1,1,1,1)）；
/// 0 灵丝时仅做轻微中性变暗（等 RGB，不偏色）。
/// 数字：复用 HornetEnergyCounter 的颜色常量——有灵丝 #FFFFFF / 描边 #000000，无灵丝 #FF4545 / 描边 #000000。
/// </summary>
public partial class HornetSilkCounter : Control
{
    public const string NodeName = "HornetSilkCounter";

    /// <summary>计数器根尺寸（挂在 NEnergyCounter 下的本地坐标位置见 <see cref="CounterOffset"/>）。</summary>
    public static readonly Vector2 CounterSize = new(112f, 112f);

    /// <summary>
    /// 相对 NEnergyCounter 根节点（128×128）的本地位置（移至能量球正上方）：
    /// 能量球 Layer1 以 256×256 居中显示，占本地 [-64, 192]×[-64, 192]，视觉顶边 y = -64；
    /// x = (128 - 112) / 2 = 8 使计数器与能量球水平中心 (64) 对齐；
    /// y = -180 使计数器底边位于 y = -68（距 Layer1 顶边 4px 盒间距）；
    /// 结合 silk_icon.png 约 12px 的上下透明/内边距（92×92 图标盒内可见图像上下各留约 12px），
    /// 图标可见底缘约在 y = -80，与能量球白光晕顶边保留约 16px 的清晰间隙。
    /// </summary>
    public static readonly Vector2 CounterOffset = new(8f, -180f);

    /// <summary>查找本地灵丝计数器并返回其屏幕/世界坐标中心（纯表现层粒子汇聚目标；未找到返回 null）。</summary>
    public static Vector2? TryGetCounterGlobalCenter()
    {
        try
        {
            if (Engine.GetMainLoop() is not SceneTree tree || tree.Root == null)
            {
                return null;
            }

            HornetSilkCounter? counter = tree.Root.FindChild(HornetSilkCounter.NodeName, recursive: true, owned: false) as HornetSilkCounter;
            if (counter == null || !GodotObject.IsInstanceValid(counter) || !counter.IsInsideTree())
            {
                return null;
            }

            return counter.GlobalPosition + counter.Size * 0.5f;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static readonly Vector2 IconSize = new(92f, 92f);

    /// <summary>有灵丝时图标 modulate：保持原图纯白，不染色。</summary>
    public static readonly Color IconActiveModulate = new(1f, 1f, 1f, 1f);

    /// <summary>0 灵丝时图标 modulate：轻微中性变暗（R=G=B）。</summary>
    public static readonly Color IconEmptyModulate = new(0.78f, 0.78f, 0.78f, 1f);

    // 字号/描边：24 / 11，使「0/9」～「9/9」完整、舒展地落在灵丝图标内部居中显示
    private const int LabelFontSize = 24;
    private const int LabelOutlineSize = 11;
    private const int LabelShadowOutlineSize = 11;
    private const int LabelShadowOffsetX = 2;
    private const int LabelShadowOffsetY = 1;
    private const string CounterFontPath = "res://themes/kreon_bold_shared.tres";

    private Player? _player;
    private SecondaryResourceState? _boundState;
    private TextureRect? _icon;
    private Label? _label;
    private int _displayedSilk = -1;
    private bool _loggedFirstRefresh;
    private Tween? _gainTween;

    /// <summary>由战斗 UI 补丁在加入场景树前/后调用，绑定本地玩家并订阅灵丝状态变化。</summary>
    public void Initialize(Player player)
    {
        _player = player;
        SilkResource.MaxAmountChanged -= OnSilkMaxAmountChanged;
        SilkResource.MaxAmountChanged += OnSilkMaxAmountChanged;
        if (IsNodeReady())
        {
            BindStateAndRefresh();
        }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = CounterSize;
        Size = CounterSize;
        PivotOffset = CounterSize * 0.5f;
        // 0 灵丝时也必须全程常驻可见（不沿用储君 0 星隐藏逻辑）
        Visible = true;
        Modulate = Colors.White;
        SelfModulate = Colors.White;

        Vector2 iconPos = (CounterSize - IconSize) * 0.5f;
        _icon = new TextureRect
        {
            Name = "Icon",
            MouseFilter = MouseFilterEnum.Ignore,
            Position = iconPos,
            Size = IconSize,
            CustomMinimumSize = IconSize,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Texture = LoadIconTexture(),
            Modulate = IconActiveModulate,
        };
        AddChild(_icon);

        _label = new Label
        {
            Name = "SilkLabel",
            MouseFilter = MouseFilterEnum.Ignore,
            Position = Vector2.Zero,
            Size = CounterSize,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        ApplyLabelTheme(_label);
        AddChild(_label);

        Connect(Control.SignalName.MouseEntered, Callable.From(OnHovered));
        Connect(Control.SignalName.MouseExited, Callable.From(OnUnhovered));

        BindStateAndRefresh();
    }

    public override void _ExitTree()
    {
        SilkResource.MaxAmountChanged -= OnSilkMaxAmountChanged;
        if (_boundState != null)
        {
            _boundState.Changed -= OnSilkStateChanged;
            _boundState = null;
        }

        _gainTween?.Kill();
        _gainTween = null;
        NHoverTipSet.Remove(this);
    }

    private static void ApplyLabelTheme(Label label)
    {
        label.AddThemeColorOverride(ThemeConstants.Label.FontColor, HornetEnergyCounter.ZeroEnergyFontColor);
        label.AddThemeColorOverride(ThemeConstants.Label.FontOutlineColor, HornetEnergyCounter.ZeroEnergyOutlineColor);
        label.AddThemeColorOverride(ThemeConstants.Label.FontShadowColor, new Color(0f, 0f, 0f, 0.188f));
        label.AddThemeFontSizeOverride(ThemeConstants.Label.FontSize, LabelFontSize);
        label.AddThemeConstantOverride(ThemeConstants.Label.OutlineSize, LabelOutlineSize);
        label.AddThemeConstantOverride("shadow_outline_size", LabelShadowOutlineSize);
        label.AddThemeConstantOverride("shadow_offset_x", LabelShadowOffsetX);
        label.AddThemeConstantOverride("shadow_offset_y", LabelShadowOffsetY);
        try
        {
            if (ResourceLoader.Exists(CounterFontPath))
            {
                Font? font = ResourceLoader.Load<Font>(CounterFontPath);
                if (font != null)
                {
                    label.AddThemeFontOverride(ThemeConstants.Label.Font, font);
                }
            }
        }
        catch (Exception)
        {
            // 字体加载失败时保留默认主题字体，不影响计数功能。
        }
    }

    private static Texture2D? LoadIconTexture()
    {
        string path = SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.SilkResourceIcon(),
            SilksongAssetPaths.VanillaSilkResourceIconPlaceholder);
        return ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
    }

    private void BindStateAndRefresh()
    {
        if (_player == null)
        {
            return;
        }

        if (ModSecondaryResourceRegistry.HasAny && _player.PlayerCombatState != null)
        {
            try
            {
                SecondaryResourceState state = SecondaryResourceStateStore.Get(_player);
                if (!ReferenceEquals(_boundState, state))
                {
                    if (_boundState != null)
                    {
                        _boundState.Changed -= OnSilkStateChanged;
                    }

                    _boundState = state;
                    _boundState.Changed += OnSilkStateChanged;
                }
            }
            catch (Exception)
            {
                // 战斗状态尚未就绪时忽略，待后续刷新。
            }
        }

        RefreshDisplay(false);
    }

    private void OnSilkStateChanged(SecondaryResourceChangedEvent change)
    {
        if (_player == null || !string.Equals(change.Definition.Id, SilkResource.Id, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        RefreshDisplay(animateGain: change.NewAmount > change.OldAmount);
    }

    /// <summary>灵丝上限动态变化（如寄生诅咒进出牌）时刷新「当前/上限」显示，不播放获得脉冲。</summary>
    private void OnSilkMaxAmountChanged(Player player)
    {
        if (_player == null || !ReferenceEquals(player, _player))
        {
            return;
        }

        RefreshDisplay(animateGain: false);
    }

    private void RefreshDisplay(bool animateGain)
    {
        if (_label == null || _icon == null || _player == null)
        {
            return;
        }

        int amount = SilkResource.GetSilk(_player);
        int max = SilkResource.GetMaxSilk(_player);
        int previous = _displayedSilk;
        _displayedSilk = amount;

        string text = $"{amount}/{max}";
        if (!string.Equals(_label.Text, text, StringComparison.Ordinal))
        {
            _label.Text = text;
        }

        bool isZero = amount <= 0;
        _label.AddThemeColorOverride(
            ThemeConstants.Label.FontColor,
            isZero ? HornetEnergyCounter.ZeroEnergyFontColor : HornetEnergyCounter.ActiveEnergyFontColor);
        _label.AddThemeColorOverride(
            ThemeConstants.Label.FontOutlineColor,
            isZero ? HornetEnergyCounter.ZeroEnergyOutlineColor : HornetEnergyCounter.ActiveEnergyOutlineColor);
        _icon.Modulate = isZero ? IconEmptyModulate : IconActiveModulate;

        if (animateGain && previous >= 0 && amount > previous)
        {
            PlayGainPulse();
        }

        if (!_loggedFirstRefresh)
        {
            _loggedFirstRefresh = true;
            LogRenderState("首次刷新");
        }
    }

    /// <summary>输出一行简洁调试日志，确认计数器节点已挂载并具备渲染条件。</summary>
    public void LogRenderState(string stage)
    {
        Node? parent = GetParent();
        int silk = _player != null ? SilkResource.GetSilk(_player) : -1;
        int max = _player != null ? SilkResource.GetMaxSilk(_player) : -1;
        MegaCrit.Sts2.Core.Logging.Log.Info(
            $"[SilksongMod] 灵丝计数器{stage}: parent={parent?.Name}/{parent?.GetPath() ?? "<none>"}, " +
            $"globalPos={GlobalPosition}, pos={Position}, size={Size}, visible={Visible}, " +
            $"textureLoaded={_icon?.Texture != null}, label={_label?.Text ?? "<null>"}, modulateAlpha={Modulate.A}, silk={silk}/{max}");
    }

    /// <summary>获得灵丝时的轻微缩放脉冲反馈（参照星辉/能量计数器的获得反馈，纯表现不影响结算）。</summary>
    private void PlayGainPulse()
    {
        if (_icon == null)
        {
            return;
        }

        _gainTween?.Kill();
        _icon.PivotOffset = _icon.Size * 0.5f;
        _icon.Scale = Vector2.One * 1.15f;
        _gainTween = CreateTween();
        _gainTween.TweenProperty(_icon, "scale", Vector2.One, 0.22f)
            .SetEase(Tween.EaseType.Out)
            .SetTrans(Tween.TransitionType.Back);
    }

    private void OnHovered()
    {
        if (_player == null || !ModSecondaryResourceRegistry.HasAny)
        {
            return;
        }

        try
        {
            HoverTip tip = ModSecondaryResourceRegistry.CreateHoverTip(
                SilkResource.Id,
                SilkResource.GetSilk(_player),
                SilkResource.GetMaxSilk(_player));
            NHoverTipSet.CreateAndShow(this, tip)?.SetGlobalPosition(GlobalPosition + new Vector2(-40f, -230f));
        }
        catch (Exception)
        {
            // 悬停提示失败不影响计数器显示。
        }
    }

    private void OnUnhovered()
    {
        NHoverTipSet.Remove(this);
    }
}
