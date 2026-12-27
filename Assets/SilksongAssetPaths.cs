using Godot;

namespace SilksongMod.Assets;

/// <summary>
/// 模组自有图片资源的统一路径约定（镜像原版 res://images 目录结构，根目录改为 res://silksong_mod/images）。
/// 资源文件名统一使用小写下划线；接入正式图片时，在角色 AssetProfile 与卡牌 CardAssetProfile 中显式引用这些路径。
/// </summary>
public static class SilksongAssetPaths
{
    public const string ModImageRoot = "res://silksong_mod/images";
    public const string ModRoot = "res://silksong_mod";
    public const string CharacterId = "hornet";
    public const string CardPoolId = "hornet";
    public const string EnergyColorName = "hornet";

    // ---- 大黄蜂卡牌实机接入资源 ----

    /// <summary>攻击牌专属卡框（598×844）：res://silksong_mod/images/packed/common_ui/card/card_frame_hornet_attack_s.png</summary>
    public const string HornetCardFrameAttackTexture =
        ModImageRoot + "/packed/common_ui/card/card_frame_hornet_attack_s.png";

    /// <summary>技能牌专属卡框（598×844）：res://silksong_mod/images/packed/common_ui/card/card_frame_hornet_skill_s.png</summary>
    public const string HornetCardFrameSkillTexture =
        ModImageRoot + "/packed/common_ui/card/card_frame_hornet_skill_s.png";

    /// <summary>能力牌专属卡框（598×844）：res://silksong_mod/images/packed/common_ui/card/card_frame_hornet_power_s.png</summary>
    public const string HornetCardFramePowerTexture =
        ModImageRoot + "/packed/common_ui/card/card_frame_hornet_power_s.png";

    /// <summary>丝线特效层（673×866）：res://silksong_mod/images/card_overlays/hornet/hornet_silk_00.png</summary>
    public const string HornetSilkOverlayTexture =
        ModImageRoot + "/card_overlays/hornet/hornet_silk_00.png";

    /// <summary>丝线特效层覆盖场景（挂载到卡牌 OverlayContainer）：res://silksong_mod/scenes/cards/overlays/hornet_silk.tscn</summary>
    public const string HornetSilkOverlayScene =
        ModRoot + "/scenes/cards/overlays/hornet_silk.tscn";

    /// <summary>无染色卡框材质（保持 Photoshop 原画颜色）：res://silksong_mod/materials/cards/frames/card_frame_hornet_mat.tres</summary>
    public const string HornetCardFrameMaterial =
        ModRoot + "/materials/cards/frames/card_frame_hornet_mat.tres";

    // ---- 角色 UI 图片 ----

    /// <summary>选人界面已解锁肖像/按钮立绘：res://silksong_mod/images/packed/character_select/char_select_hornet.png</summary>
    public static string CharacterSelectIcon(string characterId = CharacterId) =>
        $"{ModImageRoot}/packed/character_select/char_select_{characterId}.png";

    /// <summary>选人界面未解锁肖像：res://silksong_mod/images/packed/character_select/char_select_hornet_locked.png</summary>
    public static string CharacterSelectLockedIcon(string characterId = CharacterId) =>
        $"{ModImageRoot}/packed/character_select/char_select_{characterId}_locked.png";

    /// <summary>
    /// 自建静态选人背景/立绘（原版使用 Spine 场景，不在 images 下；若改用静态图放这里）：
    /// res://silksong_mod/images/packed/character_select/char_select_bg_hornet.png
    /// </summary>
    public static string CharacterSelectBackground(string characterId = CharacterId) =>
        $"{ModImageRoot}/packed/character_select/char_select_bg_{characterId}.png";

    /// <summary>顶部栏头像：res://silksong_mod/images/ui/top_panel/character_icon_hornet.png</summary>
    public static string CharacterIcon(string characterId = CharacterId) =>
        $"{ModImageRoot}/ui/top_panel/character_icon_{characterId}.png";

    /// <summary>顶部栏头像描边：res://silksong_mod/images/ui/top_panel/character_icon_hornet_outline.png</summary>
    public static string CharacterIconOutline(string characterId = CharacterId) =>
        $"{ModImageRoot}/ui/top_panel/character_icon_{characterId}_outline.png";

    /// <summary>地图标记：res://silksong_mod/images/packed/map/icons/map_marker_hornet.png</summary>
    public static string MapMarker(string characterId = CharacterId) =>
        $"{ModImageRoot}/packed/map/icons/map_marker_{characterId}.png";

    // ---- 模组专属事件插图（接入原版事件布局 %Portrait，3440×1616 RGBA PNG，与本体事件插图同规格）----

    /// <summary>模组事件插图根路径：res://silksong_mod/images/events/{fileName}</summary>
    public static string EventImage(string fileName) =>
        $"{ModImageRoot}/events/{fileName}";

    /// <summary>织巢礼拜堂（三教堂）初始页插图：res://silksong_mod/images/events/hornet_weaver_chapel.png</summary>
    public static string HornetWeaverChapelEventImage => EventImage("hornet_weaver_chapel.png");

    /// <summary>织巢礼拜堂·收割者悬停预览插图：res://silksong_mod/images/events/hornet_chapel_reaper.png</summary>
    public static string HornetChapelReaperEventImage => EventImage("hornet_chapel_reaper.png");

    /// <summary>织巢礼拜堂·漫游者悬停预览插图：res://silksong_mod/images/events/hornet_chapel_wanderer.png</summary>
    public static string HornetChapelWandererEventImage => EventImage("hornet_chapel_wanderer.png");

    /// <summary>织巢礼拜堂·野兽悬停预览插图：res://silksong_mod/images/events/hornet_chapel_beast.png</summary>
    public static string HornetChapelBeastEventImage => EventImage("hornet_chapel_beast.png");

    /// <summary>织巢礼拜堂·收割者取走后结果页插图：res://silksong_mod/images/events/hornet_chapel_reaper_taken.png</summary>
    public static string HornetChapelReaperTakenEventImage => EventImage("hornet_chapel_reaper_taken.png");

    /// <summary>织巢礼拜堂·漫游者取走后结果页插图：res://silksong_mod/images/events/hornet_chapel_wanderer_taken.png</summary>
    public static string HornetChapelWandererTakenEventImage => EventImage("hornet_chapel_wanderer_taken.png");

    /// <summary>织巢礼拜堂·野兽取走后结果页插图：res://silksong_mod/images/events/hornet_chapel_beast_taken.png</summary>
    public static string HornetChapelBeastTakenEventImage => EventImage("hornet_chapel_beast_taken.png");

    /// <summary>重生仪式事件初始插图：res://silksong_mod/images/events/hornet_rite_of_rebirth.png</summary>
    public static string HornetRiteOfRebirthEventImage => EventImage("hornet_rite_of_rebirth.png");

    /// <summary>重生仪式交付畸芽后结果页插图：res://silksong_mod/images/events/hornet_rite_of_rebirth_given.png</summary>
    public static string HornetRiteOfRebirthGivenEventImage => EventImage("hornet_rite_of_rebirth_given.png");

    /// <summary>寄生手术事件插图：res://silksong_mod/images/events/hornet_parasite_surgery.png</summary>
    public static string HornetParasiteSurgeryEventImage => EventImage("hornet_parasite_surgery.png");

    /// <summary>建筑师教堂事件初始插图：res://silksong_mod/images/events/hornet_architect_chapel.png</summary>
    public static string HornetArchitectChapelEventImage => EventImage("hornet_architect_chapel.png");

    /// <summary>建筑师教堂取走建筑师纹章后结果页插图：res://silksong_mod/images/events/hornet_architect_chapel_taken.png</summary>
    public static string HornetArchitectChapelTakenEventImage => EventImage("hornet_architect_chapel_taken.png");

    /// <summary>萨满教堂事件初始插图：res://silksong_mod/images/events/hornet_shaman_chapel.png</summary>
    public static string HornetShamanChapelEventImage => EventImage("hornet_shaman_chapel.png");

    /// <summary>萨满教堂取走萨满纹章后结果页插图：res://silksong_mod/images/events/hornet_shaman_chapel_taken.png</summary>
    public static string HornetShamanChapelTakenEventImage => EventImage("hornet_shaman_chapel_taken.png");

    /// <summary>事件 E3 · 阿特拉织巢·伊娃初始插图：res://silksong_mod/images/events/hornet_eva_atla.png</summary>
    public static string HornetEvaAtlaEventImage => EventImage("hornet_eva_atla.png");

    /// <summary>事件 E3 · 阿特拉织巢·伊娃结果页插图：res://silksong_mod/images/events/hornet_eva_atla_after.png</summary>
    public static string HornetEvaAtlaAfterEventImage => EventImage("hornet_eva_atla_after.png");

    /// <summary>联机宝箱猜拳手势（gesture: point / rock / paper / scissors）。</summary>
    public static string MultiplayerHand(string gesture, string characterId = CharacterId) =>
        $"{ModImageRoot}/ui/hands/multiplayer_hand_{characterId}_{gesture}.png";

    /// <summary>战斗能量球分层贴图（layer: 1..5）：.../ui/combat/energy_counters/hornet/hornet_orb_layer_1.png</summary>
    public static string EnergyCounterLayer(int layer, string characterId = CharacterId) =>
        $"{ModImageRoot}/ui/combat/energy_counters/{characterId}/{characterId}_orb_layer_{layer}.png";

    /// <summary>战斗左下角能量计数器场景：res://silksong_mod/scenes/combat/energy_counters/hornet_energy_counter.tscn</summary>
    public const string HornetEnergyCounterScene =
        ModRoot + "/scenes/combat/energy_counters/hornet_energy_counter.tscn";

