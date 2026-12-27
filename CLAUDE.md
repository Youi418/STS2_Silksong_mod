# 《杀戮尖塔2》模组开发项目指令（CLAUDE.md）

你正在协助开发一款 **《杀戮尖塔2》（Slay the Spire 2）** 模组。本项目基于 **Godot 4.5.1 (Megadot) + C# 13 + .NET 9.0 + HarmonyLib**。

---

## 一、强制前置规则与真相来源（Source of Truth）

0. **新会话必先对账总进度（防失忆铁律）**：每次新开会话前，**必须先读取 [`docs/PROGRESS.md`](docs/PROGRESS.md)** 并结合 `git status` / `git log` 核实磁盘真实状态，严禁凭记忆猜测已完成内容或遗漏任务。涉及大黄蜂任何卡牌/工具/纹章的动作与特效时，严格按工单与 **[`docs/design/hornet_animations.md`](docs/design/hornet_animations.md)** 写死的路径与原版帧率执行，无需自行盲搜素材库。
1. **严禁混用 1 代 API**：绝对不要使用《杀戮尖塔1》的 Java / ModTheSpire / BaseMod 写法（如 `AbstractCard`、`AbstractRelic`、`AbstractDungeon` 等）。2 代全部基类均为 `AbstractModel` 及其子类。
2. **先读文档建立框架**：本地 `docs/sts2_guides/` 目录存放了 2 代基础开发指南。在编写任何具体模块前，**必须先读取下表中对应的 `.md` 文件**，了解基本架构、注册方式与资源路径：

| 开发任务 | 必读本地文档 |
| :--- | :--- |
| 项目结构、清单 JSON、构建配置、入口点 | `docs/sts2_guides/01_环境搭建.md` |
| 模组加载机制、Harmony 自动补丁原理 | `docs/sts2_guides/00_模组加载机制.md` |
| 自定义遗物、遗物池、初始遗物补丁 | `docs/sts2_guides/02_自定义遗物.md` |
| 自定义卡牌、伤害/选牌/抽牌指令、关键词 | `docs/sts2_guides/03_自定义卡牌.md` |
| 自定义药水、药水池、自动触发药水 | `docs/sts2_guides/04_自定义药水.md` |
| 自定义附魔、数值加成回调 | `docs/sts2_guides/05_自定义附魔.md` |
| 自定义普通事件、多页事件、先古之民事件 | `docs/sts2_guides/06_自定义事件.md` |
| 自定义能力（Buff / Debuff） | `docs/sts2_guides/07_自定义能力.md` |
| 自定义角色、专属三池、场景节点树、着色器 | `docs/sts2_guides/08_自定义角色.md` |
| 自定义敌怪、AI 状态机、遭遇与站位 | `docs/sts2_guides/09_自定义敌怪.md` |

3. **API 演进与源码优先原则（关键）**：
   * 游戏处于持续更新阶段，**`docs/sts2_guides/` 仅作为架构与思路参考，不保证与最新版游戏 100% 一致**。
   * **本地反编译源码路径**：`C:\Users\You_i\Desktop\Slay the Spire 2`
   * 一旦按照文档编写代码出现编译报错（如找不到方法/属性、参数签名不匹配、枚举变更）或文档未涵盖某个功能时，**禁止死磕文档或凭空猜测 API**，必须主动去上述反编译源码目录（或查阅 `sts2.dll` 元数据）检索对应类（如 `CardModel`、`DamageCmd`、`ModManifest` 等）的最新定义，**以最新游戏源码为最终真相**。
   * 查明新版 API 差异并修复通过后，需向用户简要说明差异点，必要时同步修正 `docs/sts2_guides/` 中的对应条目。

