using System;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Pools;
using SilksongMod.Powers;
using STS2RitsuLib.Combat.SecondaryResources;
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
    private const string LegacyPollipTintMeta = "silksong_mod_pollip_tint";
    private const string PollipVenomSwappedMeta = "silksong_mod_pollip_venom_swapped";
    private const float EnergyIconScaleFactor = 1.6f;
    private static readonly Vector2 FallbackEnergyIconSize = new(64f, 64f);

    private static readonly System.Collections.Generic.Dictionary<string, bool> PathExistsCache = new(StringComparer.Ordinal);
    private static readonly System.Collections.Generic.Dictionary<string, Texture2D?> VenomPortraitCache = new(StringComparer.Ordinal);
    private static Texture2D? _attackFrameTexture;
    private static Texture2D? _skillFrameTexture;
    private static Texture2D? _powerFrameTexture;
    private static Material? _frameMaterial;
    private static Texture2D? _energyIconTexture;
    private static PackedScene? _silkOverlayScene;

    /// <summary>退出前释放卡面静态资源强引用，避免残留 Texture/Material RID。</summary>
    public static void ReleaseCachedResources()
    {
        _attackFrameTexture = null;
        _skillFrameTexture = null;
        _powerFrameTexture = null;
        _frameMaterial = null;
        _energyIconTexture = null;
        _silkOverlayScene = null;
        VenomPortraitCache.Clear();
    }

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

    /// <summary>
    /// 丝线特效层仅对大黄蜂的攻击/技能/能力等常规卡牌显示；诅咒、状态、任务与先古卡牌一律不显示。
    /// </summary>
    public static bool IsSilkOverlayEligible(CardModel? model)
    {
        if (model == null || !IsHornetCard(model) || model.Rarity == CardRarity.Ancient)
        {
            return false;
        }

        return model.Type != CardType.Curse
               && model.Type != CardType.Status
               && model.Type != CardType.Quest;
    }

    public static void Apply(NCard cardNode)
    {
        if (!IsNodeUsable(cardNode))
        {
            return;
        }

        CardModel? model = cardNode.Model;
        bool isHornet = model != null && IsHornetCard(model);
        bool showSilk = IsSilkOverlayEligible(model);

        // 各步骤相互隔离，直接内联 try/catch 避免高频渲染热路径每次分配 3 个 Action 闭包。
        try { ApplySilkOverlay(cardNode, showSilk); } catch (ObjectDisposedException) { }
        try { ApplySilkCostUiSafety(cardNode, model); } catch (ObjectDisposedException) { }
        try { ApplyFrame(cardNode, model); } catch (ObjectDisposedException) { }
        try { ApplyEnergyIcon(cardNode, isHornet); } catch (ObjectDisposedException) { }
        try { ApplyPollipPortrait(cardNode, model); } catch (ObjectDisposedException) { }
    }

    /// <summary>
    /// 花芯囊专属染毒立绘：战斗内持有【花芯囊】时，直接将红工具卡面 Portrait.Texture 切换为对应的
    /// *_venom.png 专属立绘（不再叠加任何 Modulate 紫雾滤镜，Portrait.Modulate 始终保持纯白）；
    /// 未持有花芯囊、非红工具或战斗外自动恢复模型原始立绘。
    /// </summary>
    private static void ApplyPollipPortrait(NCard cardNode, CardModel? model)
    {
        TextureRect? portrait = GetCardChild<TextureRect>(cardNode, "Portrait", "%Portrait");
        if (portrait == null)
        {
            return;
        }

        // 清除旧版 Modulate 紫雾滤镜及残留标记，肖像始终保持原色渲染。
        if (portrait.Modulate != Colors.White)
        {
            portrait.Modulate = Colors.White;
        }

        if (portrait.HasMeta(LegacyPollipTintMeta))
        {
            portrait.RemoveMeta(LegacyPollipTintMeta);
        }

        Texture2D? venomTexture = null;
        if (model is HornetRedToolCard redTool
            && model.IsMutable
            && model.Owner != null
            && CombatManager.Instance.IsInProgress
            && HornetPollipPouchPower.IsActiveFor(model.Owner.Creature))
        {
            venomTexture = GetVenomPortrait(redTool.AssetEntryName);
        }

        if (venomTexture != null)
        {
            if (!ReferenceEquals(portrait.Texture, venomTexture))
            {
                portrait.Texture = venomTexture;
            }

            if (!portrait.HasMeta(PollipVenomSwappedMeta))
            {
                portrait.SetMeta(PollipVenomSwappedMeta, true);
            }

            return;
        }

        if (portrait.HasMeta(PollipVenomSwappedMeta))
        {
            portrait.RemoveMeta(PollipVenomSwappedMeta);
            if (model != null)
            {
                Texture2D originalTexture = model.Portrait;
                if (!ReferenceEquals(portrait.Texture, originalTexture))
                {
                    portrait.Texture = originalTexture;
                }
            }
        }
    }

    /// <summary>
    /// 获取红色工具对应的花芯囊中毒专属立绘贴图（CacheMode.Reuse，按资源条目缓存；缺图时缓存 null 避免反复扫盘）。
    /// </summary>
    private static Texture2D? GetVenomPortrait(string assetEntry)
    {
        if (string.IsNullOrEmpty(assetEntry))
        {
            return null;
        }

        if (VenomPortraitCache.TryGetValue(assetEntry, out Texture2D? cached))
        {
            if (cached == null || GodotObject.IsInstanceValid(cached))
            {
                return cached;
            }

            VenomPortraitCache.Remove(assetEntry);
        }

        string path = SilksongAssetPaths.CardVenomPortrait(assetEntry);
        if (!PathExistsCache.TryGetValue(path, out bool exists))
        {
            exists = ResourceLoader.Exists(path);
            PathExistsCache[path] = exists;
        }

        Texture2D? texture = null;
        if (exists)
        {
            try
            {
                texture = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
            }
            catch (Exception)
            {
                texture = null;
            }
        }

        VenomPortraitCache[assetEntry] = texture;
        return texture;
    }

    /// <summary>
    /// 刷新指定玩家手牌区全部卡牌的花芯囊专属立绘（花芯囊获得/移除与战斗结束时调用，纯表现层）。
    /// 打出【花芯囊】瞬间立即把当前手牌中所有红工具切换为花芯囊中毒立绘。
    /// </summary>
    public static void RefreshPollipTintsForPlayer(Player? player)
    {
        if (player == null)
        {
            return;
        }

        try
        {
            PlayerCombatState? combatState = player.PlayerCombatState;
            if (combatState?.Hand == null)
            {
                return;
            }

            foreach (CardModel card in combatState.Hand.Cards)
            {
                if (card == null)
                {
                    continue;
                }

                NCard? node = NCard.FindOnTable(card, PileType.Hand);
                if (node != null && GodotObject.IsInstanceValid(node))
                {
                    Apply(node);
                }
            }
        }
        catch (Exception)
        {
            // 表现层刷新失败不影响战斗流程。
        }
    }

    private static void ApplyFrame(NCard cardNode, CardModel? model)
    {
        if (model == null || model.Rarity == CardRarity.Ancient || !IsHornetCard(model))
        {
            return;
        }

        TextureRect? frame = GetCardChild<TextureRect>(cardNode, "Frame", "%Frame");
        if (frame == null)
        {
            return;
        }

        Texture2D? frameTexture = ResolveFrameTexture(model.Type);
        if (frameTexture != null && !ReferenceEquals(frame.Texture, frameTexture))
        {
            frame.Texture = frameTexture;
        }

        Material? frameMaterial = GetCachedResource(ref _frameMaterial, SilksongAssetPaths.HornetCardFrameMaterial);
        if (frameMaterial != null && !ReferenceEquals(frame.Material, frameMaterial))
        {
            frame.Material = frameMaterial;
        }
    }

    private static Texture2D? ResolveFrameTexture(CardType cardType)
    {
        return cardType switch
        {
            CardType.Attack => GetCachedResource(ref _attackFrameTexture, SilksongAssetPaths.HornetCardFrameAttackTexture),
            CardType.Power => GetCachedResource(ref _powerFrameTexture, SilksongAssetPaths.HornetCardFramePowerTexture),
            CardType.Skill => GetCachedResource(ref _skillFrameTexture, SilksongAssetPaths.HornetCardFrameSkillTexture),
            // 其他类型默认回退到技能牌卡框（旧版通用卡框已移除）。
            _ => GetCachedResource(ref _skillFrameTexture, SilksongAssetPaths.HornetCardFrameSkillTexture)
        };
    }

    private static void ApplyEnergyIcon(NCard cardNode, bool isHornet)
    {
        TextureRect? energyIcon = GetCardChild<TextureRect>(cardNode, "EnergyIcon", "%EnergyIcon");
        if (energyIcon == null)
        {
            return;
        }

        if (isHornet)
        {
            Texture2D? iconTexture = GetCachedResource(ref _energyIconTexture, SilksongAssetPaths.EnergyIcon());
            if (iconTexture != null && !ReferenceEquals(energyIcon.Texture, iconTexture))
            {
                energyIcon.Texture = iconTexture;
            }

            if (!energyIcon.HasMeta(EnergyIconScaledMeta))
            {
                Vector2 iconSize = ResolveNodeSize(energyIcon, FallbackEnergyIconSize);
                energyIcon.PivotOffset = iconSize * 0.5f;
                energyIcon.Scale = Vector2.One * EnergyIconScaleFactor;
                energyIcon.ClipContents = false;
                energyIcon.SetMeta(EnergyIconScaledMeta, true);
            }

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

    /// <summary>
    /// 卡面灵丝费用角标（NSecondaryResourceCardCostUi）安全兜底：
    /// RitsuLib 未在 NCard.Reload / UpdatePortrait / OnReturnedFromPool 重置该 UI 节点，
    /// 因此：
    /// - 当模型为空（回收对象池）或卡牌不含灵丝费用时，强制 Visible=false，根除不耗丝牌残留旧数字；
    /// - 当卡牌确实含灵丝费用时，调用 Refresh(model) 兜底刷新并确保可见且绘制在丝线特效层之上。
    /// 直接子节点倒序零分配查找，避免高频渲染路径分配集合或递归。
    /// </summary>
    private static void ApplySilkCostUiSafety(NCard cardNode, CardModel? model)
    {
        NSecondaryResourceCardCostUi? costUi = FindSilkCostUi(cardNode);
        if (costUi == null)
        {
            return;
        }

        if (model == null || !SilkResource.CardHasSilkCost(model))
        {
            if (costUi.Visible)
            {
                costUi.Visible = false;
            }

            return;
        }

        if (model is IHornetVariableSilkCostCard)
        {
            SilkResource.ApplyVariableSilkCostUi(costUi, cardNode);
            return;
        }

        costUi.AutoRefresh = true;
        try
        {
            costUi.Refresh(model);
        }
        catch (Exception)
        {
            // 兜底刷新失败时保持节点可用的现有状态，不影响卡牌渲染。
        }

        if (!costUi.Visible)
        {
            costUi.Visible = true;
        }

        SilkResource.ApplySilkCostUiLayerOrder(costUi);
    }

    private static NSecondaryResourceCardCostUi? FindSilkCostUi(NCard cardNode)
    {
        Control? body = cardNode.GetNodeOrNull<Control>("CardContainer")
                        ?? cardNode.GetNodeOrNull<Control>("%CardContainer");
        NSecondaryResourceCardCostUi? found = FindDirectCostUiChild(body);
        return found ?? FindDirectCostUiChild(cardNode);
    }

    private static NSecondaryResourceCardCostUi? FindDirectCostUiChild(Node? parent)
    {
        if (parent == null || !GodotObject.IsInstanceValid(parent))
        {
            return null;
        }

        for (int i = parent.GetChildCount() - 1; i >= 0; i--)
        {
            Node child = parent.GetChild(i);
            if (child is NSecondaryResourceCardCostUi ui
                && GodotObject.IsInstanceValid(ui)
                && ui.HasMeta(SilkResource.SilkCostUiMetaKey))
            {
                return ui;
            }
        }

        return null;
    }

    private static void ApplySilkOverlay(NCard cardNode, bool showOverlay)
    {
        Control? overlayContainer = GetCardChild<Control>(cardNode, "OverlayContainer", "%OverlayContainer");
        if (overlayContainer == null)
        {
            return;
        }

        Control? existing = overlayContainer.GetNodeOrNull<Control>(SilkOverlayNodeName);
        if (existing != null && !GodotObject.IsInstanceValid(existing))
        {
            existing = null;
        }

        if (!showOverlay)
        {
            if (existing != null && existing.Visible)
            {
                existing.Visible = false;
            }

            return;
        }

        if (existing == null)
        {
            PackedScene? scene = GetCachedResource(ref _silkOverlayScene, SilksongAssetPaths.HornetSilkOverlayScene);
            if (scene == null)
            {
                return;
            }

            existing = scene.Instantiate<Control>();
            existing.Name = SilkOverlayNodeName;
            overlayContainer.AddChild(existing);
            overlayContainer.MoveChild(existing, 0);
        }

        if (!existing.Visible)
        {
            existing.Visible = true;
            existing.Modulate = Colors.White;
            existing.SelfModulate = Colors.White;
        }
    }

    private static Vector2 ResolveNodeSize(Control node, Vector2 fallback)
    {
        Vector2 size = node.Size;
        return size.X > 0f && size.Y > 0f ? size : fallback;
    }

    private static T? GetCardChild<T>(NCard cardNode, string childName, string uniquePath) where T : Node
    {
        Control? body = cardNode.GetNodeOrNull<Control>("CardContainer");
        T? child = body?.GetNodeOrNull<T>(childName);
        if (child != null && GodotObject.IsInstanceValid(child))
        {
            return child;
        }

        child = cardNode.GetNodeOrNull<T>(uniquePath);
        return child != null && GodotObject.IsInstanceValid(child) ? child : null;
    }

    private static bool IsNodeUsable(GodotObject? obj)
    {
        return obj != null && GodotObject.IsInstanceValid(obj);
    }

    /// <summary>
    /// 使用 Godot 原生 CacheMode.Reuse 共享资源，并缓存路径存在性避免重复扫盘。
    /// </summary>
    private static T? GetCachedResource<T>(ref T? cache, string path) where T : Resource
    {
        if (cache != null && GodotObject.IsInstanceValid(cache))
        {
            return cache;
        }

        cache = null;
        if (!PathExistsCache.TryGetValue(path, out bool exists))
        {
            exists = ResourceLoader.Exists(path);
            PathExistsCache[path] = exists;
        }

        if (!exists)
        {
            return null;
        }

        try
        {
            cache = ResourceLoader.Load<T>(path, null, ResourceLoader.CacheMode.Reuse);
        }
        catch (Exception)
        {
            cache = null;
        }

        return cache;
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
        if (__instance == null)
        {
            return;
        }

        HornetCardVisuals.Apply(__instance);
    }
}

/// <summary>
/// NCard.UpdateVisuals() / _Ready() 都会调用 UpdatePortrait()，这里在其后完整刷新卡框、丝线层与能量图标，
/// 保证手牌刷新、牌堆预览、百科与对象池复用场景下丝线特效不会丢失。
/// </summary>
public sealed class HornetCardPortraitPatch : IPatchMethod
{
    public static string PatchId => "ncard_hornet_card_portrait_frame";

    public static bool IsCritical => false;

    public static string Description => "Refresh Hornet card frame, silk overlay, and energy icon after NCard.UpdatePortrait";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NCard), "UpdatePortrait")
        ];
    }

    public static void Postfix(NCard __instance)
    {
        if (__instance == null)
        {
            return;
        }

        HornetCardVisuals.Apply(__instance);
    }
}

