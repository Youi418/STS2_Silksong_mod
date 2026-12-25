# 项目进度总账（PROGRESS.md）

> **用途**：本文件是《杀戮尖塔2》大黄蜂（Hornet）模组的持久化进度总账。**每次新开会话必须先阅读本文件，并结合 `git status` / `git log` 对齐磁盘真实状态，严禁凭记忆猜测上下文。**
> **设计真值**：`docs/design/hornet.md`（大黄蜂定稿机制文档，与实验性 `LittleHornet` 严格隔离）。

---

## 一、已完成且实机验收通过

### 1. 大黄蜂基础框架与灵丝核心底座（Batch 1，`a6fc057`）
- **角色与基础面板**（`Characters/Hornet.cs`）：50 最大生命、3 初始能量、10 手牌上限、开放生态（允许格挡、升级、附魔与联机协作）；共享非 Spine 战斗/商店/火堆视觉场景、能量球与选人视听。
- **灵丝副资源系统**（`Mechanics/SilkResource.cs`、`Characters/HornetSilkCounter.cs`、`Patches/HornetSilkCounterPatches.cs`）：初始上限 9、开战 0 丝、跨回合保留、战后清零；带【织针】词条的攻击牌每次打出（含重放）稳定产 1 丝。
- **穿盾受击底线与缚丝配额**（`Mechanics/HornetCombatRules.cs`、`Mechanics/HornetBindRules.cs`、`Patches/HornetCombatRulePatches.cs`）：
  - 穿盾扣血单段上限 20，单只敌人单次多段攻击自第 4 段穿盾扣血起免疫；
  - 【缚丝】基础 0 费 / 6 丝、8(12) 格挡 + 5(7) 回血，每战回血配额普通/事件 1 次、精英 2 次、Boss 4 次，超额自动转化为等量额外格挡。

### 2. 织者纺锤、四色【织入】插槽底层、猎手纹章与初始 9 牌（Batch 2，`9f8ed83`）
- **总控遗物与菜单**（`Relics/WeaverSpindle.cs`、`UI/HornetCrestMenu.cs`、`Mechanics/HornetCrestRules.cs`）：非战斗右键切换纹章与插拔四色【织入】槽位，支持同名共享、临时复制继承、与原版附魔共存。
- **猎手纹章**（`Relics/HornetHunterCrest.cs`、`Powers/HornetHunterFocusPower.cs`、`Mechanics/HornetHunterFocusRules.cs`）：【织针】攻击累计 6/12 次触发 ×1.3 / ×1.5 独立乘区，受任意生命伤害清零；缚丝保留专注并激活本回合下张攻击双倍专注倍率 + 抽 1 牌。
- **初始 9 牌**：`HornetHunterAttack`（`[猎手]攻击`）×4、`HornetDefend`（`丝幕防御`）×4、`HornetHunterBind`（`[猎手]缚丝`，锁定不可删/变/入白槽）×1。

### 3. 6 张白卡（灵丝技能）完整实现、动画与独立场景 VFX（Batch 3，`8868199` + 工作区待提交验收成果）
- **全部 6 张白卡落地**：
  1. `Cards/HornetSilkSpear.cs`（丝之矛）
  2. `Cards/HornetSilkStorm.cs`（灵丝风暴）
  3. `Cards/HornetSilkBladeDash.cs`（丝刃冲刺）
  4. `Cards/HornetCrossStitch.cs`（十字绣 + `Powers/HornetParryPower.cs`）
  5. `Cards/HornetRuneRage.cs`（符文之怒 + `Powers/HornetBurningRunePower.cs`）
  6. `Cards/HornetPaleNails.cs`（苍白之爪 + `Mechanics/HornetTrueDamageRules.cs` 强制真实伤害）
- **视听表现**：6 张白卡均已接入先古符文卡图、`Vfx/HornetCombatVfx.cs` 独立场景 VFX、分段原版音效与原生高帧率本体动作。