4. **前置依赖 STS2-RitsuLib**：
   * 本项目依赖 `STS2-RitsuLib`（RitsuLib 框架库，本地创意工坊路径：`D:\Steam\steamapps\workshop\content\2868840\3747602295`），清单 `build/silksong_mod.json` 已声明 `"dependencies": [{ "id": "STS2-RitsuLib" }]`。
   * 项目通过 `<Import Project="...\RitsuLib.References.props" />` 引入 facade、Runtime、Shared、Ui、Settings 5 个程序集（`Private=false`，不会复制进 `build/`）；多版本 variant 包须在 csproj 中设置 `<RitsuLibReferenceTarget>`，本机游戏 `v0.115.0` 对应 `0.114.0`。若游戏升级或修改工坊包，需检查 `compat/` 下的版本目录。
   * 后续开发中，内容注册、设置界面、持久化、生命周期与补丁等功能**优先使用 RitsuLib API**（如 `RitsuLibFramework.CreateContentPack`、`CreatePatcher`、`SubscribeLifecycle`、`GetDataStore`、`RegisterModSettings`），先查阅 `docs/ritsulib_readme.md` 与官方文档 https://sts2-ritsulib.ritsukage.com/ 。
   * 涉及 RitsuLib 的 API（如内容注册、设置界面、持久化）时，优先查阅 docs/ritsulib_readme.md

---

## 二、核心编码与防踩坑规范

### 1. 清单与入口规范
* **模组清单**：采用 `01_环境搭建.md` 的新版规范（同级目录 `<Mod ID>.json`，含 `id`、`has_pck`、`has_dll`、`affects_gameplay`）；若游戏更新导致字段变化，以源码 `ModManifest.cs` 为准。
* **入口类**：必须为 `static class`，标注 `[ModInitializer(nameof(Initialize))]`，初始化方法无参无返回值。
* **Godot 脚本映射**：只要模组包含挂载了 C# 脚本的 `.tscn` 场景，必须在 `Initialize()` 中调用：
  ```csharp
  Godot.Bridge.ScriptManagerBridge.LookupScriptsInAssembly(Assembly.GetExecutingAssembly());
  ```

### 2. 命名与 ID 映射规则（必须全局唯一）
* **C# 类名**：大驼峰（如 `MyCustomCard`）。
* **ModelId（本地化 JSON 键名 / 控制台命令）**：全大写下划线（如 `MY_CUSTOM_CARD`）。
* **资源文件名（`.png` / `.tres` / `.tscn`）**：全小写下划线（如 `my_custom_card.png`）。

### 3. 异步指令与动态变量
* 所有战斗操作接口（`DamageCmd`、`CreatureCmd`、`PlayerCmd`、`PowerCmd`、`CardPileCmd`、`CardSelectCmd`、`RelicCmd`、`Cmd.Wait`）均为异步方法，调用时必须正确 `await`。
* 需要展示在描述里的数值必须通过 `CanonicalVars`（`DynamicVar`）声明，并在本地化文本中用 `{变量名}` 或 `{变量名:diff()}` 引用。

### 4. 文案与剧情真值铁律（强制）
* **原版剧情为准、一切从简、严禁胡编乱造**：所有遗物风味/描述、事件剧情文本与台词均由架构师严格对照《空洞骑士：丝之歌》原版剧情与官方台词撰写入工单；执行侧（DeepSeek）在写入 `zhs`/`eng` 本地化 JSON 时**必须逐字照抄工单定稿文本**，严禁自行扩写、杜撰 NPC 设定或编造非原版台词。
* **事件选项极简铁律**：事件选项按钮只写简短动作与得失（如“获得【建筑师纹章】。”），**严禁把遗物/卡牌的详细槽位或战斗效果抄进事件选项描述里**（鼠标悬停已有遗物/卡牌悬浮提示）。
* **卡面升级数值与描述极简铁律（强制）**：
  * 凡是卡牌升级后发生**数值变化**的，必须通过 `DynamicVar` + `{变量名:diff()}` 实现，让玩家在勾选「升级预览」时自动以绿字对比显示，**绝对禁止把“升级后变为 XX / 升级：+X”写死在卡面描述里**；仅当升级后**机制本身发生变化**（新增效果或改变规则）时才允许用 `{IfUpgraded:show:...|...}` 在升级预览中体现差异；
  * 底层防御性边界条件（如“本次正在打出的牌除外”“弹药耗尽后进入弃牌区”“手牌满 10 张时把最后获得的牌送回抽牌堆顶”等）属于代码层职责，**严禁写入卡面描述**，卡面只保留干净凝练的核心玩法说明。

