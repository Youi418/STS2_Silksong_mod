# silksong_mod 图片资源目录规范

本目录对应 Godot 资源路径 `res://silksong_mod/images/`，目录层级尽量镜像原版 `res://images/`。
文件名统一使用**小写下划线**；`<card_entry>` 为卡牌资源条目名（如 `hornet_strike`），`hornet` 为角色/卡池 ID。

> 大黄蜂默认直接解锁（`RequiresEpochAndTimeline = false`，不注册 `RequireEpoch` 门控），选人背景、选人缩略图与地图标记已通过 `Hornet` 的 `CustomCharacterSelectBgPath` / `CustomCharacterSelectIconPath` / `CustomMapMarkerPath` 接入本目录图片；未解锁缩略图直接复用已解锁缩略图（不单独制作 `_locked` 图片）。
> 顶部栏头像已接入（`CustomIconTexturePath` / `CustomIconPath` 通过 `ExistsOrPlaceholder` 自动检测并回退占位）；顶部栏头像描边暂未制作，放入 `character_icon_hornet_outline.png` 并重新导入后会自动生效，目前回退铁甲战士占位（`PlaceholderCharacterId = "ironclad"`）。其余资源（战斗视觉、卡牌等）同样通过 RitsuLib 的 `CharacterAssetProfile` / `CardAssetProfile`（或 `Hornet` 的 `Custom*Path` 属性）显式切换；代码中可使用 `SilksongMod.Assets.SilksongAssetPaths` 生成路径。

## 一、卡牌（Cards）

### 1. 卡图（Portrait）

| 放置目录（项目内） | res:// 路径 | 文件名规范 | 说明 |
| :--- | :--- | :--- | :--- |
| `packed/card_portraits/hornet/` | `res://silksong_mod/images/packed/card_portraits/hornet/<card_entry>.png` | 如 `hornet_strike.png` | **推荐**：卡牌主卡图独立 PNG，供 `CardAssetProfile.PortraitPath` / `CardModel.Portrait` 使用 |
| `packed/card_portraits/hornet/beta/` | `res://silksong_mod/images/packed/card_portraits/hornet/beta/<card_entry>.png` | 如 `hornet_strike.png` | 可选：测试版卡图（Beta art） |
| `atlases/card_atlas.sprites/hornet/` | `res://silksong_mod/images/atlases/card_atlas.sprites/hornet/<card_entry>.tres` | 如 `hornet_strike.tres` | 可选：若改用原版图集精灵方式，替代独立 PNG |

原版参考：`res://images/packed/card_portraits/ironclad/strike_ironclad.png`、`res://images/atlases/card_atlas.sprites/ironclad/strike_ironclad.tres`。

### 2. 卡框 / 肖像边框 / 横幅

| 放置目录（项目内） | res:// 路径 | 文件名规范 | 说明 |
| :--- | :--- | :--- | :--- |
| `packed/common_ui/card/` | `res://silksong_mod/images/packed/common_ui/card/<name>.png` | 原版：`card_frame_attack_s.png`、`card_frame_skill_s.png`、`card_frame_power_s.png`、`card_frame_quest_s.png`、`card_frame_ancient_s.png`；`card_portrait_border_attack_s.png`、`..._skill_s.png`、`..._power_s.png`、`..._plaque_s.png`；`card_banner.png`、`ancient_banner.png` | 自定义卡框/肖像边框/卡名横幅的源 PNG（一般可复用原版，无需新增） |
| `atlases/ui_atlas.sprites/card/` | `res://silksong_mod/images/atlases/ui_atlas.sprites/card/<name>.tres` | 原版：`card_frame_attack_s.tres`、`card_frame_skill_s.tres`、`card_frame_power_s.tres`、`card_portrait_border_*_s.tres`、`card_banner.tres` | 上述 UI 图集的 `.tres` 精灵版本 |

原版卡框颜色**不是**按角色存贴图，而是由卡池 `CardPoolModel.CardFrameMaterialPath` 指向 `res://materials/cards/frames/card_frame_<color>_mat.tres`（如 `card_frame_red_mat.tres`）着色；若要给大黄蜂新配色，后续应在 `silksong_mod/materials/cards/frames/` 准备材质（不在 `images/` 下）。

### 3. 卡牌特效层（Frame SDF / 闪光 / 覆盖层）

