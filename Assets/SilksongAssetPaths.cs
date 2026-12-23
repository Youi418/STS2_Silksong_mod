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

    /// <summary>空中状态 Power 图标（可选，256×256 PNG）：res://silksong_mod/images/ui/combat/powers/airborne_power.png</summary>
    public static string AirbornePowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/airborne_power.png";

    /// <summary>空中状态 Power 缺图时的原版占位图标（soar_power，256×256）。</summary>
    public const string VanillaAirbornePowerIconPlaceholder =
        "res://images/powers/soar_power.png";

    /// <summary>蓄力状态 Power 图标（可选，256×256 PNG）：res://silksong_mod/images/ui/combat/powers/charging_power.png</summary>
    public static string ChargingPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/charging_power.png";

    /// <summary>蓄力状态 Power 缺图时的原版占位图标（burst_power，256×256）。</summary>
    public const string VanillaChargingPowerIconPlaceholder =
        "res://images/powers/burst_power.png";

    /// <summary>大黄蜂身位 Power 图标（可选，256×256 PNG）：res://silksong_mod/images/ui/combat/powers/hornet_position_power.png</summary>
    public static string HornetPositionPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_position_power.png";

    /// <summary>大黄蜂身位 Power 缺图时的原版占位图标（guarded_power，256×256；与空中/朝向图标区分）。</summary>
    public const string VanillaHornetPositionPowerIconPlaceholder =
        "res://images/powers/guarded_power.png";

    /// <summary>朝左朝向 Power 图标（可选，256×256 PNG）：res://silksong_mod/images/ui/combat/powers/facing_left_power.png</summary>
    public static string FacingLeftPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/facing_left_power.png";

    /// <summary>朝左朝向 Power 缺图时的原版占位图标（back_attack_right_power 箭头向左，256×256）。</summary>
    public const string VanillaFacingLeftPowerIconPlaceholder =
        "res://images/powers/back_attack_right_power.png";

    /// <summary>朝右朝向 Power 图标（可选，256×256 PNG）：res://silksong_mod/images/ui/combat/powers/facing_right_power.png</summary>
    public static string FacingRightPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/facing_right_power.png";

    /// <summary>朝右朝向 Power 缺图时的原版占位图标（back_attack_left_power 箭头向右，256×256）。</summary>
    public const string VanillaFacingRightPowerIconPlaceholder =
        "res://images/powers/back_attack_left_power.png";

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

    // ---- 大黄蜂战斗状态 Power 图标（可选，缺图时回退原版 Power 图标占位）----

    /// <summary>弹反 Power 图标（可选，256×256）：res://silksong_mod/images/ui/combat/powers/hornet_parry_power.png</summary>
    public static string HornetParryPowerIcon() =>
        $"{ModImageRoot}/ui/combat/powers/hornet_parry_power.png";

    /// <summary>弹反 Power 缺图时的原版占位图标（guarded_power）。</summary>
    public const string VanillaHornetParryPowerIconPlaceholder =
        "res://images/powers/guarded_power.png";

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

    /// <summary>
    /// 大黄蜂 CharacterSelectSfx 使用的内部标记路径（并非真实 FMOD 事件）。
    /// SfxCmd.Play 补丁会拦截该标记并改用独立 AudioStreamPlayer 播放 hornet_select.ogg，
    /// 避免借用铁甲战士音效，也避免影响其他原版角色。
    /// </summary>
    public const string HornetSelectSfxSentinel = "silksong_mod/audio/hornet_select_sfx";
}
