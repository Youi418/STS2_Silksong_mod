using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using SilksongMod.Characters;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 为大黄蜂持有的卡牌在描述文字下方垫一层不透明暗酒红底板，
/// 挡住自定义透明卡框背后透出的原版高亮底光（Highlight），同时不影响点击与文字层级。
/// </summary>
public sealed class CardDescriptionBackplatePatch : IPatchMethod
{
    private const string PlateName = "HornetDescriptionBackplate";
    private const string UniqueDescriptionLabelPath = "%DescriptionLabel";

    private static readonly Color BackplateColor = new Color("2B0A11");
    private static readonly Color BackplateBorderColor = new Color("611C25");

    public static string PatchId => "ncard_hornet_description_backplate";

    public static bool IsCritical => false;

    public static string Description => "Insert an opaque dark-wine backplate behind Hornet card description text";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NCard), "Reload")
        ];
    }

    public static void Postfix(NCard __instance)
    {
        if (__instance == null || !__instance.IsInsideTree())
        {
            return;
        }

        Control? body = __instance.Body;
        if (body == null)
        {
            body = __instance.GetNodeOrNull<Control>("%CardContainer");
            if (body == null)
            {
                return;
            }
        }

        Control? descriptionLabel = __instance.GetNodeOrNull<Control>(UniqueDescriptionLabelPath);
        if (descriptionLabel == null)
        {
            return;
        }

        Panel? plate = body.GetNodeOrNull<Panel>(PlateName);
        if (!ShouldShow(__instance.Model))
        {
            if (plate != null)
            {
                plate.Visible = false;
            }

            return;
        }

        if (plate == null)
        {
            plate = CreatePlate();
            body.AddChild(plate);
        }

        // 保持层级：紧贴在 DescriptionLabel 之前，确保位于 Highlight/Frame 之上、文字与边框之下。
        int descriptionIndex = descriptionLabel.GetIndex();
        if (plate.GetIndex() != descriptionIndex - 1)
        {
            body.MoveChild(plate, descriptionIndex);
        }

        plate.Visible = true;

        Vector2 labelPosition = descriptionLabel.Position;
        Vector2 labelSize = descriptionLabel.Size;
        if (labelSize.X <= 0f || labelSize.Y <= 0f)
        {
            // 描述文字节点在场景中是固定偏移（-122, 37）到（121, 173）的 243×136 区域。
            labelPosition = new Vector2(-122f, 37f);
            labelSize = new Vector2(243f, 136f);
        }

        plate.Position = labelPosition + new Vector2(-8f, -5f);
        plate.Size = labelSize + new Vector2(16f, 11f);
    }

    private static bool ShouldShow(CardModel? model)
    {
        if (model == null || !model.IsMutable || model.Rarity == CardRarity.Ancient)
        {
            return false;
        }

        return model.Owner?.Character is Hornet;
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