| 放置目录（项目内） | res:// 路径 | 文件名规范 | 说明 |
| :--- | :--- | :--- | :--- |
| `packed/card_template/` | `res://silksong_mod/images/packed/card_template/card_frame_sdf.exr`、`card_flash.png` | 保持原版同名 | 卡牌边框 SDF 与闪光高亮特效层；通常直接复用原版，仅在自定义时放置 |
| `card_overlays/hornet/` | `res://silksong_mod/images/card_overlays/hornet/hornet_silk_00.png` | 两位补零序列帧 `_00`、`_01`… | 卡牌覆盖层/动态特效序列贴图（原版示例：`res://images/card_overlays/infection/infection_00.png`）；配套场景放 `res://silksong_mod/scenes/cards/overlays/hornet_silk.tscn` |
| `vfx/characters/` | `res://silksong_mod/images/vfx/characters/hornet_slash_base.png` | 如 `hornet_slash_base.png` | 角色斩击/战斗/选人专属特效贴图（原版示例：`ironclad_slash_base.png`） |

### 4. 能量图标

| 放置目录（项目内） | res:// 路径 | 文件名规范 | 说明 |
| :--- | :--- | :--- | :--- |
| `packed/energy_icons/` | `res://silksong_mod/images/packed/energy_icons/energy_hornet.png` | `energy_<EnergyColorName>.png` | 能量图标 PNG 回退版本（对应 `EnergyColorName = "hornet"`） |
| `atlases/ui_atlas.sprites/card/` | `res://silksong_mod/images/atlases/ui_atlas.sprites/card/energy_hornet.tres` | `energy_<EnergyColorName>.tres` | 能量图标图集精灵版本（优先于 PNG 回退） |
| `packed/sprite_fonts/` | `res://silksong_mod/images/packed/sprite_fonts/hornet_energy_icon.png` | `<EnergyColorName>_energy_icon.png` | 卡牌描述富文本 `{能量}` 内嵌小图标 |

原版 `EnergyIconHelper.GetPath` 查找顺序：先 `res://images/atlases/ui_atlas.sprites/card/energy_<color>.tres`，不存在再 `res://images/packed/energy_icons/energy_<color>.png`。模组自定义路径需在卡牌 `CardAssetProfile.EnergyIconPath` 中显式指定（`SilksongAssetPaths.EnergyIcon*`）。

## 二、角色（Characters）

| 用途 | 放置目录（项目内） | res:// 路径 | 文件名规范 |
| :--- | :--- | :--- | :--- |
| 选人界面肖像（已解锁） | `packed/character_select/` | `res://silksong_mod/images/packed/character_select/char_select_hornet.png` | `char_select_<characterId>.png` |
| 选人界面肖像（未解锁剪影） | `packed/character_select/` | `res://silksong_mod/images/packed/character_select/char_select_hornet_locked.png` | `char_select_<characterId>_locked.png` |
| 选人背景/大立绘（静态图） | `packed/character_select/` | `res://silksong_mod/images/packed/character_select/char_select_bg_hornet.png` | 自定义命名 `char_select_bg_<characterId>.png`，直接作为 `CustomCharacterSelectBgPath` 的 `Texture2D` 路径使用（建议 2560×1200） |
| 顶部栏头像 | `ui/top_panel/` | `res://silksong_mod/images/ui/top_panel/character_icon_hornet.png` | `character_icon_<characterId>.png` |
| 顶部栏头像描边 | `ui/top_panel/` | `res://silksong_mod/images/ui/top_panel/character_icon_hornet_outline.png` | `character_icon_<characterId>_outline.png` |
| 地图标记 | `packed/map/icons/` | `res://silksong_mod/images/packed/map/icons/map_marker_hornet.png` | `map_marker_<characterId>.png` |
| 联机猜拳手势 | `ui/hands/` | `res://silksong_mod/images/ui/hands/multiplayer_hand_hornet_{point\|rock\|paper\|scissors}.png` | `multiplayer_hand_<characterId>_<gesture>.png` |
| 战斗能量球分层 | `ui/combat/energy_counters/hornet/` | `res://silksong_mod/images/ui/combat/energy_counters/hornet/hornet_orb_layer_1.png` … `_5.png` | `<characterId>_orb_layer_<1..5>.png`。当前已实装 `hornet_orb_layer_1.png`（原 `silksong_mod/images/Pharloom_symbol.png` 规范重命名而来，262×268 白色剪影；场景内保持原色不染色，`modulate` 为 `Color(1,1,1,1)`，在 128×128 容器中以 256×256 居中显示（视觉放大 2 倍，不缩放根节点与文字）；能量数字配色由 `Characters/HornetEnergyCounter.cs` 覆盖，0 能量时沿用原版中性变暗）；`_2`~`_5` 预留给后续旋转/发光装饰层。对应场景 `res://silksong_mod/scenes/combat/energy_counters/hornet_energy_counter.tscn` |
| 战斗副资源「灵丝」图标 | `ui/combat/silk/` | `res://silksong_mod/images/ui/combat/silk/silk_icon.png` | `silk_icon.png`（源自《丝之歌》官方 UI 图标 `silk_heart_inv_icon.png`，86×89 RGBA 透明底，白色本体）。用于 RitsuLib 次级战斗资源 `SILKSONG_MOD_SECONDARY_RESOURCE_SILK` 的定义图标、战斗灵丝计数器（`Characters/HornetSilkCounter.cs`）与卡面耗丝角标（`NSecondaryResourceCardCostUi`）。**禁止给图片本体染色**：有灵丝时 `modulate = Color(1, 1, 1, 1)`；0 灵丝时仅做轻微中性变暗（等 RGB）。缺图时代码通过 `SilksongAssetPaths.ExistsOrPlaceholder` 回退到原版 `res://images/ui/combat/energy_star.png` 占位 |
| 战斗待机序列帧（非 Spine） | `creature_visuals/hornet/idle/` | `res://silksong_mod/images/creature_visuals/hornet/idle/hornet_idle_00.png` … `_05.png` | `<characterId>_idle_<00..05>.png`，381×249，12 fps，帧默认朝右；对应场景 `res://silksong_mod/scenes/creature_visuals/hornet.tscn`（`Visuals/AnimatedSprite2D`，缩放 1.2 后视觉高度约 258 px，脚底对齐 y=0） |

