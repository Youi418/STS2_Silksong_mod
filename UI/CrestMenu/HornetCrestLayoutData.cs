using System;
using System.Collections.Generic;
using Godot;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using SilksongMod.Relics;

namespace SilksongMod.UI.CrestMenu;

/// <summary>单个纹章槽位的布局规格（Unity 坐标系：Y 向上，渲染时取 -Y）。</summary>
public readonly record struct HornetCrestSlotSpec(
    HornetSlotColor Color,
    int SlotIndex,
    float UnityX,
    float UnityY);

/// <summary>单个纹章的原版视觉与槽位定义。</summary>
public sealed class HornetCrestDefinition
{
    public required Type CrestType { get; init; }

    /// <summary>短标识（hunter / reaper / ...），用于标题页与调试定位。</summary>
    public required string Key { get; init; }

    public required string TexturePath { get; init; }

    public string? GlowTexturePath { get; init; }

    public float DisplaySize { get; init; } = HornetCrestLayoutData.CrestBaseSize;

    public required IReadOnlyList<HornetCrestSlotSpec> Slots { get; init; }
}

/// <summary>
/// 大黄蜂【丝之歌原版级可视化纹章界面】纯静态配置表：
/// - 8 大纹章的白色雕花本体 / 切换辉光路径与精确槽位坐标（取自原版 Global UI 设置与纹章布局真值）；
/// - 四色官方精确 RGB 色值与锁定灰槽配色；
/// - 采用 <see cref="ResourceLoader.CacheMode.Reuse"/> 的贴图加载与按路径内存缓存（命中缓存不重复扫盘 / 解码）；
/// - 贴图缓存跨界面开关驻留复用，仅在进程退出（OnProcessExitReleaseCaches）时统一释放。
/// </summary>
public static class HornetCrestLayoutData
{
    /// <summary>原版纹章槽位归一化单位像素（pos = center + (x * 62, -y * 62) * 响应式缩放）。</summary>
    public const float UnitPx = 62f;

    /// <summary>中央纹章默认展示边长（逻辑像素，随可用空间缩放）。</summary>
    public const float CrestBaseSize = 380f;

    /// <summary>单个槽位节点默认边长（逻辑像素，随可用空间缩放）。</summary>
    public const float SlotBaseSize = 128f;

    /// <summary>蜕形纹章悬浮槽逻辑宽度。</summary>
    public const float VesticrestBaseWidth = 152f;

    /// <summary>蜕形纹章悬浮槽逻辑高度。</summary>
    public const float VesticrestBaseHeight = 420f;

    // ---- 官方精确色值（取自原版 Global UI Settings）----

    /// <summary>画布背景：深邃黑曜石半透明幕布。</summary>
    public static readonly Color BackdropColor = new(0.035f, 0.038f, 0.055f, 0.94f);

    /// <summary>白槽（White）</summary>
    public static readonly Color WhiteSlotColor = new(1.000f, 1.000f, 1.000f, 1.0f);

    /// <summary>红槽（Red #EC837A）</summary>
    public static readonly Color RedSlotColor = new(0.9255f, 0.5137f, 0.4784f, 1.0f);

    /// <summary>蓝槽（Blue #7ADEEB）</summary>
    public static readonly Color BlueSlotColor = new(0.4784f, 0.8706f, 0.9255f, 1.0f);

    /// <summary>黄槽（Yellow #ECCA7A）</summary>
    public static readonly Color YellowSlotColor = new(0.9255f, 0.7922f, 0.4784f, 1.0f);

    /// <summary>锁定灰槽叠加色（配合 0.8f 缩放）</summary>
    public static readonly Color LockedSlotColor = new(0.38f, 0.38f, 0.42f, 0.72f);

    /// <summary>锁定灰槽提示色：暗灰主调混入 25% 对应槽位颜色，便于分辨红 / 蓝 / 黄 / 白锁定槽。</summary>
    public static Color GetLockedSlotHintColor(HornetSlotColor color)
    {
        return LockedSlotColor.Lerp(GetSlotColor(color), 0.25f);
    }