/// <summary>
/// 卡牌节点回收到对象池时立即隐藏丝线特效层并恢复能量图标缩放，避免复用到非大黄蜂/诅咒牌时残留。
/// </summary>
public sealed class HornetCardPoolResetPatch : IPatchMethod
{
    public static string PatchId => "ncard_hornet_card_pool_reset";

    public static bool IsCritical => false;

    public static string Description => "Hide Hornet silk overlay and reset energy icon scaling when NCard returns to pool";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(NCard), "OnReturnedFromPool")
        ];
    }

    public static void Postfix(NCard __instance)
    {
        if (__instance == null)
        {
            return;
        }

        // OnReturnedFromPool 已将 _model 置空，Apply 会走隐藏/恢复分支。
        HornetCardVisuals.Apply(__instance);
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

/// <summary>
/// 原版 NCardLibrary 的“状态、诅咒、事件、任务和衍生牌”杂项筛选默认只按
/// <c>Rarity >= Event</c> 判断（含 Token/Status/Curse/Event/Quest）。
/// 投线器衍生鱼牌需要保留 Common/Uncommon/Rare 以显示白/蓝/金稀有度横幅并参与稀有度筛选，
/// 因此在本补丁中给杂项筛选追加 <c>Pool is TokenCardPool</c>，确保 10 张鱼牌在衍生牌分页可查。
/// </summary>
public sealed class HornetTokenCardLibraryMiscFilterPatch : IPatchMethod
{
    public static string PatchId => "ncard_library_token_pool_misc_filter";

    public static bool IsCritical => false;

    public static string Description => "Include TokenCardPool cards in card library misc pool filter for Linecaster fish tokens";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(typeof(MegaCrit.Sts2.Core.Nodes.Screens.CardLibrary.NCardLibrary), "_Ready")
        ];
    }

    public static void Postfix(MegaCrit.Sts2.Core.Nodes.Screens.CardLibrary.NCardLibrary __instance)
    {
        if (__instance == null)
        {
            return;
        }

        try
        {
            System.Reflection.FieldInfo? miscField = typeof(MegaCrit.Sts2.Core.Nodes.Screens.CardLibrary.NCardLibrary)
                .GetField("_miscPoolFilter", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo? filtersField = typeof(MegaCrit.Sts2.Core.Nodes.Screens.CardLibrary.NCardLibrary)
                .GetField("_poolFilters", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            object? miscFilter = miscField?.GetValue(__instance);
            if (miscFilter == null || filtersField?.GetValue(__instance) is not System.Collections.IDictionary poolFilters)
            {
                return;
            }

            poolFilters[miscFilter] = new Func<CardModel, bool>(card =>
                card != null
                && (card.Pool is MegaCrit.Sts2.Core.Models.CardPools.TokenCardPool
                    || (uint)(card.Rarity - 6) <= 4u));
        }
        catch (Exception ex)
        {
            MegaCrit.Sts2.Core.Logging.Log.Warn($"[SilksongMod] 扩展图鉴衍生牌筛选失败（已忽略）: {ex.Message}");
        }
    }
}

