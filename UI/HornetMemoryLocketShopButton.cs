using System;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using SilksongMod.Relics;

namespace SilksongMod.UI;

/// <summary>
/// 商店常驻购买【忆境纪念盒】按钮（基础 100 金/个，不限次数，不占原版 3 个遗物槽）：
/// - 挂载在 <c>NMerchantInventory</c> 的 <c>%SlotsContainer</c> 下、删牌大按钮正下方空闲地毯区域；
/// - 三行文案：标题「忆境纪念盒」、实时折后价格（享受【会员卡】等原版商店折扣；金币不足标红）、简短效果说明；
/// - 订阅本地玩家 <see cref="Player.GoldChanged"/> 并在 <see cref="_ExitTree"/> 退订，
///   根据「是否仍有锁定灰槽」与「金币是否足够」实时切换可见性/置灰/价格颜色；
/// - 鼠标悬停展示完整遗物提示（<c>ModelDb.Relic&lt;HornetMemoryLocketRelic&gt;().HoverTips</c>）；
/// - 点击后通过 <see cref="HornetCrestSyncAction.DispatchAsync"/> 全端同步扣款并仅向购买者发放
///   1 个 <see cref="HornetMemoryLocketRelic"/>，完成后立即刷新按钮状态；
/// - 支持手柄焦点：金色 3px 高亮 focus 样式、聚焦时显示遗物悬停提示，A / ×（ui_accept / ui_select）触发购买。
/// </summary>
public partial class HornetMemoryLocketShopButton : Button
{
    public const string NodeName = "HornetMemoryLocketShopButton";
    public const decimal ItemCost = 100m;

    public static readonly Vector2 ButtonSize = new(250f, 82f);

    private const string LocTable = "relics";
    private const string RelicTitleKey = "SILKSONG_MOD_RELIC_HORNET_MEMORY_LOCKET_RELIC.title";
    private const string PriceFormatKey = "SILKSONG_MOD_UI_MERCHANT_MEMORY_LOCKET.price_format";
    private const string EffectShortKey = "SILKSONG_MOD_UI_MERCHANT_MEMORY_LOCKET.effect_short";
    private const string IconFileStem = "silksong_mod_relic_hornet_memory_locket";

    private Player? _player;
    private TextureRect? _icon;
    private Label? _titleLabel;
    private Label? _priceLabel;
    private Label? _effectLabel;
    private bool _isPurchasing;