### 4. 性能、缓存与内存泄漏重构（已落地）
- 图片/音频/序列帧统一采用 `ResourceLoader.CacheMode.Reuse` 与路径存在性缓存；
- 进战按当前玩家牌组实际持有的卡牌轻预热（`HornetCreatureVisuals.PreloadForPlayerDeck`），战后与退出统一释放静态强引用（`ReleaseCachedAssets` / `ReleaseCachedStreams`）；
- 所有 `Hornet*.cs` 与 `LittleHornetCrest*.cs` 卡牌的 `AdditionalHoverTips` 已全部加齐 `base.IsMutable ? base.Owner : null` 守卫；
- `Patches/HornetCardVisualPatches.cs` 做脏检查与零每帧闭包；常规战斗音效停止向 `godot.log` 刷 `[INFO]` 日志。

### 5. 基础攻击与基础防御收尾修复（已完成并验收通过）
- **基础攻击（`HornetCrestAttackCard` / `HornetStrike`）**：已接入 9 帧 `381×249` `Dash_Attack` 突刺动作（24 FPS）+ 前冲归位 `Tween`（`try ... finally` 必归位）+ `PlayVfxAction` 复播重置与预热补全。
  - **【设计备忘 · 临时表现】**：当前 9 帧 `Dash_Attack` 突刺动作仅为过渡通用表现；待 Phase 2 全部 8 大纹章落地后，需将每个纹章的 `[纹章]攻击` 分别替换为对应纹章的原版专属攻击动作（源素材均在 `D:\silksong_dump\_hornet_full_library\01_crests\<Crest>\body\`）。
- **基础防御（`HornetDefend`）**：已将刺耳金属拼刀音替换为短促柔和的丝幕展开音 `hornet_umbrella_open.wav`（`-16.04 LUFS` / `-3.35 dBFS`），并在 `HornetCombatAudio` 增加 `gainOffsetDb` 支持，对 `HornetDefend` 施加 `-4 dB` 衰减。

### 6. 符文之怒平衡调整、Phase 1A（通用基底卡池上篇 6 张 + 正式卡图）与废弃/占位牌清理（已完成并验收通过）
- **符文之怒平衡调整**：`HornetRuneRage` 升级仅增枚数（`3 → 4`），每枚引爆伤害固定 `8` 点；`HornetBurningRunePower` 引爆时机改为 `BeforeSideTurnStart`（玩家下回合开始）或受其他灵丝技能伤害时引爆；已同步 `docs/design/hornet.md` 与 `zhs`/`eng` 本地化。
- **Phase 1A（6 张核心通用战斗牌 + 2 个 Power + 6 张纯色虚化正式卡面）**：
  1. `HornetSwiftNeedleDash`（飞针冲刺，普通，0 费 / 1 丝，攻击，【织针】）
  2. `HornetSwiftStep` + `HornetSwiftStepPower`（疾风步，普通，0 费，技能）
  3. `HornetSpiderClimb`（蛛攀术，普通，1 费，技能，已补齐 `selectionScreenPrompt` 修复弃牌堆选牌卡死）
  4. `HornetSilkAscension`（灵丝升腾，普通，1 费，技能）
  5. `HornetCrestChargeSlashCard` + `HornetHunterChargeSlash`（蓄力斩抽象基类 + 猎手形态，罕见，3 费，保留降费 1 次，无【织针】，已接入 `HornetHunterCrest.ChargeAttackCardType`）
  6. `HornetSylphsong` + `HornetSylphsongPower`（风灵谣，罕见，1 费，能力）
  - 6 张纯色径向渐变虚化卡面已全部生成并验收通过。
- **卡池清理**：已彻底删除 Batch 1 废弃过渡牌 `HornetStrike`（织针打击）与 `HornetSilkWeave`（丝线编织），并删除已被正式卡覆盖的 5 张 `HornetPlaceholder*` 占位牌；暂留 4 张防崩兜底占位（`CommonPower` + 3 张 `Rare`）待后续补齐正式卡后整组移除。

### 7. Phase 1B — 通用基底卡池下篇（4 张特殊机制牌 + 正式卡面 + 全部 6 个 Power 图标，已验收通过）
- **4 张特殊机制牌全部落地（通用基底卡池 10/10 全部完工！）**：
  1. `HornetMemoryNeedolin`（织忆弦针，罕见，1 费 / 2 丝，`AllAllies` 全体队友 8(11) 格挡 + 2 只小钟道兽随机 7 伤）
  2. `HornetFleaCaravanMinigame`（跳蚤旅团小游戏，罕见，1 费，`CardMultiplayerConstraint.MultiplayerOnly` 联机限定，全员抽 2 + 1(2) 能量）
  3. `HornetEverbloom` + `HornetEverbloomPower`（永绽花，3 费，`CardRarity.Ancient` 先古专属，升级加【固有】+【保留】，`TryModifyPowerAmountReceived` 免疫全部 Debuff 与负层数）
  4. `HornetFarsight` + `HornetFarsightPower`（遥观仪，稀有，1 费，战后用 `Player.PlayerRng.Rewards` 按普通/升级张数分别独立判定追加 `CardReward` / `GoldReward`）
- **卡面、Power 图标与占位清理**：全部 7 个大黄蜂专属 Power 图标与全部 10 张通用基底卡面（含 `永绽花` 先古全画幅竖图）已全部验收通过；已删除 `HornetPlaceholderRarePower`，当前仅余 3 张防崩占位（`CommonPower`、`RareAttack`、`RareSkill`）。

### 8. Phase 2A-1 — 礼拜堂三大纹章（收割者 / 漫游者 / 野兽）+ 10 张专属/衍生牌 + 3 个缚丝 Power + 遗物图标（已完成并验收通过）
- **基类可扩展化重构**：`HornetCrestAttackCard`、`HornetCrestBindCard`、`HornetCrestChargeSlashCard` 已抽离虚属性/虚钩子，`WeaverSpindle.TryModifyCardBeingAddedToDeck` 支持在非猎手纹章下抓取 `蓄力斩` 时自动对齐当前纹章形态并继承升级与附魔。
- **3 个纹章遗物（`RelicRarity.Event`）+ 256×256 主图与轮廓图**：
  - `HornetReaperCrest`（收割者，白1/红2(1/1)/蓝2(1/1)/黄2(1/1)）+ `[收割者]攻击` / `[收割者]缚丝` / `[收割者]蓄力斩` + 衍生牌 `HornetSilkOrb`（灵丝球）+ `HornetReaperBindPower`；
  - `HornetWandererCrest`（漫游者，白1/红1/蓝2(0/2)/黄3(2/1)）+ `[漫游者]攻击`（3(5)×2） / `[漫游者]缚丝` / `[漫游者]蓄力斩`（4(5)×5）+ `HornetWandererBindPower`（每第 3 次织针必暴击 ×2）；
  - `HornetBeastCrest`（野兽，白1/红2(2/0)/蓝0/黄2(0/2)）+ `[野兽]攻击` / `[野兽]缚丝`（4 丝替换缚丝） / `[野兽]蓄力斩`（15(22) + 1 层 `BufferPower`）+ `HornetBeastBindPower`（攻击吸血至多 3 次不计配额 + 1.25 倍伤 + 对有格挡目标 ×2）。

### 9. Phase 2A-2 — 事件 E1（织巢礼拜堂）+ 礼拜堂三纹章卡面与 Power 图标 + 缚丝翡翠绿统一精修（已完成并验收通过）
- **事件 E1 · 织巢礼拜堂**（`Events/HornetWeaverChapelEvent.cs`）：
  - 注册到 Act 1（`Overgrowth` & `Underdocks`）并通过 `WeaverSpindle.ModifyNextEvent` 保障大黄蜂在第 1 层首次触发真正的 `?` 事件时必遇（访问过后不再重复强制）；
  - **联机防呆分流**：`IsShared = false`，大黄蜂本人三选一免费拿纹章，联机非大黄蜂队友看到「礼拜堂访客」通用选项（+60 金币 / 回 10 血 / 静默离开）。
- **美术与风格定稿**：Phase 2A-1 的 10 张正式卡面 + 3 个缚丝 Power 图标已完成；已精修漫游者攻击/蓄力斩至 `SlashEffect/000.png` 刀光峰值帧，并将全部 `[纹章]缚丝` 卡面统一为**官方纹章图标 + 深邃清透翡翠绿径向渐变（`#1C7358 → #104B39 → #062018`）**（已登记至 `CLAUDE.md` §7）。