    /// <summary>角色斩击/特效贴图：res://silksong_mod/images/vfx/characters/hornet_slash_base.png</summary>
    public static string CharacterSlashTexture(string characterId = CharacterId) =>
        $"{ModImageRoot}/vfx/characters/{characterId}_slash_base.png";

    /// <summary>战斗视觉根场景（非 Spine 序列帧）：res://silksong_mod/scenes/creature_visuals/hornet.tscn</summary>
    public const string HornetCreatureVisualsScene =
        ModRoot + "/scenes/creature_visuals/hornet.tscn";

    /// <summary>大黄蜂 Idle 序列帧（索引 0..5，12 fps）：.../images/creature_visuals/hornet/idle/hornet_idle_00.png</summary>
    public static string HornetCreatureIdleFrame(int frameIndex, string characterId = CharacterId) =>
        $"{ModImageRoot}/creature_visuals/{characterId}/idle/{characterId}_idle_{frameIndex:00}.png";

    /// <summary>
    /// 大黄蜂战斗动作动态序列帧：.../images/creature_visuals/hornet/{animName}/{animName}_00.png（_01, _02 ...）
    /// </summary>
    public static string HornetCombatAnimFrame(string animName, int frameIndex, string characterId = CharacterId) =>
        $"{ModImageRoot}/creature_visuals/{characterId}/{animName}/{animName}_{frameIndex:00}.png";

    /// <summary>
    /// 大黄蜂战斗特效动态序列帧：.../images/vfx/characters/hornet/{vfxName}/{vfxName}_00.png（_01, _02 ...）
    /// </summary>
    public static string HornetCombatVfxFrame(string vfxName, int frameIndex, string characterId = CharacterId) =>
        $"{ModImageRoot}/vfx/characters/{characterId}/{vfxName}/{vfxName}_{frameIndex:00}.png";

    /// <summary>
    /// 红色工具投射物 / 场景特效序列帧：.../images/vfx/tools/{vfxDir}/{frameIndex:000}.png（000, 001 ...）
    /// 例：ToolVfxFrame("pin_fly", 0)。
    /// </summary>
    public static string ToolVfxFrame(string vfxDir, int frameIndex) =>
        $"{ModImageRoot}/vfx/tools/{vfxDir}/{frameIndex:000}.png";

    /// <summary>
    /// 红色工具单张透明底贴图：.../images/vfx/tools/{fileName}
    /// 例：ToolVfxTexture("shakra_ring.png")。
    /// </summary>
    public static string ToolVfxTexture(string fileName) =>
        $"{ModImageRoot}/vfx/tools/{fileName}";

    /// <summary>投掷环高速自转环贴图：res://silksong_mod/images/vfx/tools/shakra_ring.png</summary>
    public const string ToolShakraRingTexture = ModImageRoot + "/vfx/tools/shakra_ring.png";

    /// <summary>熔炉之女丝弹重型炮弹贴图：res://silksong_mod/images/vfx/tools/webshot_bullet_forge.png</summary>
    public const string ToolWebshotBulletForgeTexture = ModImageRoot + "/vfx/tools/webshot_bullet_forge.png";

    /// <summary>建筑师丝弹穿透弹贴图：res://silksong_mod/images/vfx/tools/webshot_bullet_architect.png</summary>
    public const string ToolWebshotBulletArchitectTexture = ModImageRoot + "/vfx/tools/webshot_bullet_architect.png";

    /// <summary>
    /// 场景级法术演出特效序列帧：.../images/vfx/spells/{sequenceDir}/{prefix}_00.png（_01, _02 ...）
    /// 例：SpellVfxFrame("pale_nails/blade", "blade", 0)。
    /// </summary>
    public static string SpellVfxFrame(string sequenceDir, string prefix, int frameIndex) =>
        $"{ModImageRoot}/vfx/spells/{sequenceDir}/{prefix}_{frameIndex:00}.png";

    /// <summary>
    /// 大黄蜂商店（商人房间）坐姿拉琴循环序列帧（索引 0..10，共 11 帧唯一贴图，12 fps，源自
    /// Hunter/body_sit/NeedolinSit Play）：
    /// res://silksong_mod/images/merchant/hornet_merchant_00.png … _10.png
    /// </summary>
    public static string HornetMerchantIdleFrame(int frameIndex, string characterId = CharacterId) =>
        $"{ModImageRoot}/merchant/{characterId}_merchant_{frameIndex:00}.png";

    /// <summary>大黄蜂商店角色场景（非 Spine 序列帧，根节点 Node2D，AnimatedSprite2D 动画 relaxed_loop）：
    /// res://silksong_mod/scenes/merchant/characters/hornet_merchant.tscn</summary>
    public const string HornetMerchantScene =
        ModRoot + "/scenes/merchant/characters/hornet_merchant.tscn";

    /// <summary>
    /// 大黄蜂火堆休息处坐姿张望循环序列帧（索引 0..08，共 9 张唯一贴图；源自 Hunter/body_sit/SitLook 2 原版 82 帧 12 fps，
    /// 场景 SpriteFrames 以 24 个帧条目合并连续重复帧并复用这些贴图）：
    /// res://silksong_mod/images/rest_site/hornet_rest_site_00.png … _08.png
    /// </summary>
    public static string HornetRestSiteIdleFrame(int frameIndex = 0, string characterId = CharacterId) =>
        $"{ModImageRoot}/rest_site/{characterId}_rest_site_{frameIndex:00}.png";

    /// <summary>大黄蜂火堆休息处角色场景（非 Spine 序列帧，根节点 Node2D 交给 RitsuLib 转为 NRestSiteCharacter）：
    /// res://silksong_mod/scenes/rest_site/characters/hornet_rest_site.tscn</summary>
    public const string HornetRestSiteScene =
        ModRoot + "/scenes/rest_site/characters/hornet_rest_site.tscn";

    /// <summary>
    /// 大黄蜂火堆休息处长椅贴图（经典铁艺雕花长椅，183×90 透明底，源自《丝之歌》解包 Texture2D/town_bench.png，
    /// 已登记于 D:\silksong_dump\_benches\ 候选库）：
    /// res://silksong_mod/images/rest_site/hornet_rest_site_bench.png
    /// 在 hornet_rest_site.tscn 中作为 ControlRoot/Visuals/BenchSprite 渲染在大黄蜂 SpriteRoot 下方。
    /// </summary>
    public const string HornetRestSiteBenchTexture =
        ModImageRoot + "/rest_site/hornet_rest_site_bench.png";

    // ---- 状态栏能力图标（缺图时回退原版能力图标占位）----

    /// <summary>猎手专注 Power 图标（可选，256×256 PNG）：res://silksong_mod/images/ui/combat/powers/hunter_focus_power.png</summary>
    public static string HunterFocusPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hunter_focus_power.png";

    /// <summary>猎手专注 Power 缺图时的原版占位图标（focus_power，256×256）。</summary>
    public const string VanillaHunterFocusPowerIconPlaceholder =
        "res://images/powers/focus_power.png";

    // ---- 遗物图片（镜像原版 images/relics/ 目录）----

    /// <summary>遗物主图/大图（推荐 256×256）：res://silksong_mod/images/relics/&lt;小写遗物ID&gt;.png</summary>
    public static string RelicTexture(string relicIdLower) =>
        $"{ModImageRoot}/relics/{relicIdLower}.png";

    /// <summary>遗物轮廓图（推荐 256×256，与主图同尺寸）：res://silksong_mod/images/relics/&lt;小写遗物ID&gt;_outline.png</summary>
    public static string RelicOutlineTexture(string relicIdLower) =>
        $"{ModImageRoot}/relics/{relicIdLower}_outline.png";

    // ---- 药水图片（镜像原版 images/potions/ 目录）----

    /// <summary>药水主图（推荐 256×256 透明底）：res://silksong_mod/images/potions/{药水资源名}.png</summary>
    public static string PotionTexture(string potionAssetStem) =>
        $"{ModImageRoot}/potions/{potionAssetStem}.png";

    /// <summary>药水轮廓图（256×256 纯白剪影）：res://silksong_mod/images/potions/{药水资源名}_outline.png</summary>
    public static string PotionOutlineTexture(string potionAssetStem) =>
        $"{ModImageRoot}/potions/{potionAssetStem}_outline.png";

    /// <summary>药水缺图时的原版占位图（missing_potion.png）。</summary>
    public const string VanillaPotionIconPlaceholder = "res://images/potions/missing_potion.png";

    /// <summary>原版燃烧之血图集图标（遗物主图占位兜底）。</summary>
    public const string VanillaRelicIconPlaceholder =
        "res://images/atlases/relic_atlas.sprites/burning_blood.tres";

    /// <summary>原版燃烧之血轮廓图（遗物轮廓图占位兜底）。</summary>
    public const string VanillaRelicIconOutlinePlaceholder =
        "res://images/atlases/relic_outline_atlas.sprites/burning_blood.tres";

    /// <summary>原版燃烧之血大图（遗物大图占位兜底，256×256）。</summary>
    public const string VanillaRelicBigIconPlaceholder =
        "res://images/relics/burning_blood.png";

    /// <summary>
    /// 模组自定义资源已导入存在时使用新路径，否则回退到占位路径，避免缺图报错。
    /// </summary>
    public static string ExistsOrPlaceholder(string modPath, string? placeholderPath)
    {
        return ResourceLoader.Exists(modPath) ? modPath : placeholderPath ?? modPath;
    }

    // ---- 战斗副资源「灵丝」图标 ----

