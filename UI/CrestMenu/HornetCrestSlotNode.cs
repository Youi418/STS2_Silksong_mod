using System;
using Godot;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Mechanics;

namespace SilksongMod.UI.CrestMenu;

/// <summary>
/// 纹章界面单个可视化槽位节点（继承 <see cref="Control"/>）：
/// - 三态渲染：已解锁空槽 / 已织入满槽（圆形裁切卡牌缩略图 + 彩色边框光环） / 锁定灰槽
///   （0.8f 缩放 + 锁定色混入 25% 槽位颜色 + 原版锁环与左右镜像侧锁）；
/// - 四角动态骨角选中光标，悬停或选中时平滑淡入缩放，悬停播放 ui_change_selection.wav；
/// - 鼠标左键按住锁定灰槽 1.5 秒：蓄力渐强震动 + 锁环渐亮微光（无黄色进度环）；中途松手 / 移出取消且不消耗纪念盒；
///   蓄满触发 <see cref="UnlockHoldCompleted"/>；无纪念盒时播放失败音并抖动并触发 <see cref="LockedUnlockDenied"/>；
/// - <see cref="PlayUnlockFlash"/> 播放原版 5 帧解锁爆闪动画（18 FPS，约 0.28 秒，缩放淡出后自动清理）；
/// - 支持 <see cref="SetLockedHighlight"/> 让锁定灰槽呈现温和金色脉冲呼吸提示；
/// - 支持手柄焦点：FocusEntered / FocusExited 与悬停视觉 / 右侧详情联动，提供确认 / 松开 / 卸下公开方法。
/// </summary>
public partial class HornetCrestSlotNode : Control
{
    /// <summary>长按解锁所需秒数（对齐 ui_crest_slot_unlock.wav 的 1.50s 高潮点）。</summary>
    public const float HoldDuration = 1.50f;

    private const float UnlockFlashFrameRate = 18f;
    private const int UnlockFlashFrameCount = 5;
    private static readonly Color UnlockHoldWarmGold = new(1.0f, 0.84f, 0.45f, 0.98f);

    private const string PortraitCropShaderCode = """
        shader_type canvas_item;
        void fragment() {
            vec2 p = UV * 2.0 - 1.0;
            float d = length(p);
            if (d > 1.0) {
                discard;
            }
            vec2 zoomed_uv = (UV - 0.5) / 1.42 + 0.5;
            vec4 tex = texture(TEXTURE, clamp(zoomed_uv, vec2(0.0), vec2(1.0)));
            float edge = 1.0 - smoothstep(0.96, 1.0, d);
            COLOR = vec4(tex.rgb, tex.a * edge);
        }
        """;

    private static ShaderMaterial? _portraitMaskMaterial;

    /// <summary>用户在非锁定槽位上点击（左键 / 右键）。</summary>
    public event Action<HornetCrestSlotNode>? SlotClicked;

    /// <summary>鼠标首次进入槽位。</summary>
    public event Action<HornetCrestSlotNode>? SlotHovered;

    /// <summary>鼠标离开槽位。</summary>
    public event Action<HornetCrestSlotNode>? SlotUnhovered;

    /// <summary>无【忆境纪念盒】时长按锁定灰槽（已由本节点播放失败音与抖动）。</summary>
    public event Action<HornetCrestSlotNode>? LockedUnlockDenied;

    /// <summary>锁定灰槽按下左键并开始蓄力（界面在此瞬间起播解锁音效）。</summary>
    public event Action<HornetCrestSlotNode>? UnlockHoldStarted;

    /// <summary>长按途中松手 / 移出取消蓄力（界面在此停止解锁音效）。</summary>
    public event Action<HornetCrestSlotNode>? UnlockHoldCancelled;

    /// <summary>锁定灰槽长按蓄满 1.50 秒，请求界面派发同步解锁（音效保持继续播放不中断）。</summary>
    public event Action<HornetCrestSlotNode>? UnlockHoldCompleted;

    /// <summary>手柄卸下键（X / □）在已织入的非锁定槽位上触发。</summary>
    public event Action<HornetCrestSlotNode>? SlotUnequipRequested;

    public HornetSlotColor Color { get; private set; } = HornetSlotColor.White;

    public int SlotIndex { get; private set; }

    public bool IsLocked { get; private set; }