### 10. Phase 2B-1 — Boss 掉落三大纹章（建筑师 / 萨满 / 远航者）+ 蓄力斩展示对齐 + 14 张卡面统一精修（已完成并验收通过）
- **3 个 Boss 纹章遗物（`RelicRarity.Event`）+ 1 / 2 层 Boss 战后随机掉落**：
  - `WeaverSpindle.AfterCombatEnd` 在 Act 1 / Act 2 Boss 战后从尚未持有的 `[建筑师, 萨满, 远航者]` 中用确定性 `PlayerRng.Rewards` 抽 1 个追加 `RelicReward`；
  - `HornetArchitectCrest`（3红/2蓝(0/2)/2黄(0/2)，金币 ×1.3 + 红槽工具 30% 返费）+ `[建筑师]攻击`（2(3)×3） / `[建筑师]缚丝`（拉回红槽工具 + 预留 `IHornetAmmoToolCard` 补弹扣 20 金接口） / `[建筑师]蓄力斩`（4(5)×5）；
  - `HornetShamanCrest`（3白/2蓝(0/2)，灵丝技能伤害 ×1.4）+ `[萨满]攻击`（5(8) 总回 2 丝） / `[萨满]缚丝` + `HornetShamanBindPower`（`ModifyCardPlayCount` 免费重放 1 次且不二次扣丝） / `[萨满]蓄力斩`（14(20) 独立 +2 丝）；
  - `HornetSeafarerCrest`（1白/2红/2蓝/2黄）+ `[远航者]攻击`（5(8)，奇数次施加 1 层易伤，偶数次无视格挡且 +8(12) 伤） / `[远航者]缚丝` + `HornetSeafarerBindPower` + `HornetSeafarerTrueDamagePatch`（本回合全部攻击变为强制真实伤害） / `[远航者]蓄力斩`（18(25) 强制真实伤害）。