    /// <summary>灵丝副资源图标：res://silksong_mod/images/ui/combat/silk/silk_icon.png（白色本体，禁止染色）。</summary>
    public static string SilkResourceIcon() =>
        $"{ModImageRoot}/ui/combat/silk/silk_icon.png";

    /// <summary>灵丝图标缺失时的原版占位兜底（原版星辉图标）。</summary>
    public const string VanillaSilkResourceIconPlaceholder =
        "res://images/ui/combat/energy_star.png";

    /// <summary>原版卡图占位（BETA 占位图，模组卡图尚未放置时兜底，避免卡面空白）。</summary>
    public const string VanillaCardPortraitPlaceholder =
        "res://images/packed/card_portraits/beta.png";

    // ---- 卡牌图片 ----

    /// <summary>卡牌主卡图 PNG（推荐用于模组卡牌）：.../packed/card_portraits/hornet/{cardEntry}.png</summary>
    public static string CardPortrait(string cardEntry, string poolId = CardPoolId) =>
        $"{ModImageRoot}/packed/card_portraits/{poolId}/{cardEntry}.png";

    /// <summary>花芯囊生效时红色工具专属染毒立绘：.../packed/card_portraits/hornet/{cardEntry}_venom.png</summary>
    public static string CardVenomPortrait(string cardEntry, string poolId = CardPoolId) =>
        $"{ModImageRoot}/packed/card_portraits/{poolId}/{cardEntry}_venom.png";

    /// <summary>测试版卡图（可选）：.../packed/card_portraits/hornet/beta/{cardEntry}.png</summary>
    public static string CardBetaPortrait(string cardEntry, string poolId = CardPoolId) =>
        $"{ModImageRoot}/packed/card_portraits/{poolId}/beta/{cardEntry}.png";

    /// <summary>卡图图集精灵（可选，替代独立 PNG）：.../atlases/card_atlas.sprites/hornet/{cardEntry}.tres</summary>
    public static string CardPortraitAtlasSprite(string cardEntry, string poolId = CardPoolId) =>
        $"{ModImageRoot}/atlases/card_atlas.sprites/{poolId}/{cardEntry}.tres";

    /// <summary>自定义卡框/肖像边框/卡名横幅 PNG，例如 card_frame_hornet_attack_s。</summary>
    public static string CommonCardTexture(string assetName) =>
        $"{ModImageRoot}/packed/common_ui/card/{assetName}.png";

    /// <summary>卡框/能量图标等图集精灵（.tres），例如 energy_hornet。</summary>
    public static string UiAtlasCardSprite(string assetName) =>
        $"{ModImageRoot}/atlases/ui_atlas.sprites/card/{assetName}.tres";

    /// <summary>卡牌边框 SDF 特效层（一般复用原版，仅需自定义时放置）：.../packed/card_template/card_frame_sdf.exr</summary>
    public static string CardTemplateFrameSdf => $"{ModImageRoot}/packed/card_template/card_frame_sdf.exr";

    /// <summary>卡牌闪光特效层（一般复用原版，仅需自定义时放置）：.../packed/card_template/card_flash.png</summary>
    public static string CardTemplateFlash => $"{ModImageRoot}/packed/card_template/card_flash.png";

    /// <summary>卡牌覆盖层序列帧：.../card_overlays/{characterId}/{characterId}_{effectName}_{frameIndex:00}.png</summary>
    public static string CardOverlayFrame(string effectName, int frameIndex, string characterId = CharacterId) =>
        $"{ModImageRoot}/card_overlays/{characterId}/{characterId}_{effectName}_{frameIndex:00}.png";

    /// <summary>能量图标 PNG 回退路径：.../packed/energy_icons/energy_hornet.png</summary>
    public static string EnergyIcon(string energyColorName = EnergyColorName) =>
        $"{ModImageRoot}/packed/energy_icons/energy_{energyColorName}.png";

    /// <summary>能量图标图集精灵（优先于回退 PNG）：.../atlases/ui_atlas.sprites/card/energy_hornet.tres</summary>
    public static string EnergyIconAtlasSprite(string energyColorName = EnergyColorName) =>
        $"{ModImageRoot}/atlases/ui_atlas.sprites/card/energy_{energyColorName}.tres";

    /// <summary>卡牌描述富文本内嵌能量小图标：.../packed/sprite_fonts/hornet_energy_icon.png</summary>
    public static string EnergySpriteFontIcon(string energyColorName = EnergyColorName) =>
        $"{ModImageRoot}/packed/sprite_fonts/{energyColorName}_energy_icon.png";

    // ---- 大黄蜂选人音频 ----

    /// <summary>
    /// 选人界面大黄蜂专属音效（Godot AudioStreamPlayer 直接播放）：
    /// res://silksong_mod/audio/sfx/hornet_select.ogg
    /// </summary>
    public static string HornetSelectSfxAudio => $"{ModRoot}/audio/sfx/hornet_select.ogg";

    /// <summary>
    /// 选人界面大黄蜂专属循环背景音乐（Godot AudioStreamPlayer 直接播放）：
    /// res://silksong_mod/audio/bgm/hornet_select_bgm.ogg
    /// </summary>
    public static string HornetSelectBgmAudio => $"{ModRoot}/audio/bgm/hornet_select_bgm.ogg";

    // ---- 大黄蜂战斗动作音效（全部由全局 AudioStreamPlayer 播放，资源缺失时静默跳过）----

    /// <summary>猎手攻击音效：res://silksong_mod/audio/sfx/hunter_attack.ogg</summary>
    public const string HunterAttackSfx = ModRoot + "/audio/sfx/hunter_attack.ogg";

    // ---- Phase 2C 八大纹章 [纹章]攻击专属挥砍音效（原版 wav 转 ogg 并校准至约 -13 LUFS）----

    /// <summary>猎手纹章攻击挥砍音效：res://silksong_mod/audio/sfx/crest_hunter_slash.ogg</summary>
    public const string CrestHunterSlashSfx = ModRoot + "/audio/sfx/crest_hunter_slash.ogg";

    /// <summary>收割者纹章攻击挥砍音效：res://silksong_mod/audio/sfx/crest_reaper_slash.ogg</summary>
    public const string CrestReaperSlashSfx = ModRoot + "/audio/sfx/crest_reaper_slash.ogg";

    /// <summary>漫游者纹章第 1 刺音效：res://silksong_mod/audio/sfx/crest_wanderer_slash_1.ogg</summary>
    public const string CrestWandererSlash1Sfx = ModRoot + "/audio/sfx/crest_wanderer_slash_1.ogg";

    /// <summary>漫游者纹章第 2 刺音效：res://silksong_mod/audio/sfx/crest_wanderer_slash_2.ogg</summary>
    public const string CrestWandererSlash2Sfx = ModRoot + "/audio/sfx/crest_wanderer_slash_2.ogg";

    /// <summary>野兽纹章攻击挥砍音效：res://silksong_mod/audio/sfx/crest_beast_slash.ogg</summary>
    public const string CrestBeastSlashSfx = ModRoot + "/audio/sfx/crest_beast_slash.ogg";

    /// <summary>女巫纹章攻击挥砍音效：res://silksong_mod/audio/sfx/crest_witch_slash.ogg</summary>
    public const string CrestWitchSlashSfx = ModRoot + "/audio/sfx/crest_witch_slash.ogg";

    /// <summary>建筑师纹章第 1 刺音效：res://silksong_mod/audio/sfx/crest_architect_stab_1.ogg</summary>
    public const string CrestArchitectStab1Sfx = ModRoot + "/audio/sfx/crest_architect_stab_1.ogg";

    /// <summary>建筑师纹章第 2 刺音效：res://silksong_mod/audio/sfx/crest_architect_stab_2.ogg</summary>
    public const string CrestArchitectStab2Sfx = ModRoot + "/audio/sfx/crest_architect_stab_2.ogg";

    /// <summary>建筑师纹章第 3 刺音效：res://silksong_mod/audio/sfx/crest_architect_stab_3.ogg</summary>
    public const string CrestArchitectStab3Sfx = ModRoot + "/audio/sfx/crest_architect_stab_3.ogg";

    /// <summary>萨满纹章攻击挥砍音效：res://silksong_mod/audio/sfx/crest_shaman_slash.ogg</summary>
    public const string CrestShamanSlashSfx = ModRoot + "/audio/sfx/crest_shaman_slash.ogg";

    /// <summary>远航者纹章奇数次攻击音效：res://silksong_mod/audio/sfx/crest_seafarer_slash.ogg</summary>
    public const string CrestSeafarerSlashSfx = ModRoot + "/audio/sfx/crest_seafarer_slash.ogg";

    /// <summary>远航者纹章偶数次破甲重斩音效：res://silksong_mod/audio/sfx/crest_seafarer_rend.ogg</summary>
    public const string CrestSeafarerRendSfx = ModRoot + "/audio/sfx/crest_seafarer_rend.ogg";

    // ---- Phase 2D 八大纹章 [纹章]蓄力斩专属原版音效（原版 wav 转 ogg 并校准至约 -13 LUFS）----

    /// <summary>猎手蓄力斩第 1 斩音效：res://silksong_mod/audio/sfx/charge_hunter_1.ogg</summary>
    public const string ChargeHunter1Sfx = ModRoot + "/audio/sfx/charge_hunter_1.ogg";

    /// <summary>猎手蓄力斩第 2 斩音效：res://silksong_mod/audio/sfx/charge_hunter_2.ogg</summary>
    public const string ChargeHunter2Sfx = ModRoot + "/audio/sfx/charge_hunter_2.ogg";