    /// <summary>暖白主文字色。</summary>
    public static readonly Color ParchmentTextColor = new(0.94f, 0.91f, 0.83f, 1.0f);

    /// <summary>暗金强调色。</summary>
    public static readonly Color GoldAccentColor = new(0.94f, 0.78f, 0.45f, 1.0f);

    /// <summary>次要说明灰金色。</summary>
    public static readonly Color DimTextColor = new(0.74f, 0.73f, 0.69f, 0.92f);

    // ---- 八大纹章定义（槽位坐标严格按工单真值表）----

    private static readonly HornetCrestDefinition HunterDefinition = new()
    {
        CrestType = typeof(HornetHunterCrest),
        Key = "hunter",
        TexturePath = SilksongAssetPaths.CrestMenuCrestHunterTexture,
        GlowTexturePath = SilksongAssetPaths.CrestMenuCrestHunterGlowTexture,
        DisplaySize = 380f,
        Slots =
        [
            new(HornetSlotColor.White, 0, +0.00f, -1.68f),
            new(HornetSlotColor.Red, 0, +0.00f, +0.52f),
            new(HornetSlotColor.Red, 1, -0.01f, -3.81f),
            new(HornetSlotColor.Blue, 0, -1.84f, -3.02f),
            new(HornetSlotColor.Blue, 1, -3.27f, -1.52f),
            new(HornetSlotColor.Yellow, 0, +1.88f, -3.03f),
            new(HornetSlotColor.Yellow, 1, +3.31f, -1.53f),
        ],
    };

    private static readonly HornetCrestDefinition ReaperDefinition = new()
    {
        CrestType = typeof(HornetReaperCrest),
        Key = "reaper",
        TexturePath = SilksongAssetPaths.CrestMenuCrestReaperTexture,
        GlowTexturePath = SilksongAssetPaths.CrestMenuCrestReaperGlowTexture,
        DisplaySize = 448f,
        Slots =
        [
            new(HornetSlotColor.White, 0, -0.05f, +0.04f),
            new(HornetSlotColor.Red, 0, -0.05f, +2.50f),
            new(HornetSlotColor.Red, 1, -0.07f, -2.43f),
            new(HornetSlotColor.Blue, 0, -2.43f, +1.29f),
            new(HornetSlotColor.Blue, 1, -2.42f, -1.19f),
            new(HornetSlotColor.Yellow, 0, +2.35f, +1.25f),
            new(HornetSlotColor.Yellow, 1, +2.33f, -1.22f),
        ],
    };

    private static readonly HornetCrestDefinition WandererDefinition = new()
    {
        CrestType = typeof(HornetWandererCrest),
        Key = "wanderer",
        TexturePath = SilksongAssetPaths.CrestMenuCrestWandererTexture,
        GlowTexturePath = SilksongAssetPaths.CrestMenuCrestWandererGlowTexture,
        DisplaySize = 517f,
        Slots =
        [
            new(HornetSlotColor.White, 0, -0.01f, +0.90f),
            new(HornetSlotColor.Red, 0, +0.02f, +3.40f),
            new(HornetSlotColor.Blue, 0, -2.61f, +2.42f),
            new(HornetSlotColor.Blue, 1, +2.61f, +2.40f),
            new(HornetSlotColor.Yellow, 0, -2.90f, -0.83f),
            new(HornetSlotColor.Yellow, 1, +2.93f, -0.83f),
            new(HornetSlotColor.Yellow, 2, -0.01f, -2.56f),
        ],
    };

    private static readonly HornetCrestDefinition BeastDefinition = new()
    {
        CrestType = typeof(HornetBeastCrest),
        Key = "beast",
        TexturePath = SilksongAssetPaths.CrestMenuCrestBeastTexture,
        GlowTexturePath = SilksongAssetPaths.CrestMenuCrestBeastGlowTexture,
        DisplaySize = 486f,
        Slots =
        [
            new(HornetSlotColor.White, 0, +0.00f, -0.05f),
            new(HornetSlotColor.Red, 0, -0.03f, +2.07f),
            new(HornetSlotColor.Red, 1, -0.03f, -2.16f),
            new(HornetSlotColor.Yellow, 0, -1.97f, +0.97f),
            new(HornetSlotColor.Yellow, 1, +2.02f, +1.00f),
        ],
    };

