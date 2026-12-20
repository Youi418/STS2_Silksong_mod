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

    /// <summary>联机宝箱猜拳手势（gesture: point / rock / paper / scissors）。</summary>
    public static string MultiplayerHand(string gesture, string characterId = CharacterId) =>
        $"{ModImageRoot}/ui/hands/multiplayer_hand_{characterId}_{gesture}.png";

    /// <summary>战斗能量球分层贴图（layer: 1..5）：.../ui/combat/energy_counters/hornet/hornet_orb_layer_1.png</summary>
    public static string EnergyCounterLayer(int layer, string characterId = CharacterId) =>
        $"{ModImageRoot}/ui/combat/energy_counters/{characterId}/{characterId}_orb_layer_{layer}.png";

    /// <summary>角色斩击/特效贴图：res://silksong_mod/images/vfx/characters/hornet_slash_base.png</summary>
    public static string CharacterSlashTexture(string characterId = CharacterId) =>
        $"{ModImageRoot}/vfx/characters/{characterId}_slash_base.png";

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

    /// <summary>
    /// 大黄蜂 CharacterSelectSfx 使用的内部标记路径（并非真实 FMOD 事件）。
    /// SfxCmd.Play 补丁会拦截该标记并改用独立 AudioStreamPlayer 播放 hornet_select.ogg，
    /// 避免借用铁甲战士音效，也避免影响其他原版角色。
    /// </summary>
    public const string HornetSelectSfxSentinel = "silksong_mod/audio/hornet_select_sfx";
}