    /// <summary>收割者蓄力斩音效：res://silksong_mod/audio/sfx/charge_reaper.ogg</summary>
    public const string ChargeReaperSfx = ModRoot + "/audio/sfx/charge_reaper.ogg";

    /// <summary>漫游者蓄力斩音效：res://silksong_mod/audio/sfx/charge_wanderer.ogg</summary>
    public const string ChargeWandererSfx = ModRoot + "/audio/sfx/charge_wanderer.ogg";

    /// <summary>野兽蓄力斩音效：res://silksong_mod/audio/sfx/charge_beast.ogg</summary>
    public const string ChargeBeastSfx = ModRoot + "/audio/sfx/charge_beast.ogg";

    /// <summary>女巫蓄力斩音效：res://silksong_mod/audio/sfx/charge_witch.ogg</summary>
    public const string ChargeWitchSfx = ModRoot + "/audio/sfx/charge_witch.ogg";

    /// <summary>建筑师蓄力斩音效：res://silksong_mod/audio/sfx/charge_architect.ogg</summary>
    public const string ChargeArchitectSfx = ModRoot + "/audio/sfx/charge_architect.ogg";

    /// <summary>萨满蓄力斩挥剑音效：res://silksong_mod/audio/sfx/charge_shaman.ogg</summary>
    public const string ChargeShamanSfx = ModRoot + "/audio/sfx/charge_shaman.ogg";

    /// <summary>萨满蓄力斩圆盘命中音效：res://silksong_mod/audio/sfx/charge_shaman_impact.ogg</summary>
    public const string ChargeShamanImpactSfx = ModRoot + "/audio/sfx/charge_shaman_impact.ogg";

    /// <summary>远航者蓄力斩音效：res://silksong_mod/audio/sfx/charge_seafarer.ogg</summary>
    public const string ChargeSeafarerSfx = ModRoot + "/audio/sfx/charge_seafarer.ogg";

    /// <summary>丝幕防御音效：res://silksong_mod/audio/sfx/hornet_defend.ogg</summary>
    public const string HornetDefendSfx = ModRoot + "/audio/sfx/hornet_defend.ogg";

    /// <summary>猎手缚丝音效：res://silksong_mod/audio/sfx/hunter_bind.ogg</summary>
    public const string HunterBindSfx = ModRoot + "/audio/sfx/hunter_bind.ogg";

    /// <summary>丝之矛前摇音效：res://silksong_mod/audio/sfx/silk_spear_antic.ogg</summary>
    public const string SilkSpearAnticSfx = ModRoot + "/audio/sfx/silk_spear_antic.ogg";

    /// <summary>丝之矛音效：res://silksong_mod/audio/sfx/silk_spear.ogg</summary>
    public const string SilkSpearSfx = ModRoot + "/audio/sfx/silk_spear.ogg";

    /// <summary>丝之矛接针音效：res://silksong_mod/audio/sfx/silk_spear_catch.ogg</summary>
    public const string SilkSpearCatchSfx = ModRoot + "/audio/sfx/silk_spear_catch.ogg";

    /// <summary>灵丝风暴音效：res://silksong_mod/audio/sfx/silk_storm.ogg</summary>
    public const string SilkStormSfx = ModRoot + "/audio/sfx/silk_storm.ogg";

    /// <summary>丝刃冲刺前摇音效：res://silksong_mod/audio/sfx/sharp_dart_antic.ogg</summary>
    public const string SharpDartAnticSfx = ModRoot + "/audio/sfx/sharp_dart_antic.ogg";

    /// <summary>丝刃冲刺音效：res://silksong_mod/audio/sfx/silk_blade_dash.ogg</summary>
    public const string SilkBladeDashSfx = ModRoot + "/audio/sfx/silk_blade_dash.ogg";

    /// <summary>十字绣架势音效：res://silksong_mod/audio/sfx/cross_stitch_prepare.ogg</summary>
    public const string CrossStitchPrepareSfx = ModRoot + "/audio/sfx/cross_stitch_prepare.ogg";

    /// <summary>十字绣拼刀音效：res://silksong_mod/audio/sfx/cross_stitch_parry.ogg</summary>
    public const string CrossStitchParrySfx = ModRoot + "/audio/sfx/cross_stitch_parry.ogg";

    /// <summary>十字绣十字连斩音效：res://silksong_mod/audio/sfx/cross_stitch_slash.ogg</summary>
    public const string CrossStitchSlashSfx = ModRoot + "/audio/sfx/cross_stitch_slash.ogg";

    /// <summary>十字绣音效：res://silksong_mod/audio/sfx/cross_stitch.ogg</summary>
    public const string CrossStitchSfx = ModRoot + "/audio/sfx/cross_stitch.ogg";

    /// <summary>符文之怒音效：res://silksong_mod/audio/sfx/rune_rage.ogg</summary>
    public const string RuneRageSfx = ModRoot + "/audio/sfx/rune_rage.ogg";

    /// <summary>苍白之爪召唤音效：res://silksong_mod/audio/sfx/pale_nails.ogg</summary>
    public const string PaleNailsSfx = ModRoot + "/audio/sfx/pale_nails.ogg";

    /// <summary>苍白之爪发射音效：res://silksong_mod/audio/sfx/pale_nails_shoot.ogg</summary>
    public const string PaleNailsShootSfx = ModRoot + "/audio/sfx/pale_nails_shoot.ogg";

    /// <summary>苍白之爪命中音效（index 0..2 → pale_nails_impact_1..3.ogg）。</summary>
    public static string PaleNailsImpactSfx(int index) =>
        $"{ModRoot}/audio/sfx/pale_nails_impact_{(index % 3) + 1}.ogg";

    // ---- 红色工具原版音效（Phase 3A，44100 Hz 单声道 OGG）----

    /// <summary>直针投掷音效：res://silksong_mod/audio/sfx/tool_straight_pin.ogg</summary>
    public const string ToolStraightPinSfx = ModRoot + "/audio/sfx/tool_straight_pin.ogg";

    /// <summary>三重镖投掷音效：res://silksong_mod/audio/sfx/tool_tripin.ogg</summary>
    public const string ToolTripinSfx = ModRoot + "/audio/sfx/tool_tripin.ogg";

    /// <summary>蜇刺碎片抛出音效：res://silksong_mod/audio/sfx/tool_barb_throw.ogg</summary>
    public const string ToolBarbThrowSfx = ModRoot + "/audio/sfx/tool_barb_throw.ogg";

    /// <summary>蜇刺碎片回合末爆裂音效：res://silksong_mod/audio/sfx/tool_barb_burst.ogg</summary>
    public const string ToolBarbBurstSfx = ModRoot + "/audio/sfx/tool_barb_burst.ogg";

    /// <summary>钉刺落地铺设音效：res://silksong_mod/audio/sfx/tool_tack_land.ogg</summary>
    public const string ToolTackLandSfx = ModRoot + "/audio/sfx/tool_tack_land.ogg";

    /// <summary>钉刺反伤触发音效：res://silksong_mod/audio/sfx/tool_tack_hit.ogg</summary>
    public const string ToolTackHitSfx = ModRoot + "/audio/sfx/tool_tack_hit.ogg";

    /// <summary>长针飞行音效：res://silksong_mod/audio/sfx/tool_longpin.ogg</summary>
    public const string ToolLongpinSfx = ModRoot + "/audio/sfx/tool_longpin.ogg";

    /// <summary>投线器拉线音效（0.38s 短促裁剪）：res://silksong_mod/audio/sfx/tool_cast_reel.ogg</summary>
    public const string ToolCastReelSfx = ModRoot + "/audio/sfx/tool_cast_reel.ogg";

    /// <summary>弧爪飞行音效：res://silksong_mod/audio/sfx/tool_curveclaw.ogg</summary>
    public const string ToolCurveclawSfx = ModRoot + "/audio/sfx/tool_curveclaw.ogg";

    /// <summary>曲镰飞行音效：res://silksong_mod/audio/sfx/tool_curvesickle.ogg</summary>
    public const string ToolCurvesickleSfx = ModRoot + "/audio/sfx/tool_curvesickle.ogg";

    // ---- 红色工具原版音效（Phase 3B，44100 Hz 单声道 OGG）----

    /// <summary>投掷环投掷音效：res://silksong_mod/audio/sfx/tool_shakra_ring.ogg</summary>
    public const string ToolShakraRingSfx = ModRoot + "/audio/sfx/tool_shakra_ring.ogg";

    /// <summary>爆燃囊爆炸音效：res://silksong_mod/audio/sfx/tool_pimpilo_explode.ogg</summary>
    public const string ToolPimpiloExplodeSfx = ModRoot + "/audio/sfx/tool_pimpilo_explode.ogg";

    /// <summary>盐爆弹/盐蚀爆发音效：res://silksong_mod/audio/sfx/tool_salt_burst.ogg</summary>
    public const string ToolSaltBurstSfx = ModRoot + "/audio/sfx/tool_salt_burst.ogg";

    /// <summary>螺切刃钻击音效：res://silksong_mod/audio/sfx/tool_conch_drill.ogg</summary>
    public const string ToolConchDrillSfx = ModRoot + "/audio/sfx/tool_conch_drill.ogg";

    /// <summary>机轮刃滚轮音效：res://silksong_mod/audio/sfx/tool_cogwork_saw.ogg</summary>
    public const string ToolCogworkSawSfx = ModRoot + "/audio/sfx/tool_cogwork_saw.ogg";

    /// <summary>丝弹开火音效（三形态共用）：res://silksong_mod/audio/sfx/tool_webshot_fire.ogg</summary>
    public const string ToolWebshotFireSfx = ModRoot + "/audio/sfx/tool_webshot_fire.ogg";

