using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Mechanics;
using SilksongMod.Relics;

namespace SilksongMod.UI.CrestMenu;

/// <summary>
/// 联机精简模式「开局纹章自由多选」全屏面板：
/// - 固定顺序展示 6 枚事件纹章（收割者 / 漫游者 / 野兽 / 女巫 / 建筑师 / 萨满）的官方高清图腾、纹章名称与核心机制简介；
/// - 支持自由勾选 0～6 枚（想拿几个拿几个）：点击卡片或手柄聚焦按 A/× 切换选中/取消选中（金框高亮 + 勾选徽章 + ui_change_selection.wav）；
/// - 底部按钮：全选/取消全选、确认领取（已选 N 枚，N≥1 可点击）、跳过领取（仅用猎手）；顶部另有暂缓关闭（保持待领取）；
/// - 所有持久状态变更严格经 <see cref="HornetCrestSyncAction.DispatchAsync"/> 广播 <see cref="HornetCrestSyncOp.ClaimStarterCrest"/>，
///   由全端确定性动作按顺序发放所选纹章、切换第一枚选中的纹章并同步状态；本界面不直接改遗物/牌组/存档状态。
/// </summary>
public partial class HornetStarterCrestPickerOverlay : Control
{
    public const string NodeName = "HornetStarterCrestPickerOverlay";

    private const string LocTable = "relics";
    private const string LocPrefix = "SILKSONG_MOD_UI_HORNET_STARTER_CREST_PICKER.";
    private const float GamepadStickDeadzone = 0.55f;
    private const ulong GamepadStickRepeatCooldownMs = 220;

    private sealed class StarterCrestOption
    {
        public required RelicModel Canonical { get; init; }

        public required string CrestId { get; init; }

        public required string Title { get; init; }

        public required string Summary { get; init; }

        public required string TexturePath { get; init; }
    }

    private static readonly (Func<RelicModel> Canonical, string SummarySuffix)[] StarterCrestSpecs =
    [
        (static () => ModelDb.Relic<HornetReaperCrest>(), "crest.reaper.summary"),
        (static () => ModelDb.Relic<HornetWandererCrest>(), "crest.wanderer.summary"),
        (static () => ModelDb.Relic<HornetBeastCrest>(), "crest.beast.summary"),
        (static () => ModelDb.Relic<HornetWitchCrest>(), "crest.witch.summary"),
        (static () => ModelDb.Relic<HornetArchitectCrest>(), "crest.architect.summary"),
        (static () => ModelDb.Relic<HornetShamanCrest>(), "crest.shaman.summary"),
    ];

    private readonly List<StarterCrestOption> _options = [];
    private readonly List<Button> _cardButtons = [];
    private readonly List<Control> _cardBadges = [];
    private bool[] _selectedFlags = [];

    private Player? _player;
    private bool _built;
    private bool _closing;
    private bool _isDispatching;
    private int _focusedCardIndex = -1;

    private Label? _titleLabel;
    private Label? _subtitleLabel;
    private Button? _laterButton;
    private Button? _selectAllButton;
    private Button? _confirmButton;
    private Button? _skipButton;
    private Label? _mouseHintLabel;
    private Label? _gamepadHintLabel;
    private Label? _statusLabel;
    private Tween? _openTween;
    private Tween? _closeTween;
    private Control? _previousFocus;

    private Vector2 _stickNavDirection = Vector2.Zero;
    private ulong _stickNextRepeatMs;
    private float _stickAxisX;
    private float _stickAxisY;
    private Vector2 _lastAnyNavDirection = Vector2.Zero;
    private ulong _lastAnyNavMs;
    private readonly ulong[] _lastActionPressMs = new ulong[16];

    public bool IsOpen => !_closing;

    public void RequestClose()
    {
        if (!_closing)
        {
            Close(playCancelSfx: true);
        }
    }

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.All;
        ProcessMode = ProcessModeEnum.Always;
        ZIndex = 4096;
        SetProcessInput(true);

