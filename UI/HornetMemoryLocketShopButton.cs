using System;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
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
/// 商店常驻购买【忆境纪念盒】按钮（100 金/个，不限次数，不占原版 3 个遗物槽）：
/// - 挂载在 <c>NMerchantInventory</c> 的 <c>%SlotsContainer</c> 下、删牌大按钮正下方空闲地毯区域；
/// - 三行文案：标题「忆境纪念盒」、价格「100 金币」（金币不足标红）、简短效果说明；
/// - 订阅本地玩家 <see cref="Player.GoldChanged"/> 并在 <see cref="_ExitTree"/> 退订，
///   根据「是否仍有锁定灰槽」与「金币是否足够」实时切换可见性/置灰/价格颜色；
/// - 鼠标悬停展示完整遗物提示（<c>ModelDb.Relic&lt;HornetMemoryLocketRelic&gt;().HoverTips</c>）；
/// - 点击后扣除 100 金币并直接发放 <see cref="HornetMemoryLocketRelic"/>，
///   弹出选槽解锁弹窗；完成后立即刷新按钮状态，可连续购买直到金币不足或全部灰槽解锁。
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
        AddThemeStyleboxOverride("focus", CreateStyleBox(new Color(0.22f, 0.17f, 0.11f, 0.97f), new Color("F0D28A")));
        AddThemeStyleboxOverride("disabled", CreateStyleBox(new Color(0.12f, 0.11f, 0.10f, 0.82f), new Color(0.45f, 0.42f, 0.38f, 0.9f)));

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
        RefreshState();
    }

    public override void _ExitTree()
    {
        Pressed -= OnPressed;
        MouseEntered -= OnMouseEntered;
        MouseExited -= OnMouseExited;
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

        bool canAfford = _player.Gold >= ItemCost;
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
            string priceText = FormatPrice();
            if (!string.Equals(_priceLabel.Text, priceText, StringComparison.Ordinal))
            {
                _priceLabel.Text = priceText;
            }

            _priceLabel.AddThemeColorOverride(
                ThemeConstants.Label.FontColor,
                canAfford ? StsColors.gold : StsColors.red);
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
            if (player.Gold < ItemCost || !WeaverSpindle.HasAnyLockedCrestSlot(player))
            {
                return;
            }

            await PlayerCmd.LoseGold(ItemCost, player);
            await RelicCmd.Obtain<HornetMemoryLocketRelic>(player);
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

    private static void ApplyLabelTheme(Label label, Color color, int fontSize, int outlineSize)
    {
        label.AddThemeColorOverride(ThemeConstants.Label.FontColor, color);
        label.AddThemeColorOverride(ThemeConstants.Label.FontOutlineColor, Colors.Black);
        label.AddThemeFontSizeOverride(ThemeConstants.Label.FontSize, fontSize);
        label.AddThemeConstantOverride(ThemeConstants.Label.OutlineSize, outlineSize);
    }

    private static string FormatPrice()
    {
        try
        {
            LocString loc = new(LocTable, PriceFormatKey);
            loc.Add("Cost", (int)ItemCost);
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

        return $"{ItemCost.ToString("0")} 金币";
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