    private static readonly HornetCrestDefinition WitchDefinition = new()
    {
        CrestType = typeof(HornetWitchCrest),
        Key = "witch",
        TexturePath = SilksongAssetPaths.CrestMenuCrestWitchTexture,
        GlowTexturePath = SilksongAssetPaths.CrestMenuCrestWitchGlowTexture,
        DisplaySize = 471f,
        Slots =
        [
            new(HornetSlotColor.White, 0, +0.25f, -0.15f),
            new(HornetSlotColor.Red, 0, -0.36f, +2.59f),
            new(HornetSlotColor.Red, 1, +0.30f, -2.66f),
            new(HornetSlotColor.Blue, 0, +2.60f, -1.13f),
            new(HornetSlotColor.Blue, 1, -2.47f, -1.06f),
            new(HornetSlotColor.Blue, 2, +2.24f, +1.13f),
        ],
    };

    private static readonly HornetCrestDefinition ArchitectDefinition = new()
    {
        CrestType = typeof(HornetArchitectCrest),
        Key = "architect",
        TexturePath = SilksongAssetPaths.CrestMenuCrestArchitectTexture,
        GlowTexturePath = SilksongAssetPaths.CrestMenuCrestArchitectGlowTexture,
        DisplaySize = 486f,
        Slots =
        [
            new(HornetSlotColor.Red, 0, -0.02f, +1.89f),
            new(HornetSlotColor.Red, 1, +0.00f, -0.12f),
            new(HornetSlotColor.Red, 2, -0.02f, -2.14f),
            new(HornetSlotColor.Blue, 0, -1.83f, +2.73f),
            new(HornetSlotColor.Blue, 1, -3.02f, +1.06f),
            new(HornetSlotColor.Yellow, 0, +1.82f, +2.76f),
            new(HornetSlotColor.Yellow, 1, +2.98f, +1.02f),
        ],
    };

    private static readonly HornetCrestDefinition ShamanDefinition = new()
    {
        CrestType = typeof(HornetShamanCrest),
        Key = "shaman",
        TexturePath = SilksongAssetPaths.CrestMenuCrestShamanTexture,
        GlowTexturePath = SilksongAssetPaths.CrestMenuCrestShamanGlowTexture,
        DisplaySize = 486f,
        Slots =
        [
            new(HornetSlotColor.White, 0, +0.01f, +0.03f),
            new(HornetSlotColor.White, 1, +0.01f, +2.17f),
            new(HornetSlotColor.White, 2, -0.04f, -2.19f),
            new(HornetSlotColor.Blue, 0, -2.27f, +0.05f),
            new(HornetSlotColor.Blue, 1, +2.32f, +0.06f),
        ],
    };

    private static readonly HornetCrestDefinition SeafarerDefinition = new()
    {
        CrestType = typeof(HornetSeafarerCrest),
        Key = "seafarer",
        TexturePath = SilksongAssetPaths.CrestMenuCrestSeafarerTexture,
        GlowTexturePath = SilksongAssetPaths.CrestMenuCrestSeafarerGlowTexture,
        DisplaySize = 464f,
        Slots =
        [
            new(HornetSlotColor.White, 0, -0.01f, -0.01f),
            new(HornetSlotColor.Red, 0, -0.02f, +2.41f),
            new(HornetSlotColor.Red, 1, -0.03f, -3.74f),
            new(HornetSlotColor.Blue, 0, +1.64f, -1.77f),
            new(HornetSlotColor.Blue, 1, -1.67f, -1.75f),
            new(HornetSlotColor.Yellow, 0, -2.37f, +0.15f),
            new(HornetSlotColor.Yellow, 1, +2.31f, +0.16f),
        ],
    };