### 5. 联机同步与防崩溃底线
* 凡是新增了玩法内容，清单中的 `"affects_gameplay"` 必须设为 `true`。
* **严禁在战斗或牌局逻辑中使用 `System.Random`、`Guid.NewGuid()` 或 `GD.Randf()`**，防止多人联机 `StateDivergence`（状态分歧掉线）；所有随机逻辑必须使用游戏内置的确定性随机数接口。
* 禁止将内部标记、占位或未完成测试的 `Model` 类注册进全局随机池。

### 5. 资产绑定保护规则
* **改动前必须核实资源文件**：在修改或删除任何美术/音频资产路径绑定（如 `Characters/Hornet.cs` 中的 `Custom*Path`、`SilksongAssetPaths.cs` 等）之前，必须先检查对应的资源文件是否已存在于磁盘目录（如 `silksong_mod/images/`、`silksong_mod/audio/`）。
* **已存在资源禁止擅自解绑**：如果磁盘上已存在对应资源文件，**禁止擅自删除或回退其绑定**；即使指令表述有歧义，也必须先向用户确认后再动手。
* **可选/分批资源长期保留自动兜底绑定**：对于可选或分批制作的美术/音频资源，优先使用 `ExistsOrPlaceholder` 这类自动检测兜底机制长期保留绑定，避免因分批加图而反复删改代码。

### 6. 音频资源与音量处理规范
* **播放节点**：所有 UI / 技能 / 语音 / BGM 均使用全局 `AudioStreamPlayer`，**禁止**误用带距离衰减的 `AudioStreamPlayer2D`。
* **音量换算公式**：读取游戏 `settings.save` 的 `volume_master`、`volume_sfx`、`volume_bgm` 时，将默认滑条 `0.5` 归一化为 `1.0` 倍线性增益（`0` 为静音，滑条越高越响）；**禁止**照搬 FMOD 曲线做 `master² × channel²` 双重平方衰减（默认设置下会仅剩 `0.0625`，约 `-24 dB`，导致独立 `AudioStreamPlayer` 播放的正常素材异常小声）。
* **响度检测与防削波补偿**：接入任何新音频素材（`.ogg` / `.wav`）前，先检查素材的综合响度（LUFS）与真峰值（dBFS）：
  * 预留清晰的基准增益常量（如 `SfxGainDb` / `BgmGainDb`）和线性增益防削波上限，确保默认设置下响度与原版持平（SFX 约 `-10 ~ -14 LUFS`、BGM 约 `-18 ~ -20 LUFS`），且滑条拉满时真峰值不超过约 `-0.9 dBFS`，避免爆音。
* **日志与打包**：音频播放时在 `godot.log` 打印一行简短的音量调试日志（包含读取到的设置值、基准增益与最终 `VolumeDb`）；新增或替换音频文件后，必须执行 Godot `--import` 并重新导出 `.pck`。