    /// <summary>是否来自【蜕形纹章】的通用蓝 / 黄槽（槽位索引固定为 0）。</summary>
    public bool IsUniversal { get; private set; }

    public string? CardId { get; private set; }

    public string? CardTitle { get; private set; }

    public bool IsEmpty => !IsLocked && string.IsNullOrEmpty(CardId);

    /// <summary>当前玩家持有的【忆境纪念盒】数量（由纹章界面创建/刷新槽位时写入）。</summary>
    public int LocketCount { get; private set; }

    /// <summary>长按解锁蓄力进度（0..1），仅用于驱动震动 / 微光，不再绘制进度环。</summary>
    public float HoldProgress
    {
        get => _holdProgress;
        set
        {
            float clamped = Mathf.Clamp(value, 0f, 1f);
            if (Mathf.IsEqualApprox(_holdProgress, clamped))
            {
                return;
            }

            _holdProgress = clamped;
        }
    }

    /// <summary>当前是否处于长按蓄力状态（用于界面防误触/测试检查）。</summary>
    public bool IsHoldingUnlock => _isHoldingUnlock;

    private bool _setupDone;
    private bool _readyDone;
    private bool _hovered;
    private bool _focusHovered;
    private bool _selected;
    private float _holdProgress;
    private bool _lockedHighlightEnabled;

    private bool _isHoldingUnlock;
    private float _holdElapsed;
    private Vector2 _holdBasePosition;

    private TextureRect? _unlockFlashRect;
    private float _unlockFlashElapsed;
    private int _unlockFlashFrame;

    private Texture2D? _portraitTexture;
    private TextureRect? _slotBase;
    private TextureRect? _lockRing;
    private TextureRect? _lockSideLeft;
    private TextureRect? _lockSideRight;
    private TextureRect? _portraitRect;
    private Panel? _portraitFrame;
    private Control? _cursorLayer;
    private readonly TextureRect?[] _cursors = new TextureRect?[4];
    private Tween? _cursorTween;
    private Tween? _lockedHighlightTween;

    /// <summary>
    /// 配置槽位显示状态（必须在加入场景树前调用；可在加入前加载贴图）。
    /// </summary>
    public void Setup(
        HornetSlotColor color,
        int slotIndex,
        bool locked,
        bool universal,
        string? cardId,
        string? cardTitle,
        Texture2D? portraitTexture)
    {
        Color = color;
        SlotIndex = slotIndex;
        IsLocked = locked;
        IsUniversal = universal;
        CardId = string.IsNullOrEmpty(cardId) ? null : cardId;
        CardTitle = cardTitle;
        _portraitTexture = locked ? null : portraitTexture;
        _setupDone = true;

        if (_readyDone)
        {
            BuildVisuals();
            ApplyLayout();
        }
    }

    /// <summary>更新当前持有的纪念盒数量（影响长按是否可开启蓄力）。</summary>
    public void SetLocketCount(int count)
    {
        LocketCount = Math.Max(0, count);
    }

    /// <summary>开启 / 关闭锁定灰槽的温和金色脉冲呼吸提示。</summary>
    public void SetLockedHighlight(bool enabled)
    {
        _lockedHighlightEnabled = enabled;
        if (!_readyDone)
        {
            return;
        }

        KillLockedHighlightTween();
        UpdateLockedVisualColors();
        if (enabled && IsLocked && !_isHoldingUnlock)
        {
            StartLockedHighlightPulse();
        }
    }

