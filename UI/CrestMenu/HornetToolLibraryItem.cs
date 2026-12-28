using System;
using Godot;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Mechanics;

namespace SilksongMod.UI.CrestMenu;

/// <summary>
/// 左侧「四色工具库」单个卡牌图标项（继承 <see cref="Control"/>）：
/// - 中央高清卡面圆形裁剪缩略图（复用 <see cref="HornetCrestLayoutData.LoadTexture"/> / CacheMode.Reuse），
///   外框采用所属颜色官方 RGB 描边；
/// - 已织入当前纹章或蜕形纹章中的卡牌：左上角显示金色丝线菱形角标，背景微亮；
/// - 牌组持有多张同名牌时，右下角显示 ×N 徽章；
/// - 图标下方一行居中小号卡名（溢出省略号截断）；
/// - 悬停高亮 + ui_change_selection.wav，并暴露点击 / 悬停事件供纹章界面实现双向织入与右侧详情展示；
/// - 支持手柄焦点（FocusMode.All）：FocusEntered / FocusExited 同步高亮、音效与右侧详情，ActivateByGamepad 等价左键点击。
/// </summary>
public partial class HornetToolLibraryItem : Control
{
    private const float NameAreaHeight = 20f;

    public event Action<HornetToolLibraryItem>? ItemClicked;

    public event Action<HornetToolLibraryItem>? ItemHovered;

    public event Action<HornetToolLibraryItem>? ItemUnhovered;

    public HornetSlotColor SlotColor { get; private set; } = HornetSlotColor.White;

    public string CardId { get; private set; } = string.Empty;

    public string CardTitle { get; private set; } = string.Empty;

    public int CopyCount { get; private set; }

    public bool IsWoven { get; private set; }

    public bool IsCardSelected => _isCardSelected;

    private bool _setupDone;
    private bool _readyDone;
    private bool _hovered;
    private bool _focusHovered;
    private bool _isCardSelected;
    private float _cardWidth = 84f;
    private Texture2D? _portraitTexture;

    private Panel? _background;
    private StyleBoxFlat? _backgroundStyle;
    private Panel? _portraitFrame;
    private StyleBoxFlat? _frameStyle;
    private TextureRect? _portrait;
    private Panel? _wovenBadge;
    private StyleBoxFlat? _wovenBadgeStyle;
    private Panel? _countBadge;
    private StyleBoxFlat? _countBadgeStyle;
    private Label? _countLabel;
    private Label? _nameLabel;

    public void Setup(
        HornetSlotColor color,
        string cardId,
        string cardTitle,
        int copyCount,
        bool woven,
        Texture2D? portraitTexture)
    {
        SlotColor = color;
        CardId = cardId ?? string.Empty;
        CardTitle = cardTitle ?? string.Empty;
        CopyCount = Math.Max(1, copyCount);
        IsWoven = woven;
        _portraitTexture = portraitTexture;
        _setupDone = true;

        if (_readyDone)
        {
            BuildVisuals();
            ApplyLayout(_cardWidth, _cardWidth + NameAreaHeight);
            ApplyVisualState();
        }
    }

    public override void _Ready()
    {
        _readyDone = true;
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseEntered += OnMouseEntered;
        MouseExited += OnMouseExited;
        FocusEntered += OnFocusEntered;
        FocusExited += OnFocusExited;
        Resized += OnResized;

        if (_setupDone)
        {
            BuildVisuals();
            ApplyLayout(Size.X > 1f ? Size.X : _cardWidth, Size.Y > 1f ? Size.Y : _cardWidth + NameAreaHeight);
            ApplyVisualState();
        }
    }

    public override void _ExitTree()
    {
        MouseEntered -= OnMouseEntered;
        MouseExited -= OnMouseExited;
        FocusEntered -= OnFocusEntered;
        FocusExited -= OnFocusExited;
        Resized -= OnResized;
        _focusHovered = false;
        base._ExitTree();
    }