### 7. 《丝之歌》解包素材库、卡图与战斗 VFX 规范
* **本地全量解包素材源（只读引用，严禁污染源目录）**：
  * 全量切图总库：`D:\silksong_dump\_all_extracted\`（56,326 张 PNG：`01_unity_sprites`、`02_tk2d_collections` 已全部校正 90° 旋转、`03_standalone_textures`，附 `index.html` 与 `spell_vfx_preview.html`）；
  * 分类动作与图标/音效库：`D:\silksong_dump\_hornet_full_library\`、`D:\silksong_dump\_ui_icons\`、`D:\silksong_dump\AudioClip\`、`D:\silksong_ripped\ExportedProject\Assets\`。
* **卡图（1000×760 RGB）统一规范**：
  * **纯色背景铁律**：一律使用干净的**纯色柔和径向渐变 + 暗角背景**，**严禁**使用 `char_select_bg_hornet.png` 或任何模糊人物剪影垫底；
  * **分类选图规范**：白卡（灵丝技能）卡面使用 `Atlases\Ancestral_Art_Prompts\` 对应的先古符文图标，**不使用大黄蜂人物动作帧**，且**背景全部统一为与「符文之怒」同款的深邃先古紫径向渐变**；全部 `[纹章]缚丝` 卡面统一使用对应纹章官方图标（`_ui_icons\crests\crest_*.png`）+ **深邃清透翡翠绿径向渐变背景**（中心 `#1C7358` → 中段 `#104B39` → 四角 `#062018`，非沉闷墨绿）；全部 `[纹章]蓄力斩` 卡面统一使用 `Prompts\prompt_nail_art.png`（水平翻转朝右）+ **极深暗血红径向渐变背景**（中心 `#3D070F` → 中段 `#220307` → 四角 `#0B0103`，与普通攻击亮绯红明显区分）；红/蓝/黄工具优先使用对应原版工具图标；
  * **动作卡图 1:1 叠合铁律**：若本体帧与特效帧来自同画布序列帧，**必须先取同帧号按 `(0, 0)` 或画布中心 1:1 原位叠合**，再整体缩放居中，严禁分别裁切各自居中或混用不同帧号导致错位；
  * **安全区**：主体居中并留足上下边距，避开顶部卡名横幅与底部卡类标签。
* **战斗独立 VFX 规范**：
  * 角色本体动作走 `HornetCreatureVisuals`；独立弹道/贯穿/目标挂载/常驻标记特效统一挂在 `NCombatRoom.Instance?.CombatVfxContainer`（后层用 `BackCombatVfxContainer`），坐标取 `creature.GetCreatureNode()?.VfxSpawnPosition` 与 `VfxCmd.GetSideCenter`，纯表现层不干扰联机确定性（严禁 `GD.Randf()`），播完自动 `QueueFree()`；
  * **常规版与 `_Zap` 分离**：基础特效一律采用常规版，`_Zap` 雷纹变体单独留待蓝卡【伏特丝】生效时切换，禁止混用。

### 8. 性能、资源缓存与运行时防卡顿红线（实机踩坑铁律）
1. **悬停提示严禁裸读 `base.Owner`（防 `CanonicalModelException` 刷屏卡死非战斗界面）**：
   * 卡牌在先古之民选选项、选牌、卡组与百科界面会以不可变（Canonical）原型读取 `AdditionalHoverTips`。任何访问 `Owner` 的写法**必须**加守卫：`base.IsMutable ? base.Owner : null`（如 `SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)`），严禁裸写 `base.Owner`。
2. **自定义动作攻击牌必须禁用引擎默认攻击动画（防穿帮打断）**：
   * 凡是自行通过 `HornetCreatureVisuals` / `HornetCombatVfx` 播放自定义动作的攻击牌，调用 `DamageCmd.Attack(...).FromCard(this, cardPlay)` 时**必须**链式加上 `.WithNoAttackerAnim()`，防止引擎在伤害瞬间插入默认 `"Attack"` 动画强行打断自定义动作并切回站姿。