    public override void _Ready()
    {
        _readyDone = true;
        ClipContents = false;
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseEntered += OnMouseEntered;
        MouseExited += OnMouseExited;
        FocusEntered += OnFocusEntered;
        FocusExited += OnFocusExited;
        Resized += OnResized;
        SetProcess(false);

        if (_setupDone)
        {
            BuildVisuals();
            ApplyLayout();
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
        KillCursorTween();
        KillLockedHighlightTween();
        _isHoldingUnlock = false;
        _holdProgress = 0f;
        _unlockFlashRect = null;
        SetProcess(false);
        base._ExitTree();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        if (_isHoldingUnlock)
        {
            _holdElapsed += dt;
            float progress = Mathf.Clamp(_holdElapsed / HoldDuration, 0f, 1f);
            HoldProgress = progress;
            ApplyHoldJitter(progress);
            UpdateLockedVisualColors();

            if (progress >= 1f)
            {
                CompleteUnlockHold();
            }
        }

        if (_unlockFlashRect != null && GodotObject.IsInstanceValid(_unlockFlashRect))
        {
            UpdateUnlockFlash(dt);
        }

        if (!_isHoldingUnlock
            && (_unlockFlashRect == null || !GodotObject.IsInstanceValid(_unlockFlashRect)))
        {
            SetProcess(false);
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton mouseButton || !mouseButton.Pressed)
        {
            if (@event is InputEventMouseButton releaseButton
                && releaseButton.ButtonIndex == MouseButton.Left
                && !releaseButton.Pressed
                && _isHoldingUnlock)
            {
                CancelUnlockHold(restorePosition: true);
                AcceptEvent();
            }

            return;
        }

        if (mouseButton.ButtonIndex == MouseButton.Right)
        {
            if (!IsLocked)
            {
                SlotClicked?.Invoke(this);
                AcceptEvent();
            }

            return;
        }

        if (mouseButton.ButtonIndex != MouseButton.Left)
        {
            return;
        }

        HandlePrimaryAccept();
        AcceptEvent();
    }

    /// <summary>
    /// 手柄确认键（Xbox A / PlayStation ×）按下：行为与鼠标左键点击一致。
    /// 锁定槽无纪念盒时失败抖动并通知界面；有纪念盒则进入 1.50 秒长按蓄力解锁；未锁定槽触发点击事件。
    /// </summary>
    public void OnGamepadAcceptPressed()
    {
        HandlePrimaryAccept();
    }

    /// <summary>手柄确认键松开：若正在长按解锁蓄力则取消并归位（不消耗纪念盒）。</summary>
    public void OnGamepadAcceptReleased()
    {
        if (_isHoldingUnlock)
        {
            CancelUnlockHold(restorePosition: true);
        }
    }

    /// <summary>手柄卸下键（Xbox X / PlayStation □）：仅对已织入的非锁定槽位生效。</summary>
    public void OnGamepadUnequipPressed()
    {
        if (!IsLocked && !IsEmpty)
        {
            SlotUnequipRequested?.Invoke(this);
        }
    }

    private void HandlePrimaryAccept()
    {
        if (IsLocked)
        {
            if (LocketCount <= 0)
            {
                HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.CrestMenuUiFailureSfx);
                PlayShake();
                LockedUnlockDenied?.Invoke(this);
            }
            else
            {
                BeginUnlockHold();
            }

            return;
        }

        SlotClicked?.Invoke(this);
    }

    /// <summary>由界面在响应式布局或状态变化时设置选中态（显示骨角光标）。</summary>
    public void SetSelected(bool selected)
    {
        if (_selected == selected)
        {
            return;
        }

        _selected = selected;
        UpdateCursorVisual(true);
    }

    /// <summary>不可操作 / 失败时播放绑定到本节点的确定性抖动 Tween。</summary>
    public void PlayShake()
    {
        if (!GodotObject.IsInstanceValid(this))
        {
            return;
        }

        Vector2 origin = _isHoldingUnlock ? _holdBasePosition : Position;
        Tween tween = CreateTween();
        float[] offsets = [4.0f, -3.5f, 2.5f, -1.5f, 0.0f];
        for (int i = 0; i < offsets.Length; i++)
        {
            tween.TweenProperty(this, "position", origin + new Vector2(offsets[i], 0f), 0.035f);
        }

        tween.TweenProperty(this, "position", origin, 0.03f);
    }

    /// <summary>
    /// 在槽位正中发现原版 5 帧解锁爆闪（18 FPS，约 0.28 秒），叠加发光缩放淡出并自动清理。
    /// </summary>
    public void PlayUnlockFlash()
    {
        CleanupUnlockFlash();
        Texture2D? firstFrame = HornetCrestLayoutData.LoadTexture(
            SilksongAssetPaths.CrestMenuUnlockFlashTexture(0));
        if (firstFrame == null || !IsInsideTree())
        {
            return;
        }

        TextureRect flash = new()
        {
            Name = "UnlockFlash",
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Texture = firstFrame,
            Material = new CanvasItemMaterial
            {
                BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
            },
            Modulate = new Color(1f, 1f, 1f, 0f),
        };
        AddChild(flash);
        _unlockFlashRect = flash;
        _unlockFlashElapsed = 0f;
        _unlockFlashFrame = 0;
        UpdateUnlockFlash(0f);
        SetProcess(true);
    }