    /// <summary>编织者丝弹蓄力音效：res://silksong_mod/audio/sfx/tool_webshot_weaver_antic.ogg</summary>
    public const string ToolWebshotWeaverAnticSfx = ModRoot + "/audio/sfx/tool_webshot_weaver_antic.ogg";

    // ---- Phase 3C 红色工具原版音效（44100 Hz 单声道 OGG）----

    /// <summary>掘洞钻钻击启动音效：res://silksong_mod/audio/sfx/tool_delvers_drill.ogg</summary>
    public const string ToolDelversDrillSfx = ModRoot + "/audio/sfx/tool_delvers_drill.ogg";

    /// <summary>掘洞钻连续钻击循环音效（截前 0.45s + 末尾 0.08s 淡出）：res://silksong_mod/audio/sfx/tool_delvers_drill_loop.ogg</summary>
    public const string ToolDelversDrillLoopSfx = ModRoot + "/audio/sfx/tool_delvers_drill_loop.ogg";

    /// <summary>齿轮蜂召唤音效：res://silksong_mod/audio/sfx/tool_cogfly_summon.ogg</summary>
    public const string ToolCogflySummonSfx = ModRoot + "/audio/sfx/tool_cogfly_summon.ogg";

    /// <summary>齿轮蜂冲撞音效：res://silksong_mod/audio/sfx/tool_cogfly_dash.ogg</summary>
    public const string ToolCogflyDashSfx = ModRoot + "/audio/sfx/tool_cogfly_dash.ogg";

    /// <summary>电枢球紫电风暴引爆音效（原版 projectile_zap_burst.wav）：res://silksong_mod/audio/sfx/tool_voltvessel.ogg</summary>
    public const string ToolVoltvesselSfx = ModRoot + "/audio/sfx/tool_voltvessel.ogg";

    /// <summary>电枢球流星锤落地蓄电音效（原版 lightning_antic.wav）：res://silksong_mod/audio/sfx/tool_voltvessel_antic.ogg</summary>
    public const string ToolVoltvesselAnticSfx = ModRoot + "/audio/sfx/tool_voltvessel_antic.ogg";

    /// <summary>念珠炮音效（裁前 0.45s + 0.08s 淡出）：res://silksong_mod/audio/sfx/tool_rosary_cannon.ogg</summary>
    public const string ToolRosaryCannonSfx = ModRoot + "/audio/sfx/tool_rosary_cannon.ogg";

    /// <summary>燧石板 Pt2 引燃音效：res://silksong_mod/audio/sfx/tool_flintslate.ogg</summary>
    public const string ToolFlintslateSfx = ModRoot + "/audio/sfx/tool_flintslate.ogg";

    /// <summary>燧石板 Pt1 磨石前摇音效：res://silksong_mod/audio/sfx/tool_flintslate_antic.ogg</summary>
    public const string ToolFlintslateAnticSfx = ModRoot + "/audio/sfx/tool_flintslate_antic.ogg";

    /// <summary>陷阱设置器布置音效：res://silksong_mod/audio/sfx/tool_snare_set.ogg</summary>
    public const string ToolSnareSetSfx = ModRoot + "/audio/sfx/tool_snare_set.ogg";

    /// <summary>陷阱爆裂音效：res://silksong_mod/audio/sfx/tool_snare_burst.ogg</summary>
    public const string ToolSnareBurstSfx = ModRoot + "/audio/sfx/tool_snare_burst.ogg";

    /// <summary>跳蚤秘酿音效：res://silksong_mod/audio/sfx/tool_flea_brew.ogg</summary>
    public const string ToolFleaBrewSfx = ModRoot + "/audio/sfx/tool_flea_brew.ogg";

    /// <summary>生质液瓶注射音效（原版 lifeblood_burst.wav）：res://silksong_mod/audio/sfx/tool_plasmium_inject.ogg</summary>
    public const string ToolPlasmiumInjectSfx = ModRoot + "/audio/sfx/tool_plasmium_inject.ogg";

    /// <summary>生质过载每回合自动回盾音效（原版 ui_lifeblood_regen.wav）：res://silksong_mod/audio/sfx/tool_plasmium_regen.ogg</summary>
    public const string ToolPlasmiumRegenSfx = ModRoot + "/audio/sfx/tool_plasmium_regen.ogg";

    // ---- 大黄蜂战斗状态 Power 图标（可选，缺图时回退原版 Power 图标占位）----

    /// <summary>弹反 Power 图标（可选，256×256）：res://silksong_mod/images/ui/combat/powers/hornet_parry_power.png</summary>
    public static string HornetParryPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_parry_power.png";

    /// <summary>弹反 Power 缺图时的原版占位图标（guarded_power）。</summary>
    public const string VanillaHornetParryPowerIconPlaceholder =
        "res://images/powers/guarded_power.png";

    /// <summary>虚化 Power 图标（可选，256×256）：res://silksong_mod/images/ui/combat/powers/hornet_phased_power.png</summary>
    public static string HornetPhasedPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_phased_power.png";

    /// <summary>虚化 Power 缺图时的原版占位图标（buffer_power）。</summary>
    public const string VanillaHornetPhasedPowerIconPlaceholder =
        "res://images/powers/buffer_power.png";

    /// <summary>燃烧符文 Power 图标（可选，256×256）：res://silksong_mod/images/ui/combat/powers/hornet_burning_rune_power.png</summary>
    public static string HornetBurningRunePowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_burning_rune_power.png";

    /// <summary>燃烧符文 Power 缺图时的原版占位图标（poison_power）。</summary>
    public const string VanillaHornetBurningRunePowerIconPlaceholder =
        "res://images/powers/poison_power.png";

    /// <summary>疾风步 Power 图标（可选，256×256）：res://silksong_mod/images/ui/combat/powers/hornet_swift_step_power.png</summary>
    public static string HornetSwiftStepPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_swift_step_power.png";

    /// <summary>疾风步 Power 缺图时的原版占位图标（soar_power，风系）。</summary>
    public const string VanillaHornetSwiftStepPowerIconPlaceholder =
        "res://images/powers/soar_power.png";

    /// <summary>风灵谣 Power 图标（可选，256×256）：res://silksong_mod/images/ui/combat/powers/hornet_sylphsong_power.png</summary>
    public static string HornetSylphsongPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_sylphsong_power.png";

    /// <summary>风灵谣 Power 缺图时的原版占位图标（focus_power）。</summary>
    public const string VanillaHornetSylphsongPowerIconPlaceholder =
        "res://images/powers/focus_power.png";

    /// <summary>永绽花 Power 图标（可选，256×256）：res://silksong_mod/images/ui/combat/powers/hornet_everbloom_power.png</summary>
    public static string HornetEverbloomPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_everbloom_power.png";

    /// <summary>永绽花 Power 缺图时的原版占位图标（artifact_power，负面效果免疫语义）。</summary>
    public const string VanillaHornetEverbloomPowerIconPlaceholder =
        "res://images/powers/artifact_power.png";

    /// <summary>遥观仪 Power 图标（可选，256×256）：res://silksong_mod/images/ui/combat/powers/hornet_farsight_power.png</summary>
    public static string HornetFarsightPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_farsight_power.png";

    /// <summary>遥观仪 Power 缺图时的原版占位图标（clarity_power）。</summary>
    public const string VanillaHornetFarsightPowerIconPlaceholder =
        "res://images/powers/clarity_power.png";

    /// <summary>收割者缚丝 Power 图标（可选，256×256）：res://silksong_mod/images/ui/combat/powers/hornet_reaper_bind_power.png</summary>
    public static string HornetReaperBindPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_reaper_bind_power.png";

    /// <summary>收割者缚丝 Power 缺图时的原版占位图标（reaper_form_power）。</summary>
    public const string VanillaHornetReaperBindPowerIconPlaceholder =
        "res://images/powers/reaper_form_power.png";

    /// <summary>漫游者缚丝 Power 图标（可选，256×256）：res://silksong_mod/images/ui/combat/powers/hornet_wanderer_bind_power.png</summary>
    public static string HornetWandererBindPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_wanderer_bind_power.png";

    /// <summary>漫游者缚丝 Power 缺图时的原版占位图标（focus_power）。</summary>
    public const string VanillaHornetWandererBindPowerIconPlaceholder =
        "res://images/powers/focus_power.png";

    /// <summary>野兽缚丝 Power 图标（可选，256×256）：res://silksong_mod/images/ui/combat/powers/hornet_beast_bind_power.png</summary>
    public static string HornetBeastBindPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_beast_bind_power.png";

    /// <summary>野兽缚丝 Power 缺图时的原版占位图标（rage_power）。</summary>
    public const string VanillaHornetBeastBindPowerIconPlaceholder =
        "res://images/powers/rage_power.png";

    /// <summary>萨满缚丝 Power 图标（可选，256×256）：res://silksong_mod/images/ui/combat/powers/hornet_shaman_bind_power.png</summary>
    public static string HornetShamanBindPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_shaman_bind_power.png";

    /// <summary>萨满缚丝 Power 缺图时的原版占位图标（burst_power）。</summary>
    public const string VanillaHornetShamanBindPowerIconPlaceholder =
        "res://images/powers/burst_power.png";

    /// <summary>扭曲根须 Power 图标（可选，256×256）：res://silksong_mod/images/ui/combat/powers/hornet_twisted_roots_power.png</summary>
    public static string HornetTwistedRootsPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_twisted_roots_power.png";