- **全套美术与展示精修（已验收通过）**：
  - 3 组 256×256 遗物主图/轮廓图、9 张 1000×760 正式卡面、2 个 256×256 缚丝 Power 图标全部导入打包；
  - **蓄力斩奖励/商店展示前自动对齐**：`WeaverSpindle` 通过原生 `TryModifyCardRewardOptionsLate` + `ModifyMerchantCardCreationResults` 钩子，在保持池权重严格 1× 不变的前提下，于奖励/商店展示前直接显示当前激活纹章对应的蓄力斩；
  - **视觉风格全盘统一**：萨满攻击拉开本体与剑气间距（87px）；全部 7 张 `[纹章]蓄力斩` 统一为极深暗血红（`#3D070F→#220307→#0B0103`）+ 官方 `prompt_nail_art.png`；全部 6 张白卡统一为与符文之怒同款的深邃先古紫（`#6F4583→#3A1B48→#1F0D29`）。

### 11. Phase 2B-2 — 第 8 大纹章【女巫纹章】+【扭曲根须】+ 事件 E2（寄生诅咒交付链）+ 全套美术（已部署待实机验收，八大纹章全部集齐！）
- **【扭曲根须】状态**（`Powers/HornetTwistedRootsPower.cs`）：Debuff/Counter，不衰减，玩家回合末（`BeforeSideTurnEnd`）造成层数伤害，目标死亡（`AfterDeath`）返还 2 点灵丝。
- **女巫纹章与专属牌组**：
  - `HornetWitchCrest`（`RelicRarity.Event`，白1｜红2(1/1)｜蓝3(1/2)｜黄0，【织针】攻击全体施加 1 层扭曲根须）；
  - `HornetWitchAttack`（5(8) + 主目标额外 +1 层扭曲根须）、`HornetWitchBind`（扭曲虹吸：全体层数×3(4) 伤 + 等量格挡 + 总伤 20% 回血不计配额）、`HornetWitchChargeSlash`（Token，`AllEnemies`，3(4)×6 全体 + 3(4) 层扭曲根须 + 1 丝）。