> **选人背景/立绘说明**：原版并不在 `images/` 放选人背景大图，而是使用场景 `res://scenes/screens/char_select/char_select_bg_<id>.tscn` 挂载 Spine 资源（`res://animations/character_select/<id>/characterselect_<id>.{atlas,png,skel}` 与 `_skel_data.tres`）。**RitsuLib 0.6.24 已支持在 `CustomCharacterSelectBgPath` 中直接指定 PNG（`Texture2D`）**：`CharacterSelectBackgroundRuntimeFactoryPatch` 会把贴图包装成铺满父容器的 `TextureRect`（`IgnoreSize` + `KeepAspectCovered`），因此静态立绘无需再自建 `.tscn` 背景场景，直接放 `char_select_bg_<id>.png` 即可；若后续要改为 Spine 动画立绘，再另建 `animations/` 与 `scenes/` 目录。

## 三、遗物（Relics）

目录镜像原版 `res://images/relics/`；文件名使用 `<ModelId 全小写>`（即 `silksong_mod_relic_<类名下划线>`）。

| 用途 | 放置目录（项目内） | res:// 路径 | 文件名规范 | 规格 |
| :--- | :--- | :--- | :--- | :--- |
| 遗物主图 / 检视大图 | `relics/` | `res://silksong_mod/images/relics/silksong_mod_relic_<stem>.png` | 小写遗物 ID，如 `silksong_mod_relic_hunter_crest.png` | 256×256 RGBA，透明背景；同时用于顶部栏小图标（60×60 缩放）与检视界面大图（192×192 显示） |
| 遗物轮廓图 | `relics/` | `res://silksong_mod/images/relics/silksong_mod_relic_<stem>_outline.png` | `<小写遗物ID>_outline.png` | 256×256 RGBA，与主图同尺寸；纯白/浅灰单色剪影（游戏会染成半透明黑并绘制在主图后方） |

当前已预留的遗物资源路径：
- 「大黄蜂遗物」：`silksong_mod_relic_hornet_starter_relic.png`、`silksong_mod_relic_hornet_starter_relic_outline.png`
- 「猎手纹章」：`silksong_mod_relic_hunter_crest.png`、`silksong_mod_relic_hunter_crest_outline.png`

未放置真图时，代码通过 `SilksongAssetPaths.ExistsOrPlaceholder` 自动回退原版 `burning_blood` 图集/大图占位；放入 PNG 并执行 Godot `--import` 后自动生效，无需改代码。

## 四、与原版路径的对应关系

原版使用的是 `res://images/...`；本模组统一加前缀 `res://silksong_mod/` 避免污染/覆盖本体资源。
RitsuLib 0.114.0 不会自动为模组模型推断 `res://silksong_mod/...` 路径，需要在 `CharacterAssetProfile` / `Custom*Path` 与 `CardAssetProfile` 中显式填入对应路径；辅助方法见 `Assets/SilksongAssetPaths.cs`。