    /// <summary>扭曲根须 Power 缺图时的原版占位图标（poison_power）。</summary>
    public const string VanillaHornetTwistedRootsPowerIconPlaceholder =
        "res://images/powers/poison_power.png";

    /// <summary>远航者缚丝 Power 图标（可选，256×256）：res://silksong_mod/images/ui/combat/powers/hornet_seafarer_bind_power.png</summary>
    public static string HornetSeafarerBindPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_seafarer_bind_power.png";

    /// <summary>远航者缚丝 Power 缺图时的原版占位图标（clarity_power）。</summary>
    public const string VanillaHornetSeafarerBindPowerIconPlaceholder =
        "res://images/powers/clarity_power.png";

    /// <summary>空中锋刺 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_sting_shard_power.png</summary>
    public static string HornetStingShardPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_sting_shard_power.png";

    /// <summary>空中锋刺 Power 缺图时的原版占位图标（thorns_power）。</summary>
    public const string VanillaHornetStingShardPowerIconPlaceholder =
        "res://images/powers/thorns_power.png";

    /// <summary>钉刺 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_tacks_power.png</summary>
    public static string HornetTacksPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_tacks_power.png";

    /// <summary>钉刺 Power 缺图时的原版占位图标（flame_barrier_power）。</summary>
    public const string VanillaHornetTacksPowerIconPlaceholder =
        "res://images/powers/flame_barrier_power.png";

    /// <summary>盐蚀 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_salt_erosion_power.png</summary>
    public static string HornetSaltErosionPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_salt_erosion_power.png";

    /// <summary>盐蚀 Power 缺图时的原版占位图标（poison_power）。</summary>
    public const string VanillaHornetSaltErosionPowerIconPlaceholder =
        "res://images/powers/poison_power.png";

    /// <summary>燧石烈焰 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_flintstone_power.png</summary>
    public static string HornetFlintstonePowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_flintstone_power.png";

    /// <summary>燧石烈焰 Power 缺图时的原版占位图标（flame_barrier_power）。</summary>
    public const string VanillaHornetFlintstonePowerIconPlaceholder =
        "res://images/powers/flame_barrier_power.png";

    /// <summary>陷阱 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_snare_power.png</summary>
    public static string HornetSnarePowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_snare_power.png";

    /// <summary>陷阱 Power 缺图时的原版占位图标（thorns_power）。</summary>
    public const string VanillaHornetSnarePowerIconPlaceholder =
        "res://images/powers/thorns_power.png";

    /// <summary>跳蚤秘酿 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_flea_brew_power.png</summary>
    public static string HornetFleaBrewPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_flea_brew_power.png";

    /// <summary>跳蚤秘酿 Power 缺图时的原版占位图标（burst_power）。</summary>
    public const string VanillaHornetFleaBrewPowerIconPlaceholder =
        "res://images/powers/burst_power.png";

    /// <summary>生质护甲 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_plasmium_armor_power.png</summary>
    public static string HornetPlasmiumArmorPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_plasmium_armor_power.png";

    /// <summary>生质护甲 Power 缺图时的原版占位图标（guarded_power）。</summary>
    public const string VanillaHornetPlasmiumArmorPowerIconPlaceholder =
        "res://images/powers/guarded_power.png";

    /// <summary>生质过载 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_plasmium_overload_power.png</summary>
    public static string HornetPlasmiumOverloadPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_plasmium_overload_power.png";

    /// <summary>生质过载 Power 缺图时的原版占位图标（focus_power）。</summary>
    public const string VanillaHornetPlasmiumOverloadPowerIconPlaceholder =
        "res://images/powers/focus_power.png";

    // ---- 蓝色工具（Phase 4A）卡牌 Zap 雷纹 VFX、音效与 Power 图标 ----

    /// <summary>蓝色工具 / 伏特丝 Zap 雷纹序列帧：res://silksong_mod/images/vfx/zap/{dir}/{frameIndex:000}.png</summary>
    public static string ZapVfxFrame(string dir, int frameIndex) =>
        $"{ModImageRoot}/vfx/zap/{dir}/{frameIndex:000}.png";

    /// <summary>蓝色工具 / 伏特丝 Zap 雷纹单文件贴图：res://silksong_mod/images/vfx/zap/{relativePath}</summary>
    public static string ZapVfxFile(string relativePath) =>
        $"{ModImageRoot}/vfx/zap/{relativePath}";

    /// <summary>护佑钟触发音效：res://silksong_mod/audio/sfx/tool_warding_bell.ogg</summary>
    public const string ToolWardingBellSfx = ModRoot + "/audio/sfx/tool_warding_bell.ogg";

    /// <summary>注丝套针触发音效：res://silksong_mod/audio/sfx/tool_injector_band.ogg</summary>
    public const string ToolInjectorBandSfx = ModRoot + "/audio/sfx/tool_injector_band.ogg";

    /// <summary>伏特丝追加雷击音效（丝之矛 / 十字绣 / 丝刃冲刺 / 苍白之爪）：res://silksong_mod/audio/sfx/tool_volt_overlay.ogg</summary>
    public const string ToolVoltOverlaySfx = ModRoot + "/audio/sfx/tool_volt_overlay.ogg";

    /// <summary>伏特丝 · 灵丝风暴紫电风暴音效（截前 0.55s + 0.08s 淡出）：res://silksong_mod/audio/sfx/tool_volt_storm.ogg</summary>
    public const string ToolVoltStormSfx = ModRoot + "/audio/sfx/tool_volt_storm.ogg";

    /// <summary>伏特丝 · 符文之怒紫电符文引爆音效：res://silksong_mod/audio/sfx/tool_volt_rune.ogg</summary>
    public const string ToolVoltRuneSfx = ModRoot + "/audio/sfx/tool_volt_rune.ogg";

    /// <summary>花芯囊 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_pollip_pouch_power.png</summary>
    public static string HornetPollipPouchPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_pollip_pouch_power.png";

    /// <summary>花芯囊 Power 缺图占位（poison_power）。</summary>
    public const string VanillaHornetPollipPouchPowerIconPlaceholder = "res://images/powers/poison_power.png";

    /// <summary>伏特丝 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_volt_filament_power.png</summary>
    public static string HornetVoltFilamentPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_volt_filament_power.png";

    /// <summary>伏特丝 Power 缺图占位（focus_power）。</summary>
    public const string VanillaHornetVoltFilamentPowerIconPlaceholder = "res://images/powers/focus_power.png";

    /// <summary>护佑钟 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_warding_bell_power.png</summary>
    public static string HornetWardingBellPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_warding_bell_power.png";

    /// <summary>护佑钟 Power 缺图占位（guarded_power）。</summary>
    public const string VanillaHornetWardingBellPowerIconPlaceholder = "res://images/powers/guarded_power.png";

    /// <summary>双瞳 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_druids_eyes_power.png</summary>
    public static string HornetDruidsEyesPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_druids_eyes_power.png";

    /// <summary>双瞳 Power 缺图占位（focus_power）。</summary>
    public const string VanillaHornetDruidsEyesPowerIconPlaceholder = "res://images/powers/focus_power.png";

    /// <summary>锯齿环 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_sawtooth_circlet_power.png</summary>
    public static string HornetSawtoothCircletPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_sawtooth_circlet_power.png";

    /// <summary>锯齿环 Power 缺图占位（thorns_power）。</summary>
    public const string VanillaHornetSawtoothCircletPowerIconPlaceholder = "res://images/powers/thorns_power.png";

    /// <summary>织光仪 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_weavelight_power.png</summary>
    public static string HornetWeavelightPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_weavelight_power.png";

    /// <summary>织光仪 Power 缺图占位（focus_power）。</summary>
    public const string VanillaHornetWeavelightPowerIconPlaceholder = "res://images/powers/focus_power.png";

    /// <summary>注丝套针 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_injector_band_power.png</summary>
    public static string HornetInjectorBandPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_injector_band_power.png";

    /// <summary>注丝套针 Power 缺图占位（burst_power）。</summary>
    public const string VanillaHornetInjectorBandPowerIconPlaceholder = "res://images/powers/burst_power.png";

    /// <summary>丝轴延展器 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_spool_extender_power.png</summary>
    public static string HornetSpoolExtenderPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_spool_extender_power.png";

    /// <summary>丝轴延展器 Power 缺图占位（focus_power）。</summary>
    public const string VanillaHornetSpoolExtenderPowerIconPlaceholder = "res://images/powers/focus_power.png";

    // ---- 蓝色工具（Phase 4B）音效与 Power 图标 ----

    /// <summary>爪镜 / 双生爪镜缚丝炫光爆发音效：res://silksong_mod/audio/sfx/tool_dazzle_bind.ogg</summary>
    public const string ToolDazzleBindSfx = ModRoot + "/audio/sfx/tool_dazzle_bind.ogg";

    /// <summary>灵火提灯发射灵火音效：res://silksong_mod/audio/sfx/tool_wisp_shoot.ogg</summary>
    public const string ToolWispShootSfx = ModRoot + "/audio/sfx/tool_wisp_shoot.ogg";

    /// <summary>灵火命中爆裂音效：res://silksong_mod/audio/sfx/tool_wisp_explode.ogg</summary>
    public const string ToolWispExplodeSfx = ModRoot + "/audio/sfx/tool_wisp_explode.ogg";

    /// <summary>长爪 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_longclaw_power.png</summary>
    public static string HornetLongclawPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_longclaw_power.png";

    /// <summary>长爪 Power 缺图占位（focus_power）。</summary>
    public const string VanillaHornetLongclawPowerIconPlaceholder = "res://images/powers/focus_power.png";