- **任务诅咒牌与事件 E2 交付链**：
  - `HornetParasiteCurse`（注册 `CurseCardPool`，`CanBeGeneratedByModifiers = false`，`Unplayable + Eternal`；通过 `WeaverSpindle.ModifyMaxSecondaryResource` 与 `SilkResource.MaxAmountChanged` 实现在手时灵丝上限实时压为 3 且截断超额、离手瞬间恢复）；
  - `HornetParasiteCurseEvent`（Act 1/2 接取）与 `HornetParasitePurifyEvent`（全层交付，`WeaverSpindle.ModifyNextEvent` 优先定向保底，均已做联机非大黄蜂队友安全分流）。
- **全套美术一步到位**：女巫纹章 256×256 主图/轮廓图、扭曲根须 256×256 Power 图标、4 张 1000×760 正式卡面（女巫缚丝统一翡翠绿、女巫蓄力斩统一极深暗血红）全部导入打包。

> **里程碑提示**：截至目前，大黄蜂的 **6 张白卡 + 10 张通用基底卡 + 全部 8 大纹章（含 24 张纹章专属牌 + 灵丝球 + 寄生诅咒）+ 事件 E1/E2** 已全部落地！强烈建议实机验收 Phase 2B-2 后执行一次阶段性 **`git commit` 保底**（同时可选是否保留 `HornetDebugFullSilkRelic` 继续方便 Phase 3 测试）。

---

### 12. Phase 2 收尾精修 — 苍白之爪齐发防打断 + 8 蓄力斩全罕见蓝标 + 女巫新任务链/建筑师教堂 + 7 张事件专属背景图（已部署待实机验收）
- **苍白之爪（`Cards/HornetPaleNails.cs`）**：改为 3 枚白爪同一帧齐发（总飞行约 `0.38s`），命中瞬间无间隔连续结算全部 3 次强制真实伤害并自动转火，`finally` 加 `IsBodyAnimationStillOwnedOrIdle` 守卫，彻底根治连打下一张牌打断动画与漏结算问题。
- **全部 8 张 `[纹章]蓄力斩` 统一为 `CardRarity.Uncommon` 罕见蓝标**：在 `HornetCrestChargeSlashCard` 加 `IsPoolRepresentative`（仅猎手为 `true`），并在 `HornetCardPool.FilterThroughEpochs` 过滤非代表形态，奖励/商店/变形/战斗生成池权重严格保持 **1×**。
- **女巫纹章新获取链 & 第 2 章建筑师教堂**：
  - 首战遗物【畸芽】`Relics/HornetTwistedBudRelic.cs`（`WeaverSpindle.TwistedBudOffered` 保障全局仅首战可选掉落 1 次，官方丝缠畸芽 256×256 主图与轮廓图）；
  - 重生仪式（原扭曲藤蔓，持有畸芽且三教堂后触发，交畸芽给灰根塞寄生诅咒，已彻底删除剧透文案）→ 寄生手术（原净化仪式，支付 100 金移除全部寄生诅咒解锁女巫纹章，不足 100 金锁定置灰）；
  - 第 2 章新事件「建筑师教堂」（`Events/HornetArchitectChapelEvent.cs`，拿走建筑师纹章 / 路过；Boss 掉落池已移除建筑师，仅留萨满/远航者）。
- **7 张事件专属背景图**：项目根目录 7 张原图均已转为 `3440×1616` PNG 导入至 `silksong_mod/images/events/` 并接入全部事件；织巢礼拜堂选完后通过 `NEventRoom.Instance.SetPortrait`（`LocalContext.IsMe(Owner)` 守卫）实时切换对应教堂结果页图。

> **里程碑提示**：大黄蜂 **6 白卡 + 10 通用基底卡 + 全部 8 大纹章 + 4 套完整事件链（含专属背景图）** 现已全部完工！实机验收本轮精修后，强烈建议执行一次里程碑 **`git commit` 保底**，再进入 **Phase 3（红色工具池 24 张 +【弹药 / 空匣】底层）**。

---

