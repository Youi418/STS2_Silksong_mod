using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 为大黄蜂卡牌在描述区域垫一层不透明暗酒红底板（#2B0A11）。
/// 节点层级：位于 Highlight 之上，Portrait（卡图）/ PortraitBorder（肖像边框）/
/// DescriptionLabel（文字）与 Frame 之下，用来挡住透明卡框背后透出的原版高亮底光，
/// 同时不遮挡卡图、卡框与描述文字。仅匹配大黄蜂自己的卡池/卡牌，不影响铁甲战士等原版角色。
/// </summary>
public sealed class CardDescriptionBackplatePatch : IPatchMethod
{
    private const string PlateName = "HornetDescriptionBackplate";
    private const string DescriptionLabelPath = "%DescriptionLabel";
    private const string HighlightPath = "%Highlight";

    private static readonly Color BackplateColor = new Color("2B0A11");
    private static readonly Color BackplateBorderColor = new Color("611C25");
    private static readonly Vector2 DescriptionFallbackPosition = new(-122f, 37f);
    private static readonly Vector2 DescriptionFallbackSize = new(243f, 136f);

    public static string PatchId => "ncard_hornet_description_backplate";

    public static bool IsCritical => false;

    public static string Description => "Insert an opaque dark-wine backplate above Highlight and below Portrait/PortraitBorder/DescriptionLabel for Hornet cards";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NCard), "Reload")
        ];
    }

    public static void Postfix(NCard __instance)
    {
        if (__instance == null)
        {
            return;
        }

        Control? body = __instance.Body ?? __instance.GetNodeOrNull<Control>("%CardContainer");
        if (body == null)
        {
            return;
        }

        Panel? plate = body.GetNodeOrNull<Panel>(PlateName);
        CardModel? model = __instance.Model;
        bool shouldShow = model != null
                          && model.Rarity != CardRarity.Ancient
                          && HornetCardVisuals.IsHornetCard(model);

        if (!shouldShow)
        {
            if (plate != null)
            {
                plate.Visible = false;
            }

            return;
        }

        Control? descriptionLabel = __instance.GetNodeOrNull<Control>(DescriptionLabelPath)
                                    ?? body.GetNodeOrNull<Control>("DescriptionLabel");
        if (descriptionLabel == null)
        {
            return;
        }

        if (plate == null)
        {
            plate = CreatePlate();
            body.AddChild(plate);
        }

        // 层级要求：Highlight 之上，Portrait / PortraitBorder / DescriptionLabel（以及 Frame）之下。
        // 插入到 Highlight 的后一位即可满足：Shadow, Highlight, [Plate], Portrait..., Frame, DescriptionLabel, PortraitBorder...
        Control? highlight = __instance.GetNodeOrNull<Control>(HighlightPath);
        int targetIndex = highlight != null ? highlight.GetIndex() + 1 : 2;
        if (plate.GetIndex() != targetIndex)
        {
            body.MoveChild(plate, targetIndex);
        }

        Vector2 labelPosition = descriptionLabel.Position;
        Vector2 labelSize = descriptionLabel.Size;
        if (labelSize.X <= 0f || labelSize.Y <= 0f)
        {
            labelPosition = DescriptionFallbackPosition;
            labelSize = DescriptionFallbackSize;
        }

        plate.Position = labelPosition + new Vector2(-8f, -5f);
        plate.Size = labelSize + new Vector2(16f, 11f);
        plate.Visible = true;
    }

    private static Panel CreatePlate()
    {
        StyleBoxFlat style = new()
        {
            BgColor = BackplateColor,
            BorderColor = BackplateBorderColor,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6
        };

        Panel plate = new()
        {
            Name = PlateName,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        plate.AddThemeStyleboxOverride("panel", style);
        return plate;
    }
}
