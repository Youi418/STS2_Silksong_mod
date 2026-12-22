# 《杀戮尖塔2》模组开发项目指令（CLAUDE.md）

你正在协助开发一款 **《杀戮尖塔2》（Slay the Spire 2）** 模组。本项目基于 **Godot 4.5.1 (Megadot) + C# 13 + .NET 9.0 + HarmonyLib**。

---

## 一、强制前置规则与真相来源（Source of Truth）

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

### 4. 联机同步与防崩溃底线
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