### 13. Phase 2 最终文案、萨满教堂、1920×1080 事件背景与三教堂三段式多页重构（已完成并验收通过）
- **文案与图标校准**：【畸芽】换为官方 `mandrake_icon0000.png` 与原版描述「灰藤扭曲成团，持续发出哀鸣。」；「重生仪式」与「寄生手术」白字换为《丝之歌》原版灰根 / 雅纳碧台词；全部 5 个事件选项文案精简清理（`CLAUDE.md` 新增「文案与剧情真值铁律」与「事件选项极简铁律」）。
- **第 2 章新事件「萨满教堂」**（`Events/HornetShamanChapelEvent.cs`）：拿走萨满纹章 / 路过（含联机访客分流），Boss 掉落池已移除萨满，仅留远航者纹章。
- **14 张事件图 1:1 `1920×1080` 无损对齐 & 仓库根目录清空**：全部 14 张事件图均已按原版 `1920×1080` 无裁切无缩放转存至 `silksong_mod/images/events/`，原件归档至仓外 `D:\silksong_dump\_custom_event_art\`，`SilksongModInitializer.cs` 收纳至 `Core/`，仓库根目录零杂图零残留。
- **三教堂原生三段式多页流程**（`Events/HornetWeaverChapelEvent.cs`）：三教堂全景 → 进入对应教堂（未取走图）→ 拿走对应纹章（取走后空坛图），全原生 `SetEventState` 零悬停黑科技。

> **里程碑提交**：已完成里程碑保底提交 **`301b7dd`**（`feat: 完成大黄蜂白卡、通用基底卡、八大纹章与五套专属事件链里程碑`）。

---

## 二、当前推进阶段

- **Phase 3 · 全部 24 张红色工具池（Phase 3A + 3B + 3C 全部实机验收通过，24/24 正式收官！）**：
  - 完整落地 `HornetRedToolCard` 弹药/空匣/红槽织入/洗牌装填/力量抵消底层与全部 24 张红工具（含【盐蚀】、【生质护甲/过载】、独立猩红机械随从【齿轮蜂】、三把丝弹像素级枪口对齐与编织者 5 层磁轨炮、电枢球流星锤紫电球爆裂、火刀持续火星与跳蚤秘酿持续金色气泡）；
  - 已删除 `HornetPlaceholderRareAttack` 与 `HornetPlaceholderRareSkill`，当前仅余最后 1 张占位牌 `HornetPlaceholderCommonPower`。
  - **架构师铁律升级**：已新建项目级自动加载规则 `.agents/rules/architect_rules.md`（强制先查源码 + 开图验真身 + 扫像素量坐标）。
- **Phase 4 · 全部 22 + 1 张蓝色工具池（Phase 4A + 4B + 4C 全部实机验收通过，23/23 正式收官！）**：
  - 包含【花毒】+ 24 张红工具花毒立绘（含全部 7 张官方独立 `_venom` 原图）、伏特丝 6 白卡全套原版 `_Zap` 雷纹特效与音效、护佑钟/锯齿环/灵火提灯/爪镜原版 Trobbio 炫光大爆裂 VFX，以及全部占位牌彻底清空；
  - **里程碑提交**：已完成里程碑保底提交 **`b37f6a0`**（`feat: 完成全部 24 张红色工具、23 张蓝色工具、花毒专属立绘与原版视听特效里程碑`）。
- **Phase 5A · 黄色工具底座 + 首批 6 张技能型黄色工具（已实机验收通过，卡面已随 Phase 5B 精修为沉稳金黄暗角）**：
  - `HornetYellowToolCard`（黄槽【织入】接入 `HornetCrestRules.IsYellowToolCard`）+ 6 张技能型黄工具：`罗盘`、`丝速脚环`（本回合 0 费牌/红色工具动态减费）、`迅捷脊锁`（空匣红工具/诅咒弃置回能）、`登极握爪`（弃牌堆【织针】/工具选回首顶）、`蛛丝弦`（`HornetSilkTiedRules`【系丝】实例标签 + 抽牌拽伙伴防递归守卫）、`磁石骰`（确定性 `Rng.CombatCardSelection` 掷骰 + 5～6 点【磁石偏转】Power 敌方攻击待扣生命偏转为 1）。
- **Phase 5B · 黄色工具池 11/11 全部收官 + 负重环带热修与 11 卡面沉稳金黄精修（已完成并提交里程碑）**：
  - Phase 5A/5B 卡面精修：全部 11 张黄色工具卡面统一重绘为沉稳金黄径向渐变 + 明显暗角（`#B89C24 → #7D6612(52%) → #2E2405`，无外晕），修正【登极握爪】（`T_longneedle_old1.png`）与【蛛丝弦】（`T_attunement_charm.png`）源图；
  - 剩余 5 张能力型黄工具：`棘刺手环`（增伤 25(50)% + 受敌方攻击伤害 ×2 不叠乘且保留单段 20 伤上限）、`负重环带`（`BeforeSideTurnEnd` 记留牌、`AfterPlayerTurnStart` 给予 3(4)×留牌数格挡与 1×留牌数灵丝 + Harmony 精准拦截敌方塞牌 `AddGeneratedCardsToCombat` 与敌方回合强制弃牌 `CardCmd.DiscardAndDraw`，并修复全部拦截返回失败占位防止 `AddGeneratedCardToCombat` 索引越界）、`壳囊`（红工具 `MaxAmmo` 动态 +1 并全牌堆 `ReloadAmmo(1)`）、`碎壳挂坠`（`AfterDeath` + `AfterBlockBroken` 存活破盾回能，击杀同击防重复）、`窃贼印记`（`AfterCombatEnd` 追加 50 金币 `GoldReward` + 掉血 `PlayerCmd.LoseGold` 8(5) 金）；5 张卡面 + 5 张 Power 图标已导入打包。