    /// <summary>释放静态共享圆形裁切材质（进程退出时统一调用）。</summary>
    public static void ReleaseSharedResources()
    {
        _portraitMaskMaterial = null;
    }

    /// <summary>供左侧工具库等同类缩略图复用的圆形裁切材质。</summary>
    internal static ShaderMaterial GetSharedPortraitMaskMaterial()
    {
        return GetPortraitMaskMaterial();
    }

    private static ShaderMaterial GetPortraitMaskMaterial()
    {
        if (_portraitMaskMaterial != null)
        {
            return _portraitMaskMaterial;
        }

        Shader shader = new()
        {
            Code = PortraitCropShaderCode,
        };
        _portraitMaskMaterial = new ShaderMaterial
        {
            Shader = shader,
        };
        return _portraitMaskMaterial;
    }

    private void BeginUnlockHold()
    {
        _isHoldingUnlock = true;
        _holdElapsed = 0f;
        _holdBasePosition = Position;
        HoldProgress = 0f;
        KillLockedHighlightTween();
        UpdateLockedVisualColors();
        SetProcess(true);
        UnlockHoldStarted?.Invoke(this);
    }

    private void CompleteUnlockHold()
    {
        _isHoldingUnlock = false;
        _holdElapsed = 0f;
        HoldProgress = 0f;
        Position = _holdBasePosition;
        UpdateLockedVisualColors();
        if (_lockedHighlightEnabled)
        {
            StartLockedHighlightPulse();
        }

        if (_unlockFlashRect == null)
        {
            SetProcess(false);
        }

        UnlockHoldCompleted?.Invoke(this);
    }

    private void CancelUnlockHold(bool restorePosition)
    {
        if (!_isHoldingUnlock)
        {
            return;
        }

        _isHoldingUnlock = false;
        _holdElapsed = 0f;
        HoldProgress = 0f;
        if (restorePosition)
        {
            Position = _holdBasePosition;
        }

        UpdateLockedVisualColors();
        if (_lockedHighlightEnabled)
        {
            StartLockedHighlightPulse();
        }

        if (_unlockFlashRect == null)
        {
            SetProcess(false);
        }

        UnlockHoldCancelled?.Invoke(this);
    }

    private void ApplyHoldJitter(float progress)
    {
        float amplitude = Mathf.Lerp(1.0f, 4.5f, progress);
        float t = _holdElapsed;
        Vector2 offset = new(
            Mathf.Sin(t * 58f) * amplitude,
            Mathf.Cos(t * 44f) * amplitude * 0.7f);
        Position = _holdBasePosition + offset;
    }

    private void UpdateUnlockFlash(float delta)
    {
        if (_unlockFlashRect == null || !GodotObject.IsInstanceValid(_unlockFlashRect))
        {
            CleanupUnlockFlash();
            return;
        }

        _unlockFlashElapsed += delta;
        float duration = UnlockFlashFrameCount / UnlockFlashFrameRate;
        float normalized = Mathf.Clamp(_unlockFlashElapsed / duration, 0f, 1f);
        int frame = Mathf.Clamp(
            (int)(_unlockFlashElapsed * UnlockFlashFrameRate),
            0,
            UnlockFlashFrameCount - 1);
        if (frame != _unlockFlashFrame)
        {
            _unlockFlashFrame = frame;
            _unlockFlashRect.Texture = HornetCrestLayoutData.LoadTexture(
                SilksongAssetPaths.CrestMenuUnlockFlashTexture(frame));
        }

        float baseSize = Mathf.Max(Size.X, Size.Y) * 1.35f;
        _unlockFlashRect.Size = new Vector2(baseSize, baseSize);
        _unlockFlashRect.Position = Size * 0.5f - _unlockFlashRect.Size * 0.5f;
        _unlockFlashRect.PivotOffset = _unlockFlashRect.Size * 0.5f;
        float scale = Mathf.Lerp(0.82f, 1.48f, normalized);
        _unlockFlashRect.Scale = new Vector2(scale, scale);
        float alpha = Mathf.Clamp(1f - normalized * normalized, 0f, 1f);
        _unlockFlashRect.Modulate = new Color(1f, 1f, 1f, alpha);

        if (_unlockFlashElapsed >= duration)
        {
            CleanupUnlockFlash();
        }
    }