    /// <summary>全部 8 大纹章定义（确定性顺序）。</summary>
    public static readonly IReadOnlyList<HornetCrestDefinition> AllDefinitions =
    [
        HunterDefinition,
        ReaperDefinition,
        WandererDefinition,
        BeastDefinition,
        WitchDefinition,
        ArchitectDefinition,
        ShamanDefinition,
        SeafarerDefinition,
    ];

    private static readonly Dictionary<Type, HornetCrestDefinition> DefinitionByType = BuildLookup();

    // ---- 贴图加载缓存（路径 → ResourceLoader.CacheMode.Reuse 纹理，含缺失 null 缓存避免重复扫盘）----

    private static readonly Dictionary<string, Texture2D?> TextureCache = new(StringComparer.Ordinal);

    private static Dictionary<Type, HornetCrestDefinition> BuildLookup()
    {
        Dictionary<Type, HornetCrestDefinition> map = [];
        foreach (HornetCrestDefinition definition in AllDefinitions)
        {
            map[definition.CrestType] = definition;
        }

        return map;
    }

    /// <summary>按纹章类型取得布局定义；未登记返回 null。</summary>
    public static HornetCrestDefinition? GetDefinition(Type? crestType)
    {
        if (crestType == null)
        {
            return null;
        }

        return DefinitionByType.TryGetValue(crestType, out HornetCrestDefinition? definition)
            ? definition
            : null;
    }

    /// <summary>按纹章实例取得布局定义。</summary>
    public static HornetCrestDefinition? GetDefinition(HornetCrestRelic? crest)
    {
        return crest != null ? GetDefinition(crest.GetType()) : null;
    }

    /// <summary>四色官方配色。</summary>
    public static Color GetSlotColor(HornetSlotColor color)
    {
        return color switch
        {
            HornetSlotColor.White => WhiteSlotColor,
            HornetSlotColor.Red => RedSlotColor,
            HornetSlotColor.Blue => BlueSlotColor,
            HornetSlotColor.Yellow => YellowSlotColor,
            _ => WhiteSlotColor,
        };
    }

    /// <summary>空槽 / 满槽槽位图腾贴图路径。</summary>
    public static string GetSlotTexturePath(HornetSlotColor color, bool filled)
    {
        return color switch
        {
            HornetSlotColor.White => SilksongAssetPaths.CrestMenuSlotWhiteTexture,
            HornetSlotColor.Red => filled
                ? SilksongAssetPaths.CrestMenuSlotRedFilledTexture
                : SilksongAssetPaths.CrestMenuSlotRedTexture,
            HornetSlotColor.Blue => filled
                ? SilksongAssetPaths.CrestMenuSlotBlueFilledTexture
                : SilksongAssetPaths.CrestMenuSlotBlueTexture,
            HornetSlotColor.Yellow => filled
                ? SilksongAssetPaths.CrestMenuSlotYellowFilledTexture
                : SilksongAssetPaths.CrestMenuSlotYellowTexture,
            _ => SilksongAssetPaths.CrestMenuSlotWhiteTexture,
        };
    }

    /// <summary>
    /// 以 Godot 原生 <see cref="ResourceLoader.CacheMode.Reuse"/> 加载贴图，并按路径缓存（含 null 结果）。
    /// 路径为空、不存在或加载异常时返回 null，不抛异常。
    /// </summary>
    public static Texture2D? LoadTexture(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        if (TextureCache.TryGetValue(path, out Texture2D? cached))
        {
            return cached;
        }

        Texture2D? texture = null;
        try
        {
            if (ResourceLoader.Exists(path))
            {
                texture = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
            }
        }
        catch (Exception)
        {
            texture = null;
        }

        TextureCache[path] = texture;
        return texture;
    }

    /// <summary>释放静态贴图强引用（进程退出时统一调用，避免残留 Texture/RID）。</summary>
    public static void ReleaseCachedResources()
    {
        TextureCache.Clear();
    }
}
