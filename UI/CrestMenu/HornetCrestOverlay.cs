using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using STS2RitsuLib.Combat.SecondaryResources;

namespace SilksongMod.UI.CrestMenu;

/// <summary>
/// 大黄蜂【丝之歌原版级可视化纹章界面】全屏顶层叠加层（Phase 2）：
/// - 挂载于 <c>NRun.Instance.GlobalUi</c>，<see cref="Control.LayoutPreset.FullRect"/> 覆盖全屏，
///   吞噬底层鼠标事件，支持 Esc / 右上角关闭按钮 / 点击主面板边缘外关闭；
/// - 黑曜石幕布 + 顶部/底部径向暗角 + 四角原版 Border_Fleur 雕花与顶/底饰边；
/// - 顶栏居中标题「纹章与织入」、右侧【忆境纪念盒】图标计数角标与关闭按钮；
/// - 三栏响应式布局：左栏四色可视化工具库（卡牌缩略图网格 + 双向织入/卸下）；中栏中央高清白色纹章本体 +
///   精确槽位阵 + 蜕形纹章悬浮拱门 + 底部持有纹章切换栏；右栏默认显示当前纹章详情，悬停槽位 / 工具库卡牌实时更新；
/// - 支持先选空槽再点左侧同色卡牌织入、直接点击左侧卡牌自动织入 / 卸下、点击已织入槽直接卸下 / 替换，
///   所有修改经 <see cref="HornetCrestSyncAction.DispatchAsync"/> 全端同步；
/// - 支持锁定灰槽长按 1.5 秒消耗【忆境纪念盒】解锁（蓄力渐强震动 + 微光 + 原版音效高潮点 + 5 帧爆闪）。
/// </summary>
public partial class HornetCrestOverlay : Control
{
    public const string NodeName = "HornetCrestOverlay";

    private const string LocTable = "relics";
    private const string LocPrefix = "SILKSONG_MOD_UI_HORNET_CREST_MENU.";

    private const float TopBarMinHeight = 68f;
    private const float TopBarMaxHeight = 94f;
    private const float ColumnGapMin = 10f;
    private const float ColumnGapMax = 26f;
    private const float ScreenMarginMin = 14f;
    private const float ScreenMarginMax = 44f;
    private const float SwitchBarMinHeight = 82f;
    private const float SwitchBarMaxHeight = 126f;
    private const float MaxLayoutScale = 1.15f;
    private const float GamepadStickDeadzone = 0.55f;
    private const ulong GamepadStickRepeatCooldownMs = 180;
    private const float GamepadHintsHeight = 28f;
    private const float GamepadHintsReserveHeight = 36f;

    private sealed class CrestTabEntry
    {
        public required HornetCrestRelic Crest { get; init; }

        public required Button Button { get; init; }

        public required TextureRect Glow { get; init; }

        public required TextureRect Icon { get; init; }

        public bool IsActive { get; set; }
    }

    private sealed class ColorSectionView
    {
        public required HornetSlotColor Color { get; init; }

        public required Control Root { get; init; }

        public required GridContainer Grid { get; init; }

        public required Label CountLabel { get; init; }

        public required List<HornetToolLibraryItem> Items { get; init; }
    }

    private readonly record struct WovenSlotLocation(bool IsUniversal, HornetSlotColor Color, int SlotIndex);

    private readonly record struct DeckCardGroup(CardModel Card, string CardId, string Title, int Count);

    private Player? _player;
    private HornetCrestRelic? _activeCrest;
    private HornetVesticrestRelic? _vesticrest;
    private HornetCrestDefinition? _activeDefinition;
    private List<HornetCrestRelic> _crests = [];

    private bool _built;
    private bool _closing;
    private bool _isDispatching;

    private Control? _topBar;
    private TextureRect? _topBorderOrnament;
    private Label? _titleLabel;
    private TextureRect? _locketIcon;
    private Label? _locketCountLabel;
    private Button? _closeButton;

    private Control? _decorationsLayer;
    private TextureRect? _vignetteTop;
    private TextureRect? _vignetteBottom;
    private readonly TextureRect?[] _cornerDecorations = new TextureRect?[4];
    private TextureRect? _bottomBorderOrnament;

    private PanelContainer? _leftPanel;
    private ScrollContainer? _toolLibraryScroll;
    private VBoxContainer? _toolLibrarySections;
    private Label? _leftHintLabel;
    private readonly Dictionary<HornetSlotColor, ColorSectionView> _colorSections = new();
    private readonly Dictionary<HornetSlotColor, Tween?> _sectionTweens = new();
    private readonly List<HornetToolLibraryItem> _libraryItems = [];
    private HornetToolLibraryItem? _hoveredLibraryItem;
    private string? _selectedLibraryCardId;
    private bool _highlightLockedSlots;

    private Control? _centerPanel;
    private Control? _stageArea;
    private Control? _crestGroup;
    private TextureRect? _crestGlow;
    private TextureRect? _crestTexture;
    private Control? _slotsLayer;
    private Control? _vestiColumn;
    private Label? _vestiLabel;
    private HornetCrestSlotNode? _universalBlueSlot;
    private HornetCrestSlotNode? _universalYellowSlot;

    private Panel? _switchBar;
    private Button? _prevCrestButton;
    private Button? _nextCrestButton;
    private HBoxContainer? _crestTabsRow;
    private readonly List<CrestTabEntry> _crestTabs = [];

    private PanelContainer? _rightPanel;
    private Label? _detailTitleLabel;
    private TextureRect? _detailDivider;
    private RichTextLabel? _detailBody;
    private ScrollContainer? _detailScroll;
    private Label? _detailFooterHint;

    private readonly List<(HornetCrestSlotNode Node, HornetCrestSlotSpec Spec)> _mainSlots = [];
    private HornetCrestSlotNode? _hoveredSlot;
    private HornetCrestSlotNode? _selectedSlot;

    private Tween? _openTween;
    private Tween? _switchTween;
    private Tween? _glowTween;
    private Tween? _closeTween;
    private Tween? _holdAudioFadeTween;
    private AudioStreamPlayer? _holdUnlockAudioPlayer;

    private PanelContainer? _gamepadHintsBar;
    private Label? _gamepadHintsLabel;
    private Vector2 _stickNavDirection = Vector2.Zero;
    private ulong _stickNextRepeatMs;
    private float _stickAxisX;
    private float _stickAxisY;
    private Vector2 _lastAnyNavDirection = Vector2.Zero;
    private ulong _lastAnyNavMs;
    private readonly ulong[] _lastActionPressMs = new ulong[16];
    private Control? _previousFocus;
    private bool _pendingRefocusFirstSlot;
    private WovenSlotLocation? _pendingGamepadSlotFocus;
    private string? _pendingGamepadLibraryFocus;

    /// <summary>界面是否仍处于打开状态（尚未开始关闭渐隐），供全局快捷键开关判断。</summary>
    public bool IsOpen => !_closing;

    /// <summary>供全局 R3 快捷键外部请求关闭（幂等，已开始关闭时忽略）。</summary>
    public void RequestClose()
    {
        if (!_closing)
        {
            Close();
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

        BuildStaticFrame();
        InitializeHoldUnlockAudio();
        Resized += OnOverlayResized;
    }

    public override void _ExitTree()
    {
        Resized -= OnOverlayResized;
        KillSectionTweens();
        KillAllTweens();
        StopHoldUnlockAudio(fade: false);
        _previousFocus = null;
        if (_holdUnlockAudioPlayer != null && GodotObject.IsInstanceValid(_holdUnlockAudioPlayer))
        {
            _holdUnlockAudioPlayer.Finished -= OnHoldUnlockAudioFinished;
        }

        base._ExitTree();
    }

    public override void _Input(InputEvent @event)
    {
        HornetGamepadSupport.NotifyInput(@event);
        UpdateGamepadHints();

        bool isControllerAction = @event is InputEventAction actionEvent
                                  && HornetGamepadSupport.IsControllerActionName(actionEvent.Action);
        if (@event is InputEventJoypadButton
            || @event is InputEventJoypadMotion
            || isControllerAction)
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
                HandleGamepadDecodedAction(action, pressed, fromControllerAction: isControllerAction);
            }

            return;
        }

        if (@event is not InputEventKey key
            || !key.Pressed
            || key.Echo
            || (key.Keycode != Key.Escape && key.PhysicalKeycode != Key.Escape))
        {
            return;
        }

        if (_closing)
        {
            GetViewport()?.SetInputAsHandled();
            return;
        }