    private void CleanupUnlockFlash()
    {
        if (_unlockFlashRect != null && GodotObject.IsInstanceValid(_unlockFlashRect))
        {
            _unlockFlashRect.QueueFree();
        }

        _unlockFlashRect = null;
        _unlockFlashElapsed = 0f;
        _unlockFlashFrame = 0;
    }

    private void BuildVisuals()
    {
        foreach (Node child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }

        _slotBase = null;
        _lockRing = null;
        _lockSideLeft = null;
        _lockSideRight = null;
        _portraitRect = null;
        _portraitFrame = null;
        _cursorLayer = null;
        _unlockFlashRect = null;
        for (int i = 0; i < _cursors.Length; i++)
        {
            _cursors[i] = null;
        }

        bool equipped = !IsLocked && !string.IsNullOrEmpty(CardId);
        string basePath = IsLocked
            ? SilksongAssetPaths.CrestMenuSlotLockedFillTexture
            : HornetCrestLayoutData.GetSlotTexturePath(Color, equipped);
        _slotBase = new TextureRect
        {
            Name = "SlotBase",
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Texture = HornetCrestLayoutData.LoadTexture(basePath),
        };
        AddChild(_slotBase);

        if (IsLocked)
        {
            _lockRing = CreateLockedOverlayTextureRect(
                "LockRing",
                SilksongAssetPaths.CrestMenuSlotLockRingTexture);
            _lockSideLeft = CreateLockedOverlayTextureRect(
                "LockSideLeft",
                SilksongAssetPaths.CrestMenuSlotLockSideTexture);
            _lockSideRight = CreateLockedOverlayTextureRect(
                "LockSideRight",
                SilksongAssetPaths.CrestMenuSlotLockSideTexture);
            _lockSideRight.FlipH = true;
        }

        if (equipped)
        {
            if (_portraitTexture != null)
            {
                _portraitRect = new TextureRect
                {
                    Name = "Portrait",
                    MouseFilter = MouseFilterEnum.Ignore,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                    Texture = _portraitTexture,
                    Material = GetPortraitMaskMaterial(),
                };
                AddChild(_portraitRect);
            }

            Color slotColor = HornetCrestLayoutData.GetSlotColor(Color);
            StyleBoxFlat frameStyle = new()
            {
                BgColor = Colors.Transparent,
                DrawCenter = false,
                BorderColor = slotColor,
                BorderWidthLeft = 3,
                BorderWidthTop = 3,
                BorderWidthRight = 3,
                BorderWidthBottom = 3,
                CornerRadiusTopLeft = 100,
                CornerRadiusTopRight = 100,
                CornerRadiusBottomLeft = 100,
                CornerRadiusBottomRight = 100,
                ShadowColor = new Color(slotColor.R, slotColor.G, slotColor.B, 0.62f),
                ShadowSize = 9,
            };
            _portraitFrame = new Panel
            {
                Name = "PortraitFrame",
                MouseFilter = MouseFilterEnum.Ignore,
            };
            _portraitFrame.AddThemeStyleboxOverride("panel", frameStyle);
            AddChild(_portraitFrame);
        }

        // 四角骨角选中光标置于最上层（四象限镜像）。
        _cursorLayer = new Control
        {
            Name = "SelectionCursors",
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = new Color(1f, 1f, 1f, 0f),
        };
        AddChild(_cursorLayer);
        Texture2D? cursorTexture = HornetCrestLayoutData.LoadTexture(SilksongAssetPaths.CrestMenuSelectionCursorTexture);
        for (int i = 0; i < 4; i++)
        {
            TextureRect cursor = new()
            {
                Name = $"Cursor{i}",
                MouseFilter = MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Texture = cursorTexture,
                FlipH = i == 1 || i == 3,
                FlipV = i >= 2,
            };
            _cursorLayer.AddChild(cursor);
            _cursors[i] = cursor;
        }

        UpdateLockedVisualColors();
        UpdateCursorVisual(false);
        if (_lockedHighlightEnabled && IsLocked && !_isHoldingUnlock)
        {
            StartLockedHighlightPulse();
        }
    }