- **Phase 6 · 专属遗物池（11 件）、专属药水池（3 瓶）、事件 E3（阿特拉织巢·伊娃）与联机同步全套大修（全部实机验收通过并提交里程碑！）**：
  - **专属药水池（3 瓶）**：彻底清空铁甲战士占位池，落地 `念珠串`（`PotionUsage.AnyTime` 任意时刻得 80 金）、`碎片包`（全牌堆选红工具满弹）、`苔莓浓汤`（+6 丝 +10 血）；
  - **专属遗物池（11 件）**：彻底清空铁甲战士占位池，落地 `飘泊者披风`、`生质液腺`（`RelicRarity.Ancient` 同层）、`熔岩钟`（免战斗外伤害 + Harmony Prefix 拦 `CreatureCmd.LoseMaxHp` 免扣最大生命）、`磁石胸针`、`寻宝仪`、`面具碎片` / `丝轴碎片` / `丝之心`（单格叠加吸收 + `NRelicInventory.AnimateRelic` 重定向防按钮锁死）、`忆境纪念盒`（商店右下常驻 100 金不限次购买 + Boss 固定掉 1 个 + 可储存单格叠加 + 非战斗右键选槽解锁取消零浪费）、`蜕形纹章`（永久 1 通用蓝槽 + 1 通用黄槽，切纹章不卸下，全链路织入与菜单 UI 接入）；
  - **事件 E3 · 阿特拉织巢·伊娃**：全层触发（累计解锁任意纹章灰槽 ≥ 3 个后保底定向），二选一（接受蜕形纹章 / 献出 15% 最大生命解锁所有纹章剩余全部灰槽，受熔岩钟保护），2 张 `1920×1080` 专属背景图导入、原件归档仓外；
  - **联机与 UI 大修**：新增 `NetHornetCrestSyncAction` / `HornetCrestSyncAction` 经 `ActionQueueSynchronizer` 全端同步切纹章 / 主纹章织入 / 蜕形通用槽 / 忆境纪念盒解锁灰槽；双大黄蜂战斗起止改为 `ClearForPlayer` 按玩家隔离；修复 `NSecondaryResourceCardCostUi` 回池/检视残留「6 丝」与耗丝牌偶发不显示丝费的双面 Bug；8 大纹章遗物悬停动态实时显示已解锁槽数。
