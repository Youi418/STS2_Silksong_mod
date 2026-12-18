using System;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using SilksongMod.Assets;
using SilksongMod.Pools;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 按卡池统一判定大黄蜂卡牌并应用专属视觉效果（战斗、手牌、百科、选牌界面等所有 NCard 渲染入口）。
/// </summary>
internal static class HornetCardVisuals
{
    private const string SilkOverlayNodeName = "HornetSilkOverlay";
    private const string EnergyIconScaledMeta = "silksong_mod_hornet_energy_icon_scaled";
    private const float EnergyIconScaleFactor = 2f;
    private static readonly Vector2 FallbackEnergyIconSize = new(64f, 64f);

    private static Texture2D? _frameTexture;
    private static Material? _frameMaterial;
    private static Texture2D? _energyIconTexture;
    private static PackedScene? _silkOverlayScene;
    private static bool _silkOverlaySceneLoadAttempted;

    public static bool IsHornetCard(CardModel? card)
    {
        if (card == null)
        {
            return false;
        }

        // 真正的独立大黄蜂卡牌（Pool 直接指向 HornetCardPool）。
        if (card.Pool is HornetCardPool)
        {
            return true;
        }

        // 或能量色为 hornet 的自定义卡牌。
        if (string.Equals(card.Pool.EnergyColorName, SilksongAssetPaths.EnergyColorName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // 占位阶段 HornetCardPool 复用原版铁甲战士卡牌 ID，Canonical/百科卡牌的 Pool 会优先解析到 IroncladCardPool，
        // 因此用卡池成员身份兜底判断，确保无 Owner 的百科/选牌界面同样生效。
        return ModelDb.CardPool<HornetCardPool>().AllCardIds.Contains(card.Id);
    }

    public static void Apply(NCard cardNode)
    {
        CardModel? model = cardNode.Model;
        bool isHornet = model != null && IsHornetCard(model);
        bool useStandardLayout = isHornet && model!.Rarity != CardRarity.Ancient;

        ApplyFrame(cardNode, useStandardLayout);
        ApplyEnergyIcon(cardNode, isHornet);
        ApplySilkOverlay(cardNode, useStandardLayout);
    }

    /// <summary>
    /// UpdateVisuals() 会反复调用 UpdatePortrait() 重置卡框纹理，因此这里单独提供卡框覆盖入口。
    /// </summary>
    public static void ApplyFrameForCard(NCard cardNode)
    {
        CardModel? model = cardNode.Model;
        bool useStandardLayout = model != null && IsHornetCard(model) && model.Rarity != CardRarity.Ancient;
        ApplyFrame(cardNode, useStandardLayout);
    }

    private static void ApplyFrame(NCard cardNode, bool useCustomFrame)
    {
        if (!useCustomFrame)
        {
            return;
        }

        TextureRect? frame = cardNode.GetNodeOrNull<TextureRect>("%Frame");
        if (frame == null)
        {
            return;
        }

        Texture2D? frameTexture = FrameTexture;
        if (frameTexture != null)
        {
            frame.Texture = frameTexture;
        }

        Material? frameMaterial = FrameMaterial;
        if (frameMaterial != null)
        {
            frame.Material = frameMaterial;
        }
    }

    private static void ApplyEnergyIcon(NCard cardNode, bool isHornet)
    {
        TextureRect? energyIcon = cardNode.GetNodeOrNull<TextureRect>("%EnergyIcon");
        if (energyIcon == null)
        {
            return;
        }

        if (isHornet)
        {
            Texture2D? iconTexture = EnergyIconTexture;
            if (iconTexture != null)
            {
                energyIcon.Texture = iconTexture;
            }

            Vector2 iconSize = ResolveNodeSize(energyIcon, FallbackEnergyIconSize);
            energyIcon.PivotOffset = iconSize * 0.5f;
            energyIcon.Scale = Vector2.One * EnergyIconScaleFactor;
            energyIcon.ClipContents = false;
            energyIcon.SetMeta(EnergyIconScaledMeta, true);
            return;
        }

        // 卡牌节点池复用：若之前被大黄蜂卡牌放大过，切回其他卡牌时恢复原状。
        if (energyIcon.HasMeta(EnergyIconScaledMeta))
        {
            Vector2 iconSize = ResolveNodeSize(energyIcon, FallbackEnergyIconSize);
            energyIcon.PivotOffset = iconSize * 0.5f;
            energyIcon.Scale = Vector2.One;
            energyIcon.RemoveMeta(EnergyIconScaledMeta);
        }
    }

    private static void ApplySilkOverlay(NCard cardNode, bool showOverlay)
    {
        Control? overlayContainer = cardNode.GetNodeOrNull<Control>("%OverlayContainer");
        if (overlayContainer == null)
        {
            return;
        }

        Control? existing = overlayContainer.GetNodeOrNull<Control>(SilkOverlayNodeName);
        if (!showOverlay)
        {
            if (existing != null)
            {
                existing.Visible = false;
            }

            return;
        }

        if (existing == null)
        {
            PackedScene? scene = SilkOverlayScene;
            if (scene == null)
            {
                return;
            }

            existing = scene.Instantiate<Control>();
            existing.Name = SilkOverlayNodeName;
            overlayContainer.AddChild(existing);
            overlayContainer.MoveChild(existing, 0);
        }

        existing.Visible = true;
    }

    private static Vector2 ResolveNodeSize(Control node, Vector2 fallback)
    {
        Vector2 size = node.Size;
        return size.X > 0f && size.Y > 0f ? size : fallback;
    }

    private static Texture2D? FrameTexture =>
        _frameTexture ??= LoadResource<Texture2D>(SilksongAssetPaths.HornetCardFrameTexture);

    private static Material? FrameMaterial =>
        _frameMaterial ??= LoadResource<Material>(SilksongAssetPaths.HornetCardFrameMaterial);

    private static Texture2D? EnergyIconTexture =>
        _energyIconTexture ??= LoadResource<Texture2D>(SilksongAssetPaths.EnergyIcon());

    private static PackedScene? SilkOverlayScene
    {
        get
        {
            if (!_silkOverlaySceneLoadAttempted)
            {
                _silkOverlaySceneLoadAttempted = true;
                _silkOverlayScene = LoadResource<PackedScene>(SilksongAssetPaths.HornetSilkOverlayScene);
            }

            return _silkOverlayScene;
        }
    }

    private static T? LoadResource<T>(string path) where T : Resource
    {
        return ResourceLoader.Exists(path) ? ResourceLoader.Load<T>(path) : null;
    }
}

/// <summary>
/// 在 NCard 加载/切换模型后，按卡池为大黄蜂卡牌应用卡框、丝线特效层、高分辨率能量图标与 2 倍缩放。
/// </summary>
public sealed class HornetCardRenderPatch : IPatchMethod
{
    public static string PatchId => "ncard_hornet_card_render";

    public static bool IsCritical => false;

    public static string Description => "Apply pool-based Hornet card frame, silk overlay, and scaled energy icon visuals";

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

        HornetCardVisuals.Apply(__instance);
    }
}

/// <summary>
/// NCard.UpdateVisuals() 每次刷新画面都会调用 UpdatePortrait() 把卡框纹理重置回原版，
/// 这里在其后再次套用大黄蜂卡框与无染色材质，保证手牌状态变化、预览等场景下不闪回战士卡框。
/// </summary>
public sealed class HornetCardPortraitPatch : IPatchMethod
{
    public static string PatchId => "ncard_hornet_card_portrait_frame";