    private TextureRect CreateLockedOverlayTextureRect(string name, string texturePath)
    {
        return new TextureRect
        {
            Name = name,
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Texture = HornetCrestLayoutData.LoadTexture(texturePath),
            Modulate = HornetCrestLayoutData.GetLockedSlotHintColor(Color),
        };
    }

    private void OnResized()
    {
        if (_isHoldingUnlock)
        {
            CancelUnlockHold(restorePosition: true);
        }

        ApplyLayout();
    }

    private void ApplyLayout()
    {
        if (!_readyDone)
        {
            return;
        }

        float width = Size.X;
        float height = Size.Y;
        if (width <= 1f || height <= 1f)
        {
            return;
        }

        Vector2 center = Size * 0.5f;
        Color slotColor = HornetCrestLayoutData.GetSlotColor(Color);

        if (_slotBase != null)
        {
            if (IsLocked)
            {
                Vector2 lockedBaseSize = Size * 1.18f;
                _slotBase.Position = center - lockedBaseSize * 0.5f;
                _slotBase.Size = lockedBaseSize;
            }
            else
            {
                Vector2 visualBaseSize = Size * 1.52f;
                _slotBase.Position = center - visualBaseSize * 0.5f;
                _slotBase.Size = visualBaseSize;
                _slotBase.Modulate = slotColor;
            }
        }

        if (IsLocked)
        {
            if (_lockRing != null)
            {
                float ringSize = Mathf.Min(width, height) * 1.38f;
                _lockRing.Position = center - new Vector2(ringSize, ringSize) * 0.5f;
                _lockRing.Size = new Vector2(ringSize, ringSize);
            }

            float sideWidth = width * 0.68f;
            float sideHeight = height * 1.16f;
            float sideY = center.Y - sideHeight * 0.5f;
            if (_lockSideLeft != null)
            {
                _lockSideLeft.Position = new Vector2(-width * 0.20f, sideY);
                _lockSideLeft.Size = new Vector2(sideWidth, sideHeight);
            }

            if (_lockSideRight != null)
            {
                _lockSideRight.Position = new Vector2(width - sideWidth + width * 0.20f, sideY);
                _lockSideRight.Size = new Vector2(sideWidth, sideHeight);
            }
        }

        if (!IsLocked && !string.IsNullOrEmpty(CardId))
        {
            float portraitSize = Mathf.Min(width, height) * 0.84f;
            Vector2 portraitPos = center - new Vector2(portraitSize, portraitSize) * 0.5f;
            if (_portraitRect != null)
            {
                _portraitRect.Position = portraitPos;
                _portraitRect.Size = new Vector2(portraitSize, portraitSize);
            }

            if (_portraitFrame != null)
            {
                float frameSize = portraitSize + 6f;
                _portraitFrame.Position = center - new Vector2(frameSize, frameSize) * 0.5f;
                _portraitFrame.Size = new Vector2(frameSize, frameSize);
            }
        }

        if (_cursorLayer != null)
        {
            _cursorLayer.Position = Vector2.Zero;
            _cursorLayer.Size = Size;
            _cursorLayer.PivotOffset = center;

            float cursorSize = Mathf.Min(width, height) * 0.38f;
            float overhang = Mathf.Min(width, height) * 0.06f;
            Vector2[] positions =
            [
                new Vector2(-overhang, -overhang),
                new Vector2(width - cursorSize + overhang, -overhang),
                new Vector2(-overhang, height - cursorSize + overhang),
                new Vector2(width - cursorSize + overhang, height - cursorSize + overhang),
            ];
            for (int i = 0; i < _cursors.Length; i++)
            {
                TextureRect? cursor = _cursors[i];
                if (cursor == null)
                {
                    continue;
                }

                cursor.Position = positions[i];
                cursor.Size = new Vector2(cursorSize, cursorSize);
            }
        }

        if (IsLocked && (_isHoldingUnlock || !_lockedHighlightEnabled))
        {
            UpdateLockedVisualColors();
        }

        if (_unlockFlashRect != null && GodotObject.IsInstanceValid(_unlockFlashRect))
        {
            UpdateUnlockFlash(0f);
        }
    }