    /// <summary>盐袋 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_salt_satchel_power.png</summary>
    public static string HornetSaltSatchelPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_salt_satchel_power.png";

    /// <summary>盐袋 Power 缺图占位（focus_power）。</summary>
    public const string VanillaHornetSaltSatchelPowerIconPlaceholder = "res://images/powers/focus_power.png";

    /// <summary>蚤母卵 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_egg_of_flealia_power.png</summary>
    public static string HornetEggOfFlealiaPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_egg_of_flealia_power.png";

    /// <summary>蚤母卵 Power 缺图占位（focus_power）。</summary>
    public const string VanillaHornetEggOfFlealiaPowerIconPlaceholder = "res://images/powers/focus_power.png";

    /// <summary>多重缚丝器 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_multibinder_power.png</summary>
    public static string HornetMultibinderPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_multibinder_power.png";

    /// <summary>多重缚丝器 Power 缺图占位（burst_power）。</summary>
    public const string VanillaHornetMultibinderPowerIconPlaceholder = "res://images/powers/burst_power.png";

    /// <summary>爪镜 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_claw_mirror_power.png</summary>
    public static string HornetClawMirrorPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_claw_mirror_power.png";

    /// <summary>爪镜 Power 缺图占位（thorns_power）。</summary>
    public const string VanillaHornetClawMirrorPowerIconPlaceholder = "res://images/powers/thorns_power.png";

    /// <summary>速射索 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_quick_sling_power.png</summary>
    public static string HornetQuickSlingPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_quick_sling_power.png";

    /// <summary>速射索 Power 缺图占位（focus_power）。</summary>
    public const string VanillaHornetQuickSlingPowerIconPlaceholder = "res://images/powers/focus_power.png";

    /// <summary>灵火提灯 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_wispfire_lantern_power.png</summary>
    public static string HornetWispfireLanternPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_wispfire_lantern_power.png";

    /// <summary>灵火提灯 Power 缺图占位（focus_power）。</summary>
    public const string VanillaHornetWispfireLanternPowerIconPlaceholder = "res://images/powers/focus_power.png";

    // ---- 蓝色工具（Phase 4C）：5 个 Power 图标与爪镜原版 Trobbio 炫光 VFX ----

    /// <summary>针徽 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_pin_badge_power.png</summary>
    public static string HornetPinBadgePowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_pin_badge_power.png";

    /// <summary>针徽 Power 缺图占位（thorns_power）。</summary>
    public const string VanillaHornetPinBadgePowerIconPlaceholder = "res://images/powers/thorns_power.png";

    /// <summary>深海珍珠 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_deep_pearl_power.png</summary>
    public static string HornetDeepPearlPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_deep_pearl_power.png";

    /// <summary>深海珍珠 Power 缺图占位（clarity_power）。</summary>
    public const string VanillaHornetDeepPearlPowerIconPlaceholder = "res://images/powers/clarity_power.png";

    /// <summary>裂痕面具 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_fractured_mask_power.png</summary>
    public static string HornetFracturedMaskPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_fractured_mask_power.png";

    /// <summary>裂痕面具 Power 缺图占位（guarded_power）。</summary>
    public const string VanillaHornetFracturedMaskPowerIconPlaceholder = "res://images/powers/guarded_power.png";

    /// <summary>记忆晶石 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_memory_crystal_power.png</summary>
    public static string HornetMemoryCrystalPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_memory_crystal_power.png";

    /// <summary>记忆晶石 Power 缺图占位（focus_power）。</summary>
    public const string VanillaHornetMemoryCrystalPowerIconPlaceholder = "res://images/powers/focus_power.png";

    // ---- 黄色工具（Phase 5A）Power 图标 ----

    /// <summary>磁石偏转 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_magnetite_deflect_power.png</summary>
    public static string HornetMagnetiteDeflectPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_magnetite_deflect_power.png";

    /// <summary>磁石偏转 Power 缺图占位（intangible_power）。</summary>
    public const string VanillaHornetMagnetiteDeflectPowerIconPlaceholder = "res://images/powers/intangible_power.png";

    // ---- 黄色工具（Phase 5B）Power 图标 ----

    /// <summary>棘刺手环 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_barbed_bracelet_power.png</summary>
    public static string HornetBarbedBraceletPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_barbed_bracelet_power.png";

    /// <summary>棘刺手环 Power 缺图占位（thorns_power）。</summary>
    public const string VanillaHornetBarbedBraceletPowerIconPlaceholder = "res://images/powers/thorns_power.png";

    /// <summary>负重环带 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_weighted_belt_power.png</summary>
    public static string HornetWeightedBeltPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_weighted_belt_power.png";

    /// <summary>负重环带 Power 缺图占位（guarded_power）。</summary>
    public const string VanillaHornetWeightedBeltPowerIconPlaceholder = "res://images/powers/guarded_power.png";

    /// <summary>壳囊 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_shell_satchel_power.png</summary>
    public static string HornetShellSatchelPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_shell_satchel_power.png";

    /// <summary>壳囊 Power 缺图占位（focus_power）。</summary>
    public const string VanillaHornetShellSatchelPowerIconPlaceholder = "res://images/powers/focus_power.png";

    /// <summary>碎壳挂坠 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_shard_pendant_power.png</summary>
    public static string HornetShardPendantPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_shard_pendant_power.png";

    /// <summary>碎壳挂坠 Power 缺图占位（burst_power）。</summary>
    public const string VanillaHornetShardPendantPowerIconPlaceholder = "res://images/powers/burst_power.png";

    /// <summary>窃贼印记 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_thiefs_mark_power.png</summary>
    public static string HornetThiefsMarkPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_thiefs_mark_power.png";

    /// <summary>窃贼印记 Power 缺图占位（clarity_power）。</summary>
    public const string VanillaHornetThiefsMarkPowerIconPlaceholder = "res://images/powers/clarity_power.png";

    /// <summary>亡虫囊能量保留 Power 图标（256×256）：res://silksong_mod/images/ui/combat/powers/hornet_conserve_energy_power.png</summary>
    public static string HornetConserveEnergyPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_conserve_energy_power.png";

    /// <summary>亡虫囊能量保留 Power 缺图占位（focus_power）。</summary>
    public const string VanillaHornetConserveEnergyPowerIconPlaceholder = "res://images/powers/focus_power.png";

    // ---- 通用攻击牌扩容 / 三 Boss 技能原版音效与特效（Phase 6） ----

    /// <summary>挑战：Garama! 挑衅语音（原版 Garama_silk_with_backing.wav，-13 LUFS）。</summary>
    public const string ChallengeGaramaSfx = ModRoot + "/audio/sfx/challenge_garama.ogg";

    /// <summary>花粉尖啸：尼莱斯尖啸（原版 flower_scream_long.wav）。</summary>
    public const string PollenShriekScreamSfx = ModRoot + "/audio/sfx/pollen_shriek_scream.ogg";

    /// <summary>花粉尖啸：花粉预警蓄积循环（原版 Flower_queen_pollen_antic_loop.wav，裁剪 0.45s + 淡出）。</summary>
    public const string PollenShriekAnticSfx = ModRoot + "/audio/sfx/pollen_shriek_antic.ogg";

    /// <summary>花粉尖啸：花粉圈引爆（原版 Flower_queen_pollen_explode.wav）。</summary>
    public const string PollenShriekExplodeSfx = ModRoot + "/audio/sfx/pollen_shriek_explode.ogg";

    /// <summary>珊瑚冲击：珊瑚矛预警循环（原版 coral_spear_antic_loop.wav，裁剪 0.25s + 淡出）。</summary>
    public const string CoralSpearAnticSfx = ModRoot + "/audio/sfx/coral_spear_antic.ogg";

    /// <summary>珊瑚冲击：珊瑚矛贯穿 1（原版 coral_spear_enter_1.wav）。</summary>
    public const string CoralSpearEnter1Sfx = ModRoot + "/audio/sfx/coral_spear_enter_1.ogg";

    /// <summary>珊瑚冲击：珊瑚矛贯穿 2（原版 coral_spear_enter_2.wav）。</summary>
    public const string CoralSpearEnter2Sfx = ModRoot + "/audio/sfx/coral_spear_enter_2.ogg";

    /// <summary>珊瑚冲击：珊瑚矛碎裂消散（原版 coral_spear_destroy_1.wav）。</summary>
    public const string CoralSpearDestroySfx = ModRoot + "/audio/sfx/coral_spear_destroy_1.ogg";

    /// <summary>刃舞俯冲：卡梅莉塔跃起（原版 carmelita_jump.wav）。</summary>
    public const string CarmelitaJumpSfx = ModRoot + "/audio/sfx/carmelita_jump.ogg";

    /// <summary>刃舞俯冲：空中裙摆旋成锯轮（原版 carmelita_in_air_dress_spin_sharp_ball.wav）。</summary>
    public const string CarmelitaSpinSfx = ModRoot + "/audio/sfx/carmelita_spin.ogg";

    /// <summary>刃舞俯冲：斜向重砸落地（原版 carmelita_spin_land.wav）。</summary>
    public const string CarmelitaSpinLandSfx = ModRoot + "/audio/sfx/carmelita_spin_land.ogg";

    /// <summary>刃舞俯冲：骨刺爆起（原版 carmelita_large_spikes_kkck_up.wav）。</summary>
    public const string CarmelitaSpikesSfx = ModRoot + "/audio/sfx/carmelita_spikes.ogg";

    /// <summary>三 Boss / 通用动作 Boss 级特效序列帧路径：.../images/vfx/bosses/{directory}/{prefix}_{frameIndex:00}.png</summary>
    public static string BossVfxFrame(string directory, string prefix, int frameIndex) =>
        $"{ModImageRoot}/vfx/bosses/{directory}/{prefix}_{frameIndex:00}.png";