- **Phase 2C & 2D · 八大纹章专属 `[纹章]攻击` 与 `[纹章]蓄力斩` 原版动作、无空帧高清刀光与专属音效全量完工（全部实机验收通过并提交里程碑！）**：
  - 8 大纹章 `[纹章]攻击` 全部替换为《丝之歌》原版专属挥砍本体帧 + 无空帧敌人身前高清刀光爆发（`PlayCrestSlashOnTarget`）+「先冲到位再砍、完整展示再归位」节奏 + 11 个原版挥砍音效（含漫游者 2 连交叉双斩、建筑师 3 连螺旋钻光、野兽缚丝猩红三爪、萨满原地墨蓝月牙剑气、远航者奇/偶双形态）；
  - 8 大纹章 `[纹章]蓄力斩` 全部替换为《丝之歌》`hornet_nail_arts.json` 原版蓄力斩本体帧 + 9 套无空帧特效 + 10 个原版 `needle_art` 音效（含猎手双连旋身大斩、收割者巨型弯月上挑镰弧、漫游者 9 帧漫天剑影、野兽 12 帧巨爪/猩红狂暴巨爪、女巫敌阵中心双圈旋风斩、建筑师超级螺旋钻刺、萨满原地 9 帧超大墨蓝圆盘冲击波、远航者蓄势重刺海蓝撕裂波）；
  - `HornetCreatureVisuals.PreloadForPlayerDeck` 按玩家牌组实际持有的具体纹章攻击与蓄力斩轻预热，严守低显存红线。
- **正式版清理 · 彻底移除旧实验角色「小黄蜂（LittleHornet）」（已完成并提交里程碑！）**：
  - 删除全部 43 个小黄蜂专属 `.cs`（含 `.cs.uid`）及双语本地化 102 条专属键，全仓 `LittleHornet` / `LITTLE_HORNET` 零残留；
  - 将 `HornetSilkCounterAttachPatch` 迁入 `HornetRulePatches`，完整保留 `HornetDebugFullSilkRelic`（`[测试] 满丝线轴`）及全部大黄蜂共享动画/特效/音频/场景资产，全仓编译 0 警告 0 错误。
- **后续路线概览**（对照 `docs/design/hornet.md`）：
  - **平衡性调优 & 最终发布（下一阶段）**：保留 `[测试] 满丝线轴` 进行多局实战与数值平衡调优 → 最终移除测试遗物 → 正式打包发布。

---

## 三、后续待做路线图（对照 `docs/design/hornet.md` 分批推进）

| 阶段 | 模块内容 | 范围与关键依赖 | 建议拆批 |
| :--- | :--- | :--- | :--- |
| **Phase 1A & 1B（已完工）** | **通用基底卡池全套（10/10 张）+ 正式纯色虚化卡面** | 全部 10 张通用基底牌落地并配齐正式卡面；仅余 3 张兜底占位 | Phase 1B 待实机终验 |
| **Phase 2A（下一批）** | **礼拜堂三选一纹章 + 事件 E1** | 收割者（含灵丝球）、漫游者、野兽 + 专属攻击/缚丝/蓄力斩 + 织巢礼拜堂事件 | 1～2 批 |
| **Phase 2B & 2C** | **Boss 掉落 3 纹章 + 女巫纹章 & 事件 E2 + 纹章专属攻击动作替换** | **2B**：建筑师、萨满、远航者、女巫（含【扭曲根须】）+ 寄生诅咒交付链 E2；<br>**2C**：将 8 大纹章各自的 `[纹章]攻击` 替换为对应纹章的专属原版攻击动作（替换当前临时的 `Dash_Attack` 突刺动作） | 2 批 |
| **Phase 3** | **红色工具池（24 张）+ 【弹药 / 空匣】底座** | 先建弹药/空匣/洗牌装填/不受力量加成底层与【花毒】/【盐蚀】/【生质护甲与过载】状态，再分批落地 24 张红工具（含独立随从【齿轮蜂】） | 3 批 |
| **Phase 4** | **蓝色工具池（22 + 1 张）+ `_Zap` 雷纹联动** | 22 张正式蓝工具 + 衍生卡【双生爪镜】，接入蓝槽【固有/保留】与【伏特丝】`_Zap` 雷纹特效切换 | 2～3 批 |
| **Phase 5** | **黄色工具池（11 张）** | 11 张黄工具，接入黄槽抽牌与【系丝】实例标签等机制 | 1～2 批 |
| **Phase 6** | **专属遗物池（11 件）、专属药水池（4 瓶）与事件 E3** | 飘泊者披风、面具碎片/丝轴碎片/丝之心战后掉落体系、商店忆境纪念盒、生质液腺、熔岩钟、磁石胸针、寻宝仪、伊娃事件 E3 与蜕形纹章、4 瓶专属药水 | 2 批 |