        BuildOptions();
        _selectedFlags = new bool[_options.Count];
        BuildUi();
        UpdateSelectionVisuals();
        UpdateActionButtons();
        RefreshHints();
    }

    public override void _ExitTree()
    {
        if (_openTween != null && GodotObject.IsInstanceValid(_openTween))
        {
            _openTween.Kill();
        }

        if (_closeTween != null && GodotObject.IsInstanceValid(_closeTween))
        {
            _closeTween.Kill();
        }

        _openTween = null;
        _closeTween = null;
        _previousFocus = null;
        base._ExitTree();
    }

    /// <summary>由 <see cref="HornetCrestMenu.Open"/> 在节点已挂载并铺满全屏后调用。</summary>
    public void Begin(Player player)
    {
        if (_built)
        {
            return;
        }

        _player = player;
        _built = true;
        _previousFocus = GetViewport()?.GuiGetFocusOwner();
        _focusedCardIndex = 0;
        UpdateSelectionVisuals();
        UpdateActionButtons();
        UpdateStatus(string.Empty, warning: false);

        PlayUiSfx(SilksongAssetPaths.CrestMenuUiOpenSfx);
        Modulate = new Color(1f, 1f, 1f, 0f);
        _openTween = CreateTween();
        _openTween.TweenProperty(this, "modulate:a", 1f, 0.18f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);

        if (HornetGamepadSupport.IsGamepadActive)
        {
            FocusSelectedCard();
        }
    }

    private void BuildOptions()
    {
        _options.Clear();
        foreach ((Func<RelicModel> canonicalFactory, string summarySuffix) in StarterCrestSpecs)
        {
            RelicModel canonical = canonicalFactory();
            HornetCrestDefinition? definition = HornetCrestLayoutData.GetDefinition(canonical.GetType());
            string title;
            try
            {
                title = canonical.Title.GetFormattedText();
            }
            catch (Exception)
            {
                title = canonical.Id.Entry;
            }

            _options.Add(new StarterCrestOption
            {
                Canonical = canonical,
                CrestId = canonical.Id.Entry,
                Title = title,
                Summary = LocKey(LocPrefix + summarySuffix, title),
                TexturePath = definition?.TexturePath ?? string.Empty,
            });
        }
    }

    private void BuildUi()
    {
        ColorRect backdrop = new()
        {
            Name = "ObsidianBackdrop",
            Color = HornetCrestLayoutData.BackdropColor,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(backdrop);
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        MarginContainer root = new()
        {
            Name = "RootMargin",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        root.AddThemeConstantOverride("margin_left", 28);
        root.AddThemeConstantOverride("margin_right", 28);
        root.AddThemeConstantOverride("margin_top", 22);
        root.AddThemeConstantOverride("margin_bottom", 20);
        AddChild(root);
        root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        VBoxContainer content = new()
        {
            Name = "Content",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        content.AddThemeConstantOverride("separation", 10);
        content.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        content.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(content);

        HBoxContainer header = new()
        {
            Name = "Header",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        header.AddThemeConstantOverride("separation", 16);
        content.AddChild(header);

        _titleLabel = CreateLabel(
            Loc("title", "开局纹章 · 自由多选"),
            32,
            HornetCrestLayoutData.GoldAccentColor,
            8,
            HorizontalAlignment.Center);
        _titleLabel.Name = "PickerTitle";
        _titleLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(_titleLabel);

        _laterButton = CreateActionButton("LaterButton", Loc("later_button", "暂缓关闭（稍后仍可领取）"));
        _laterButton.Pressed += OnLaterPressed;
        header.AddChild(_laterButton);

        _subtitleLabel = CreateLabel(
            Loc("subtitle", "自由任选任意数量的 6 枚事件纹章（想拿几个拿几个）；确认后立即切换为第一枚选中的纹章（联机精简模式）"),
            17,
            HornetCrestLayoutData.ParchmentTextColor,
            5,
            HorizontalAlignment.Center);
        _subtitleLabel.Name = "PickerSubtitle";
        _subtitleLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        content.AddChild(_subtitleLabel);

        CenterContainer center = new()
        {
            Name = "CardCenter",
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        content.AddChild(center);

        GridContainer grid = new()
        {
            Name = "CrestGrid",
            Columns = 3,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        grid.AddThemeConstantOverride("h_separation", 18);
        grid.AddThemeConstantOverride("v_separation", 14);
        center.AddChild(grid);

        for (int i = 0; i < _options.Count; i++)
        {
            Button card = CreateCardButton(i, _options[i]);
            grid.AddChild(card);
            _cardButtons.Add(card);
        }

        HBoxContainer actionBar = new()
        {
            Name = "ActionBar",
            MouseFilter = MouseFilterEnum.Ignore,
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        actionBar.AddThemeConstantOverride("separation", 14);
        content.AddChild(actionBar);

        _selectAllButton = CreateActionButton("SelectAllButton", Loc("button_select_all", "全选"));
        _selectAllButton.Pressed += OnSelectAllPressed;
        actionBar.AddChild(_selectAllButton);

        _confirmButton = CreateActionButton("ConfirmButton", LocFormat("button_confirm", "确认领取（已选 {Count} 枚）", ("Count", 0)));
        _confirmButton.Pressed += OnConfirmPressed;
        actionBar.AddChild(_confirmButton);

        _skipButton = CreateActionButton("SkipButton", Loc("button_skip", "跳过领取（仅用猎手）"));
        _skipButton.Pressed += OnSkipPressed;
        actionBar.AddChild(_skipButton);

        VBoxContainer bottom = new()
        {
            Name = "BottomHints",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        bottom.AddThemeConstantOverride("separation", 4);
        content.AddChild(bottom);

        _statusLabel = CreateLabel(string.Empty, 17, HornetCrestLayoutData.GoldAccentColor, 5, HorizontalAlignment.Center);
        _statusLabel.Name = "StatusLabel";
        bottom.AddChild(_statusLabel);

        _mouseHintLabel = CreateLabel(string.Empty, 15, HornetCrestLayoutData.DimTextColor, 4, HorizontalAlignment.Center);
        _mouseHintLabel.Name = "MouseHintLabel";
        _mouseHintLabel.Text = Loc("hint_mouse", "点击纹章卡片勾选 / 取消勾选 · 使用下方按钮全选、确认领取或跳过");
        bottom.AddChild(_mouseHintLabel);

        _gamepadHintLabel = CreateLabel(string.Empty, 15, HornetCrestLayoutData.DimTextColor, 4, HorizontalAlignment.Center);
        _gamepadHintLabel.Name = "GamepadHintLabel";
        _gamepadHintLabel.Visible = false;
        bottom.AddChild(_gamepadHintLabel);
    }

    private Button CreateCardButton(int index, StarterCrestOption option)
    {
        Button card = new()
        {
            Name = $"StarterCrestCard{index}",
            FocusMode = FocusModeEnum.All,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(340f, 232f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            ClipContents = true,
        };
        card.Pressed += () => OnCardPressed(index);
        card.FocusEntered += () => OnCardFocusEntered(index);
        card.FocusExited += () => OnCardFocusExited(index);

        MarginContainer margin = new()
        {
            Name = "CardMargin",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_top", 10);
        margin.AddThemeConstantOverride("margin_bottom", 10);
        card.AddChild(margin);
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        VBoxContainer box = new()
        {
            Name = "CardContent",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        box.AddThemeConstantOverride("separation", 5);
        margin.AddChild(box);

        Texture2D? crestTexture = HornetCrestLayoutData.LoadTexture(option.TexturePath);
        TextureRect icon = new()
        {
            Name = "CrestIcon",
            Texture = crestTexture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(0f, 98f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        box.AddChild(icon);

        Label title = CreateLabel(option.Title, 21, HornetCrestLayoutData.GoldAccentColor, 5, HorizontalAlignment.Center);
        title.Name = "CrestTitle";
        box.AddChild(title);

        Label summary = CreateLabel(option.Summary, 14, HornetCrestLayoutData.ParchmentTextColor, 3, HorizontalAlignment.Center);
        summary.Name = "CrestSummary";
        summary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        summary.VerticalAlignment = VerticalAlignment.Top;
        summary.SizeFlagsVertical = SizeFlags.ExpandFill;
        box.AddChild(summary);

        PanelContainer badge = new()
        {
            Name = "SelectedBadge",
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        badge.AddThemeStyleboxOverride("panel", CreateBadgeStyle());
        Label badgeGlyph = new()
        {
            Text = "✓",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        badgeGlyph.AddThemeColorOverride("font_color", new Color(0.08f, 0.06f, 0.02f, 1f));
        badgeGlyph.AddThemeFontSizeOverride("font_size", 24);
        badge.AddChild(badgeGlyph);
        card.AddChild(badge);
        badge.AnchorLeft = 1f;
        badge.AnchorRight = 1f;
        badge.AnchorTop = 0f;
        badge.AnchorBottom = 0f;
        badge.OffsetLeft = -50f;
        badge.OffsetRight = -10f;
        badge.OffsetTop = 8f;
        badge.OffsetBottom = 48f;
        _cardBadges.Add(badge);

        return card;
    }

    private Button CreateActionButton(string name, string text)
    {
        Button button = new()
        {
            Name = name,
            Text = text,
            FocusMode = FocusModeEnum.All,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(210f, 42f),
        };
        StyleActionButton(button);
        button.MouseEntered += () => PlayUiSfx(SilksongAssetPaths.CrestMenuUiChangeSelectionSfx);
        return button;
    }

    private void OnCardFocusEntered(int index)
    {
        if (_closing || index < 0 || index >= _options.Count)
        {
            return;
        }

        _focusedCardIndex = index;
        UpdateSelectionVisuals();
    }

    private void OnCardFocusExited(int index)
    {
        if (_focusedCardIndex == index)
        {
            _focusedCardIndex = -1;
            UpdateSelectionVisuals();
        }
    }

    private void OnCardPressed(int index)
    {
        if (_closing || _isDispatching)
        {
            return;
        }

        _focusedCardIndex = index;
        ToggleSelection(index);
    }

    private void ToggleSelection(int index)
    {
        if (index < 0 || index >= _selectedFlags.Length || _closing || _isDispatching)
        {
            return;
        }

        _selectedFlags[index] = !_selectedFlags[index];
        UpdateSelectionVisuals();
        UpdateActionButtons();
        PlayUiSfx(SilksongAssetPaths.CrestMenuUiChangeSelectionSfx);
    }

    private int CountSelected()
    {
        int count = 0;
        for (int i = 0; i < _selectedFlags.Length; i++)
        {
            if (_selectedFlags[i])
            {
                count++;
            }
        }

        return count;
    }

    private List<StarterCrestOption> GetSelectedOptions()
    {
        List<StarterCrestOption> selected = [];
        for (int i = 0; i < _options.Count && i < _selectedFlags.Length; i++)
        {
            if (_selectedFlags[i])
            {
                selected.Add(_options[i]);
            }
        }

        return selected;
    }

    private void OnSelectAllPressed()
    {
        if (_closing || _isDispatching || _selectedFlags.Length == 0)
        {
            return;
        }

        bool allSelected = CountSelected() == _selectedFlags.Length;
        for (int i = 0; i < _selectedFlags.Length; i++)
        {
            _selectedFlags[i] = !allSelected;
        }

        UpdateSelectionVisuals();
        UpdateActionButtons();
        PlayUiSfx(SilksongAssetPaths.CrestMenuUiChangeSelectionSfx);
    }

    private void OnConfirmPressed()
    {
        if (_closing || _isDispatching || _player == null)
        {
            return;
        }

        List<StarterCrestOption> selected = GetSelectedOptions();
        if (selected.Count == 0)
        {
            // 边界：已选 0 枚时确认等同于跳过领取（仅保留猎手），经全端同步结束待领取状态。
            _ = ConfirmSelectionAsync([]);
            return;
        }

        _ = ConfirmSelectionAsync(selected);
    }

    private void OnSkipPressed()
    {
        if (_closing || _isDispatching || _player == null)
        {
            return;
        }

        _ = ConfirmSelectionAsync([]);
    }

    private void OnLaterPressed()
    {
        Close(playCancelSfx: true);
    }

    private void UpdateSelectionVisuals()
    {
        for (int i = 0; i < _cardButtons.Count; i++)
        {
            Button button = _cardButtons[i];
            if (button == null || !GodotObject.IsInstanceValid(button))
            {
                continue;
            }

            bool selected = i < _selectedFlags.Length && _selectedFlags[i];
            bool focused = i == _focusedCardIndex && !selected;
            Color normalBg = selected
                ? new Color(0.17f, 0.145f, 0.095f, 0.98f)
                : focused
                    ? new Color(0.11f, 0.105f, 0.10f, 0.95f)
                    : new Color(0.055f, 0.060f, 0.088f, 0.86f);
            Color normalBorder = selected
                ? HornetCrestLayoutData.GoldAccentColor
                : focused
                    ? new Color(0.94f, 0.89f, 0.76f, 0.72f)
                    : new Color(0.76f, 0.72f, 0.58f, 0.30f);
            int normalBorderWidth = selected ? 3 : focused ? 2 : 1;
            button.AddThemeStyleboxOverride("normal", CreateCardStyleBox(normalBg, normalBorder, normalBorderWidth));
            button.AddThemeStyleboxOverride("hover", CreateCardStyleBox(new Color(0.13f, 0.12f, 0.11f, 0.97f), new Color(0.94f, 0.89f, 0.76f, 0.88f), selected ? 3 : 2));
            button.AddThemeStyleboxOverride("pressed", CreateCardStyleBox(new Color(0.20f, 0.17f, 0.11f, 0.98f), new Color(1f, 0.95f, 0.82f, 0.95f), selected ? 3 : 2));
            button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            button.AddThemeStyleboxOverride("disabled", CreateCardStyleBox(new Color(0.07f, 0.07f, 0.08f, 0.6f), new Color(0.5f, 0.5f, 0.54f, 0.25f), 1));
            button.Modulate = selected ? Colors.White : new Color(0.9f, 0.88f, 0.84f, 0.96f);

            if (i < _cardBadges.Count)
            {
                Control badge = _cardBadges[i];
                if (badge != null && GodotObject.IsInstanceValid(badge))
                {
                    badge.Visible = selected;
                }
            }
        }
    }

    private void UpdateActionButtons()
    {
        int selectedCount = CountSelected();
        bool allSelected = _selectedFlags.Length > 0 && selectedCount == _selectedFlags.Length;
        if (_selectAllButton != null && GodotObject.IsInstanceValid(_selectAllButton))
        {
            _selectAllButton.Text = allSelected
                ? Loc("button_deselect_all", "取消全选")
                : Loc("button_select_all", "全选");
            _selectAllButton.Disabled = _isDispatching;
        }

        if (_confirmButton != null && GodotObject.IsInstanceValid(_confirmButton))
        {
            _confirmButton.Text = LocFormat(
                "button_confirm",
                "确认领取（已选 {Count} 枚）",
                ("Count", selectedCount));
            _confirmButton.Disabled = _isDispatching || selectedCount < 1;
        }

        if (_skipButton != null && GodotObject.IsInstanceValid(_skipButton))
        {
            _skipButton.Disabled = _isDispatching;
        }

        if (_laterButton != null && GodotObject.IsInstanceValid(_laterButton))
        {
            _laterButton.Disabled = _isDispatching;
        }
    }

    private void SetControlsDisabled(bool disabled)
    {
        foreach (Button button in _cardButtons)
        {
            if (button != null && GodotObject.IsInstanceValid(button))
            {
                button.Disabled = disabled;
            }
        }

        if (_selectAllButton != null && GodotObject.IsInstanceValid(_selectAllButton))
        {
            _selectAllButton.Disabled = disabled;
        }

        if (_confirmButton != null && GodotObject.IsInstanceValid(_confirmButton))
        {
            _confirmButton.Disabled = disabled || CountSelected() < 1;
        }

        if (_skipButton != null && GodotObject.IsInstanceValid(_skipButton))
        {
            _skipButton.Disabled = disabled;
        }

        if (_laterButton != null && GodotObject.IsInstanceValid(_laterButton))
        {
            _laterButton.Disabled = disabled;
        }
    }

    private async Task ConfirmSelectionAsync(IReadOnlyList<StarterCrestOption> selected)
    {
        if (_isDispatching || _closing || _player == null)
        {
            return;
        }

        List<string> selectedIds = [];
        for (int i = 0; i < selected.Count; i++)
        {
            string crestId = selected[i].CrestId;
            if (!selectedIds.Contains(crestId))
            {
                selectedIds.Add(crestId);
            }
        }

        string payload = string.Join(",", selectedIds);
        _isDispatching = true;
        UpdateActionButtons();
        SetControlsDisabled(true);
        UpdateStatus(Loc("status_claiming", "正在领取并同步纹章……"), warning: false);
        bool succeeded = false;
        try
        {
            succeeded = await HornetCrestSyncAction.DispatchAsync(
                _player,
                HornetCrestSyncOp.ClaimStarterCrest,
                payload);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 领取开局纹章失败（{payload}）：{ex}");
        }

        _isDispatching = false;
        if (!GodotObject.IsInstanceValid(this))
        {
            return;
        }

        SetControlsDisabled(false);
        UpdateActionButtons();
        if (succeeded)
        {
            PlayUiSfx(SilksongAssetPaths.CrestMenuUiConfirmSfx);
            Close(playCancelSfx: false);
        }
        else
        {
            PlayUiSfx(SilksongAssetPaths.CrestMenuUiFailureSfx);
            UpdateStatus(Loc("status_failed", "领取失败，请稍后重试。"), warning: true);
            if (HornetGamepadSupport.IsGamepadActive)
            {
                FocusSelectedCard();
            }
        }
    }

    private void UpdateStatus(string text, bool warning)
    {
        if (_statusLabel != null && GodotObject.IsInstanceValid(_statusLabel))
        {
            _statusLabel.Text = text;
            _statusLabel.AddThemeColorOverride(
                "font_color",
                warning ? new Color(0.96f, 0.64f, 0.50f, 1f) : HornetCrestLayoutData.GoldAccentColor);
        }
    }

    private void RefreshHints()
    {
        bool gamepad = HornetGamepadSupport.IsGamepadActive;
        if (_mouseHintLabel != null && GodotObject.IsInstanceValid(_mouseHintLabel))
        {
            _mouseHintLabel.Visible = !gamepad;
        }

        if (_gamepadHintLabel != null && GodotObject.IsInstanceValid(_gamepadHintLabel))
        {
            _gamepadHintLabel.Visible = gamepad;
            _gamepadHintLabel.Text = LocFormat(
                "hint_gamepad",
                "方向键 / 左摇杆 选择   [{Confirm}] 勾选 / 确认按钮   [{Cancel}] 暂缓关闭",
                ("Confirm", HornetGamepadSupport.ConfirmGlyph),
                ("Cancel", HornetGamepadSupport.CancelGlyph));
        }
    }

    private void FocusSelectedCard()
    {
        if (_cardButtons.Count == 0)
        {
            return;
        }

        int index = _focusedCardIndex >= 0 && _focusedCardIndex < _cardButtons.Count
            ? _focusedCardIndex
            : 0;
        Button button = _cardButtons[index];
        if (button != null && GodotObject.IsInstanceValid(button))
        {
            button.GrabFocus();
        }
    }

    private void EnsureGamepadFocus()
    {
        Control? focusOwner = GetViewport()?.GuiGetFocusOwner();
        if (focusOwner is Control control && IsFocusableControl(control))
        {
            return;
        }

        FocusSelectedCard();
    }

    private bool IsFocusableControl(Control control)
    {
        if (control is Button button)
        {
            if (button.Disabled)
            {
                return false;
            }

            return _cardButtons.Contains(button)
                   || ReferenceEquals(button, _selectAllButton)
                   || ReferenceEquals(button, _confirmButton)
                   || ReferenceEquals(button, _skipButton)
                   || ReferenceEquals(button, _laterButton);
        }

        return false;
    }

    private List<Control> GetFocusableControls()
    {
        List<Control> controls = [];
        foreach (Button button in _cardButtons)
        {
            if (button != null && GodotObject.IsInstanceValid(button) && !button.Disabled)
            {
                controls.Add(button);
            }
        }

        foreach (Button? button in new[] { _selectAllButton, _confirmButton, _skipButton, _laterButton })
        {
            if (button != null && GodotObject.IsInstanceValid(button) && !button.Disabled)
            {
                controls.Add(button);
            }
        }

        return controls;
    }

    public override void _Input(InputEvent @event)
    {
        HornetGamepadSupport.NotifyInput(@event);
        RefreshHints();

        bool isControllerAction = @event is InputEventAction actionEvent
                                  && HornetGamepadSupport.IsControllerActionName(actionEvent.Action);
        if (@event is InputEventJoypadButton || @event is InputEventJoypadMotion || isControllerAction)
        {
            GetViewport()?.SetInputAsHandled();
            if (_closing)
            {
                return;
            }

            if (@event is InputEventJoypadMotion joypadMotion)
            {
                HandleGamepadMotion(joypadMotion);
                return;
            }

            if (HornetGamepadSupport.TryDecodeGamepadAction(@event, out HornetGamepadAction action, out bool pressed))
            {
                HandleGamepadAction(action, pressed, isControllerAction);
            }

            return;
        }

        if (@event is InputEventKey key
            && key.Pressed
            && !key.Echo
            && (key.Keycode == Key.Escape || key.PhysicalKeycode == Key.Escape))
        {
            GetViewport()?.SetInputAsHandled();
            if (!_closing && !_isDispatching)
            {
                Close(playCancelSfx: true);
            }
        }
    }

    private void HandleGamepadAction(HornetGamepadAction action, bool pressed, bool fromControllerAction)
    {
        if (_closing || _isDispatching || action == HornetGamepadAction.None)
        {
            return;
        }

        if (pressed)
        {
            int actionIndex = (int)action;
            if (actionIndex >= 0 && actionIndex < _lastActionPressMs.Length)
            {
                ulong nowMs = Time.GetTicksMsec();
                if (_lastActionPressMs[actionIndex] != 0
                    && nowMs - _lastActionPressMs[actionIndex] < 70)
                {
                    return;
                }

                _lastActionPressMs[actionIndex] = nowMs;
            }
        }

        if (!pressed)
        {
            return;
        }

        switch (action)
        {
            case HornetGamepadAction.Up:
                MoveSelection(Vector2.Up, fromControllerAction);
                break;
            case HornetGamepadAction.Down:
                MoveSelection(Vector2.Down, fromControllerAction);
                break;
            case HornetGamepadAction.Left:
                MoveSelection(Vector2.Left, fromControllerAction);
                break;
            case HornetGamepadAction.Right:
                MoveSelection(Vector2.Right, fromControllerAction);
                break;
            case HornetGamepadAction.Confirm:
                ActivateFocusedControl();
                break;
            case HornetGamepadAction.Cancel:
                Close(playCancelSfx: true);
                break;
        }
    }

    private void ActivateFocusedControl()
    {
        EnsureGamepadFocus();
        Control? focusOwner = GetViewport()?.GuiGetFocusOwner();
        if (focusOwner is Button focusedButton)
        {
            if (ReferenceEquals(focusedButton, _laterButton))
            {
                OnLaterPressed();
                return;
            }

            if (ReferenceEquals(focusedButton, _selectAllButton))
            {
                OnSelectAllPressed();
                return;
            }

            if (ReferenceEquals(focusedButton, _confirmButton))
            {
                OnConfirmPressed();
                return;
            }

            if (ReferenceEquals(focusedButton, _skipButton))
            {
                OnSkipPressed();
                return;
            }

            int cardIndex = _cardButtons.IndexOf(focusedButton);
            if (cardIndex >= 0)
            {
                _focusedCardIndex = cardIndex;
                ToggleSelection(cardIndex);
                return;
            }
        }

        if (_focusedCardIndex >= 0 && _focusedCardIndex < _options.Count)
        {
            ToggleSelection(_focusedCardIndex);
        }
    }

    private void HandleGamepadMotion(InputEventJoypadMotion motion)
    {
        if (motion.Axis == JoyAxis.LeftX)
        {
            _stickAxisX = motion.AxisValue;
        }
        else if (motion.Axis == JoyAxis.LeftY)
        {
            _stickAxisY = motion.AxisValue;
        }
        else
        {
            return;
        }

        float absX = Mathf.Abs(_stickAxisX);
        float absY = Mathf.Abs(_stickAxisY);
        Vector2 direction = Vector2.Zero;
        if (absX >= absY && absX >= GamepadStickDeadzone)
        {
            direction = new Vector2(_stickAxisX > 0f ? 1f : -1f, 0f);
        }
        else if (absY >= GamepadStickDeadzone)
        {
            direction = new Vector2(0f, _stickAxisY > 0f ? 1f : -1f);
        }

        if (direction == Vector2.Zero)
        {
            _stickNavDirection = Vector2.Zero;
            return;
        }

        ulong nowMs = Time.GetTicksMsec();
        if (_stickNavDirection == direction && nowMs < _stickNextRepeatMs)
        {
            return;
        }

        _stickNavDirection = direction;
        _stickNextRepeatMs = nowMs + GamepadStickRepeatCooldownMs;
        MoveSelection(direction, fromControllerAction: false, skipDuplicateWindow: false);
    }

    private void MoveSelection(Vector2 direction, bool fromControllerAction, bool skipDuplicateWindow = true)
    {
        if (_closing || _isDispatching)
        {
            return;
        }

        ulong nowMs = Time.GetTicksMsec();
        if (skipDuplicateWindow
            && fromControllerAction
            && _lastAnyNavMs != 0
            && _lastAnyNavDirection == direction
            && nowMs - _lastAnyNavMs <= 80)
        {
            return;
        }

        _lastAnyNavDirection = direction;
        _lastAnyNavMs = nowMs;

        EnsureGamepadFocus();
        Control? focusOwner = GetViewport()?.GuiGetFocusOwner();
        if (focusOwner == null || !IsFocusableControl(focusOwner))
        {
            return;
        }

        List<Control> candidates = GetFocusableControls();
        Control? neighbor = HornetGamepadSupport.FindBestSpatialNeighbor(focusOwner, candidates, direction);
        if (neighbor is Button nextButton && GodotObject.IsInstanceValid(nextButton))
        {
            nextButton.GrabFocus();
        }
    }

    private void Close(bool playCancelSfx)
    {
        if (_closing || _isDispatching)
        {
            return;
        }

        _closing = true;
        if (playCancelSfx)
        {
            PlayUiSfx(SilksongAssetPaths.CrestMenuUiCancelSfx);
        }

        if (_openTween != null && GodotObject.IsInstanceValid(_openTween))
        {
            _openTween.Kill();
        }

        if (_closeTween != null && GodotObject.IsInstanceValid(_closeTween))
        {
            _closeTween.Kill();
        }

        _closeTween = CreateTween();
        _closeTween.TweenProperty(this, "modulate:a", 0f, 0.12f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        _closeTween.TweenCallback(Callable.From(FinishClose));
    }

    private void FinishClose()
    {
        Control? previous = _previousFocus;
        _previousFocus = null;
        if (previous != null
            && GodotObject.IsInstanceValid(previous)
            && previous != this
            && !IsAncestorOf(previous)
            && previous.IsInsideTree()
            && previous.IsVisibleInTree())
        {
            previous.GrabFocus();
        }

        QueueFree();
    }

    // ==================== 样式与文本辅助 ====================

    private static string Loc(string suffix, string fallback)
    {
        try
        {
            string? text = new LocString(LocTable, LocPrefix + suffix).GetFormattedText();
            return string.IsNullOrEmpty(text) || string.Equals(text, LocPrefix + suffix, StringComparison.Ordinal)
                ? fallback
                : text;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    private static string LocFormat(string suffix, string fallback, params (string Key, object Value)[] variables)
    {
        try
        {
            LocString loc = new(LocTable, LocPrefix + suffix);
            foreach ((string key, object value) in variables)
            {
                switch (value)
                {
                    case decimal decimalValue:
                        loc.Add(key, decimalValue);
                        break;
                    case int intValue:
                        loc.Add(key, (decimal)intValue);
                        break;
                    case string stringValue:
                        loc.Add(key, stringValue);
                        break;
                    default:
                        loc.Add(key, value?.ToString() ?? string.Empty);
                        break;
                }
            }

            string? text = loc.GetFormattedText();
            return string.IsNullOrEmpty(text) || string.Equals(text, LocPrefix + suffix, StringComparison.Ordinal)
                ? fallback
                : text;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    private static string LocKey(string key, string fallback)
    {
        try
        {
            string? text = new LocString(LocTable, key).GetFormattedText();
            return string.IsNullOrEmpty(text) || string.Equals(text, key, StringComparison.Ordinal)
                ? fallback
                : text;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    private static void PlayUiSfx(string? path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            HornetCombatAudio.PlaySfxIfExists(path);
        }
    }

    private static Label CreateLabel(
        string text,
        int fontSize,
        Color color,
        int outlineSize,
        HorizontalAlignment alignment)
    {
        Label label = new()
        {
            Text = text,
            HorizontalAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_outline_color", Colors.Black);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeConstantOverride("outline_size", outlineSize);
        return label;
    }

    private static void StyleActionButton(Button button)
    {
        button.AddThemeFontSizeOverride("font_size", 17);
        button.AddThemeStyleboxOverride("normal", CreateCardStyleBox(new Color(0.075f, 0.08f, 0.11f, 0.92f), new Color(0.76f, 0.72f, 0.58f, 0.42f), 1, 8));
        button.AddThemeStyleboxOverride("hover", CreateCardStyleBox(new Color(0.13f, 0.12f, 0.11f, 0.96f), new Color(0.94f, 0.89f, 0.76f, 0.85f), 2, 8));
        button.AddThemeStyleboxOverride("pressed", CreateCardStyleBox(new Color(0.20f, 0.17f, 0.11f, 0.98f), new Color(1f, 0.95f, 0.82f, 0.95f), 2, 8));
        button.AddThemeStyleboxOverride("focus", CreateCardStyleBox(new Color(0.12f, 0.115f, 0.10f, 0.96f), HornetCrestLayoutData.GoldAccentColor, 2, 8));
        button.AddThemeStyleboxOverride("disabled", CreateCardStyleBox(new Color(0.07f, 0.07f, 0.08f, 0.55f), new Color(0.5f, 0.5f, 0.54f, 0.25f), 1, 8));
        button.AddThemeColorOverride("font_color", HornetCrestLayoutData.ParchmentTextColor);
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        button.AddThemeColorOverride("font_pressed_color", Colors.White);
        button.AddThemeColorOverride("font_focus_color", HornetCrestLayoutData.GoldAccentColor);
        button.AddThemeColorOverride("font_disabled_color", new Color(0.55f, 0.55f, 0.58f, 0.55f));
    }

    private static StyleBoxFlat CreateCardStyleBox(Color bgColor, Color borderColor, int borderWidth, int radius = 10)
    {
        return new StyleBoxFlat
        {
            BgColor = bgColor,
            BorderColor = borderColor,
            BorderWidthLeft = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 5,
            ContentMarginBottom = 5,
        };
    }

    private static StyleBoxFlat CreateBadgeStyle()
    {
        return new StyleBoxFlat
        {
            BgColor = HornetCrestLayoutData.GoldAccentColor,
            BorderColor = new Color(1f, 0.95f, 0.82f, 0.95f),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 18,
            CornerRadiusTopRight = 18,
            CornerRadiusBottomLeft = 18,
            CornerRadiusBottomRight = 18,
            ContentMarginLeft = 2,
            ContentMarginRight = 2,
            ContentMarginTop = 2,
            ContentMarginBottom = 2,
        };
    }
}