    /// <summary>绑定本地玩家并订阅金币变化（重复调用会自动退订旧订阅）。</summary>
    public void Initialize(Player player)
    {
        if (_player != null)
        {
            _player.GoldChanged -= OnGoldChanged;
        }

        _player = player;
        _player.GoldChanged += OnGoldChanged;
        if (IsNodeReady())
        {
            RefreshState();
        }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.All;
        CustomMinimumSize = ButtonSize;
        Size = ButtonSize;
        Text = string.Empty;

        AddThemeStyleboxOverride("normal", CreateStyleBox(new Color(0.16f, 0.12f, 0.08f, 0.94f), new Color("C7A35B")));
        AddThemeStyleboxOverride("hover", CreateStyleBox(new Color(0.22f, 0.17f, 0.11f, 0.97f), new Color("F0D28A")));
        AddThemeStyleboxOverride("pressed", CreateStyleBox(new Color(0.11f, 0.08f, 0.05f, 0.98f), new Color("C7A35B")));
        AddThemeStyleboxOverride("focus", CreateFocusStyleBox());
        AddThemeStyleboxOverride("disabled", CreateStyleBox(new Color(0.12f, 0.11f, 0.10f, 0.82f), new Color(0.45f, 0.42f, 0.38f, 0.9f)));
        SetProcessInput(true);

        _icon = new TextureRect
        {
            Name = "Icon",
            MouseFilter = MouseFilterEnum.Ignore,
            Position = new Vector2(8f, 14f),
            Size = new Vector2(54f, 54f),
            CustomMinimumSize = new Vector2(54f, 54f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Texture = LoadIconTexture(),
        };
        AddChild(_icon);

        _titleLabel = new Label
        {
            Name = "Title",
            MouseFilter = MouseFilterEnum.Ignore,
            Position = new Vector2(68f, 4f),
            Size = new Vector2(176f, 25f),
            Text = LocStringOrDefault(RelicTitleKey, "忆境纪念盒"),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        ApplyLabelTheme(_titleLabel, Colors.White, 19, 6);
        AddChild(_titleLabel);

        _priceLabel = new Label
        {
            Name = "Price",
            MouseFilter = MouseFilterEnum.Ignore,
            Position = new Vector2(68f, 27f),
            Size = new Vector2(176f, 25f),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        ApplyLabelTheme(_priceLabel, StsColors.gold, 19, 6);
        AddChild(_priceLabel);

        _effectLabel = new Label
        {
            Name = "Effect",
            MouseFilter = MouseFilterEnum.Ignore,
            Position = new Vector2(68f, 52f),
            Size = new Vector2(176f, 24f),
            Text = LocStringOrDefault(EffectShortKey, "解锁任意纹章 1 个锁定灰槽"),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        ApplyLabelTheme(_effectLabel, new Color(0.78f, 0.78f, 0.78f, 0.95f), 12, 4);
        AddChild(_effectLabel);

        Pressed += OnPressed;
        MouseEntered += OnMouseEntered;
        MouseExited += OnMouseExited;
        FocusEntered += OnFocusEntered;
        FocusExited += OnFocusExited;
        RefreshState();
    }

    public override void _ExitTree()
    {
        Pressed -= OnPressed;
        MouseEntered -= OnMouseEntered;
        MouseExited -= OnMouseExited;
        FocusEntered -= OnFocusEntered;
        FocusExited -= OnFocusExited;
        NHoverTipSet.Remove(this);
        if (_player != null)
        {
            _player.GoldChanged -= OnGoldChanged;
            _player = null;
        }
    }

    /// <summary>按当前锁定灰槽与金币状态刷新按钮可见性、可用性和价格文字颜色。</summary>
    public void RefreshState()
    {
        if (_player == null)
        {
            Visible = false;
            Disabled = true;
            NHoverTipSet.Remove(this);
            return;
        }

        bool hasLockedSlots = WeaverSpindle.HasAnyLockedCrestSlot(_player);
        Visible = hasLockedSlots;
        if (!hasLockedSlots)
        {
            Disabled = true;
            NHoverTipSet.Remove(this);
            return;
        }

        int effectivePrice = GetEffectivePrice(_player);
        bool canAfford = _player.Gold >= effectivePrice;
        Disabled = !canAfford || _isPurchasing;
        if (Disabled)
        {
            NHoverTipSet.Remove(this);
        }

        if (_titleLabel != null)
        {
            string title = LocStringOrDefault(RelicTitleKey, "忆境纪念盒");
            if (!string.Equals(_titleLabel.Text, title, StringComparison.Ordinal))
            {
                _titleLabel.Text = title;
            }
        }

        if (_priceLabel != null)
        {
            string priceText = FormatPrice(effectivePrice);
            if (!string.Equals(_priceLabel.Text, priceText, StringComparison.Ordinal))
            {
                _priceLabel.Text = priceText;
            }

            Color priceColor = canAfford ? StsColors.gold : StsColors.red;
            if (_priceLabel.GetThemeColor(ThemeConstants.Label.FontColor) != priceColor)
            {
                _priceLabel.AddThemeColorOverride(ThemeConstants.Label.FontColor, priceColor);
            }
        }

        if (_effectLabel != null)
        {
            string effectText = LocStringOrDefault(EffectShortKey, "解锁任意纹章 1 个锁定灰槽");
            if (!string.Equals(_effectLabel.Text, effectText, StringComparison.Ordinal))
            {
                _effectLabel.Text = effectText;
            }
        }
    }

    private void OnGoldChanged()
    {
        RefreshState();
    }

    public override void _Input(InputEvent @event)
    {
        if (!HasFocus() || Disabled || _isPurchasing || !IsVisibleInTree())
        {
            return;
        }

        bool isConfirm = false;
        if (HornetGamepadSupport.TryDecodeGamepadAction(@event, out HornetGamepadAction action, out bool pressed))
        {
            isConfirm = action == HornetGamepadAction.Confirm && pressed;
        }
        else if (@event is InputEventAction actionEvent && HornetGamepadSupport.IsGamepadActive)
        {
            string actionName = actionEvent.Action.ToString();
            isConfirm = actionEvent.Pressed
                        && (actionName is "ui_select" or "ui_confirm" or "ui_accept");
        }

        if (isConfirm)
        {
            OnPressed();
            GetViewport()?.SetInputAsHandled();
        }
    }

    private void OnMouseEntered()
    {
        if (_player == null || !Visible)
        {
            return;
        }

        try
        {
            NHoverTipSet.Remove(this);
            NHoverTipSet.CreateAndShow(this, ModelDb.Relic<HornetMemoryLocketRelic>().HoverTips);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 显示忆境纪念盒商店提示失败（已忽略）: {ex.Message}");
        }
    }

    private void OnMouseExited()
    {
        NHoverTipSet.Remove(this);
    }

    private void OnFocusEntered()
    {
        OnMouseEntered();
    }

    private void OnFocusExited()
    {
        OnMouseExited();
    }

    private void OnPressed()
    {
        TaskHelper.RunSafely(TryPurchaseAsync());
    }

    private async Task TryPurchaseAsync()
    {
        if (_isPurchasing || _player == null)
        {
            return;
        }

        Player player = _player;
        _isPurchasing = true;
        RefreshState();
        try
        {
            int price = GetEffectivePrice(player);
            if (player.Gold < price || !WeaverSpindle.HasAnyLockedCrestSlot(player))
            {
                return;
            }

            bool dispatched = await HornetCrestSyncAction.DispatchAsync(
                player,
                HornetCrestSyncOp.PurchaseMemoryLocket);
            if (!dispatched)
            {
                Log.Warn("[SilksongMod] 商店购买忆境纪念盒联机同步未确认完成（超时或未连接）。");
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 商店购买忆境纪念盒失败（已忽略）: {ex}");
        }
        finally
        {
            _isPurchasing = false;
            if (GodotObject.IsInstanceValid(this))
            {
                RefreshState();
            }
        }
    }

    private static Texture2D? LoadIconTexture()
    {
        string path = SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(IconFileStem),
            SilksongAssetPaths.VanillaRelicIconPlaceholder);
        try
        {
            return ResourceLoader.Exists(path)
                ? ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse)
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static StyleBoxFlat CreateStyleBox(Color background, Color border)
    {
        return new StyleBoxFlat
        {
            BgColor = background,
            BorderColor = border,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 4f,
            ContentMarginRight = 4f,
            ContentMarginTop = 4f,
            ContentMarginBottom = 4f,
        };
    }

    /// <summary>手柄焦点样式：金色 3px 高亮描边 + 轻微提亮背景，保证当前选中项一眼可辨。</summary>
    private static StyleBoxFlat CreateFocusStyleBox()
    {
        return new StyleBoxFlat
        {
            BgColor = new Color(0.27f, 0.21f, 0.13f, 0.98f),
            BorderColor = new Color(1.0f, 0.88f, 0.45f, 1.0f),
            BorderWidthLeft = 3,
            BorderWidthTop = 3,
            BorderWidthRight = 3,
            BorderWidthBottom = 3,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ShadowColor = new Color(1.0f, 0.88f, 0.45f, 0.45f),
            ShadowSize = 6,
            ContentMarginLeft = 4f,
            ContentMarginRight = 4f,
            ContentMarginTop = 4f,
            ContentMarginBottom = 4f,
        };
    }

    private static void ApplyLabelTheme(Label label, Color color, int fontSize, int outlineSize)
    {
        label.AddThemeColorOverride(ThemeConstants.Label.FontColor, color);
        label.AddThemeColorOverride(ThemeConstants.Label.FontOutlineColor, Colors.Black);
        label.AddThemeFontSizeOverride(ThemeConstants.Label.FontSize, fontSize);
        label.AddThemeConstantOverride(ThemeConstants.Label.OutlineSize, outlineSize);
    }

    private static string FormatPrice(int price)
    {
        try
        {
            LocString loc = new(LocTable, PriceFormatKey);
            loc.Add("Cost", price);
            string text = loc.GetFormattedText();
            if (!string.IsNullOrEmpty(text))
            {
                return text;
            }
        }
        catch (Exception)
        {
            // 回退到纯字符串拼接。
        }

        return $"{price} 金币";
    }

    /// <summary>
    /// 计算【忆境纪念盒】当前实时折后价格：以基础 100 金币为基数，经过原版
    /// <see cref="Hook.ModifyMerchantPrice"/>（如【会员卡】50% 折扣、【信使】20% 折扣等）计算，
    /// 最低不低于 0；UI 显示与全端同步扣款统一调用本方法，保证结果一致。
    /// </summary>
    public static int GetEffectivePrice(Player player)
    {
        if (player == null)
        {
            return BaseItemCost;
        }

        try
        {
            MerchantEntry entry = new MemoryLocketPricingEntry(player, BaseItemCost);
            decimal modified = Hook.ModifyMerchantPrice(player.RunState, player, entry, ItemCost);
            if (modified <= 0m)
            {
                return 0;
            }

            return (int)modified;
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 计算忆境纪念盒商店折扣价格失败（已回退基础价）: {ex.Message}");
            return BaseItemCost;
        }
    }

    private const int BaseItemCost = 100;

    /// <summary>仅用于承接原版商店价格钩子计算的轻量条目占位（不进入商店库存，不参与实际商品上下架）。</summary>
    private sealed class MemoryLocketPricingEntry : MerchantEntry
    {
        public MemoryLocketPricingEntry(Player player, int baseCost)
            : base(player)
        {
            _cost = baseCost;
        }

        public override bool IsStocked => true;

        /// <summary>返回固定基数，避免钩子实现访问 entry.Cost 时再次触发 Hook.ModifyMerchantPrice 形成递归。</summary>
        public override int Cost => _cost;

        public override void CalcCost()
        {
        }

        protected override Task<(bool, int)> OnTryPurchaseInternal(MerchantInventory? inventory, bool ignoreCost)
        {
            return Task.FromResult<(bool, int)>((false, 0));
        }

        protected override void ClearAfterPurchase()
        {
        }

        protected override void RestockAfterPurchase(MerchantInventory? inventory)
        {
        }
    }

    private static string LocStringOrDefault(string key, string fallback)
    {
        try
        {
            string? text = new LocString(LocTable, key).GetFormattedText();
            return string.IsNullOrEmpty(text) ? fallback : text;
        }
        catch (Exception)
        {
            return fallback;
        }
    }
}