    /// <summary>Boss 级单张透明底特效贴图：.../images/vfx/bosses/{directory}/{fileName}</summary>
    public static string BossVfxTexture(string directory, string fileName) =>
        $"{ModImageRoot}/vfx/bosses/{directory}/{fileName}";

    /// <summary>
    /// 爪镜 / 双生爪镜：原版 Trobbio 竖向爆裂序列帧（7 帧 @16 FPS，Additive）：
    /// res://silksong_mod/images/vfx/tools/dazzle_bind/blast_00.png … _06.png
    /// </summary>
    public static string ToolDazzleBindBlastFrame(int frameIndex) =>
        $"{ModImageRoot}/vfx/tools/dazzle_bind/blast_{frameIndex:00}.png";

    /// <summary>爪镜 / 双生爪镜：Trobbio 巨型辐射星芒环贴图（Additive）：.../vfx/tools/dazzle_bind/flash_round.png</summary>
    public const string ToolDazzleBindRoundTexture =
        ModImageRoot + "/vfx/tools/dazzle_bind/flash_round.png";

    /// <summary>爪镜 / 双生爪镜：Trobbio 竖向星芒强光柱贴图（Additive）：.../vfx/tools/dazzle_bind/flash_tall.png</summary>
    public const string ToolDazzleBindTallTexture =
        ModImageRoot + "/vfx/tools/dazzle_bind/flash_tall.png";

    /// <summary>
    /// 大黄蜂 CharacterSelectSfx 使用的内部标记路径（并非真实 FMOD 事件）。
    /// SfxCmd.Play 补丁会拦截该标记并改用独立 AudioStreamPlayer 播放 hornet_select.ogg，
    /// 避免借用铁甲战士音效，也避免影响其他原版角色。
    /// </summary>
    public const string HornetSelectSfxSentinel = "silksong_mod/audio/hornet_select_sfx";

    // ---- 技能牌扩容（8 张通用基底技能牌）：新增 Power 图标与 7 套武魂真身音效 ----

    /// <summary>借我点丝免耗灵丝 Power 图标（可选，256×256）：.../ui/combat/powers/hornet_free_silk_power.png</summary>
    public static string HornetFreeSilkPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_free_silk_power.png";

    /// <summary>借我点丝免耗灵丝 Power 缺图占位（focus_power）。</summary>
    public const string VanillaHornetFreeSilkPowerIconPlaceholder = "res://images/powers/focus_power.png";

    /// <summary>征骑号令 Power 图标（可选，256×256）：.../ui/combat/powers/hornet_rally_call_power.png</summary>
    public static string HornetRallyCallPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_rally_call_power.png";

    /// <summary>征骑号令 Power 缺图占位（rage_power）。</summary>
    public const string VanillaHornetRallyCallPowerIconPlaceholder = "res://images/powers/rage_power.png";

    /// <summary>虚空浪潮 Power 图标（可选，256×256）：.../ui/combat/powers/hornet_void_tide_power.png</summary>
    public static string HornetVoidTidePowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_void_tide_power.png";

    /// <summary>虚空浪潮 Power 缺图占位（poison_power）。</summary>
    public const string VanillaHornetVoidTidePowerIconPlaceholder = "res://images/powers/poison_power.png";

    /// <summary>深潜突袭 Power 图标（可选，256×256）：.../ui/combat/powers/hornet_abyssal_dive_power.png</summary>
    public static string HornetAbyssalDivePowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_abyssal_dive_power.png";

    /// <summary>深潜突袭 Power 缺图占位（intangible_power）。</summary>
    public const string VanillaHornetAbyssalDivePowerIconPlaceholder = "res://images/powers/intangible_power.png";

    /// <summary>金环瞬步：沙克拉掷环（原版 Shakra_attack_throw_01.wav）。</summary>
    public const string ShakraThrowSfx = ModRoot + "/audio/sfx/boss_skill_shakra_throw.ogg";

    /// <summary>金环瞬步：瞬冲（原版 shakra_dash_punch.wav，裁剪 0.82s + 淡出）。</summary>
    public const string ShakraDashSfx = ModRoot + "/audio/sfx/boss_skill_shakra_dash.ogg";

    /// <summary>金环瞬步：金环振鸣（原版 shakra_hanging_ring_shake_01.wav）。</summary>
    public const string ShakraRingSfx = ModRoot + "/audio/sfx/boss_skill_shakra_ring.ogg";

    /// <summary>征骑号令：战吼号令（原版 Garmond_roar_01.wav，裁剪 0.75s + 淡出）。</summary>
    public const string GarmondRoarSfx = ModRoot + "/audio/sfx/boss_skill_garmond_roar.ogg";

    /// <summary>征骑号令：蓄力（原版 garmond_charge_antic.wav，裁剪 0.56s + 淡出）。</summary>
    public const string GarmondChargeSfx = ModRoot + "/audio/sfx/boss_skill_garmond_charge.ogg";

    /// <summary>烟闪：烟雾爆闪（原版 trobbios_projectile_explode.wav，裁剪 0.70s + 淡出）。</summary>
    public const string TrobbioExplodeSfx = ModRoot + "/audio/sfx/boss_skill_trobbio_explode.ogg";

    /// <summary>烟闪：华丽亮相/遁隐（原版 trobbio_fast_spin_burst.wav，裁剪 0.60s + 淡出）。</summary>
    public const string TrobbioBurstSfx = ModRoot + "/audio/sfx/boss_skill_trobbio_burst.ogg";

    /// <summary>双生之心：金属共鸣环（原版 clockwork_dancers_halo.wav，裁剪 0.78s + 淡出）。</summary>
    public const string DancersHaloSfx = ModRoot + "/audio/sfx/boss_skill_dancers_halo.ogg";

    /// <summary>双生之心：合奏交鸣（原版 clockwork_dancers_shing_to_add_onto_clash_together.wav，裁剪 0.75s + 淡出）。</summary>
    public const string DancersClashSfx = ModRoot + "/audio/sfx/boss_skill_dancers_clash.ogg";

    /// <summary>借我点丝：蓄力涌丝（原版 silk_boss_web_attack_buildup.wav，裁剪 0.55s + 淡出）。</summary>
    public const string SilkMotherBuildupSfx = ModRoot + "/audio/sfx/boss_skill_silk_mother_buildup.ogg";

    /// <summary>借我点丝：终末丝网爆发（原版 silk_boss_web_attack_burst.wav，裁剪 0.85s + 淡出）。</summary>
    public const string SilkMotherBurstSfx = ModRoot + "/audio/sfx/boss_skill_silk_mother_burst.ogg";

    /// <summary>虚空浪潮：施放虚空浪潮（原版 lost_lace_ground_tendrils_whip_up_1.wav，裁剪 0.75s + 淡出）。</summary>
    public const string LostLaceTideSfx = ModRoot + "/audio/sfx/boss_skill_lost_lace_tide.ogg";

    /// <summary>虚空浪潮：每次触须抽打（原版 lost_lace_dash_tentacles_1.wav，裁剪 0.78s + 淡出）。</summary>
    public const string LostLaceTentaclesSfx = ModRoot + "/audio/sfx/boss_skill_lost_lace_tentacles.ogg";

    /// <summary>深潜突袭：潜入虚空（原版 lost_lace_teleport.wav，裁剪 0.70s + 淡出）。</summary>
    public const string LostLaceDiveInSfx = ModRoot + "/audio/sfx/boss_skill_lost_lace_dive_in.ogg";

    /// <summary>深潜突袭：敌方回合触须反抽（原版 lost_lace_whip_attack.wav，裁剪 0.65s + 淡出）。</summary>
    public const string LostLaceDiveCounterSfx = ModRoot + "/audio/sfx/boss_skill_lost_lace_counter.ogg";

    /// <summary>深潜突袭：下回合破土而出（原版 lost_lace_2nd_phase_intro_emerge.wav，裁剪 0.85s + 淡出）。</summary>
    public const string LostLaceDiveEmergeSfx = ModRoot + "/audio/sfx/boss_skill_lost_lace_emerge.ogg";

    // ---- 投线器钓鱼重做：10 条衍生鱼抛射贴图 / 4 段原版钓鱼抛鱼音效 ----

    /// <summary>抛射鱼贴图：res://silksong_mod/images/vfx/fish/{fishId}.png（全部 CacheMode.Reuse 缓存）。</summary>
    public static string FishVfxTexture(string fishId) =>
        $"{ModImageRoot}/vfx/fish/{fishId}.png";

    /// <summary>投线器甩竿音效（原版 hornet_fishing_throw.wav，裁剪 0.51s + 淡出）。</summary>
    public const string FishingThrowSfx = ModRoot + "/audio/sfx/fishing_throw.ogg";

    /// <summary>投线器提竿钓出鱼牌音效（原版 hornet_fishing_pull_fish_out.wav，裁剪 0.57s + 淡出）。</summary>
    public const string FishingCatchSfx = ModRoot + "/audio/sfx/fishing_catch.ogg";

    /// <summary>衍生鱼牌抛鱼音效（原版 fish_out_of_water_jump_01.wav，裁剪淡出）。</summary>
    public const string FishTossSfx = ModRoot + "/audio/sfx/fish_toss.ogg";

    /// <summary>衍生鱼牌命中砸击音效（原版 fish_out_of_water_land_01.wav，裁剪淡出）。</summary>
    public const string FishSplatSfx = ModRoot + "/audio/sfx/fish_splat.ogg";
}
