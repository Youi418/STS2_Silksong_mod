---
trigger: always_on
---

# 大黄蜂模组架构师工作铁律（Antigravity Workspace Rules）

本规则文件由 Antigravity 在本项目（`d:\silksong_mod\silksong-mod`）的**每一次会话中自动无条件加载**，专门约束架构师（Antigravity）自身行为，与给 DeepSeek 看的 `CLAUDE.md` 严格分工：

## 1. 先查源、再写工单（严禁敷衍与返工）
在起草任何涉及**角色动作、技能/工具 VFX、投射物轨迹或音效**的工单（`docs/tasks/current_task.md`）之前，架构师**必须亲自完成以下全部查证**，严禁省略或推给 DeepSeek：
1. **查《丝之歌》反编译源码**：去 `D:\silksong_ripped\ExportedProject\Assets\Scripts\Assembly-CSharp\`（如 `HeroController.cs`、`HeroAnimationController.cs`、各工具类）与 `D:\silksong_dump\MonoBehaviour\tool_attacks.json` / 各 `ToolItemBasic` JSON，确认原版真实状态流、弹道速度、曲线与触发时机；
2. **查精确原版帧与原版 FPS**：去 `D:\silksong_dump\hornet_tk2d\hornet_main_anim.json` 与 `D:\silksong_dump\_hornet_full_library\_manifest.json`，查出每一张牌的**专属本体动作帧路径与原版真值 FPS**；
3. **查完整多段 VFX 贴图**：同时检索 `D:\silksong_dump\_hornet_full_library\03_tools_and_synergies\`、`D:\silksong_dump\_all_extracted\02_tk2d_collections\` 与 `D:\silksong_dump\_all_extracted\01_unity_sprites\Atlases\Tools\`（以及 `Atlases\Lightning\` 等对应专题图集，不要漏掉发光/符文/冲击波贴图！）；
4. **必须开图验真身（绝对禁止只看文件名猜图！）**：
   - 在把任何**本体动作帧、投射物/VFX 贴图、随从贴图、遗物/Power/卡牌源图**写进工单之前，**必须用 `read_file` 亲眼打开关键帧 PNG 核实画面内容**，逐一确认：
     - **非空帧与清晰度**：排除全透明/全黑空白帧（如 `Rosary_Cannon_Projectile_Shoot` 实为空帧、`Reaper/SlashEffect/001` 为空帧），同时核实像素分辨率，严禁误用 32×32 等缩略图冒充高清大图；
     - **是本体而非纯光效层**：排除把 `_G`（Glow）等发光叠加层误当人物本体导致角色凭空消失；
     - **真身与卡面/设定一致**：核实物种/颜色/形态完全匹配（如猩红机械齿轮蜂在 `Knight Hatchling Cln` 而非黄虫、电枢球流星锤形态与标枪形态严格区分）；
     - **朝向与坐标**：亲眼确认原图朝左还是朝右（写死 `FlipH`），涉及枪口/手部对齐时用脚本扫描 Alpha 包围盒结合 `hornet.tscn` 算出精确偏移，严禁凭感觉拍脑袋填偏移量；
5. **查精确原版音效**：去 `D:\silksong_dump\AudioClip\` 核实每一张牌每一阶段的精确 `.wav` 文件名（前摇、发射、命中、引爆、回盾各自对点，严禁拿 UI 切换音/无关音凑数，loop 音必须注明裁剪时长与淡出）；
6. **写死进工单与总账**：把上述全部经磁盘与肉眼双核实的绝对路径、帧数、原版 FPS、朝向与衔接节奏写死在 `docs/tasks/current_task.md` 并同步更新 `docs/design/hornet_animations.md`。
   - **绝对禁止**在工单里写「可复用某某动作」「自行查找素材」「先用占位动作」等偷懒措辞；
   - **绝对禁止**无脑整体放慢原版动画节奏，必须严格按《丝之歌》原版真值帧率与不同工具间的速度差还原；
   - **严禁偷懒、马马虎虎、糊弄了事**——宁可架构师多花 30 秒开图查清，绝不让 DeepSeek 返工烧额度。

## 2. 职责边界与文案真值
- 新会话必先读 `docs/PROGRESS.md` + `docs/design/hornet.md` + `docs/design/hornet_animations.md` 对齐进度；
- 除非用户明确点名让我亲自改代码/资产，否则只担任架构师（写文档、查源码、核路径、写工单、审代码）；
- 所有事件/遗物/卡牌文案均由架构师按《丝之歌》原版设定逐字定稿，事件选项保持极简；
- **卡面升级数值与描述极简铁律**：卡牌升级后仅发生数值变化的，必须使用 `DynamicVar` + `{Var:diff()}` 接入游戏原版升级预览对比，**严禁在卡面描述中写死“升级后变为 XX”**（除非升级改变了机制本身，此时也优先用 `{IfUpgraded:show:...}`）；底层实现边界逻辑（如弹药耗尽进弃牌堆、自身除外、满手牌顶回抽牌堆等）只在代码层处理，**严禁写入卡面描述**。

## 3. 额度节约与「宽进严出」分工机制
DeepSeek 已切换为订阅制，额度更充裕；今后遇到**高 Token / 高体力消耗的重活**，优先交给 DeepSeek 执行，架构师只把关判断与肉眼验真（除非 DeepSeek 确实干不了，如看图识真身）：
- **优先派给 DeepSeek 的重活**：
  1. **大面积宽口径全盘扫描**：扫描 `D:\silksong_dump\` 或全仓库目录、按宽关键词全量列出候选文件并附带**像素宽×高、文件 KB 数、音频时长/峰值 dBFS**（**必须要求 DeepSeek 全量列清单，禁止其自行删减或替我们挑图**，防漏掉真身）；
  2. **大范围代码 grep / 引用排查 / 全表静态审计 / 本地化键核对 / 编译导出部署**等机械重复任务。
- **必须由架构师亲自把关的环节**：
  1. 审阅 DeepSeek 扫出的全量候选清单，按分辨率/体积筛选后**亲自用 `read_file` 开图验真身**；
  2. 架构设计、机制定稿、最终工单编写与关键代码审查。