3. **动画与音效须查原版源码真值，且保持原生高帧率**：
   * 严禁按文件名顺序盲猜动画或混用不匹配的音效；必须核对 `D:\silksong_ripped\` 反编译源码、PlayMakerFSM 与 `D:\silksong_dump\AudioClip\` 原版分段音效（前摇 / 爆发 / 命中 / 收招）；
   * 序列帧保持《丝之歌》原生流畅高帧率（`20～28 FPS`），禁止通过压低到 `12～16 FPS` 拖慢节奏（会产生明显 PPT 掉帧感）；节奏清晰度靠位移 `Tween` 与合理的 `CustomScaledWait`（快速模式仍保留约 `80%` 关键时长）保证；本体重播同名动作前须重置 `Frame = 0` 并同步 `SetAnimationSpeed`。
4. **资源加载严禁 `CacheMode.Ignore` 与全量同步预热（防显存暴涨与 RID 泄漏）**：
   * 全部图片、材质、场景、音频加载统一使用 Godot 原生 `ResourceLoader.CacheMode.Reuse`；纹理按路径去重共享，严禁因 FPS/loop 不同重复解码整套序列帧；
   * 序列帧与路径检查必须先走 O(1) 内存缓存命中再扫盘，`ResourceLoader.Exists` 结果按路径缓存，严禁在属性 Getter 或出牌热路径里反复扫盘；
   * 禁止进战斗时一次性同步加载全卡池数百张贴图；改为在 `BeforeCombatStart` 按**当前玩家牌组实际持有的卡牌**轻预热，并在 `AfterCombatEnd` 与 `ProcessExit` 统一释放静态字典对 Godot `Resource`/`Texture2D`/`SpriteFrames`/`AudioStream` 的强引用及全部常驻 VFX 标记。
5. **高频补丁与战斗钩子零闭包、脏检查、零热路径 LINQ**：
   * `NCard.Reload` / `UpdatePortrait` 等高频渲染补丁禁止每帧分配 `Action` 闭包，并对 `Texture`/`Material`/`Visible` 做脏检查跳过无效赋值；
   * 遗物/纹章在 `TryModifyEnergyCostInCombat`、`TryModifyKeywordsInCombat`、`ModifySecondaryResourceCost` 等高频钩子中须缓存当前激活纹章实例，严禁热路径线性扫遗物或 LINQ 分配。
6. **临时延时绑定目标节点 `Tween`，禁止堆积 `SceneTreeTimer` 与常规音效日志刷屏**：
   * VFX 延时回调与兜底自毁统一使用绑定到目标节点的 `node.CreateTween().TweenInterval(...)`（节点 `QueueFree` 时自动销毁），避免全局 `SceneTreeTimer` 滞留；
   * 常规战斗音效播放禁止每次向 `godot.log` 刷 `[INFO]` 日志，仅在异常时输出 `Log.Warn`。

---

## 三、Git 版本控制、回滚与 GitHub 工作流

本项目使用 Git 管理代码并托管于 GitHub，你必须严格遵守以下安全底线：

1. **改动前保底**：在开始一个新功能或大范围重构前，先检查 `git status`。若工作区有未提交的正常代码，先提示或执行一次保底提交，确保随时有干净的回滚点。
2. **小步验证与提交**：
   * 每次只实现一个独立功能模块，改完后必须运行 `dotnet build` 验证无报错。
   * 编译通过（或经用户游戏内实测通过）后，执行 `git add` 与 `git commit`，提交信息使用清晰的前缀（如 `feat: 新增自定义卡牌 xxx`、`fix: 适配新版 API 修复编译报错`）。
3. **止损与回滚机制**：
   * 如果某次修改导致连续报错超过 3 轮仍无法解决，或引发严重逻辑破坏，**禁止继续叠加补丁把代码改烂**。
   * 必须主动停止并告知用户，提供回滚方案（如 `git restore <文件>` 撤销单文件改动，或 `git reset --hard HEAD` 回到上一个稳定提交），经用户确认后执行回滚。
   * **严禁**未经用户明确同意执行 `git push --force` 或重写已推送到远程的历史提交。
4. **GitHub 推送与忽略文件**：
   * 完成阶段性功能或用户明确要求时，执行 `git push` 同步到 GitHub。
   * 确保项目 `.gitignore` 已忽略编译产物与游戏本体文件（如 `bin/`、`obj/`、`.godot/`、`build/*.dll`、`build/*.pdb`、`build/*.pck`、`libs/sts2.dll`、`libs/0Harmony.dll`），**不要把游戏本体 DLL 或临时构建文件上传到 GitHub**。

---

## 四、开发交付要求

每当新增一个游戏内容（卡牌、遗物、药水、附魔、事件、能力、角色、敌怪）时，除 C# 逻辑外，必须同步完成或明确列出：
1. 对应的注册代码（`ModHelper.AddModelToPool` 或 Harmony Patch）。
2. 对应的简体中文（`zhs`）本地化 JSON 条目及文件路径。
3. 需要用户在 Godot 编辑器中准备的贴图/场景精确路径（`.png` / `.tres` / `.tscn`）。
执行 git commit 时，禁止在提交信息末尾添加任何 Co-Authored-By 署名。

---

## 本地文档核对与外部协作规范

### 1. 本地文档与源码优先（禁止盲从外部指令）
- 用户转贴的架构方案、排查步骤或代码指令可能来自无法直接读取本仓库的外部讨论，其中提到的类名、方法签名、节点路径、钩子名称仅作为思路示意。
- 动手改代码前，**必须先查阅本仓库实际源码与下方的本地参考文档**进行核对；若外部指令中的具体 API 写法与本地源码/教程文档不一致，**以本地源码和教程文档为准**，并在修改前明确向用户指出差异。
- 严禁凭空猜测或套用《杀戮尖塔1》的旧 API 写法。

### 2. 本地参考文档索引
- `docs/PROGRESS.md` — **项目实时进度总账（每次新开会话必读，优先以此文件对齐已完成模块、待收尾缺陷与后续路线图）**。
- `docs/sts2_guides/00_模组加载机制.md` — 模组加载机制、Harmony 自动补丁原理。
- `docs/sts2_guides/01_环境搭建.md` — 项目结构、清单 JSON、构建配置与入口点。
- `docs/sts2_guides/02_自定义遗物.md` — 自定义遗物、遗物池、初始遗物补丁。
- `docs/sts2_guides/03_自定义卡牌.md` — 自定义卡牌、伤害/选牌/抽牌指令与关键词。
- `docs/sts2_guides/04_自定义药水.md` — 自定义药水、药水池、自动触发药水。
- `docs/sts2_guides/05_自定义附魔.md` — 自定义附魔与数值加成回调。
- `docs/sts2_guides/06_自定义事件.md` — 普通事件、多页事件与先古之民事件。
- `docs/sts2_guides/07_自定义能力.md` — 自定义能力（Buff / Debuff）。
- `docs/sts2_guides/08_自定义角色.md` — 自定义角色、专属三池、场景节点树与着色器。
- `docs/sts2_guides/09_自定义敌怪.md` — 自定义敌怪、AI 状态机、遭遇与站位。
- `docs/ritsulib_readme.md` — STS2-RitsuLib 框架说明与 API 概览（内容注册、设置、持久化、生命周期、补丁等）。
- `silksong_mod/images/README.md` — 模组图片资源目录规范与角色/卡牌资源路径约定。
- `docs/design/01_little_hornet_mechanics.md` — 小黄蜂（Little Hornet）实验性六身位机制设计文档（仅作按阶段拆解开发的蓝图参考；**严禁未经用户明确点名擅自批量实现其中尚未开工的机制**）。
- `docs/design/hornet.md` — 大黄蜂（Hornet）核心机制定稿设计文档（基础面板、穿盾受击底线、织者纺锤与四色【织入】插槽、八大纹章、全卡池、遗物、药水与 3 条事件链；严格与小黄蜂隔离，按小批量工单分批实施）。

### 3. 报错与卡壳时的“排障简报”规范
- 当出现编译失败、运行异常、表现不符合预期，或用户要求“出排障简报”以便转交外部复盘时，不要只做笼统口头总结，必须按以下结构输出一段可直接复制的精简简报：
  1. **完整报错与现象**：原始报错信息/堆栈（保留关键行）及复现现象；
  2. **改动现场**：本次修改涉及的文件路径与关键代码片段；
  3. **文档对照**：本次参考的本地教程 `.md` 文件名、对应小节及关键原文；
  4. **当前判断**：已排查过哪些可能、卡点在哪里。

### 4. 阶段交接快照（防上下文漂移）
- 当一个大阶段完成或用户要求“同步当前仓库状态”时，输出一份精简的 1 页纸交接快照：包含当前目录结构、已接入的核心功能（角色/纹章/卡牌/视觉/音频）、已验证可用的构建部署命令，以及下一步待办，方便直接同步上下文。