    public static bool IsCritical => false;

    public static string Description => "Reapply Hornet card frame after NCard.UpdatePortrait resets textures";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NCard), "UpdatePortrait")
        ];
    }

    public static void Postfix(NCard __instance)
    {
        if (__instance == null || !__instance.IsInsideTree())
        {
            return;
        }

        HornetCardVisuals.ApplyFrameForCard(__instance);
    }
}

/// <summary>
/// 让大黄蜂卡牌（含 Canonical/百科卡牌）的描述能量符号前缀统一为 "hornet"，
/// 再由 RitsuLib 的富文本能量图标映射替换为模组内的 hornet_energy_icon.png。
/// </summary>
public sealed class HornetCardEnergyPrefixPatch : IPatchMethod
{
    public static string PatchId => "energy_icon_helper_hornet_prefix";

    public static bool IsCritical => false;

    public static string Description => "Use hornet energy prefix for Hornet pool cards including compendium";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(EnergyIconHelper), "GetPrefix", [typeof(AbstractModel)], ignoreIfMissing: true)
        ];
    }

    public static void Postfix(AbstractModel __0, ref string __result)
    {
        if (__0 is CardModel card && HornetCardVisuals.IsHornetCard(card))
        {
            __result = SilksongAssetPaths.EnergyColorName;
        }
    }
}