    private void UpdateLockedVisualColors()
    {
        if (!IsLocked)
        {
            return;
        }

        Color hintColor = HornetCrestLayoutData.GetLockedSlotHintColor(Color);
        if (_slotBase != null)
        {
            _slotBase.Modulate = hintColor;
        }

        Color ringColor = hintColor.Lerp(UnlockHoldWarmGold, _holdProgress);
        if (_lockRing != null)
        {
            _lockRing.Modulate = ringColor;
        }

        if (_lockSideLeft != null)
        {
            _lockSideLeft.Modulate = ringColor;
        }

        if (_lockSideRight != null)
        {
            _lockSideRight.Modulate = ringColor;
        }
    }

    private void StartLockedHighlightPulse()
    {
        KillLockedHighlightTween();
        if (!IsLocked || _lockRing == null)
        {
            return;
        }

        Color baseColor = HornetCrestLayoutData.GetLockedSlotHintColor(Color);
        Color pulseColor = new(1.0f, 0.84f, 0.45f, 0.98f);
        Tween tween = CreateTween();
        tween.SetLoops();
        tween.TweenProperty(_lockRing, "modulate", pulseColor, 0.9f)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
        if (_lockSideLeft != null)
        {
            tween.Parallel().TweenProperty(_lockSideLeft, "modulate", pulseColor, 0.9f)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);
        }

        if (_lockSideRight != null)
        {
            tween.Parallel().TweenProperty(_lockSideRight, "modulate", pulseColor, 0.9f)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);
        }

        tween.TweenProperty(_lockRing, "modulate", baseColor, 0.9f)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
        if (_lockSideLeft != null)
        {
            tween.Parallel().TweenProperty(_lockSideLeft, "modulate", baseColor, 0.9f)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);
        }

        if (_lockSideRight != null)
        {
            tween.Parallel().TweenProperty(_lockSideRight, "modulate", baseColor, 0.9f)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);
        }

        _lockedHighlightTween = tween;
    }

    private void KillLockedHighlightTween()
    {
        if (_lockedHighlightTween != null && GodotObject.IsInstanceValid(_lockedHighlightTween))
        {
            _lockedHighlightTween.Kill();
        }

        _lockedHighlightTween = null;
    }

    private void OnMouseEntered()
    {
        _hovered = true;
        PlayHoverEnterVisual();
    }

    private void OnMouseExited()
    {
        if (_isHoldingUnlock)
        {
            CancelUnlockHold(restorePosition: true);
        }

        _hovered = false;
        UpdateCursorVisual(true);
        SlotUnhovered?.Invoke(this);
    }

    private void OnFocusEntered()
    {
        _focusHovered = true;
        PlayHoverEnterVisual();
    }

    private void OnFocusExited()
    {
        _focusHovered = false;
        if (_isHoldingUnlock)
        {
            CancelUnlockHold(restorePosition: true);
        }

        UpdateCursorVisual(true);
        SlotUnhovered?.Invoke(this);
    }

    private void PlayHoverEnterVisual()
    {
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.CrestMenuUiChangeSelectionSfx);
        UpdateCursorVisual(true);
        SlotHovered?.Invoke(this);
    }

    private void UpdateCursorVisual(bool animate)
    {
        if (_cursorLayer == null || !GodotObject.IsInstanceValid(_cursorLayer))
        {
            return;
        }

        bool active = _hovered || _focusHovered || _selected;
        float targetAlpha = active ? 1f : 0f;
        Vector2 targetScale = active ? Vector2.One : new Vector2(0.92f, 0.92f);

        KillCursorTween();
        if (!animate || !IsInsideTree())
        {
            _cursorLayer.Modulate = new Color(1f, 1f, 1f, targetAlpha);
            _cursorLayer.Scale = targetScale;
            return;
        }

        _cursorTween = CreateTween();
        _cursorTween.SetParallel(true);
        _cursorTween.TweenProperty(_cursorLayer, "modulate:a", targetAlpha, 0.14f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        _cursorTween.TweenProperty(_cursorLayer, "scale", targetScale, 0.14f)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
    }

    private void KillCursorTween()
    {
        if (_cursorTween != null && GodotObject.IsInstanceValid(_cursorTween))
        {
            _cursorTween.Kill();
        }

        _cursorTween = null;
    }
}