    /// <summary>手柄确认键触发：行为等价于鼠标左键点击该工具库条目（织入 / 卸下 / 替换）。</summary>
    public void ActivateByGamepad()
    {
        ItemClicked?.Invoke(this);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouseButton
            && mouseButton.ButtonIndex == MouseButton.Left
            && mouseButton.Pressed)
        {
            ItemClicked?.Invoke(this);
            AcceptEvent();
        }
    }

    /// <summary>由工具库网格布局调用，调整卡牌项宽度（高度按宽度自动适配）。</summary>
    public void SetCardWidth(float width)
    {
        _cardWidth = Mathf.Clamp(width, 48f, 96f);
        CustomMinimumSize = new Vector2(_cardWidth, _cardWidth + NameAreaHeight);
        if (_readyDone)
        {
            ApplyLayout(_cardWidth, _cardWidth + NameAreaHeight);
        }
    }

    public void SetWoven(bool woven)
    {
        if (IsWoven == woven)
        {
            return;
        }

        IsWoven = woven;
        ApplyVisualState();
    }

    public void SetCardSelected(bool selected)
    {
        if (_isCardSelected == selected)
        {
            return;
        }

        _isCardSelected = selected;
        ApplyVisualState();
    }

    private void OnResized()
    {
        if (Size.X > 1f && Size.Y > 1f)
        {
            ApplyLayout(Size.X, Size.Y);
        }
    }

    private void BuildVisuals()
    {
        foreach (Node child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }

        Color slotColor = HornetCrestLayoutData.GetSlotColor(SlotColor);

        _backgroundStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.050f, 0.055f, 0.080f, 0.86f),
            BorderColor = new Color(1f, 1f, 1f, 0.16f),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
        };
        _background = new Panel
        {
            Name = "Background",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _background.AddThemeStyleboxOverride("panel", _backgroundStyle);
        AddChild(_background);

        _portrait = new TextureRect
        {
            Name = "Portrait",
            Texture = _portraitTexture,
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Material = HornetCrestSlotNode.GetSharedPortraitMaskMaterial(),
        };
        AddChild(_portrait);

        _frameStyle = new StyleBoxFlat
        {
            BgColor = Colors.Transparent,
            DrawCenter = false,
            BorderColor = slotColor,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 100,
            CornerRadiusTopRight = 100,
            CornerRadiusBottomLeft = 100,
            CornerRadiusBottomRight = 100,
            ShadowColor = new Color(slotColor.R, slotColor.G, slotColor.B, 0.25f),
            ShadowSize = 2,
        };
        _portraitFrame = new Panel
        {
            Name = "PortraitFrame",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _portraitFrame.AddThemeStyleboxOverride("panel", _frameStyle);
        AddChild(_portraitFrame);

        _wovenBadgeStyle = new StyleBoxFlat
        {
            BgColor = new Color(1.0f, 0.82f, 0.35f, 0.96f),
            BorderColor = slotColor,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3,
            ShadowColor = new Color(1.0f, 0.82f, 0.35f, 0.55f),
            ShadowSize = 4,
        };
        _wovenBadge = new Panel
        {
            Name = "WovenBadge",
            MouseFilter = MouseFilterEnum.Ignore,
            RotationDegrees = 45f,
        };
        _wovenBadge.AddThemeStyleboxOverride("panel", _wovenBadgeStyle);
        AddChild(_wovenBadge);

        _countBadgeStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.020f, 0.024f, 0.036f, 0.90f),
            BorderColor = new Color(slotColor.R, slotColor.G, slotColor.B, 0.78f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
        };
        _countBadge = new Panel
        {
            Name = "CountBadge",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _countBadge.AddThemeStyleboxOverride("panel", _countBadgeStyle);
        AddChild(_countBadge);

        _countLabel = new Label
        {
            Name = "CountLabel",
            Text = $"×{CopyCount}",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _countLabel.AddThemeColorOverride("font_color", HornetCrestLayoutData.ParchmentTextColor);
        _countLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _countLabel.AddThemeFontSizeOverride("font_size", 11);
        _countLabel.AddThemeConstantOverride("outline_size", 2);
        _countBadge.AddChild(_countLabel);

        _nameLabel = new Label
        {
            Name = "NameLabel",
            Text = CardTitle,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _nameLabel.AddThemeColorOverride("font_color", HornetCrestLayoutData.ParchmentTextColor);
        _nameLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _nameLabel.AddThemeFontSizeOverride("font_size", 12);
        _nameLabel.AddThemeConstantOverride("outline_size", 3);
        AddChild(_nameLabel);
    }

    private void ApplyLayout(float width, float height)
    {
        float w = Mathf.Max(44f, width);
        float h = Mathf.Max(w + NameAreaHeight, height);
        float pad = 5f;
        float thumb = Mathf.Max(24f, w - pad * 2f);

        if (_background != null)
        {
            _background.Position = Vector2.Zero;
            _background.Size = new Vector2(w, h);
        }

        if (_portrait != null)
        {
            _portrait.Position = new Vector2(pad, pad);
            _portrait.Size = new Vector2(thumb, thumb);
        }

        if (_portraitFrame != null)
        {
            float frameSize = thumb + 4f;
            _portraitFrame.Position = new Vector2(pad - 2f, pad - 2f);
            _portraitFrame.Size = new Vector2(frameSize, frameSize);
        }

        if (_wovenBadge != null)
        {
            float badgeSize = 12f;
            _wovenBadge.Size = new Vector2(badgeSize, badgeSize);
            _wovenBadge.PivotOffset = new Vector2(badgeSize, badgeSize) * 0.5f;
            _wovenBadge.Position = new Vector2(pad - 1f, pad - 1f);
        }

        if (_countBadge != null)
        {
            float badgeWidth = Mathf.Clamp(thumb * 0.42f, 24f, 34f);
            const float badgeHeight = 16f;
            _countBadge.Size = new Vector2(badgeWidth, badgeHeight);
            _countBadge.Position = new Vector2(
                pad + thumb - badgeWidth - 1f,
                pad + thumb - badgeHeight - 1f);
        }

        if (_countLabel != null && _countBadge != null)
        {
            _countLabel.Position = Vector2.Zero;
            _countLabel.Size = _countBadge.Size;
        }

        if (_nameLabel != null)
        {
            float nameY = pad + thumb + 2f;
            _nameLabel.Position = new Vector2(0f, nameY);
            _nameLabel.Size = new Vector2(w, Mathf.Max(14f, Mathf.Min(NameAreaHeight - 2f, h - nameY)));
        }
    }

    private void ApplyVisualState()
    {
        Color slotColor = HornetCrestLayoutData.GetSlotColor(SlotColor);
        Color gold = HornetCrestLayoutData.GoldAccentColor;
        bool hovered = _hovered || _focusHovered;

        Color baseBg = IsWoven
            ? new Color(
                slotColor.R * 0.16f + 0.045f,
                slotColor.G * 0.16f + 0.052f,
                slotColor.B * 0.16f + 0.070f,
                0.92f)
            : new Color(0.050f, 0.055f, 0.080f, 0.86f);
        Color border;
        Color shadowColor;
        int shadowSize;
        if (_isCardSelected)
        {
            baseBg = new Color(
                Mathf.Lerp(baseBg.R, gold.R, 0.18f),
                Mathf.Lerp(baseBg.G, gold.G, 0.18f),
                Mathf.Lerp(baseBg.B, gold.B, 0.18f),
                0.95f);
            border = gold;
            shadowColor = new Color(gold.R, gold.G, gold.B, 0.55f);
            shadowSize = 7;
        }
        else if (hovered)
        {
            baseBg = new Color(
                Mathf.Lerp(baseBg.R, 1f, 0.08f),
                Mathf.Lerp(baseBg.G, 1f, 0.08f),
                Mathf.Lerp(baseBg.B, 1f, 0.08f),
                Mathf.Max(baseBg.A, 0.95f));
            border = new Color(0.95f, 0.90f, 0.78f, 0.85f);
            shadowColor = new Color(slotColor.R, slotColor.G, slotColor.B, 0.42f);
            shadowSize = 5;
        }
        else
        {
            border = IsWoven
                ? new Color(slotColor.R, slotColor.G, slotColor.B, 0.62f)
                : new Color(1f, 1f, 1f, 0.14f);
            shadowColor = new Color(slotColor.R, slotColor.G, slotColor.B, IsWoven ? 0.24f : 0f);
            shadowSize = IsWoven ? 3 : 0;
        }

        if (_backgroundStyle != null)
        {
            _backgroundStyle.BgColor = baseBg;
            _backgroundStyle.BorderColor = border;
            _backgroundStyle.ShadowColor = shadowColor;
            _backgroundStyle.ShadowSize = shadowSize;
            if (_background != null)
            {
                _background.AddThemeStyleboxOverride("panel", _backgroundStyle);
            }
        }

        if (_frameStyle != null)
        {
            _frameStyle.BorderColor = _isCardSelected || hovered
                ? new Color(1f, 0.95f, 0.84f, 0.96f)
                : slotColor;
            _frameStyle.ShadowColor = new Color(slotColor.R, slotColor.G, slotColor.B, hovered || _isCardSelected ? 0.7f : 0.30f);
            _frameStyle.ShadowSize = _isCardSelected ? 8 : (hovered ? 6 : 2);
            if (_portraitFrame != null)
            {
                _portraitFrame.AddThemeStyleboxOverride("panel", _frameStyle);
            }
        }

        if (_wovenBadge != null)
        {
            _wovenBadge.Visible = IsWoven;
        }

        if (_countBadge != null)
        {
            _countBadge.Visible = CopyCount > 1;
        }

        if (_portrait != null)
        {
            _portrait.Modulate = hovered || _isCardSelected || IsWoven
                ? Colors.White
                : new Color(0.93f, 0.93f, 0.93f, 0.94f);
        }

        if (_nameLabel != null)
        {
            _nameLabel.AddThemeColorOverride(
                "font_color",
                IsWoven ? new Color(1f, 0.94f, 0.78f, 1f) : HornetCrestLayoutData.ParchmentTextColor);
        }
    }

    private void OnMouseEntered()
    {
        _hovered = true;
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.CrestMenuUiChangeSelectionSfx);
        ApplyVisualState();
        ItemHovered?.Invoke(this);
    }

    private void OnMouseExited()
    {
        _hovered = false;
        ApplyVisualState();
        ItemUnhovered?.Invoke(this);
    }

    private void OnFocusEntered()
    {
        _focusHovered = true;
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.CrestMenuUiChangeSelectionSfx);
        ApplyVisualState();
        ItemHovered?.Invoke(this);
    }

    private void OnFocusExited()
    {
        _focusHovered = false;
        ApplyVisualState();
        ItemUnhovered?.Invoke(this);
    }
}