        Close();
        GetViewport()?.SetInputAsHandled();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouseButton
            && mouseButton.ButtonIndex == MouseButton.Left
            && mouseButton.Pressed
            && !_closing)
        {
            Close();
            AcceptEvent();
        }
    }

    /// <summary>由 <see cref="HornetCrestMenu.Open"/> 在节点已挂载并铺满全屏后调用。</summary>
    public void Begin(Player player, bool highlightLockedSlots = false)
    {
        if (_built)
        {
            return;
        }

        _player = player;
        _highlightLockedSlots = highlightLockedSlots;
        _built = true;
        _previousFocus = GetViewport()?.GuiGetFocusOwner();

        HornetCrestRules.RefreshPlayerCrestVisuals(player);
        PlayUiSfx(SilksongAssetPaths.CrestMenuUiOpenSfx);
        RefreshAllData();
        RebuildAllDynamic();
        LayoutAll();
        UpdateGamepadHints();

        if (HornetGamepadSupport.IsGamepadActive)
        {
            FocusPreferredGamepadSlot(preferSelected: false, preferLockedHighlight: highlightLockedSlots);
        }

        Modulate = new Color(1f, 1f, 1f, 0f);
        _openTween = CreateTween();
        _openTween.TweenProperty(this, "modulate:a", 1f, 0.18f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    private void OnOverlayResized()
    {
        if (_built)
        {
            LayoutAll();
        }

    }

    private void RefreshAllData()
    {
        if (_player == null)
        {
            return;
        }

        HornetCrestRules.RefreshPlayerCrestVisuals(_player);
        _crests = _player.Relics.OfType<HornetCrestRelic>().ToList();
        _activeCrest = HornetCrestRules.GetActiveCrest(_player) ?? _crests.FirstOrDefault();
        _vesticrest = _player.GetRelic<HornetVesticrestRelic>() is { IsMelted: false } vesticrest
            ? vesticrest
            : null;
        _activeDefinition = HornetCrestLayoutData.GetDefinition(_activeCrest);
    }

    private void RebuildAllDynamic()
    {
        if (!_built || _player == null)
        {
            return;
        }

        ClearAllSelections(animate: false);
        SetFooterHint(null);
        _hoveredSlot = null;
        _hoveredLibraryItem = null;
        UpdateLocketBadge();
        RebuildCrestCenter();
        RebuildSwitchBar();
        RebuildToolLibrary();
        ShowCrestDefaultDetails();
        LayoutAll();

        if (_pendingRefocusFirstSlot)
        {
            _pendingRefocusFirstSlot = false;
            if (HornetGamepadSupport.IsGamepadActive)
            {
                FocusPreferredGamepadSlot(preferSelected: false, preferLockedHighlight: false);
            }
        }
        else if (_pendingGamepadSlotFocus.HasValue || _pendingGamepadLibraryFocus != null)
        {
            ConsumePendingGamepadFocus();
        }
    }

    private void KillAllTweens()
    {
        KillTween(ref _openTween);
        KillTween(ref _switchTween);
        KillTween(ref _glowTween);
        KillTween(ref _closeTween);
    }

    private static void KillTween(ref Tween? tween)
    {
        if (tween != null && GodotObject.IsInstanceValid(tween))
        {
            tween.Kill();
        }

        tween = null;
    }

    private static void PlayUiSfx(string? path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            HornetCombatAudio.PlaySfxIfExists(path);
        }
    }

    // ---- 本地化与 BBCode 辅助 ----

    private static string Loc(string suffix, string fallback)
    {
        try
        {
            string? text = new LocString(LocTable, LocPrefix + suffix).GetFormattedText();
            return string.IsNullOrEmpty(text) ? fallback : text;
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
            return string.IsNullOrEmpty(text) ? fallback : text;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    /// <summary>将本地化 / 卡牌文本中的 [gold] / [blue] 等自定义颜色标签转换为 Godot RichTextLabel 的 [color]。</summary>
    private static string ToBbcode(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return string.Empty;
        }

        (string Tag, string Hex)[] colors =
        [
            ("gold", "#f0c674"),
            ("blue", "#7ADEEB"),
            ("green", "#7FE08A"),
            ("red", "#EC837A"),
            ("purple", "#C79CFF"),
            ("orange", "#F0A860"),
            ("pink", "#FF9BD2"),
        ];
        string result = raw;
        foreach ((string tag, string hex) in colors)
        {
            result = result.Replace($"[{tag}]", $"[color={hex}]", StringComparison.Ordinal);
            result = result.Replace($"[/{tag}]", "[/color]", StringComparison.Ordinal);
        }

        return result;
    }

    private static string ColorShortName(HornetSlotColor color)
    {
        return color switch
        {
            HornetSlotColor.White => Loc("color_short_white", "白色"),
            HornetSlotColor.Red => Loc("color_short_red", "红色"),
            HornetSlotColor.Blue => Loc("color_short_blue", "蓝色"),
            HornetSlotColor.Yellow => Loc("color_short_yellow", "黄色"),
            _ => color.ToString(),
        };
    }

    private static string ColorEffectText(HornetSlotColor color)
    {
        return color switch
        {
            HornetSlotColor.White => Loc("effect_white", "灵丝消耗 -1（最低 1），能量消耗 -1（最低 0）"),
            HornetSlotColor.Red => Loc("effect_red", "初始弹药 +1，每次洗牌自动装填 1 发"),
            HornetSlotColor.Blue => Loc("effect_blue", "能力牌获得【固有】；技能/攻击牌获得【保留】"),
            HornetSlotColor.Yellow => Loc("effect_yellow", "打出时额外抽 1 张牌"),
            _ => string.Empty,
        };
    }

    private CardModel? ResolveDeckCard(string? cardId)
    {
        if (_player == null || string.IsNullOrEmpty(cardId))
        {
            return null;
        }

        foreach (CardModel card in _player.Deck.Cards)
        {
            if (card != null && string.Equals(card.Id.Entry, cardId, StringComparison.Ordinal))
            {
                return card;
            }
        }

        return null;
    }

    private string GetCrestDescription(HornetCrestRelic crest)
    {
        try
        {
            return ToBbcode(crest.DynamicDescription.GetFormattedText());
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static string GetCardDescription(CardModel? card)
    {
        if (card == null)
        {
            return string.Empty;
        }

        try
        {
            string formatted = card.GetDescriptionForPile(PileType.None);
            if (!string.IsNullOrWhiteSpace(formatted))
            {
                return ToBbcode(formatted);
            }
        }
        catch (Exception)
        {
            // 回退到手写 DynamicVars 填充。
        }

        try
        {
            LocString description = card.Description;
            card.DynamicVars.AddTo(description);
            return ToBbcode(description.GetFormattedText());
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    // ==================== 静态框架 ====================

    private void BuildStaticFrame()
    {
        ColorRect backdrop = new()
        {
            Name = "ObsidianBackdrop",
            Color = HornetCrestLayoutData.BackdropColor,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddFullRect(backdrop);

        TextureRect vignette = new()
        {
            Name = "RadialVignette",
            Texture = CreateRadialVignetteTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddFullRect(vignette);

        _vignetteTop = new TextureRect
        {
            Name = "TopEdgeVignette",
            Texture = CreateEdgeVignetteTexture(top: true),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_vignetteTop);

        _vignetteBottom = new TextureRect
        {
            Name = "BottomEdgeVignette",
            Texture = CreateEdgeVignetteTexture(top: false),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_vignetteBottom);

        _decorationsLayer = new Control
        {
            Name = "BorderDecorations",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddFullRect(_decorationsLayer);

        Texture2D? cornerTexture = HornetCrestLayoutData.LoadTexture(
            SilksongAssetPaths.CrestMenuBorderFleurCornerTexture);
        for (int i = 0; i < _cornerDecorations.Length; i++)
        {
            TextureRect corner = new()
            {
                Name = $"BorderCorner{i}",
                Texture = cornerTexture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore,
                Modulate = new Color(1f, 1f, 1f, 0.72f),
                FlipH = i == 1 || i == 3,
                FlipV = i >= 2,
            };
            _decorationsLayer.AddChild(corner);
            _cornerDecorations[i] = corner;
        }

        _bottomBorderOrnament = new TextureRect
        {
            Name = "BottomBorderOrnament",
            Texture = HornetCrestLayoutData.LoadTexture(SilksongAssetPaths.CrestMenuBorderFleurBottomTexture),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = new Color(1f, 1f, 1f, 0.55f),
        };
        _decorationsLayer.AddChild(_bottomBorderOrnament);

        BuildTopBar();
        BuildLeftPanel();
        BuildCenterPanel();
        BuildRightPanel();
        BuildGamepadHintsBar();

        // 四角雕花绘制在顶栏之上、三栏面板之下，确保顶栏不会压暗角落装饰，也不遮挡面板内容。
        if (_decorationsLayer != null && _topBar != null)
        {
            MoveChild(_decorationsLayer, _topBar.GetIndex() + 1);
        }
    }

    private void BuildTopBar()
    {
        _topBar = new Control
        {
            Name = "TopBar",
            MouseFilter = MouseFilterEnum.Stop,
        };
        AddChild(_topBar);

        Panel backdrop = new()
        {
            Name = "TopBarBackdrop",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        StyleBoxFlat backdropStyle = new()
        {
            BgColor = new Color(0.022f, 0.025f, 0.040f, 0.72f),
            BorderColor = new Color(0.72f, 0.68f, 0.58f, 0.24f),
            BorderWidthBottom = 1,
        };
        backdrop.AddThemeStyleboxOverride("panel", backdropStyle);
        _topBar.AddChild(backdrop);
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _topBorderOrnament = new TextureRect
        {
            Name = "TopFleurOrnament",
            Texture = HornetCrestLayoutData.LoadTexture(SilksongAssetPaths.CrestMenuBorderFleurTopTexture),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = new Color(1f, 1f, 1f, 0.58f),
        };
        _topBar.AddChild(_topBorderOrnament);

        _titleLabel = CreateLabel(
            Loc("overlay_title", "纹章与织入"),
            30,
            HornetCrestLayoutData.ParchmentTextColor,
            8,
            HorizontalAlignment.Center);
        _titleLabel.Name = "OverlayTitle";
        _titleLabel.VerticalAlignment = VerticalAlignment.Center;
        _topBar.AddChild(_titleLabel);

        _locketIcon = new TextureRect
        {
            Name = "MemoryLocketIcon",
            Texture = HornetCrestLayoutData.LoadTexture(
                SilksongAssetPaths.RelicTexture("silksong_mod_relic_hornet_memory_locket")),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _topBar.AddChild(_locketIcon);

        _locketCountLabel = CreateLabel("×0", 20, HornetCrestLayoutData.ParchmentTextColor, 5, HorizontalAlignment.Left);
        _locketCountLabel.Name = "MemoryLocketCount";
        _locketCountLabel.VerticalAlignment = VerticalAlignment.Center;
        _topBar.AddChild(_locketCountLabel);

        _closeButton = new Button
        {
            Name = "CloseButton",
            Text = "×",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = Loc("close_hint", "关闭（Esc）"),
        };
        StyleButton(_closeButton, new Color(0.08f, 0.085f, 0.12f, 0.86f), new Color(1f, 1f, 1f, 0.1f), 34, "font_color", new Color(0.9f, 0.88f, 0.8f, 1f));
        _closeButton.AddThemeFontSizeOverride("font_size", 26);
        _closeButton.Pressed += Close;
        _closeButton.MouseEntered += () => PlayUiSfx(SilksongAssetPaths.CrestMenuUiChangeSelectionSfx);
        _topBar.AddChild(_closeButton);
    }

    private void BuildLeftPanel()
    {
        _leftPanel = CreatePanelContainer("LeftPanel", new Color(0.050f, 0.055f, 0.080f, 0.72f));
        AddChild(_leftPanel);

        VBoxContainer content = CreateVBox(10);
        content.Name = "LeftContent";
        _leftPanel.AddChild(content);

        Label title = CreateLabel(Loc("left_library_title", "工具库"), 24, HornetCrestLayoutData.GoldAccentColor, 5);
        content.AddChild(title);
        content.AddChild(CreateDivider());

        _toolLibraryScroll = new ScrollContainer
        {
            Name = "ToolLibraryScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Pass,
        };
        content.AddChild(_toolLibraryScroll);

        _toolLibrarySections = CreateVBox(14);
        _toolLibrarySections.Name = "ToolLibrarySections";
        _toolLibrarySections.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _toolLibrarySections.SizeFlagsVertical = SizeFlags.ExpandFill;
        _toolLibraryScroll.AddChild(_toolLibrarySections);

        _leftHintLabel = CreateWrappedLabel(
            Loc("left_library_hint", "点击卡牌自动织入或卸下；先选槽位再点同色卡牌可指定织入。"),
            12,
            HornetCrestLayoutData.DimTextColor,
            3);
        _leftHintLabel.Name = "LeftLibraryHint";
        content.AddChild(_leftHintLabel);
    }

    private void BuildCenterPanel()
    {
        _centerPanel = new Control
        {
            Name = "CenterPanel",
            MouseFilter = MouseFilterEnum.Stop,
        };
        AddChild(_centerPanel);

        _stageArea = new Control
        {
            Name = "CrestStageArea",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _centerPanel.AddChild(_stageArea);

        _crestGroup = new Control
        {
            Name = "CrestGroup",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _stageArea.AddChild(_crestGroup);

        _crestGlow = new TextureRect
        {
            Name = "CrestGlow",
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Modulate = new Color(1f, 1f, 1f, 0f),
            Visible = false,
            Material = new CanvasItemMaterial
            {
                BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
            },
        };
        _crestGroup.AddChild(_crestGlow);

        _crestTexture = new TextureRect
        {
            Name = "CrestTexture",
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Modulate = Colors.White,
        };
        _crestGroup.AddChild(_crestTexture);

        _slotsLayer = new Control
        {
            Name = "CrestSlotsLayer",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _crestGroup.AddChild(_slotsLayer);

        _vestiColumn = new Control
        {
            Name = "VesticrestColumn",
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _stageArea.AddChild(_vestiColumn);

        _switchBar = new Panel
        {
            Name = "CrestSwitchBar",
            MouseFilter = MouseFilterEnum.Stop,
        };
        _switchBar.AddThemeStyleboxOverride("panel", CreateSwitchBarStyle());
        _centerPanel.AddChild(_switchBar);

        _prevCrestButton = CreateArrowButton("PrevCrestButton", "<");
        _prevCrestButton.Pressed += OnPrevCrestPressed;
        _switchBar.AddChild(_prevCrestButton);

        _nextCrestButton = CreateArrowButton("NextCrestButton", ">");
        _nextCrestButton.Pressed += OnNextCrestPressed;
        _switchBar.AddChild(_nextCrestButton);

        _crestTabsRow = new HBoxContainer
        {
            Name = "CrestTabsRow",
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _crestTabsRow.AddThemeConstantOverride("separation", 6);
        _switchBar.AddChild(_crestTabsRow);
    }

    private void BuildGamepadHintsBar()
    {
        _gamepadHintsBar = new PanelContainer
        {
            Name = "GamepadHintsBar",
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        StyleBoxFlat barStyle = new()
        {
            BgColor = new Color(0.024f, 0.028f, 0.044f, 0.78f),
            BorderColor = new Color(0.72f, 0.68f, 0.58f, 0.30f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 10f,
            ContentMarginRight = 10f,
            ContentMarginTop = 2f,
            ContentMarginBottom = 2f,
        };
        _gamepadHintsBar.AddThemeStyleboxOverride("panel", barStyle);

        _gamepadHintsLabel = CreateLabel(
            string.Empty,
            15,
            HornetCrestLayoutData.ParchmentTextColor,
            4,
            HorizontalAlignment.Center);
        _gamepadHintsLabel.Name = "GamepadHintsLabel";
        _gamepadHintsLabel.VerticalAlignment = VerticalAlignment.Center;
        _gamepadHintsLabel.ClipText = true;
        _gamepadHintsLabel.MouseFilter = MouseFilterEnum.Ignore;
        _gamepadHintsBar.AddChild(_gamepadHintsLabel);
        AddChild(_gamepadHintsBar);
    }

    private void BuildRightPanel()
    {
        _rightPanel = CreatePanelContainer("RightPanel", new Color(0.050f, 0.055f, 0.080f, 0.72f));
        AddChild(_rightPanel);

        _detailScroll = new ScrollContainer
        {
            Name = "DetailScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Pass,
        };
        VBoxContainer rightRoot = CreateVBox(8);
        rightRoot.Name = "RightRoot";
        _rightPanel.AddChild(rightRoot);
        rightRoot.AddChild(_detailScroll);

        VBoxContainer content = CreateVBox(10);
        content.Name = "DetailContent";
        content.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _detailScroll.AddChild(content);

        _detailTitleLabel = CreateWrappedLabel(string.Empty, 25, HornetCrestLayoutData.GoldAccentColor, 5);
        _detailTitleLabel.Name = "DetailTitle";
        content.AddChild(_detailTitleLabel);

        _detailDivider = CreateDivider();
        _detailDivider.Name = "DetailDivider";
        content.AddChild(_detailDivider);

        _detailBody = new RichTextLabel
        {
            Name = "DetailBody",
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            SelectionEnabled = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0f, 12f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _detailBody.AddThemeColorOverride("default_color", HornetCrestLayoutData.ParchmentTextColor);
        _detailBody.AddThemeFontSizeOverride("normal_font_size", 17);
        _detailBody.AddThemeFontSizeOverride("bold_font_size", 18);
        content.AddChild(_detailBody);

        _detailFooterHint = CreateWrappedLabel(string.Empty, 13, HornetCrestLayoutData.GoldAccentColor, 3);
        _detailFooterHint.Name = "DetailFooterHint";
        _detailFooterHint.Visible = false;
        rightRoot.AddChild(_detailFooterHint);
    }

    private static StyleBoxFlat CreatePanelStyle(Color backgroundColor, Color borderColor)
    {
        return new StyleBoxFlat
        {
            BgColor = backgroundColor,
            BorderColor = borderColor,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 18,
            ContentMarginRight = 18,
            ContentMarginTop = 16,
            ContentMarginBottom = 16,
        };
    }

    private static StyleBoxFlat CreateSwitchBarStyle()
    {
        return new StyleBoxFlat
        {
            BgColor = new Color(0.024f, 0.028f, 0.044f, 0.78f),
            BorderColor = new Color(0.72f, 0.68f, 0.58f, 0.24f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 4,
            ContentMarginBottom = 4,
        };
    }

    private static PanelContainer CreatePanelContainer(string name, Color backgroundColor)
    {
        PanelContainer panel = new()
        {
            Name = name,
            MouseFilter = MouseFilterEnum.Stop,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        panel.AddThemeStyleboxOverride(
            "panel",
            CreatePanelStyle(backgroundColor, new Color(0.76f, 0.72f, 0.58f, 0.30f)));
        return panel;
    }

    private static VBoxContainer CreateVBox(int separation)
    {
        VBoxContainer box = new();
        box.AddThemeConstantOverride("separation", separation);
        box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        box.SizeFlagsVertical = SizeFlags.ExpandFill;
        return box;
    }

    private static Label CreateLabel(
        string text,
        int fontSize,
        Color color,
        int outlineSize,
        HorizontalAlignment alignment = HorizontalAlignment.Left)
    {
        Label label = new()
        {
            Text = text,
            HorizontalAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        label.AddThemeColorOverride(ThemeConstants.Label.FontColor, color);
        label.AddThemeColorOverride(ThemeConstants.Label.FontOutlineColor, Colors.Black);
        label.AddThemeFontSizeOverride(ThemeConstants.Label.FontSize, fontSize);
        label.AddThemeConstantOverride(ThemeConstants.Label.OutlineSize, outlineSize);
        return label;
    }

    private static Label CreateWrappedLabel(string text, int fontSize, Color color, int outlineSize)
    {
        Label label = CreateLabel(text, fontSize, color, outlineSize);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return label;
    }

    private static TextureRect CreateDivider()
    {
        return new TextureRect
        {
            Texture = HornetCrestLayoutData.LoadTexture(SilksongAssetPaths.CrestMenuHorizontalDividerTexture),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(0f, 24f),
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = new Color(1f, 1f, 1f, 0.58f),
        };
    }

    private static void StyleButton(
        Button button,
        Color baseColor,
        Color hoverColor,
        int radius,
        string fontColorThemeName,
        Color fontColor)
    {
        button.AddThemeStyleboxOverride("normal", CreateButtonStyleBox(baseColor, new Color(1f, 1f, 1f, 0.22f), radius));
        button.AddThemeStyleboxOverride("hover", CreateButtonStyleBox(hoverColor, new Color(0.94f, 0.89f, 0.76f, 0.75f), radius, mergeWith: baseColor));
        button.AddThemeStyleboxOverride("pressed", CreateButtonStyleBox(new Color(0.95f, 0.9f, 0.78f, 0.24f), new Color(1f, 0.95f, 0.82f, 0.9f), radius));
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        button.AddThemeStyleboxOverride("disabled", CreateButtonStyleBox(new Color(0.08f, 0.08f, 0.1f, 0.35f), new Color(0.5f, 0.5f, 0.54f, 0.25f), radius));
        button.AddThemeColorOverride("font_color", fontColor);
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        button.AddThemeColorOverride("font_pressed_color", Colors.White);
        button.AddThemeColorOverride("font_disabled_color", new Color(0.55f, 0.55f, 0.58f, 0.55f));
    }

    private static StyleBoxFlat CreateButtonStyleBox(
        Color bgColor,
        Color borderColor,
        int radius,
        Color? mergeWith = null)
    {
        Color finalBg = bgColor;
        if (mergeWith.HasValue)
        {
            finalBg = new Color(
                Mathf.Lerp(mergeWith.Value.R, bgColor.R, 0.6f),
                Mathf.Lerp(mergeWith.Value.G, bgColor.G, 0.6f),
                Mathf.Lerp(mergeWith.Value.B, bgColor.B, 0.6f),
                Mathf.Lerp(mergeWith.Value.A, bgColor.A, 0.6f));
        }

        return new StyleBoxFlat
        {
            BgColor = finalBg,
            BorderColor = borderColor,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 4,
            ContentMarginBottom = 4,
        };
    }

    private static Button CreateArrowButton(string name, string text)
    {
        Button button = new()
        {
            Name = name,
            Text = text,
            Alignment = HorizontalAlignment.Center,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        StyleButton(button, new Color(0.09f, 0.10f, 0.14f, 0.85f), new Color(0.25f, 0.24f, 0.20f, 0.92f), 6, "font_color", HornetCrestLayoutData.GoldAccentColor);
        button.AddThemeFontSizeOverride("font_size", 24);
        button.MouseEntered += () => PlayUiSfx(SilksongAssetPaths.CrestMenuUiChangeSelectionSfx);
        return button;
    }

    private static GradientTexture2D CreateRadialVignetteTexture()
    {
        Gradient gradient = new();
        gradient.SetColor(0, new Color(0f, 0f, 0.012f, 0f));
        gradient.SetColor(1, new Color(0f, 0f, 0.012f, 0.88f));
        gradient.AddPoint(0.55f, new Color(0f, 0f, 0.012f, 0f));
        gradient.AddPoint(0.82f, new Color(0f, 0f, 0.012f, 0.42f));
        return new GradientTexture2D
        {
            Gradient = gradient,
            Width = 512,
            Height = 512,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1f, 0.5f),
        };
    }

    private static GradientTexture2D CreateEdgeVignetteTexture(bool top)
    {
        Gradient gradient = new();
        Color dark = new(0f, 0f, 0.01f, 0.62f);
        Color clear = new(0f, 0f, 0.01f, 0f);
        gradient.SetColor(0, top ? dark : clear);
        gradient.SetColor(1, top ? clear : dark);
        return new GradientTexture2D
        {
            Gradient = gradient,
            Width = 16,
            Height = 256,
            Fill = GradientTexture2D.FillEnum.Linear,
            FillFrom = new Vector2(0.5f, 0f),
            FillTo = new Vector2(0.5f, 1f),
        };
    }

    private void AddFullRect(Control child)
    {
        AddChild(child);
        child.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    // ==================== 动态内容重建 ====================

    private int GetLocketCount()
    {
        return _player?.GetRelic<HornetMemoryLocketRelic>() is { } locket
            ? Math.Max(0, locket.StoredCount)
            : 0;
    }

    private void UpdateLocketBadge()
    {
        int count = GetLocketCount();
        if (_locketCountLabel != null)
        {
            _locketCountLabel.Text = $"×{count}";
            _locketCountLabel.Modulate = new Color(1f, 1f, 1f, count > 0 ? 1f : 0.52f);
        }

        if (_locketIcon != null)
        {
            _locketIcon.Modulate = new Color(1f, 1f, 1f, count > 0 ? 1f : 0.55f);
        }

        foreach ((HornetCrestSlotNode node, HornetCrestSlotSpec _) in _mainSlots)
        {
            if (node != null && GodotObject.IsInstanceValid(node))
            {
                node.SetLocketCount(count);
            }
        }

        if (_universalBlueSlot != null && GodotObject.IsInstanceValid(_universalBlueSlot))
        {
            _universalBlueSlot.SetLocketCount(count);
        }

        if (_universalYellowSlot != null && GodotObject.IsInstanceValid(_universalYellowSlot))
        {
            _universalYellowSlot.SetLocketCount(count);
        }
    }

    private void RebuildCrestCenter()
    {
        if (_slotsLayer == null)
        {
            return;
        }

        _hoveredSlot = null;
        _selectedSlot = null;
        _mainSlots.Clear();
        _universalBlueSlot = null;
        _universalYellowSlot = null;
        ClearChildren(_slotsLayer);
        ClearChildren(_vestiColumn);

        if (_crestGlow != null)
        {
            _crestGlow.Visible = false;
            _crestGlow.Modulate = new Color(1f, 1f, 1f, 0f);
        }

        if (_crestTexture != null)
        {
            _crestTexture.Texture = _activeDefinition != null
                ? HornetCrestLayoutData.LoadTexture(_activeDefinition.TexturePath)
                : null;
            _crestTexture.Visible = _activeCrest != null && _crestTexture.Texture != null;
            _crestTexture.Modulate = Colors.White;
        }

        if (_activeCrest != null && _activeDefinition != null)
        {
            foreach (HornetCrestSlotSpec spec in _activeDefinition.Slots)
            {
                bool locked = spec.SlotIndex >= _activeCrest.GetUnlockedCount(spec.Color);
                string? cardId = locked ? null : _activeCrest.GetEquippedCardId(spec.Color, spec.SlotIndex);
                HornetCrestSlotNode node = CreateSlotNode(
                    spec.Color,
                    spec.SlotIndex,
                    locked,
                    universal: false,
                    cardId,
                    _slotsLayer);
                _mainSlots.Add((node, spec));
            }
        }

        if (_vesticrest != null && _vestiColumn != null)
        {
            _vestiColumn.Visible = true;
            BuildVesticrestColumn();
        }
        else if (_vestiColumn != null)
        {
            _vestiColumn.Visible = false;
        }
    }

    private void BuildVesticrestColumn()
    {
        if (_vestiColumn == null || _vesticrest == null)
        {
            return;
        }

        // 自上而下层级：top 拱门包覆蓝槽 -> mid 连接饰置于蓝/黄槽之间 -> 黄槽位于 mid 弧腹正下方 -> bot 尾饰与标签。
        AddVestiOrnament(SilksongAssetPaths.CrestMenuExtraSocketTopTexture, new Vector2(2f, 13f), new Vector2(148f, 133f), 1f);

        _universalBlueSlot = CreateSlotNode(
            HornetSlotColor.Blue,
            0,
            locked: false,
            universal: true,
            _vesticrest.GetEquippedCardId(HornetSlotColor.Blue),
            _vestiColumn);
        PlaceVestiSlot(_universalBlueSlot, new Vector2(14f, 92f), new Vector2(123f, 123f));

        AddVestiOrnament(SilksongAssetPaths.CrestMenuExtraSocketMidTexture, new Vector2(1f, 187f), new Vector2(149f, 114f), 0.92f);

        _universalYellowSlot = CreateSlotNode(
            HornetSlotColor.Yellow,
            0,
            locked: false,
            universal: true,
            _vesticrest.GetEquippedCardId(HornetSlotColor.Yellow),
            _vestiColumn);
        PlaceVestiSlot(_universalYellowSlot, new Vector2(16f, 236f), new Vector2(123f, 123f));

        AddVestiOrnament(SilksongAssetPaths.CrestMenuExtraSocketBotTexture, new Vector2(36f, 351f), new Vector2(79f, 39f), 0.95f);
        _vestiLabel = CreateLabel(
            Loc("vesticrest_arch_title", "蜕形纹章"),
            12,
            new Color(0.72f, 0.85f, 0.95f, 0.88f),
            3,
            HorizontalAlignment.Center);
        _vestiLabel.Name = "VesticrestLabel";
        _vestiLabel.Position = new Vector2(0f, 396f);
        _vestiLabel.Size = new Vector2(HornetCrestLayoutData.VesticrestBaseWidth, 24f);
        _vestiColumn.AddChild(_vestiLabel);
    }

    private void AddVestiOrnament(string path, Vector2 position, Vector2 size, float alpha)
    {
        if (_vestiColumn == null)
        {
            return;
        }

        TextureRect ornament = new()
        {
            Texture = HornetCrestLayoutData.LoadTexture(path),
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Position = position,
            Size = size,
            Modulate = new Color(1f, 1f, 1f, alpha),
        };
        _vestiColumn.AddChild(ornament);
    }

    private static void PlaceVestiSlot(HornetCrestSlotNode? node, Vector2 position, Vector2 size)
    {
        if (node == null || !GodotObject.IsInstanceValid(node))
        {
            return;
        }

        node.Position = position;
        node.Size = size;
    }

    private HornetCrestSlotNode CreateSlotNode(
        HornetSlotColor color,
        int slotIndex,
        bool locked,
        bool universal,
        string? cardId,
        Node parent)
    {
        CardModel? card = ResolveDeckCard(cardId);
        Texture2D? portrait = null;
        if (card != null && !locked)
        {
            try
            {
                portrait = HornetCrestLayoutData.LoadTexture(card.PortraitPath);
            }
            catch (Exception)
            {
                portrait = null;
            }
        }

        HornetCrestSlotNode node = new();
        node.Setup(color, slotIndex, locked, universal, cardId, card?.Title, portrait);
        node.SetLocketCount(GetLocketCount());
        node.SetLockedHighlight(_highlightLockedSlots && locked);
        node.SlotClicked += OnSlotClicked;
        node.SlotHovered += OnSlotHovered;
        node.SlotUnhovered += OnSlotUnhovered;
        node.LockedUnlockDenied += OnLockedUnlockDenied;
        node.SlotUnequipRequested += OnSlotUnequipRequested;
        node.UnlockHoldStarted += OnUnlockHoldStarted;
        node.UnlockHoldCancelled += OnUnlockHoldCancelled;
        node.UnlockHoldCompleted += OnUnlockHoldCompleted;
        parent.AddChild(node);
        return node;
    }

    private static void ClearChildren(Node? parent)
    {
        if (parent == null || !GodotObject.IsInstanceValid(parent))
        {
            return;
        }

        foreach (Node child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    private void RebuildSwitchBar()
    {
        if (_crestTabsRow == null)
        {
            return;
        }

        ClearChildren(_crestTabsRow);
        _crestTabs.Clear();

        foreach (HornetCrestRelic crest in _crests)
        {
            HornetCrestRelic capturedCrest = crest;
            Button button = new()
            {
                Name = $"CrestTab_{crest.Id.Entry}",
                Text = string.Empty,
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                Flat = false,
            };
            StyleButton(
                button,
                new Color(0.06f, 0.065f, 0.09f, 0.35f),
                new Color(0.22f, 0.20f, 0.17f, 0.55f),
                8,
                "font_color",
                Colors.White);
            button.Pressed += () => OnCrestTabPressed(capturedCrest);
            button.MouseEntered += () => PlayUiSfx(SilksongAssetPaths.CrestMenuUiChangeSelectionSfx);

            TextureRect glow = new()
            {
                Name = "Glow",
                MouseFilter = MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Material = new CanvasItemMaterial
                {
                    BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
                },
                Modulate = new Color(1f, 1f, 1f, 0f),
                Visible = false,
            };
            button.AddChild(glow);

            TextureRect icon = new()
            {
                Name = "Icon",
                MouseFilter = MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            };
            button.AddChild(icon);

            _crestTabsRow.AddChild(button);
            _crestTabs.Add(new CrestTabEntry
            {
                Crest = crest,
                Button = button,
                Glow = glow,
                Icon = icon,
            });
        }

        UpdateCrestTabStates();
    }

    private void UpdateCrestTabStates()
    {
        if (_prevCrestButton != null)
        {
            _prevCrestButton.Disabled = _crests.Count <= 1;
        }

        if (_nextCrestButton != null)
        {
            _nextCrestButton.Disabled = _crests.Count <= 1;
        }

        foreach (CrestTabEntry entry in _crestTabs)
        {
            bool active = _activeCrest != null
                          && string.Equals(entry.Crest.Id.Entry, _activeCrest.Id.Entry, StringComparison.Ordinal);
            entry.IsActive = active;
            HornetCrestDefinition? definition = HornetCrestLayoutData.GetDefinition(entry.Crest);
            Texture2D? iconTexture = definition != null
                ? HornetCrestLayoutData.LoadTexture(definition.TexturePath)
                : null;
            Texture2D? glowTexture = definition != null && !string.IsNullOrEmpty(definition.GlowTexturePath)
                ? HornetCrestLayoutData.LoadTexture(definition.GlowTexturePath)
                : null;
            bool showGlowOnly = active && glowTexture != null;
            entry.Icon.Texture = iconTexture;
            entry.Icon.Visible = !showGlowOnly;
            entry.Icon.Modulate = active
                ? Colors.White
                : new Color(0.60f, 0.60f, 0.64f, 0.78f);

            entry.Glow.Texture = glowTexture ?? iconTexture;
            entry.Glow.Visible = showGlowOnly;
            entry.Glow.Modulate = showGlowOnly
                ? Colors.White
                : Colors.Transparent;
        }
    }

    private void RebuildToolLibrary()
    {
        if (_toolLibrarySections == null || _player == null)
        {
            return;
        }

        KillSectionTweens();
        ClearChildren(_toolLibrarySections);
        _colorSections.Clear();
        _libraryItems.Clear();
        _hoveredLibraryItem = null;

        foreach (HornetSlotColor color in HornetCrestRules.SlotColors)
        {
            List<DeckCardGroup> groups = GetDeckCardGroups(color);
            int wovenKinds = 0;
            foreach (DeckCardGroup group in groups)
            {
                if (IsCardWoven(group.CardId, color))
                {
                    wovenKinds++;
                }
            }

            Color slotColor = HornetCrestLayoutData.GetSlotColor(color);
            VBoxContainer sectionRoot = new()
            {
                Name = $"LibrarySection_{color}",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            sectionRoot.AddThemeConstantOverride("separation", 6);

            HBoxContainer header = new()
            {
                Name = "SectionHeader",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            header.AddThemeConstantOverride("separation", 8);

            string titleText = Loc(
                "library_section_" + color.ToString().ToLowerInvariant(),
                color switch
                {
                    HornetSlotColor.White => "白 · 灵丝技能",
                    HornetSlotColor.Red => "红 · 红色工具",
                    HornetSlotColor.Blue => "蓝 · 蓝色工具",
                    _ => "黄 · 黄色工具",
                });
            Label titleLabel = CreateLabel(titleText, 16, slotColor, 4);
            titleLabel.Name = "SectionTitle";
            header.AddChild(titleLabel);

            string countText = LocFormat(
                "library_section_count_format",
                $"已织入 {wovenKinds}/{groups.Count}",
                ("Woven", wovenKinds),
                ("Total", groups.Count));
            Label countLabel = CreateLabel(countText, 13, HornetCrestLayoutData.DimTextColor, 3, HorizontalAlignment.Right);
            countLabel.Name = "SectionCount";
            countLabel.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            header.AddChild(countLabel);
            sectionRoot.AddChild(header);

            ColorRect thinBar = new()
            {
                Name = "ColorTitleBar",
                Color = new Color(slotColor.R, slotColor.G, slotColor.B, 0.62f),
                CustomMinimumSize = new Vector2(0f, 2f),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            sectionRoot.AddChild(thinBar);

            GridContainer grid = new()
            {
                Name = $"LibraryGrid_{color}",
                Columns = 3,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            grid.AddThemeConstantOverride("h_separation", 8);
            grid.AddThemeConstantOverride("v_separation", 10);

            List<HornetToolLibraryItem> items = [];
            if (groups.Count == 0)
            {
                grid.AddChild(CreateWrappedLabel(
                    Loc("library_section_empty", "牌组中暂无该颜色卡牌"),
                    13,
                    HornetCrestLayoutData.DimTextColor,
                    3));
            }
            else
            {
                foreach (DeckCardGroup group in groups)
                {
                    Texture2D? portrait = null;
                    try
                    {
                        portrait = HornetCrestLayoutData.LoadTexture(group.Card.PortraitPath);
                    }
                    catch (Exception)
                    {
                        portrait = null;
                    }

                    bool woven = IsCardWoven(group.CardId, color);
                    HornetToolLibraryItem item = new();
                    item.Setup(color, group.CardId, group.Title, group.Count, woven, portrait);
                    item.SetCardWidth(84f);
                    item.ItemClicked += OnLibraryItemClicked;
                    item.ItemHovered += OnLibraryItemHovered;
                    item.ItemUnhovered += OnLibraryItemUnhovered;
                    grid.AddChild(item);
                    items.Add(item);
                    _libraryItems.Add(item);
                }
            }

            sectionRoot.AddChild(grid);
            _toolLibrarySections.AddChild(sectionRoot);
            _colorSections[color] = new ColorSectionView
            {
                Color = color,
                Root = sectionRoot,
                Grid = grid,
                CountLabel = countLabel,
                Items = items,
            };
            _sectionTweens[color] = null;
            sectionRoot.Modulate = Colors.White;
        }

        LayoutToolLibrary(_leftPanel?.Size.X ?? 300f);
    }

    private void LayoutToolLibrary(float leftPanelWidth)
    {
        if (_toolLibrarySections == null || _colorSections.Count == 0)
        {
            return;
        }

        float availableWidth = Mathf.Max(110f, leftPanelWidth - 36f - 14f);
        int columns = Mathf.Clamp(Mathf.FloorToInt((availableWidth + 8f) / 92f), 3, 4);
        float itemWidth = Mathf.Clamp(
            (availableWidth - 8f * (columns - 1)) / columns,
            52f,
            86f);

        foreach (ColorSectionView section in _colorSections.Values)
        {
            if (section.Grid != null && GodotObject.IsInstanceValid(section.Grid))
            {
                section.Grid.Columns = columns;
            }

            foreach (HornetToolLibraryItem item in section.Items)
            {
                if (item != null && GodotObject.IsInstanceValid(item))
                {
                    item.SetCardWidth(itemWidth);
                }
            }
        }
    }

    private List<DeckCardGroup> GetDeckCardGroups(HornetSlotColor color)
    {
        List<DeckCardGroup> result = [];
        Dictionary<string, int> indexById = new(StringComparer.Ordinal);
        if (_player == null)
        {
            return result;
        }

        foreach (CardModel card in _player.Deck.Cards)
        {
            if (card == null || !HornetCrestRules.IsCardColor(card, color))
            {
                continue;
            }

            string cardId = card.Id.Entry;
            if (indexById.TryGetValue(cardId, out int existingIndex))
            {
                DeckCardGroup entry = result[existingIndex];
                result[existingIndex] = new DeckCardGroup(entry.Card, entry.CardId, entry.Title, entry.Count + 1);
            }
            else
            {
                indexById[cardId] = result.Count;
                result.Add(new DeckCardGroup(card, cardId, card.Title, 1));
            }
        }

        return result;
    }

    private bool IsCardWoven(string cardId, HornetSlotColor color)
    {
        return _player != null && HornetCrestRules.IsModelWovenInColor(_player, color, cardId);
    }

    private bool TryFindWovenLocation(string cardId, out WovenSlotLocation location)
    {
        location = default;
        if (_player == null || string.IsNullOrEmpty(cardId))
        {
            return false;
        }

        if (_activeCrest != null)
        {
            foreach (HornetSlotColor color in HornetCrestRules.SlotColors)
            {
                int unlocked = _activeCrest.GetUnlockedCount(color);
                for (int slot = 0; slot < unlocked; slot++)
                {
                    if (string.Equals(_activeCrest.GetEquippedCardId(color, slot), cardId, StringComparison.Ordinal))
                    {
                        location = new WovenSlotLocation(false, color, slot);
                        return true;
                    }
                }
            }
        }

        if (_vesticrest != null)
        {
            foreach (HornetSlotColor color in new[] { HornetSlotColor.Blue, HornetSlotColor.Yellow })
            {
                if (string.Equals(_vesticrest.GetEquippedCardId(color), cardId, StringComparison.Ordinal))
                {
                    location = new WovenSlotLocation(true, color, 0);
                    return true;
                }
            }
        }

        return false;
    }

    private bool TryFindFirstEmptySlot(HornetSlotColor color, out WovenSlotLocation location)
    {
        location = default;
        if (_activeCrest != null)
        {
            int unlocked = _activeCrest.GetUnlockedCount(color);
            for (int slot = 0; slot < unlocked; slot++)
            {
                if (string.IsNullOrEmpty(_activeCrest.GetEquippedCardId(color, slot)))
                {
                    location = new WovenSlotLocation(false, color, slot);
                    return true;
                }
            }
        }

        if (color is HornetSlotColor.Blue or HornetSlotColor.Yellow
            && _vesticrest != null
            && string.IsNullOrEmpty(_vesticrest.GetEquippedCardId(color)))
        {
            location = new WovenSlotLocation(true, color, 0);
            return true;
        }

        return false;
    }

    private void KillSectionTweens()
    {
        foreach (HornetSlotColor color in HornetCrestRules.SlotColors)
        {
            if (_sectionTweens.TryGetValue(color, out Tween? tween)
                && tween != null
                && GodotObject.IsInstanceValid(tween))
            {
                tween.Kill();
            }
        }

        _sectionTweens.Clear();
    }

    // ==================== 响应式布局 ====================

    private void LayoutAll()
    {
        if (!_built || _player == null || Size.X <= 8f || Size.Y <= 8f)
        {
            return;
        }

        float width = Size.X;
        float height = Size.Y;
        float topHeight = Mathf.Clamp(height * 0.078f, TopBarMinHeight, TopBarMaxHeight);
        LayoutDecorations(width, height);

        if (_topBar != null)
        {
            _topBar.Position = Vector2.Zero;
            _topBar.Size = new Vector2(width, topHeight);
        }

        LayoutTopBar(width, topHeight);

        float marginX = Mathf.Clamp(width * 0.024f, ScreenMarginMin, ScreenMarginMax);
        float gap = Mathf.Clamp(width * 0.015f, ColumnGapMin, ColumnGapMax);
        float mainTop = topHeight + 8f;
        float mainHeight = Mathf.Max(220f, height - mainTop - 12f - GamepadHintsReserveHeight);
        float usableWidth = Mathf.Max(240f, width - marginX * 2f - gap * 2f);
        float leftWidth = usableWidth * 0.28f;
        float centerWidth = usableWidth * 0.44f;
        float rightWidth = usableWidth * 0.28f;
        float centerX = marginX + leftWidth + gap;
        float rightX = centerX + centerWidth + gap;

        if (_leftPanel != null)
        {
            _leftPanel.Position = new Vector2(marginX, mainTop);
            _leftPanel.Size = new Vector2(leftWidth, mainHeight);
        }

        LayoutToolLibrary(leftWidth);

        if (_centerPanel != null)
        {
            _centerPanel.Position = new Vector2(centerX, mainTop);
            _centerPanel.Size = new Vector2(centerWidth, mainHeight);
        }

        if (_rightPanel != null)
        {
            _rightPanel.Position = new Vector2(rightX, mainTop);
            _rightPanel.Size = new Vector2(rightWidth, mainHeight);
        }

        if (_centerPanel != null)
        {
            float switchHeight = Mathf.Clamp(mainHeight * 0.16f, SwitchBarMinHeight, SwitchBarMaxHeight);
            float stageHeight = Mathf.Max(160f, mainHeight - switchHeight);
            if (_stageArea != null)
            {
                _stageArea.Position = Vector2.Zero;
                _stageArea.Size = new Vector2(centerWidth, stageHeight);
            }

            if (_switchBar != null)
            {
                _switchBar.Position = new Vector2(0f, stageHeight);
                _switchBar.Size = new Vector2(centerWidth, switchHeight);
            }

            LayoutCrestStage(centerWidth, stageHeight);
            LayoutSwitchBar(centerWidth, switchHeight);
        }

        if (_gamepadHintsBar != null && GodotObject.IsInstanceValid(_gamepadHintsBar))
        {
            _gamepadHintsBar.Position = new Vector2(marginX, height - 10f - GamepadHintsHeight);
            _gamepadHintsBar.Size = new Vector2(
                Mathf.Max(120f, width - marginX * 2f),
                GamepadHintsHeight);
        }
    }

    private void LayoutDecorations(float width, float height)
    {
        if (_vignetteTop != null)
        {
            float vh = height * 0.24f;
            _vignetteTop.Position = Vector2.Zero;
            _vignetteTop.Size = new Vector2(width, vh);
        }

        if (_vignetteBottom != null)
        {
            float vh = height * 0.24f;
            _vignetteBottom.Position = new Vector2(0f, height - vh);
            _vignetteBottom.Size = new Vector2(width, vh);
        }

        float cornerSize = Mathf.Clamp(Mathf.Min(width, height) * 0.115f, 72f, 146f);
        Vector2[] positions =
        [
            new Vector2(10f, 8f),
            new Vector2(width - cornerSize - 10f, 8f),
            new Vector2(10f, height - cornerSize - 8f),
            new Vector2(width - cornerSize - 10f, height - cornerSize - 8f),
        ];
        for (int i = 0; i < _cornerDecorations.Length; i++)
        {
            TextureRect? corner = _cornerDecorations[i];
            if (corner == null)
            {
                continue;
            }

            corner.Position = positions[i];
            corner.Size = new Vector2(cornerSize, cornerSize);
        }

        if (_bottomBorderOrnament != null)
        {
            float bw = Mathf.Clamp(width * 0.27f, 240f, 540f);
            float bh = bw * (72f / 764f);
            _bottomBorderOrnament.Size = new Vector2(bw, bh);
            _bottomBorderOrnament.Position = new Vector2((width - bw) * 0.5f, height - bh - 2f);
        }
    }

    private void LayoutTopBar(float width, float height)
    {
        float margin = Mathf.Clamp(width * 0.025f, 12f, 42f);
        if (_titleLabel != null)
        {
            _titleLabel.Position = Vector2.Zero;
            _titleLabel.Size = new Vector2(width, height);
        }

        if (_topBorderOrnament != null)
        {
            float bw = Mathf.Clamp(width * 0.34f, 320f, 620f);
            float bh = Mathf.Min(height * 0.72f, 56f);
            _topBorderOrnament.Size = new Vector2(bw, bh);
            _topBorderOrnament.Position = new Vector2((width - bw) * 0.5f, (height - bh) * 0.5f + 2f);
        }

        if (_closeButton != null)
        {
            float cs = Mathf.Clamp(height * 0.52f, 34f, 42f);
            _closeButton.Size = new Vector2(cs, cs);
            _closeButton.Position = new Vector2(width - margin - cs, (height - cs) * 0.5f);
        }

        if (_locketIcon != null && _locketCountLabel != null)
        {
            float iconSize = Mathf.Clamp(height * 0.42f, 28f, 36f);
            float countWidth = 74f;
            float gap = 6f;
            float clusterWidth = iconSize + gap + countWidth;
            float clusterRight = _closeButton != null
                ? _closeButton.Position.X - 18f
                : width - margin;
            float clusterX = Mathf.Max(margin, clusterRight - clusterWidth);
            _locketIcon.Size = new Vector2(iconSize, iconSize);
            _locketIcon.Position = new Vector2(clusterX, (height - iconSize) * 0.5f);
            _locketCountLabel.Position = new Vector2(clusterX + iconSize + gap, (height - iconSize) * 0.5f);
            _locketCountLabel.Size = new Vector2(countWidth, iconSize);
        }
    }

    private void LayoutCrestStage(float width, float height)
    {
        if (_stageArea == null)
        {
            return;
        }

        float baseCrestSize = _activeDefinition?.DisplaySize ?? HornetCrestLayoutData.CrestBaseSize;
        float slotHalfPx = HornetCrestLayoutData.SlotBaseSize * 0.5f;
        float minLocalX = -baseCrestSize * 0.5f;
        float maxLocalX = baseCrestSize * 0.5f;
        float minLocalY = -baseCrestSize * 0.5f;
        float maxLocalY = baseCrestSize * 0.5f;
        foreach ((_, HornetCrestSlotSpec spec) in _mainSlots)
        {
            float sx = spec.UnityX * HornetCrestLayoutData.UnitPx;
            float sy = -spec.UnityY * HornetCrestLayoutData.UnitPx;
            minLocalX = Mathf.Min(minLocalX, sx - slotHalfPx);
            maxLocalX = Mathf.Max(maxLocalX, sx + slotHalfPx);
            minLocalY = Mathf.Min(minLocalY, sy - slotHalfPx);
            maxLocalY = Mathf.Max(maxLocalY, sy + slotHalfPx);
        }

        float vestiGap = 18f;
        float crestContentWidth = maxLocalX - minLocalX;
        float crestContentHeight = maxLocalY - minLocalY;
        float totalContentWidth = _vesticrest != null
            ? HornetCrestLayoutData.VesticrestBaseWidth + vestiGap + crestContentWidth
            : crestContentWidth;
        float totalContentHeight = _vesticrest != null
            ? Mathf.Max(crestContentHeight, HornetCrestLayoutData.VesticrestBaseHeight)
            : crestContentHeight;

        float scaleByWidth = (width - 20f) / Mathf.Max(1f, totalContentWidth);
        float scaleByHeight = (height - 20f) / Mathf.Max(1f, totalContentHeight);
        float scale = Mathf.Clamp(Mathf.Min(scaleByWidth, scaleByHeight), 0.35f, MaxLayoutScale);

        float midLocalX = (minLocalX + maxLocalX) * 0.5f;
        float midLocalY = (minLocalY + maxLocalY) * 0.5f;
        float blockLeftX = (width - totalContentWidth * scale) * 0.5f;
        float crestOriginX = _vesticrest != null
            ? blockLeftX + (HornetCrestLayoutData.VesticrestBaseWidth + vestiGap - minLocalX) * scale
            : width * 0.5f - midLocalX * scale;
        float crestOriginY = height * 0.5f - midLocalY * scale;
        Vector2 center = new(crestOriginX, crestOriginY);

        if (_crestGroup != null)
        {
            _crestGroup.Position = Vector2.Zero;
            _crestGroup.Size = new Vector2(width, height);
            _crestGroup.PivotOffset = center;
        }

        float crestSize = baseCrestSize * scale;
        if (_crestTexture != null)
        {
            _crestTexture.Size = new Vector2(crestSize, crestSize);
            _crestTexture.Position = center - _crestTexture.Size * 0.5f;
        }

        if (_crestGlow != null)
        {
            float glowSize = crestSize * 1.28f;
            _crestGlow.Size = new Vector2(glowSize, glowSize);
            _crestGlow.Position = center - _crestGlow.Size * 0.5f;
            _crestGlow.PivotOffset = _crestGlow.Size * 0.5f;
        }

        float slotSize = HornetCrestLayoutData.SlotBaseSize * scale;
        foreach ((HornetCrestSlotNode node, HornetCrestSlotSpec spec) in _mainSlots)
        {
            if (node == null || !GodotObject.IsInstanceValid(node))
            {
                continue;
            }

            Vector2 pos = center
                          + new Vector2(
                              spec.UnityX * HornetCrestLayoutData.UnitPx * scale,
                              -spec.UnityY * HornetCrestLayoutData.UnitPx * scale)
                          - new Vector2(slotSize, slotSize) * 0.5f;
            node.Position = pos;
            node.Size = new Vector2(slotSize, slotSize);
        }

        if (_vestiColumn != null)
        {
            if (_vesticrest != null)
            {
                _vestiColumn.Visible = true;
                float vx = Mathf.Max(8f, blockLeftX);
                float vestiHeight = HornetCrestLayoutData.VesticrestBaseHeight * scale;
                float vy = Mathf.Clamp(
                    height * 0.5f - vestiHeight * 0.5f,
                    4f,
                    Mathf.Max(4f, height - vestiHeight - 4f));
                _vestiColumn.Position = new Vector2(vx, vy);
                _vestiColumn.Scale = new Vector2(scale, scale);
                _vestiColumn.Size = new Vector2(
                    HornetCrestLayoutData.VesticrestBaseWidth,
                    HornetCrestLayoutData.VesticrestBaseHeight);
            }
            else
            {
                _vestiColumn.Visible = false;
            }
        }
    }

    private void LayoutSwitchBar(float width, float height)
    {
        if (_switchBar == null)
        {
            return;
        }

        float arrowSize = Mathf.Clamp(height * 0.48f, 30f, 44f);
        float arrowY = (height - arrowSize) * 0.5f;
        if (_prevCrestButton != null)
        {
            _prevCrestButton.Position = new Vector2(10f, arrowY);
            _prevCrestButton.Size = new Vector2(arrowSize, arrowSize);
        }

        if (_nextCrestButton != null)
        {
            _nextCrestButton.Position = new Vector2(width - 10f - arrowSize, arrowY);
            _nextCrestButton.Size = new Vector2(arrowSize, arrowSize);
        }

        if (_crestTabsRow == null)
        {
            return;
        }

        float rowX = 10f + arrowSize + 8f;
        float rowWidth = Mathf.Max(40f, width - rowX - (10f + arrowSize + 8f));
        const float separation = 6f;
        float itemSize = 48f;
        if (_crestTabs.Count > 0)
        {
            float availablePerItem = (rowWidth - separation * (_crestTabs.Count - 1)) / _crestTabs.Count;
            itemSize = Mathf.Clamp(availablePerItem, 34f, 72f);
        }

        _crestTabsRow.Position = new Vector2(rowX, (height - itemSize) * 0.5f);
        _crestTabsRow.Size = new Vector2(rowWidth, itemSize);
        _crestTabsRow.AddThemeConstantOverride("separation", (int)separation);

        foreach (CrestTabEntry entry in _crestTabs)
        {
            if (entry.Button == null || !GodotObject.IsInstanceValid(entry.Button))
            {
                continue;
            }

            entry.Button.CustomMinimumSize = new Vector2(itemSize, itemSize);
            entry.Button.Size = new Vector2(itemSize, itemSize);
            float iconSize = itemSize * 0.78f;
            float iconOffset = (itemSize - iconSize) * 0.5f;
            entry.Icon.Size = new Vector2(iconSize, iconSize);
            entry.Icon.Position = new Vector2(iconOffset, iconOffset);
            entry.Icon.PivotOffset = new Vector2(iconSize, iconSize) * 0.5f;
            entry.Icon.Scale = entry.IsActive ? new Vector2(1.15f, 1.15f) : new Vector2(0.75f, 0.75f);

            float glowSize = iconSize * 1.75f;
            entry.Glow.Size = new Vector2(glowSize, glowSize);
            entry.Glow.Position = new Vector2((itemSize - glowSize) * 0.5f, (itemSize - glowSize) * 0.5f);
            entry.Glow.PivotOffset = new Vector2(glowSize, glowSize) * 0.5f;
            entry.Glow.Scale = entry.IsActive ? new Vector2(1.15f, 1.15f) : Vector2.One;
        }
    }

    // ==================== 右侧详情栏 ====================

    private void UpdateDetailsPanel(string title, string bodyBbcode)
    {
        if (_detailTitleLabel != null)
        {
            _detailTitleLabel.Text = title ?? string.Empty;
        }

        if (_detailBody != null)
        {
            _detailBody.Text = bodyBbcode ?? string.Empty;
        }

        if (_detailScroll != null)
        {
            _detailScroll.ScrollVertical = 0;
        }
    }

    private static string EscapeBbcodeText(string? raw)
    {
        return string.IsNullOrEmpty(raw) ? string.Empty : raw.Replace("[", "[lb]", StringComparison.Ordinal);
    }

    private void ShowCrestDefaultDetails()
    {
        if (_activeCrest == null)
        {
            UpdateDetailsPanel(Loc("no_active_crest", "当前没有激活的纹章。"), string.Empty);
            return;
        }

        string title = _activeCrest.Title.GetFormattedText();
        string description = GetCrestDescription(_activeCrest);
        string hint = Loc("crest_details_hint", "悬停槽位查看详情 · 点击空槽织入 · 点击已织入槽卸下");
        string body = string.IsNullOrWhiteSpace(description)
            ? $"[color=#9d9a91]{EscapeBbcodeText(hint)}[/color]"
            : $"{description}\n\n[color=#9d9a91]{EscapeBbcodeText(hint)}[/color]";
        UpdateDetailsPanel(title, body);
    }

    private void ShowSlotDetails(HornetCrestSlotNode slot)
    {
        if (slot == null || !GodotObject.IsInstanceValid(slot))
        {
            ShowCrestDefaultDetails();
            return;
        }

        string colorShort = ColorShortName(slot.Color);
        string title;
        if (slot.IsUniversal)
        {
            title = slot.Color == HornetSlotColor.Blue
                ? Loc("universal_blue_title", "通用蓝槽")
                : Loc("universal_yellow_title", "通用黄槽");
        }
        else
        {
            title = LocFormat(
                "slot_detail_title_format",
                $"{colorShort}槽 · 第 {slot.SlotIndex + 1} 格",
                ("Color", colorShort),
                ("Index", slot.SlotIndex + 1));
        }

        string bonusHeader = Loc("slot_bonus_header", "【织入】加成");
        string bonusText = ColorEffectText(slot.Color);
        string body;
        if (slot.IsLocked)
        {
            int locketCount = GetLocketCount();
            string state = Loc("slot_state_locked", "锁定灰槽");
            string lockedBody = locketCount > 0
                ? LocFormat(
                    "slot_locked_body_with_locket",
                    $"长按消耗 1 个【忆境纪念盒】解锁此槽位（当前持有 {locketCount} 个）",
                    ("Count", locketCount))
                : Loc("slot_locked_body_no_locket", "锁定灰槽：获取【忆境纪念盒】后可在此长按解锁");
            body = $"[color=#a3a3ad]{EscapeBbcodeText(state)}[/color]\n\n{ToBbcode(lockedBody)}";
        }
        else if (slot.IsEmpty)
        {
            string state = Loc("slot_state_empty", "空槽位");
            string emptyBody = ToBbcode(Loc("slot_empty_body", "点击此槽位，从牌组中选择对应颜色的卡牌进行【织入】。"));
            string clickHint = Loc("slot_empty_click_hint", "点击织入卡牌。");
            body = $"[color=#a3a3ad]{EscapeBbcodeText(state)}[/color]\n\n{emptyBody}\n\n"
                   + $"[color=#f0c674]{EscapeBbcodeText(bonusHeader)}[/color]\n{bonusText}\n\n"
                   + $"[color=#9d9a91]{EscapeBbcodeText(clickHint)}[/color]";
        }
        else
        {
            CardModel? card = ResolveDeckCard(slot.CardId);
            string cardTitle = card?.Title ?? slot.CardTitle ?? slot.CardId ?? string.Empty;
            string cardDescription = GetCardDescription(card);
            string state = Loc("slot_state_equipped", "已织入");
            string equippedHint = Loc("slot_equipped_body_hint", "点击可卸下此卡。");
            body = $"[color=#f0c674]{EscapeBbcodeText(state)}[/color] · [color=#fff2d0]{EscapeBbcodeText(cardTitle)}[/color]\n"
                   + $"{cardDescription}\n\n"
                   + $"[color=#f0c674]{EscapeBbcodeText(bonusHeader)}[/color]\n{bonusText}\n\n"
                   + $"[color=#9d9a91]{EscapeBbcodeText(equippedHint)}[/color]";
        }

        UpdateDetailsPanel(title, body);
    }

    private void OnSlotHovered(HornetCrestSlotNode slot)
    {
        if (_closing)
        {
            return;
        }

        _hoveredSlot = slot;
        ShowSlotDetails(slot);
    }

    private void OnSlotUnhovered(HornetCrestSlotNode slot)
    {
        if (!ReferenceEquals(_hoveredSlot, slot))
        {
            return;
        }

        _hoveredSlot = null;
        RestoreDetailsAfterHover();
    }

    private void RestoreDetailsAfterHover()
    {
        if (_hoveredLibraryItem != null && GodotObject.IsInstanceValid(_hoveredLibraryItem))
        {
            ShowLibraryItemDetails(_hoveredLibraryItem);
            return;
        }

        if (_hoveredSlot != null && GodotObject.IsInstanceValid(_hoveredSlot))
        {
            ShowSlotDetails(_hoveredSlot);
            return;
        }

        if (_selectedSlot != null && GodotObject.IsInstanceValid(_selectedSlot))
        {
            ShowSlotDetails(_selectedSlot);
            return;
        }

        ShowCrestDefaultDetails();
    }

    private void OnLibraryItemHovered(HornetToolLibraryItem item)
    {
        if (_closing)
        {
            return;
        }

        _hoveredLibraryItem = item;
        ShowLibraryItemDetails(item);
    }

    private void OnLibraryItemUnhovered(HornetToolLibraryItem item)
    {
        if (!ReferenceEquals(_hoveredLibraryItem, item))
        {
            return;
        }

        _hoveredLibraryItem = null;
        RestoreDetailsAfterHover();
    }

    private void ShowLibraryItemDetails(HornetToolLibraryItem item)
    {
        if (item == null || !GodotObject.IsInstanceValid(item))
        {
            return;
        }

        CardModel? card = ResolveDeckCard(item.CardId);
        string title = card?.Title ?? item.CardTitle;
        string costText = BuildCardCostText(card);
        string costLine = string.IsNullOrEmpty(costText)
            ? string.Empty
            : $"[color=#9d9a91]{EscapeBbcodeText(costText)}[/color]\n";
        string description = GetCardDescription(card);
        string bonusHeader = Loc("slot_bonus_header", "【织入】加成");
        string bonusText = ColorEffectText(item.SlotColor);
        string stateLine = item.IsWoven
            ? $"[color=#f0c674]{EscapeBbcodeText(Loc("slot_state_equipped", "已织入"))}[/color] · "
              + $"[color=#9d9a91]{EscapeBbcodeText(Loc("library_item_woven_hint", "已织入当前纹章或蜕形纹章"))}[/color]"
            : $"[color=#9d9a91]{EscapeBbcodeText(Loc("library_item_not_woven_hint", "尚未织入"))}[/color]";
        string clickHint = item.IsWoven
            ? Loc("library_item_click_unequip_hint", "点击直接卸下此卡牌。")
            : Loc("library_item_click_weave_hint", "点击自动织入该颜色的空闲槽位；若无空槽，可再点击一个已织入槽位进行替换。");
        string body = $"{stateLine}\n{costLine}\n{description}\n\n"
                      + $"[color=#f0c674]{EscapeBbcodeText(bonusHeader)}[/color]\n{bonusText}\n\n"
                      + $"[color=#9d9a91]{EscapeBbcodeText(clickHint)}[/color]";
        UpdateDetailsPanel(title, body);
    }

    private static string BuildCardCostText(CardModel? card)
    {
        if (card == null)
        {
            return string.Empty;
        }

        string energy = card.EnergyCost.CostsX
            ? "X"
            : Math.Max(0, card.EnergyCost.GetWithModifiers(CostModifiers.Local)).ToString();
        string? silk = TryGetSilkCostText(card);
        return silk == null
            ? LocFormat(
                "library_cost_energy_only",
                $"能量消耗：{energy}",
                ("Energy", energy))
            : LocFormat(
                "library_cost_with_silk",
                $"能量消耗：{energy} · 灵丝消耗：{silk}",
                ("Energy", energy),
                ("Silk", silk));
    }

    private static string? TryGetSilkCostText(CardModel? card)
    {
        if (card == null)
        {
            return null;
        }

        if (card is IHornetVariableSilkCostCard)
        {
            return "X";
        }

        try
        {
            if (SecondaryResourceCardExtensions.TryGetSecondaryCosts(card, out SecondaryResourceCostSet? costs)
                && costs != null)
            {
                foreach (string resourceId in costs.ResourceIds)
                {
                    if (!string.Equals(resourceId, SilkResource.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    SecondaryResourceCost cost = costs.Get(resourceId);
                    return cost.CostsX ? "X" : cost.Amount.ToString();
                }
            }
        }
        catch (Exception)
        {
            return null;
        }

        return null;
    }

    private void SetFooterHint(string? text, bool warning = false)
    {
        if (_detailFooterHint == null)
        {
            return;
        }

        string value = text ?? string.Empty;
        _detailFooterHint.Text = value;
        _detailFooterHint.Visible = !string.IsNullOrWhiteSpace(value);
        _detailFooterHint.AddThemeColorOverride(
            ThemeConstants.Label.FontColor,
            warning ? new Color(0.96f, 0.64f, 0.50f, 1f) : HornetCrestLayoutData.GoldAccentColor);
    }

    private void OnSlotClicked(HornetCrestSlotNode slot)
    {
        if (_closing || _isDispatching || slot == null || !GodotObject.IsInstanceValid(slot))
        {
            return;
        }

        if (slot.IsLocked)
        {
            return;
        }

        if (slot.IsEmpty)
        {
            SelectSlot(slot);
            ShowSlotDetails(slot);
            string colorName = ColorShortName(slot.Color);
            SetFooterHint(LocFormat(
                "slot_selected_hint_format",
                $"已选中{colorName}槽 · 点击左侧对应颜色卡牌织入",
                ("Color", colorName)));
            return;
        }

        WovenSlotLocation slotLocation = new(slot.IsUniversal, slot.Color, slot.SlotIndex);
        string? selectedCardId = _selectedLibraryCardId;
        if (!string.IsNullOrEmpty(selectedCardId))
        {
            if (string.Equals(selectedCardId, slot.CardId, StringComparison.Ordinal))
            {
                SelectLibraryCard(null);
                SetFooterHint(null);
                RestoreDetailsAfterHover();
                return;
            }

            HornetToolLibraryItem? selectedItem = FindLibraryItem(selectedCardId);
            HornetSlotColor selectedColor = selectedItem?.SlotColor ?? slot.Color;
            if (selectedColor == slot.Color)
            {
                if (TryFindWovenLocation(selectedCardId, out _))
                {
                    PlayUiSfx(SilksongAssetPaths.CrestMenuUiFailureSfx);
                    SetFooterHint(Loc("library_already_woven_hint", "该卡牌已织入"), warning: true);
                    return;
                }

                ClearAllSelections();
                SetFooterHint(null);
                TaskHelper.RunSafely(ReplaceSlotAsync(slotLocation, selectedCardId));
                return;
            }
        }

        ClearAllSelections();
        SetFooterHint(null);
        TaskHelper.RunSafely(UnequipFromLibraryAsync(slotLocation));
    }

    private void OnLibraryItemClicked(HornetToolLibraryItem item)
    {
        if (_closing || _isDispatching || _player == null || item == null || !GodotObject.IsInstanceValid(item))
        {
            return;
        }

        string cardId = item.CardId;
        HornetSlotColor color = item.SlotColor;

        if (_selectedSlot != null && GodotObject.IsInstanceValid(_selectedSlot))
        {
            if (_selectedSlot.Color != color)
            {
                PlayUiSfx(SilksongAssetPaths.CrestMenuUiFailureSfx);
                SetFooterHint(Loc("library_wrong_color_hint", "请选择与所选槽位颜色一致的卡牌"), warning: true);
                return;
            }

            if (TryFindWovenLocation(cardId, out _))
            {
                PlayUiSfx(SilksongAssetPaths.CrestMenuUiFailureSfx);
                SetFooterHint(Loc("library_already_woven_hint", "该卡牌已织入"), warning: true);
                return;
            }

            WovenSlotLocation selectedLocation = new(
                _selectedSlot.IsUniversal,
                _selectedSlot.Color,
                _selectedSlot.SlotIndex);
            ClearAllSelections();
            SetFooterHint(null);
            TaskHelper.RunSafely(EquipFromLibraryAsync(selectedLocation, cardId));
            return;
        }

        if (string.Equals(_selectedLibraryCardId, cardId, StringComparison.Ordinal))
        {
            SelectLibraryCard(null);
            SetFooterHint(null);
            RestoreDetailsAfterHover();
            return;
        }

        if (TryFindWovenLocation(cardId, out WovenSlotLocation existing))
        {
            SelectLibraryCard(null);
            SetFooterHint(null);
            TaskHelper.RunSafely(UnequipFromLibraryAsync(existing));
            return;
        }

        if (TryFindFirstEmptySlot(color, out WovenSlotLocation emptyLocation))
        {
            SelectLibraryCard(null);
            SetFooterHint(null);
            TaskHelper.RunSafely(EquipFromLibraryAsync(emptyLocation, cardId));
            return;
        }

        SelectLibraryCard(cardId);
        PlayUiSfx(SilksongAssetPaths.CrestMenuUiFailureSfx);
        SetFooterHint(
            Loc("library_no_empty_slot_hint", "该颜色无空闲槽位，请先点击已织入槽位卸下"),
            warning: true);
        ShowLibraryItemDetails(item);
    }

    private HornetToolLibraryItem? FindLibraryItem(string? cardId)
    {
        if (string.IsNullOrEmpty(cardId))
        {
            return null;
        }

        foreach (HornetToolLibraryItem item in _libraryItems)
        {
            if (item != null
                && GodotObject.IsInstanceValid(item)
                && string.Equals(item.CardId, cardId, StringComparison.Ordinal))
            {
                return item;
            }
        }

        return null;
    }

    // ==================== 选择与高亮状态 ====================

    private void ClearAllSelections(bool animate = true)
    {
        if (_selectedSlot != null && GodotObject.IsInstanceValid(_selectedSlot))
        {
            _selectedSlot.SetSelected(false);
        }

        _selectedSlot = null;
        _selectedLibraryCardId = null;
        foreach (HornetToolLibraryItem item in _libraryItems)
        {
            if (item != null && GodotObject.IsInstanceValid(item))
            {
                item.SetCardSelected(false);
            }
        }

        SetLibraryColorFocus(null, animate);
    }

    private void ClearLibraryCardSelection()
    {
        _selectedLibraryCardId = null;
        foreach (HornetToolLibraryItem item in _libraryItems)
        {
            if (item != null && GodotObject.IsInstanceValid(item))
            {
                item.SetCardSelected(false);
            }
        }
    }

    private void SelectSlot(HornetCrestSlotNode slot)
    {
        if (slot == null || !GodotObject.IsInstanceValid(slot))
        {
            return;
        }

        ClearLibraryCardSelection();
        if (_selectedSlot != null
            && GodotObject.IsInstanceValid(_selectedSlot)
            && !ReferenceEquals(_selectedSlot, slot))
        {
            _selectedSlot.SetSelected(false);
        }

        _selectedSlot = slot;
        slot.SetSelected(true);
        SetLibraryColorFocus(slot.Color, animate: true);
    }

    private void SelectLibraryCard(string? cardId)
    {
        if (_selectedSlot != null && GodotObject.IsInstanceValid(_selectedSlot))
        {
            _selectedSlot.SetSelected(false);
        }

        _selectedSlot = null;
        SetLibraryColorFocus(null, animate: true);
        _selectedLibraryCardId = string.IsNullOrEmpty(cardId) ? null : cardId;
        foreach (HornetToolLibraryItem item in _libraryItems)
        {
            if (item != null && GodotObject.IsInstanceValid(item))
            {
                item.SetCardSelected(
                    _selectedLibraryCardId != null
                    && string.Equals(item.CardId, _selectedLibraryCardId, StringComparison.Ordinal));
            }
        }
    }

    private void SetLibraryColorFocus(HornetSlotColor? focusColor, bool animate)
    {
        foreach (KeyValuePair<HornetSlotColor, ColorSectionView> kvp in _colorSections)
        {
            ColorSectionView section = kvp.Value;
            if (section.Root == null || !GodotObject.IsInstanceValid(section.Root))
            {
                continue;
            }

            float targetAlpha = focusColor.HasValue && kvp.Key != focusColor.Value ? 0.28f : 1f;
            if (_sectionTweens.TryGetValue(kvp.Key, out Tween? existing)
                && existing != null
                && GodotObject.IsInstanceValid(existing))
            {
                existing.Kill();
            }

            if (!animate || !IsInsideTree())
            {
                section.Root.Modulate = new Color(1f, 1f, 1f, targetAlpha);
                _sectionTweens[kvp.Key] = null;
                continue;
            }

            Tween tween = section.Root.CreateTween();
            tween.TweenProperty(section.Root, "modulate:a", targetAlpha, 0.18f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            _sectionTweens[kvp.Key] = tween;
        }
    }

    // ==================== 织入 / 卸下 / 替换同步 ====================

    private async Task<bool> DispatchEquipAsync(WovenSlotLocation location, string cardId)
    {
        if (_player == null)
        {
            return false;
        }

        if (!location.IsUniversal && _activeCrest == null)
        {
            return false;
        }

        string? crestId = _activeCrest?.Id.Entry;
        _isDispatching = true;
        bool dispatched = false;
        try
        {
            if (location.IsUniversal)
            {
                await HornetCrestSyncAction.DispatchAsync(
                    _player,
                    HornetCrestSyncOp.EquipUniversalSlot,
                    slotColor: location.Color,
                    cardId: cardId);
            }
            else
            {
                await HornetCrestSyncAction.DispatchAsync(
                    _player,
                    HornetCrestSyncOp.EquipCrestSlot,
                    crestId: crestId ?? string.Empty,
                    slotColor: location.Color,
                    cardId: cardId,
                    slotIndex: location.SlotIndex);
            }

            dispatched = true;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 织入卡牌失败（{cardId}）: {ex}");
        }
        finally
        {
            _isDispatching = false;
        }

        if (!GodotObject.IsInstanceValid(this) || _closing)
        {
            return false;
        }

        RefreshAllData();
        return dispatched
               && (location.IsUniversal
                   ? _vesticrest != null
                     && string.Equals(_vesticrest.GetEquippedCardId(location.Color), cardId, StringComparison.Ordinal)
                   : _activeCrest != null
                     && string.Equals(_activeCrest.GetEquippedCardId(location.Color, location.SlotIndex), cardId, StringComparison.Ordinal));
    }

    private async Task<bool> DispatchUnequipAsync(WovenSlotLocation location)
    {
        if (_player == null)
        {
            return false;
        }

        if (!location.IsUniversal && _activeCrest == null)
        {
            return false;
        }

        string? crestId = _activeCrest?.Id.Entry;
        _isDispatching = true;
        bool dispatched = false;
        try
        {
            if (location.IsUniversal)
            {
                await HornetCrestSyncAction.DispatchAsync(
                    _player,
                    HornetCrestSyncOp.UnequipUniversalSlot,
                    slotColor: location.Color);
            }
            else
            {
                await HornetCrestSyncAction.DispatchAsync(
                    _player,
                    HornetCrestSyncOp.UnequipCrestSlot,
                    crestId: crestId ?? string.Empty,
                    slotColor: location.Color,
                    slotIndex: location.SlotIndex);
            }

            dispatched = true;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 卸下卡牌失败（{location.Color}:{location.SlotIndex}）: {ex}");
        }
        finally
        {
            _isDispatching = false;
        }

        if (!GodotObject.IsInstanceValid(this) || _closing)
        {
            return false;
        }

        RefreshAllData();
        return dispatched
               && (location.IsUniversal
                   ? string.IsNullOrEmpty(_vesticrest?.GetEquippedCardId(location.Color))
                   : string.IsNullOrEmpty(_activeCrest?.GetEquippedCardId(location.Color, location.SlotIndex)));
    }

    private async Task EquipFromLibraryAsync(WovenSlotLocation location, string cardId)
    {
        bool success = await DispatchEquipAsync(location, cardId);
        if (!GodotObject.IsInstanceValid(this) || _closing)
        {
            return;
        }

        if (success)
        {
            PlayUiSfx(SilksongAssetPaths.CrestMenuUiConfirmSfx);
            RebuildAllDynamic();
        }
        else
        {
            PlayUiSfx(SilksongAssetPaths.CrestMenuUiFailureSfx);
            RebuildAllDynamic();
            SetFooterHint(Loc("library_equip_failed_hint", "织入失败，请稍后重试"), warning: true);
        }
    }

    private async Task UnequipFromLibraryAsync(WovenSlotLocation location)
    {
        bool success = await DispatchUnequipAsync(location);
        if (!GodotObject.IsInstanceValid(this) || _closing)
        {
            return;
        }

        if (success)
        {
            PlayUiSfx(SilksongAssetPaths.CrestMenuUiCancelSfx);
        }
        else
        {
            PlayUiSfx(SilksongAssetPaths.CrestMenuUiFailureSfx);
        }

        RebuildAllDynamic();
    }

    private async Task ReplaceSlotAsync(WovenSlotLocation location, string newCardId)
    {
        if (_player == null || (!location.IsUniversal && _activeCrest == null))
        {
            return;
        }

        string? crestId = _activeCrest?.Id.Entry;
        _isDispatching = true;
        bool dispatchedUnequip = false;
        bool dispatchedEquip = false;
        try
        {
            if (location.IsUniversal)
            {
                await HornetCrestSyncAction.DispatchAsync(
                    _player,
                    HornetCrestSyncOp.UnequipUniversalSlot,
                    slotColor: location.Color);
            }
            else
            {
                await HornetCrestSyncAction.DispatchAsync(
                    _player,
                    HornetCrestSyncOp.UnequipCrestSlot,
                    crestId: crestId ?? string.Empty,
                    slotColor: location.Color,
                    slotIndex: location.SlotIndex);
            }

            dispatchedUnequip = true;

            if (location.IsUniversal)
            {
                await HornetCrestSyncAction.DispatchAsync(
                    _player,
                    HornetCrestSyncOp.EquipUniversalSlot,
                    slotColor: location.Color,
                    cardId: newCardId);
            }
            else
            {
                await HornetCrestSyncAction.DispatchAsync(
                    _player,
                    HornetCrestSyncOp.EquipCrestSlot,
                    crestId: crestId ?? string.Empty,
                    slotColor: location.Color,
                    cardId: newCardId,
                    slotIndex: location.SlotIndex);
            }

            dispatchedEquip = true;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 替换槽位卡牌失败（{newCardId}）: {ex}");
        }
        finally
        {
            _isDispatching = false;
        }

        if (!GodotObject.IsInstanceValid(this) || _closing)
        {
            return;
        }

        RefreshAllData();
        bool success = dispatchedUnequip
                       && dispatchedEquip
                       && (location.IsUniversal
                           ? _vesticrest != null
                             && string.Equals(_vesticrest.GetEquippedCardId(location.Color), newCardId, StringComparison.Ordinal)
                           : _activeCrest != null
                             && string.Equals(_activeCrest.GetEquippedCardId(location.Color, location.SlotIndex), newCardId, StringComparison.Ordinal));
        if (success)
        {
            PlayUiSfx(SilksongAssetPaths.CrestMenuUiConfirmSfx);
            RebuildAllDynamic();
        }
        else
        {
            PlayUiSfx(SilksongAssetPaths.CrestMenuUiFailureSfx);
            RebuildAllDynamic();
            SetFooterHint(Loc("library_equip_failed_hint", "织入失败，请稍后重试"), warning: true);
        }
    }

    // ==================== 长按解锁闭环（1.5s 音效高潮点同步） ====================

    private void OnLockedUnlockDenied(HornetCrestSlotNode slot)
    {
        if (_closing)
        {
            return;
        }

        if (slot != null && GodotObject.IsInstanceValid(slot))
        {
            ShowSlotDetails(slot);
        }

        SetFooterHint(Loc("locked_need_locket_hint", "需要持有【忆境纪念盒】方可解锁"), warning: true);
    }

    private void InitializeHoldUnlockAudio()
    {
        _holdUnlockAudioPlayer = new AudioStreamPlayer
        {
            Name = "CrestUnlockHoldAudio",
            Bus = "Master",
            VolumeDb = -80f,
        };
        _holdUnlockAudioPlayer.Finished += OnHoldUnlockAudioFinished;
        AddChild(_holdUnlockAudioPlayer);
    }

    private void StartHoldUnlockAudio()
    {
        if (_holdUnlockAudioPlayer == null || !GodotObject.IsInstanceValid(_holdUnlockAudioPlayer))
        {
            return;
        }

        KillHoldAudioFadeTween();
        string path = SilksongAssetPaths.CrestMenuUiSlotUnlockSfx;
        AudioStream? stream = null;
        try
        {
            if (ResourceLoader.Exists(path))
            {
                stream = ResourceLoader.Load<AudioStream>(path, null, ResourceLoader.CacheMode.Reuse);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 加载长按解锁音效失败（已忽略）: {ex.Message}");
        }

        if (stream == null)
        {
            return;
        }

        try
        {
            _holdUnlockAudioPlayer.Stop();
            _holdUnlockAudioPlayer.Stream = stream;
            _holdUnlockAudioPlayer.VolumeDb = HornetCombatAudio.GetSfxVolumeDb();
            _holdUnlockAudioPlayer.Play();
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 播放长按解锁音效失败（已忽略）: {ex.Message}");
        }
    }

    private void StopHoldUnlockAudio(bool fade)
    {
        KillHoldAudioFadeTween();
        if (_holdUnlockAudioPlayer == null || !GodotObject.IsInstanceValid(_holdUnlockAudioPlayer))
        {
            return;
        }

        if (!_holdUnlockAudioPlayer.Playing)
        {
            _holdUnlockAudioPlayer.Stream = null;
            _holdUnlockAudioPlayer.VolumeDb = -80f;
            return;
        }

        if (!fade || !IsInsideTree())
        {
            _holdUnlockAudioPlayer.Stop();
            _holdUnlockAudioPlayer.Stream = null;
            _holdUnlockAudioPlayer.VolumeDb = -80f;
            return;
        }

        AudioStreamPlayer player = _holdUnlockAudioPlayer;
        float startDb = player.VolumeDb;
        _holdAudioFadeTween = CreateTween();
        _holdAudioFadeTween.TweenProperty(player, "volume_db", Mathf.Min(startDb, -60f), 0.06f)
            .SetTrans(Tween.TransitionType.Linear)
            .SetEase(Tween.EaseType.In);
        _holdAudioFadeTween.TweenCallback(Callable.From(() =>
        {
            _holdAudioFadeTween = null;
            if (player != null && GodotObject.IsInstanceValid(player))
            {
                player.Stop();
                player.Stream = null;
                player.VolumeDb = -80f;
            }
        }));
    }

    private void OnHoldUnlockAudioFinished()
    {
        if (_holdUnlockAudioPlayer != null && GodotObject.IsInstanceValid(_holdUnlockAudioPlayer))
        {
            _holdUnlockAudioPlayer.Stream = null;
            _holdUnlockAudioPlayer.VolumeDb = -80f;
        }
    }

    private void KillHoldAudioFadeTween()
    {
        if (_holdAudioFadeTween != null && GodotObject.IsInstanceValid(_holdAudioFadeTween))
        {
            _holdAudioFadeTween.Kill();
        }

        _holdAudioFadeTween = null;
    }

    private void OnUnlockHoldStarted(HornetCrestSlotNode slot)
    {
        if (_closing)
        {
            return;
        }

        StartHoldUnlockAudio();
    }

    private void OnUnlockHoldCancelled(HornetCrestSlotNode slot)
    {
        StopHoldUnlockAudio(fade: true);
        if (!_isDispatching)
        {
            _pendingGamepadSlotFocus = null;
        }
    }

    private void OnUnlockHoldCompleted(HornetCrestSlotNode slot)
    {
        if (_closing || _isDispatching || _player == null || slot == null || _activeCrest == null)
        {
            return;
        }

        string crestId = _activeCrest.Id.Entry;
        HornetSlotColor color = slot.Color;
        TaskHelper.RunSafely(UnlockSlotAsync(crestId, color));
    }

    private async Task UnlockSlotAsync(string crestId, HornetSlotColor color)
    {
        if (_player == null)
        {
            return;
        }

        int oldUnlocked = _activeCrest != null
                          && string.Equals(_activeCrest.Id.Entry, crestId, StringComparison.Ordinal)
            ? _activeCrest.GetUnlockedCount(color)
            : 0;
        _isDispatching = true;
        bool dispatched = false;
        try
        {
            await HornetCrestSyncAction.DispatchAsync(
                _player,
                HornetCrestSyncOp.UnlockGreySlot,
                crestId: crestId,
                slotColor: color);
            dispatched = true;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 长按解锁灰槽失败（{crestId}:{color}）: {ex}");
        }
        finally
        {
            _isDispatching = false;
        }

        if (!GodotObject.IsInstanceValid(this) || _closing)
        {
            return;
        }

        RefreshAllData();
        HornetCrestRelic? crest = _crests.FirstOrDefault(
            c => string.Equals(c.Id.Entry, crestId, StringComparison.Ordinal));
        int newUnlocked = crest?.GetUnlockedCount(color) ?? oldUnlocked;
        bool success = dispatched && newUnlocked > oldUnlocked;
        if (!success)
        {
            StopHoldUnlockAudio(fade: true);
            PlayUiSfx(SilksongAssetPaths.CrestMenuUiFailureSfx);
            RebuildAllDynamic();
            return;
        }

        // 解锁音效已从按下瞬间开始播放并正好踩中 1.50s 高潮点，此处不重播也不中断，让其自然播完钟鸣余韵。
        RefreshAllData();
        RebuildAllDynamic();
        int newlyUnlockedIndex = newUnlocked - 1;
        HornetCrestSlotNode? unlockedNode = FindSlotNode(color, newlyUnlockedIndex);
        if (unlockedNode != null)
        {
            unlockedNode.PlayUnlockFlash();
            ShowSlotDetails(unlockedNode);
        }
    }

    private HornetCrestSlotNode? FindSlotNode(HornetSlotColor color, int slotIndex)
    {
        foreach ((HornetCrestSlotNode node, HornetCrestSlotSpec spec) in _mainSlots)
        {
            if (node != null
                && GodotObject.IsInstanceValid(node)
                && spec.Color == color
                && spec.SlotIndex == slotIndex)
            {
                return node;
            }
        }

        return null;
    }

    // ==================== 纹章切换与动效 ====================

    private int FindActiveCrestIndex()
    {
        if (_activeCrest == null)
        {
            return -1;
        }

        for (int i = 0; i < _crests.Count; i++)
        {
            if (string.Equals(_crests[i].Id.Entry, _activeCrest.Id.Entry, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private void OnPrevCrestPressed()
    {
        SwitchByDelta(-1);
    }

    private void OnNextCrestPressed()
    {
        SwitchByDelta(1);
    }

    private void SwitchByDelta(int delta)
    {
        if (_closing || _isDispatching || _crests.Count <= 1)
        {
            return;
        }

        int currentIndex = FindActiveCrestIndex();
        if (currentIndex < 0)
        {
            return;
        }

        int targetIndex = (currentIndex + delta + _crests.Count) % _crests.Count;
        OnCrestTabPressed(_crests[targetIndex]);
    }

    private void OnCrestTabPressed(HornetCrestRelic targetCrest)
    {
        if (_closing || _isDispatching || _player == null || targetCrest == null)
        {
            return;
        }

        if (_activeCrest != null
            && string.Equals(_activeCrest.Id.Entry, targetCrest.Id.Entry, StringComparison.Ordinal))
        {
            return;
        }

        PlayUiSfx(SilksongAssetPaths.CrestMenuUiCrestChangeSelectSfx);
        _isDispatching = true;
        TaskHelper.RunSafely(SwitchCrestAsync(targetCrest));
    }

    private async Task SwitchCrestAsync(HornetCrestRelic targetCrest)
    {
        if (_player == null)
        {
            _isDispatching = false;
            _pendingRefocusFirstSlot = false;
            return;
        }

        bool dispatched = false;
        try
        {
            await HornetCrestSyncAction.DispatchAsync(
                _player,
                HornetCrestSyncOp.SwitchCrest,
                crestId: targetCrest.Id.Entry);
            dispatched = true;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 切换纹章失败（{targetCrest.Id.Entry}）: {ex}");
        }
        finally
        {
            _isDispatching = false;
        }

        if (!GodotObject.IsInstanceValid(this) || _closing)
        {
            return;
        }

        RefreshAllData();
        bool success = dispatched
                       && _activeCrest != null
                       && string.Equals(_activeCrest.Id.Entry, targetCrest.Id.Entry, StringComparison.Ordinal);
        if (!success)
        {
            _pendingRefocusFirstSlot = false;
            PlayUiSfx(SilksongAssetPaths.CrestMenuUiFailureSfx);
            return;
        }

        PlayUiSfx(SilksongAssetPaths.CrestMenuUiCrestChangeConfirmSfx);
        AnimateCrestChange();
    }

    private void AnimateCrestChange()
    {
        if (_crestGroup == null || !GodotObject.IsInstanceValid(_crestGroup))
        {
            RebuildAllDynamic();
            return;
        }

        KillTween(ref _switchTween);
        KillTween(ref _glowTween);

        _switchTween = CreateTween();
        _switchTween.TweenProperty(_crestGroup, "modulate:a", 0f, 0.10f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        _switchTween.TweenCallback(Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(this) || _closing)
            {
                return;
            }

            RefreshAllData();
            RebuildAllDynamic();
            if (_crestGroup == null || !GodotObject.IsInstanceValid(_crestGroup))
            {
                return;
            }

            _crestGroup.Modulate = new Color(1f, 1f, 1f, 0f);
            _crestGroup.Scale = new Vector2(0.86f, 0.86f);
            PlayGlowBurst();
        }));
        _switchTween.TweenProperty(_crestGroup, "scale", new Vector2(1.06f, 1.06f), 0.17f)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        _switchTween.Parallel().TweenProperty(_crestGroup, "modulate:a", 1f, 0.15f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        _switchTween.TweenProperty(_crestGroup, "scale", Vector2.One, 0.07f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.InOut);
    }

    private void PlayGlowBurst()
    {
        if (_crestGlow == null
            || !GodotObject.IsInstanceValid(_crestGlow)
            || _activeDefinition == null
            || _activeCrest == null)
        {
            if (_crestGlow != null && GodotObject.IsInstanceValid(_crestGlow))
            {
                _crestGlow.Visible = false;
            }

            return;
        }

        Texture2D? glowTexture = _activeDefinition.GlowTexturePath != null
            ? HornetCrestLayoutData.LoadTexture(_activeDefinition.GlowTexturePath)
            : null;
        glowTexture ??= HornetCrestLayoutData.LoadTexture(_activeDefinition.TexturePath);
        if (glowTexture == null)
        {
            _crestGlow.Visible = false;
            return;
        }

        KillTween(ref _glowTween);
        _crestGlow.Texture = glowTexture;
        _crestGlow.Visible = true;
        _crestGlow.Modulate = new Color(1f, 1f, 1f, 0f);
        _crestGlow.Scale = new Vector2(0.82f, 0.82f);
        _glowTween = CreateTween();
        _glowTween.TweenProperty(_crestGlow, "modulate:a", 0.9f, 0.08f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        _glowTween.Parallel().TweenProperty(_crestGlow, "scale", new Vector2(1.12f, 1.12f), 0.10f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        _glowTween.TweenProperty(_crestGlow, "modulate:a", 0f, 0.27f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        _glowTween.Parallel().TweenProperty(_crestGlow, "scale", new Vector2(1.34f, 1.34f), 0.27f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        _glowTween.TweenCallback(Callable.From(() =>
        {
            if (_crestGlow != null && GodotObject.IsInstanceValid(_crestGlow))
            {
                _crestGlow.Visible = false;
            }
        }));
    }

    // ==================== 手柄交互（方向 / 确认 / 卸下 / 取消 / 切纹章） ====================

    private void HandleGamepadDecodedAction(
        HornetGamepadAction action,
        bool pressed,
        bool fromControllerAction)
    {
        if (action == HornetGamepadAction.None)
        {
            return;
        }

        if (pressed)
        {
            int actionIndex = (int)action;
            if (actionIndex >= 0 && actionIndex < _lastActionPressMs.Length)
            {
                ulong now = Time.GetTicksMsec();
                if (_lastActionPressMs[actionIndex] != 0
                    && now - _lastActionPressMs[actionIndex] < 70)
                {
                    return;
                }

                _lastActionPressMs[actionIndex] = now;
            }
        }

        if (!pressed)
        {
            if (action == HornetGamepadAction.Confirm)
            {
                HandleGamepadAcceptReleased();
            }

            return;
        }

        switch (action)
        {
            case HornetGamepadAction.Shortcut:
                Close();
                return;
            case HornetGamepadAction.Up:
                HandleDecodedDirection(Vector2.Up, fromControllerAction);
                return;
            case HornetGamepadAction.Down:
                HandleDecodedDirection(Vector2.Down, fromControllerAction);
                return;
            case HornetGamepadAction.Left:
                HandleDecodedDirection(Vector2.Left, fromControllerAction);
                return;
            case HornetGamepadAction.Right:
                HandleDecodedDirection(Vector2.Right, fromControllerAction);
                return;
            case HornetGamepadAction.PrevCrest:
                HandleGamepadCrestSwitch(-1);
                return;
            case HornetGamepadAction.NextCrest:
                HandleGamepadCrestSwitch(1);
                return;
            case HornetGamepadAction.Confirm:
                HandleGamepadAcceptPressed();
                return;
            case HornetGamepadAction.Unequip:
                HandleGamepadUnequipPressed();
                return;
            case HornetGamepadAction.Cancel:
                HandleGamepadCancelPressed();
                return;
        }
    }

    private void HandleDecodedDirection(Vector2 direction, bool fromControllerAction)
    {
        ulong now = Time.GetTicksMsec();
        if (fromControllerAction
            && _lastAnyNavMs != 0
            && _lastAnyNavDirection == direction
            && now - _lastAnyNavMs <= 80)
        {
            // 原版 Steam / Godot 手柄策略会把左摇杆同时转成 controller_d_pad_* 动作，避免与原始摇杆输入重复导航。
            return;
        }

        HandleGamepadDirection(direction);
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

        ulong now = Time.GetTicksMsec();
        if (_stickNavDirection == direction && now < _stickNextRepeatMs)
        {
            return;
        }

        if (_lastAnyNavMs != 0
            && _lastAnyNavDirection == direction
            && now - _lastAnyNavMs <= 80)
        {
            _stickNavDirection = direction;
            _stickNextRepeatMs = now + GamepadStickRepeatCooldownMs;
            return;
        }

        _stickNavDirection = direction;
        _stickNextRepeatMs = now + GamepadStickRepeatCooldownMs;
        HandleGamepadDirection(direction);
    }

    private void HandleGamepadDirection(Vector2 direction)
    {
        if (_closing || _isDispatching)
        {
            return;
        }

        _lastAnyNavDirection = direction;
        _lastAnyNavMs = Time.GetTicksMsec();

        if (!EnsureGamepadFocus())
        {
            return;
        }

        Control? focusOwner = GetViewport()?.GuiGetFocusOwner();
        if (focusOwner is HornetCrestSlotNode slot && IsSlotInCurrentTree(slot))
        {
            HandleSlotDirection(slot, direction);
        }
        else if (focusOwner is HornetToolLibraryItem item && IsItemInCurrentTree(item))
        {
            HandleItemDirection(item, direction);
        }
    }

    private void HandleSlotDirection(HornetCrestSlotNode slot, Vector2 direction)
    {
        List<Control> slots = GetVisibleCenterSlots();
        Control? next = HornetGamepadSupport.FindBestSpatialNeighbor(slot, slots, direction);
        if (next is HornetCrestSlotNode nextSlot && IsSlotInCurrentTree(nextSlot))
        {
            nextSlot.GrabFocus();
            return;
        }

        if (direction.X < -0.5f)
        {
            HornetToolLibraryItem? nearestItem = FindNearestLibraryItemByY(slot);
            if (nearestItem != null)
            {
                FocusLibraryItem(nearestItem);
            }
        }
    }

    private void HandleItemDirection(HornetToolLibraryItem item, Vector2 direction)
    {
        List<HornetToolLibraryItem> items = GetNavigableLibraryItems();
        List<Control> candidates = [];
        foreach (HornetToolLibraryItem candidate in items)
        {
            if (!ReferenceEquals(candidate, item))
            {
                candidates.Add(candidate);
            }
        }

        Control? next = HornetGamepadSupport.FindBestSpatialNeighbor(item, candidates, direction);
        if (next is HornetToolLibraryItem nextItem && IsItemInCurrentTree(nextItem))
        {
            FocusLibraryItem(nextItem);
            return;
        }

        if (direction.X > 0.5f)
        {
            HornetCrestSlotNode? leftmostSlot = FindLeftmostVisibleSlot(item);
            if (leftmostSlot != null)
            {
                leftmostSlot.GrabFocus();
            }
        }
    }

    private void HandleGamepadCrestSwitch(int delta)
    {
        if (_closing || _isDispatching || _crests.Count <= 1)
        {
            return;
        }

        _pendingRefocusFirstSlot = true;
        if (delta < 0)
        {
            OnPrevCrestPressed();
        }
        else
        {
            OnNextCrestPressed();
        }

        if (!_isDispatching)
        {
            _pendingRefocusFirstSlot = false;
        }
    }

    private void HandleGamepadAcceptPressed()
    {
        if (_closing || _isDispatching)
        {
            return;
        }

        if (!EnsureGamepadFocus())
        {
            return;
        }

        Control? focusOwner = GetViewport()?.GuiGetFocusOwner();
        if (focusOwner is HornetCrestSlotNode slot && IsSlotInCurrentTree(slot))
        {
            bool wasEmpty = !slot.IsLocked && slot.IsEmpty;
            if (!wasEmpty)
            {
                _pendingGamepadSlotFocus = new WovenSlotLocation(slot.IsUniversal, slot.Color, slot.SlotIndex);
            }
            else
            {
                _pendingGamepadSlotFocus = null;
            }

            _pendingGamepadLibraryFocus = null;
            slot.OnGamepadAcceptPressed();

            if (wasEmpty && ReferenceEquals(_selectedSlot, slot))
            {
                _pendingGamepadSlotFocus = null;
                FocusFirstUnwovenLibraryItem(slot.Color);
                return;
            }

            if (!_isDispatching && !slot.IsHoldingUnlock)
            {
                ClearPendingGamepadFocus();
            }

            return;
        }

        if (focusOwner is HornetToolLibraryItem item && IsItemInCurrentTree(item))
        {
            HornetCrestSlotNode? selectedBefore = _selectedSlot != null && IsSlotInCurrentTree(_selectedSlot)
                ? _selectedSlot
                : null;
            _pendingGamepadSlotFocus = selectedBefore != null
                ? new WovenSlotLocation(selectedBefore.IsUniversal, selectedBefore.Color, selectedBefore.SlotIndex)
                : null;
            _pendingGamepadLibraryFocus = selectedBefore == null ? item.CardId : null;

            item.ActivateByGamepad();

            if (!_isDispatching)
            {
                ClearPendingGamepadFocus();
            }
        }
    }

    private void HandleGamepadAcceptReleased()
    {
        List<Control> slots = GetVisibleCenterSlots();
        foreach (Control control in slots)
        {
            if (control is HornetCrestSlotNode slot
                && GodotObject.IsInstanceValid(slot)
                && slot.IsHoldingUnlock)
            {
                slot.OnGamepadAcceptReleased();
            }
        }

        Control? focusOwner = GetViewport()?.GuiGetFocusOwner();
        if (focusOwner is HornetCrestSlotNode focusedSlot
            && GodotObject.IsInstanceValid(focusedSlot)
            && focusedSlot.IsHoldingUnlock)
        {
            focusedSlot.OnGamepadAcceptReleased();
        }

        if (!_isDispatching)
        {
            _pendingGamepadSlotFocus = null;
        }
    }

    private void HandleGamepadUnequipPressed()
    {
        if (_closing || _isDispatching)
        {
            return;
        }

        if (!EnsureGamepadFocus())
        {
            return;
        }

        Control? focusOwner = GetViewport()?.GuiGetFocusOwner();
        if (focusOwner is HornetCrestSlotNode slot && IsSlotInCurrentTree(slot))
        {
            if (slot.IsLocked || slot.IsEmpty)
            {
                return;
            }

            _pendingGamepadSlotFocus = new WovenSlotLocation(slot.IsUniversal, slot.Color, slot.SlotIndex);
            _pendingGamepadLibraryFocus = null;
            slot.OnGamepadUnequipPressed();
            if (!_isDispatching)
            {
                ClearPendingGamepadFocus();
            }

            return;
        }

        if (focusOwner is HornetToolLibraryItem item && IsItemInCurrentTree(item))
        {
            if (!item.IsWoven)
            {
                return;
            }

            _pendingGamepadLibraryFocus = item.CardId;
            _pendingGamepadSlotFocus = null;
            if (!TryGamepadUnequipLibraryItem(item) || !_isDispatching)
            {
                ClearPendingGamepadFocus();
            }
        }
    }

    private void HandleGamepadCancelPressed()
    {
        if (_closing)
        {
            return;
        }

        if (_selectedSlot != null && GodotObject.IsInstanceValid(_selectedSlot))
        {
            HornetCrestSlotNode oldSlot = _selectedSlot;
            ClearAllSelections();
            SetFooterHint(null);
            RestoreDetailsAfterHover();
            if (IsSlotInCurrentTree(oldSlot))
            {
                oldSlot.GrabFocus();
            }
            else
            {
                FocusPreferredGamepadSlot(preferSelected: false, preferLockedHighlight: false);
            }

            return;
        }

        Close();
    }

    private void OnSlotUnequipRequested(HornetCrestSlotNode slot)
    {
        if (_closing || _isDispatching || slot == null || !GodotObject.IsInstanceValid(slot))
        {
            return;
        }

        if (slot.IsLocked || slot.IsEmpty)
        {
            return;
        }

        WovenSlotLocation location = new(slot.IsUniversal, slot.Color, slot.SlotIndex);
        ClearAllSelections();
        SetFooterHint(null);
        TaskHelper.RunSafely(UnequipFromLibraryAsync(location));
    }

    private bool TryGamepadUnequipLibraryItem(HornetToolLibraryItem item)
    {
        if (_closing || _isDispatching || item == null || !GodotObject.IsInstanceValid(item) || !item.IsWoven)
        {
            return false;
        }

        if (!TryFindWovenLocation(item.CardId, out WovenSlotLocation existing))
        {
            return false;
        }

        ClearAllSelections();
        SetFooterHint(null);
        TaskHelper.RunSafely(UnequipFromLibraryAsync(existing));
        return true;
    }

    private List<Control> GetVisibleCenterSlots()
    {
        List<Control> result = [];
        foreach ((HornetCrestSlotNode node, HornetCrestSlotSpec _) in _mainSlots)
        {
            if (IsSlotInCurrentTree(node))
            {
                result.Add(node);
            }
        }

        if (IsSlotInCurrentTree(_universalBlueSlot))
        {
            result.Add(_universalBlueSlot!);
        }

        if (IsSlotInCurrentTree(_universalYellowSlot))
        {
            result.Add(_universalYellowSlot!);
        }

        return result;
    }

    private List<HornetToolLibraryItem> GetNavigableLibraryItems()
    {
        List<HornetToolLibraryItem> result = [];
        HornetCrestSlotNode? selected = _selectedSlot != null && IsSlotInCurrentTree(_selectedSlot)
            ? _selectedSlot
            : null;
        foreach (HornetToolLibraryItem item in _libraryItems)
        {
            if (!IsItemInCurrentTree(item))
            {
                continue;
            }

            if (selected != null && item.SlotColor != selected.Color)
            {
                continue;
            }

            result.Add(item);
        }

        return result;
    }

    private HornetToolLibraryItem? FindNearestLibraryItemByY(Control origin)
    {
        if (origin == null || !GodotObject.IsInstanceValid(origin) || !origin.IsInsideTree())
        {
            return null;
        }

        Vector2 originCenter = origin.GetGlobalRect().GetCenter();
        HornetToolLibraryItem? best = null;
        float bestDy = float.MaxValue;
        float bestDistance = float.MaxValue;
        foreach (HornetToolLibraryItem item in GetNavigableLibraryItems())
        {
            Vector2 itemCenter = item.GetGlobalRect().GetCenter();
            float dy = Mathf.Abs(itemCenter.Y - originCenter.Y);
            float distance = itemCenter.DistanceSquaredTo(originCenter);
            if (dy < bestDy - 0.5f || (Mathf.Abs(dy - bestDy) <= 0.5f && distance < bestDistance))
            {
                best = item;
                bestDy = dy;
                bestDistance = distance;
            }
        }

        return best;
    }

    private HornetCrestSlotNode? FindLeftmostVisibleSlot(Control origin)
    {
        if (origin == null || !GodotObject.IsInstanceValid(origin) || !origin.IsInsideTree())
        {
            return null;
        }

        Vector2 originCenter = origin.GetGlobalRect().GetCenter();
        HornetCrestSlotNode? best = null;
        float bestX = float.MaxValue;
        float bestDy = float.MaxValue;
        foreach (Control control in GetVisibleCenterSlots())
        {
            if (control is not HornetCrestSlotNode slot)
            {
                continue;
            }

            Vector2 center = slot.GetGlobalRect().GetCenter();
            float dy = Mathf.Abs(center.Y - originCenter.Y);
            if (center.X < bestX - 1f || (Mathf.Abs(center.X - bestX) <= 1f && dy < bestDy))
            {
                best = slot;
                bestX = center.X;
                bestDy = dy;
            }
        }

        return best;
    }

    private void FocusFirstUnwovenLibraryItem(HornetSlotColor color)
    {
        HornetToolLibraryItem? fallback = null;
        foreach (HornetToolLibraryItem item in GetNavigableLibraryItems())
        {
            if (item.SlotColor != color)
            {
                continue;
            }

            fallback ??= item;
            if (!item.IsWoven)
            {
                FocusLibraryItem(item);
                return;
            }
        }

        if (fallback != null)
        {
            FocusLibraryItem(fallback);
        }
    }

    private void FocusLibraryItem(HornetToolLibraryItem item)
    {
        if (!IsItemInCurrentTree(item))
        {
            return;
        }

        item.GrabFocus();
        if (_toolLibraryScroll != null && GodotObject.IsInstanceValid(_toolLibraryScroll))
        {
            _toolLibraryScroll.EnsureControlVisible(item);
        }
    }

    private bool EnsureGamepadFocus()
    {
        Control? focusOwner = GetViewport()?.GuiGetFocusOwner();
        if ((focusOwner is HornetCrestSlotNode slot && IsSlotInCurrentTree(slot))
            || (focusOwner is HornetToolLibraryItem item && IsItemInCurrentTree(item)))
        {
            return true;
        }

        return FocusPreferredGamepadSlot(preferSelected: true, preferLockedHighlight: false);
    }

    private bool FocusPreferredGamepadSlot(bool preferSelected, bool preferLockedHighlight)
    {
        HornetCrestSlotNode? target = null;
        if (preferSelected && IsSlotInCurrentTree(_selectedSlot))
        {
            target = _selectedSlot;
        }

        if (target == null && preferLockedHighlight)
        {
            foreach ((HornetCrestSlotNode node, HornetCrestSlotSpec _) in _mainSlots)
            {
                if (node != null && IsSlotInCurrentTree(node) && node.IsLocked)
                {
                    target = node;
                    break;
                }
            }
        }

        if (target == null)
        {
            foreach ((HornetCrestSlotNode node, HornetCrestSlotSpec _) in _mainSlots)
            {
                if (IsSlotInCurrentTree(node))
                {
                    target = node;
                    break;
                }
            }
        }

        if (target == null && IsSlotInCurrentTree(_universalBlueSlot))
        {
            target = _universalBlueSlot;
        }

        if (target == null && IsSlotInCurrentTree(_universalYellowSlot))
        {
            target = _universalYellowSlot;
        }

        if (target != null)
        {
            target.GrabFocus();
            return true;
        }

        List<HornetToolLibraryItem> items = GetNavigableLibraryItems();
        if (items.Count > 0)
        {
            FocusLibraryItem(items[0]);
            return true;
        }

        GrabFocus();
        return IsInsideTree();
    }

    private void ConsumePendingGamepadFocus()
    {
        if (!HornetGamepadSupport.IsGamepadActive)
        {
            ClearPendingGamepadFocus();
            return;
        }

        if (_pendingGamepadSlotFocus is WovenSlotLocation location)
        {
            HornetCrestSlotNode? node = FindSlotNode(location);
            bool valid = IsSlotInCurrentTree(node);
            ClearPendingGamepadFocus();
            if (valid && node != null)
            {
                node.GrabFocus();
                return;
            }
        }

        if (!string.IsNullOrEmpty(_pendingGamepadLibraryFocus))
        {
            string cardId = _pendingGamepadLibraryFocus;
            HornetToolLibraryItem? item = FindLibraryItem(cardId);
            bool valid = IsItemInCurrentTree(item);
            ClearPendingGamepadFocus();
            if (valid && item != null)
            {
                FocusLibraryItem(item);
                return;
            }
        }

        ClearPendingGamepadFocus();
    }

    private void ClearPendingGamepadFocus()
    {
        _pendingGamepadSlotFocus = null;
        _pendingGamepadLibraryFocus = null;
    }

    private HornetCrestSlotNode? FindSlotNode(WovenSlotLocation location)
    {
        if (location.IsUniversal)
        {
            return location.Color == HornetSlotColor.Blue ? _universalBlueSlot : _universalYellowSlot;
        }

        return FindSlotNode(location.Color, location.SlotIndex);
    }

    private bool IsSlotInCurrentTree(HornetCrestSlotNode? slot)
    {
        return slot != null
               && GodotObject.IsInstanceValid(slot)
               && slot.IsInsideTree()
               && IsAncestorOf(slot)
               && slot.Visible
               && slot.IsVisibleInTree();
    }

    private bool IsItemInCurrentTree(HornetToolLibraryItem? item)
    {
        return item != null
               && GodotObject.IsInstanceValid(item)
               && item.IsInsideTree()
               && IsAncestorOf(item)
               && item.Visible
               && item.IsVisibleInTree();
    }

    private void UpdateGamepadHints()
    {
        if (_gamepadHintsBar != null && GodotObject.IsInstanceValid(_gamepadHintsBar))
        {
            bool active = HornetGamepadSupport.IsGamepadActive;
            if (_gamepadHintsBar.Visible != active)
            {
                _gamepadHintsBar.Visible = active;
            }

            if (!active)
            {
                return;
            }
        }

        if (_gamepadHintsLabel == null || !GodotObject.IsInstanceValid(_gamepadHintsLabel))
        {
            return;
        }

        string text = BuildGamepadHintsText();
        if (!string.Equals(_gamepadHintsLabel.Text, text, StringComparison.Ordinal))
        {
            _gamepadHintsLabel.Text = text;
        }
    }

    private static string BuildGamepadHintsText()
    {
        string confirm = HornetGamepadSupport.ConfirmGlyph;
        string unequip = HornetGamepadSupport.UnequipGlyph;
        string switchGlyph = HornetGamepadSupport.PrevNextCrestGlyph;
        string cancel = HornetGamepadSupport.CancelGlyph;
        try
        {
            LocString loc = new(LocTable, LocPrefix + "gamepad_hints");
            loc.Add("Confirm", confirm);
            loc.Add("Unequip", unequip);
            loc.Add("Switch", switchGlyph);
            loc.Add("Cancel", cancel);
            string text = loc.GetFormattedText();
            if (!string.IsNullOrEmpty(text))
            {
                return text;
            }
        }
        catch (Exception)
        {
            // 回退到内联中文提示。
        }

        return $"[{confirm}] 织入 / 长按解锁   [{unequip}] 卸下   [{switchGlyph}] 切换纹章   [{cancel}] 返回";
    }

    private void CleanupGamepadStateForClose()
    {
        _pendingRefocusFirstSlot = false;
        ClearPendingGamepadFocus();
        _stickNavDirection = Vector2.Zero;
        _stickAxisX = 0f;
        _stickAxisY = 0f;
        _lastAnyNavDirection = Vector2.Zero;
        _lastAnyNavMs = 0;
        Array.Clear(_lastActionPressMs, 0, _lastActionPressMs.Length);

        foreach ((HornetCrestSlotNode node, HornetCrestSlotSpec _) in _mainSlots)
        {
            if (node != null && GodotObject.IsInstanceValid(node) && node.IsHoldingUnlock)
            {
                node.OnGamepadAcceptReleased();
            }
        }

        if (_universalBlueSlot != null && GodotObject.IsInstanceValid(_universalBlueSlot) && _universalBlueSlot.IsHoldingUnlock)
        {
            _universalBlueSlot.OnGamepadAcceptReleased();
        }

        if (_universalYellowSlot != null && GodotObject.IsInstanceValid(_universalYellowSlot) && _universalYellowSlot.IsHoldingUnlock)
        {
            _universalYellowSlot.OnGamepadAcceptReleased();
        }

        ClearAllSelections(animate: false);
        Viewport? viewport = GetViewport();
        Control? focusOwner = viewport?.GuiGetFocusOwner();
        Control? previous = _previousFocus;
        _previousFocus = null;
        if (focusOwner != null
            && GodotObject.IsInstanceValid(focusOwner)
            && IsAncestorOf(focusOwner))
        {
            viewport?.GuiReleaseFocus();
        }

        if (previous != null
            && GodotObject.IsInstanceValid(previous)
            && !IsAncestorOf(previous)
            && previous.IsInsideTree()
            && previous.IsVisibleInTree())
        {
            previous.GrabFocus();
        }
    }

    // ==================== 关闭与清理 ====================

    private void Close()
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        StopHoldUnlockAudio(fade: false);
        PlayUiSfx(SilksongAssetPaths.CrestMenuUiCloseSfx);
        KillTween(ref _openTween);
        KillTween(ref _switchTween);
        KillTween(ref _glowTween);
        KillTween(ref _closeTween);

        _closeTween = CreateTween();
        _closeTween.TweenProperty(this, "modulate:a", 0f, 0.12f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        _closeTween.TweenCallback(Callable.From(FinishClose));
    }

    private void FinishClose()
    {
        CleanupGamepadStateForClose();
        QueueFree();
    }
}
