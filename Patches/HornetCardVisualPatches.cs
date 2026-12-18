using System;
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
/// 按独立卡池判定大黄蜂卡牌并应用专属视觉效果（战斗、手牌、百科、选牌界面等所有 NCard 渲染入口）。
/// 只匹配大黄蜂自己的卡池/卡牌，不匹配铁甲战士或其他原版角色。
/// </summary>
internal static class HornetCardVisuals
{
    private const string SilkOverlayNodeName = "HornetSilkOverlay";
    private const string EnergyIconScaledMeta = "silksong_mod_hornet_energy_icon_scaled";
    private const float EnergyIconScaleFactor = 1.6f;
    private static readonly Vector2 FallbackEnergyIconSize = new(64f, 64f);

    private static Texture2D? _attackFrameTexture;
    private static Texture2D? _skillFrameTexture;
    private static Texture2D? _powerFrameTexture;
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

        if (card.Pool is HornetCardPool)
        {
            return true;
        }

        return string.Equals(card.Pool.EnergyColorName, SilksongAssetPaths.EnergyColorName, StringComparison.OrdinalIgnoreCase);
    }

    public static void Apply(NCard cardNode)
    {
        CardModel? model = cardNode.Model;
        bool isHornet = model != null && IsHornetCard(model);
        bool useStandardLayout = isHornet && model!.Rarity != CardRarity.Ancient;

        ApplyFrame(cardNode, model);
        ApplyEnergyIcon(cardNode, isHornet);
        ApplySilkOverlay(cardNode, useStandardLayout);
    }

    /// <summary>
    /// UpdateVisuals() 会反复调用 UpdatePortrait() 重置卡框纹理，因此这里单独提供卡框覆盖入口。
    /// </summary>
    public static void ApplyFrameForCard(NCard cardNode)
    {
        ApplyFrame(cardNode, cardNode.Model);
    }

    private static void ApplyFrame(NCard cardNode, CardModel? model)
    {
        if (model == null || model.Rarity == CardRarity.Ancient || !IsHornetCard(model))
        {
            return;
        }

        TextureRect? frame = cardNode.GetNodeOrNull<TextureRect>("%Frame");
        if (frame == null)
        {
            return;
        }

        Texture2D? frameTexture = ResolveFrameTexture(model.Type);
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

    private static Texture2D? ResolveFrameTexture(CardType cardType)
    {
        return cardType switch
        {
            CardType.Attack => FrameAttackTexture,
            CardType.Power => FramePowerTexture,
            CardType.Skill => FrameSkillTexture,
            // 其他类型默认回退到技能牌卡框（旧版通用卡框已移除）。
            _ => FrameSkillTexture
        };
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

    private static Texture2D? FrameAttackTexture =>
        _attackFrameTexture ??= LoadResource<Texture2D>(SilksongAssetPaths.HornetCardFrameAttackTexture);

    private static Texture2D? FrameSkillTexture =>
        _skillFrameTexture ??= LoadResource<Texture2D>(SilksongAssetPaths.HornetCardFrameSkillTexture);

    private static Texture2D? FramePowerTexture =>
        _powerFrameTexture ??= LoadResource<Texture2D>(SilksongAssetPaths.HornetCardFramePowerTexture);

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
/// 在 NCard 加载/切换模型后，为大黄蜂卡牌应用卡框、丝线特效层、高分辨率能量图标与 1.6 倍缩放。
/// </summary>
public sealed class HornetCardRenderPatch : IPatchMethod
{
    public static string PatchId => "ncard_hornet_card_render";

    public static bool IsCritical => false;

    public static string Description => "Apply Hornet-only card frame, silk overlay, and 1.6x scaled energy icon visuals";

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
/// 这里在其后再次套用大黄蜂卡框与无染色材质，保证手牌状态变化、预览等场景下不闪回默认卡框。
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
/// 把能量色 "hornet" 的原版路径解析绑定到模组内的
/// res://silksong_mod/images/packed/energy_icons/energy_hornet.png，
/// 修复原版按 res://images/... 查找缺失资源导致的预加载失败与能量图标串台。
/// </summary>
public sealed class HornetEnergyIconPathPatch : IPatchMethod
{
    public static string PatchId => "energy_icon_helper_hornet_path";

    public static bool IsCritical => false;

    public static string Description => "Resolve hornet energy icon path to silksong_mod/images/packed/energy_icons/energy_hornet.png";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(EnergyIconHelper), "GetPath", [typeof(string)], ignoreIfMissing: true)
        ];
    }

    public static void Postfix(string __0, ref string __result)
    {
        if (string.Equals(__0, SilksongAssetPaths.EnergyColorName, StringComparison.OrdinalIgnoreCase))
        {
            __result = SilksongAssetPaths.EnergyIcon();
        }
    }
}
