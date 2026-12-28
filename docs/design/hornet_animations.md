# 《空洞骑士：丝之歌》大黄蜂全量动作与动画映射总账（hornet_animations.md）

> **权威数据来源（100% 来自原版解包源码与资产）**：
> - 反编译 C# 源码：`D:\silksong_ripped\ExportedProject\Assets\Scripts\Assembly-CSharp\`（`HeroController.cs`、`HeroAnimationController.cs`、`ToolPin.cs`、`ToolBoomerang.cs`、`ToolRing.cs`、`BombBounce.cs`、`ConchProjectileCollision.cs`）
> - tk2d 完整动画表：`D:\silksong_dump\hornet_tk2d\hornet_main_anim.json` & `hornet_main_collection.json`
> - PlayMaker FSM & Prefab 参数：`D:\silksong_dump\MonoBehaviour\tool_attacks.json`、`bomb_tool_control.json`、`ToolPin.json`、`ToolBoomerang.json`、`ToolRing.json` 及各 `ToolItemBasic` JSON
> - 切片序列帧与音效：`D:\silksong_dump\_hornet_full_library\_manifest.json`、`02_tk2d_collections\`、`AudioClip\`
>
> **铁律**：严禁“凭感觉瞎改快慢”或“无脑整体放慢”！每一项动作的帧序、FPS、出手触发帧、弹道速度比例与多段切换必须严格对齐下表中的《丝之歌》源码真值。

---

## 一、大黄蜂通用投掷本体动作（源码 `HeroController.cs:4024` + `HeroAnimationController.cs:629`）

在《丝之歌》源码中，大黄蜂投掷常规红色工具时交替播放 **`ToolThrow Q`** 与 **`ToolThrowAlt Q`**（均为 **40 FPS、8 帧、总长 `0.200s`**，且在**第 2 帧 `t = 0.050s`** 触发投射物生成与 `throw_effect` 闪光）：

| 原版 Clip 名 | 帧率 / 总长 | 精确帧序列（`02_tk2d_collections\Knight\`） | 触发帧 | 适用范围 |
| :--- | :---: | :--- | :---: | :--- |
| **`ToolThrow Q`** | **40 FPS** / `0.200s` | `Hornet_tool_throw_v020000`, `0001`, `0002`, `0002`, `0003`, `0003`, `0006`, `0006`（8 帧，含原版双拍停帧） | `#2` (`0.050s`) | 常规投掷类红工具（奇数次） |
| **`ToolThrowAlt Q`** | **40 FPS** / `0.200s` | `hornet_alt_side_tool_throw0000`, `0001`, `0002`, `0002`, `0003`, `0003`, `Hornet_tool_throw_v020006`, `0006`（8 帧） | `#2` (`0.050s`) | 常规投掷类红工具（偶数次交替）与 `ThrowAnim=1/2` |
| **`throw_effect`** | **24 FPS** / `0.125s` | `throw_effect0000..0002.png`（3 帧） | 与 `#2` 同步 | `ToolPin.OnEnable` 在大黄蜂出手点激活的闪光特效 |

---

## 二、Phase 3A & 3B 全部 16 张红工具《丝之歌》源码真值映射表

| # | 卡名 | 原版本体动作（精确 FPS） | 原版速度/曲线参数（源码真值） | 原版投射物/多段 VFX（精确 FPS） | 原版音效（`AudioClip\`） |
| :---: | :--- | :--- | :--- | :--- | :--- |
| 1 | **直针** | `ToolThrow Q` / `Alt Q` (**40 FPS**, `0.20s`, `#2` 出手) | `ThrowVelocity=(60, 0)`（高速直线） | `throw_effect` + `Pin Fly` (**20 FPS**, 2f) → `Pin Thunk` (**20 FPS**, 4f=`0.20s`) | `straight_pin_throw_1.wav` |
| 2 | **三重镖** | `ToolThrow Q` / `Alt Q` (**40 FPS**, `0.20s`) | `tool_attacks.json [TriPin Ground R]`：3 枚扇形角 **`0° / +10° / +20°`**，`Speed=60`，`Scale=1.2` | `throw_effect` + 3× `TriPin Fly` (**20 FPS**, 2f) → `TriPin Thunk` (**20 FPS**, 5f=`0.25s`) | `hornet_throw_tripin_1.wav` |
| 3 | **蜇刺碎片** | `ToolThrow Q` / `Alt Q` (**40 FPS**, `0.20s`) | `ThrowVelocity=(33, 17)`（斜上抛） | `Barb Fly` (**15 FPS**, 4f=`0.27s`) → `Barb Set` (**15 FPS**, 14f=**`0.93s`**)；回合末：`Barb Burst` (**15 FPS**, 12f=**`0.80s`**) + `Barb Splinter Fly` (12 FPS) | 抛：`hornet_tool_barb_throw.wav`<br>爆：`hornet_tool_barb_explode_into_projectiles.wav` |
| 4 | **钉刺** | `ToolThrow Q` / `Alt Q` (**40 FPS**, `0.20s`) | `tool_attacks.json [Tacks R]`：抛洒速度 `15..22`，角度 `-10°..+30°` | `Tack Fly` (**15 FPS**, 4f=`0.27s`) → `Tack Settle` (**12 FPS**, 5f=**`0.42s`**) | 落：`hornet_tool_tack_land_1.wav`<br>反伤：`hornet_tool_tack_deal_damage_1.wav` |
| 5 | **长针** | `ToolThrow Q` / `Alt Q` (**40 FPS**, `0.20s`) | `tool_attacks.json [Fisherpin]`：**`Speed=35`**（明显重于直针 `60`，飞行约为直针 1.7 倍） | `throw_effect` + `Fisherpin Fly` (**20 FPS**, 4f, 朝右) → `Fisherpin Thunk` (**20 FPS**, 5f=`0.25s`) | `straight_pin_throw_2.wav` |
| 6 | **投线器** | **`Linecaster Throw`** (**12 FPS**, 9f=**`0.75s`**) | `tool_attacks.json [Caster Throw]` → `[Reel In]` | 甩出白色细丝线 `Line2D` + `Pin Fly` 钩针 → 命中拉回 | 卷线：`hornet_reeling_in_loop.wav`（截 0.38s + 淡出） |
| 7 | **弧爪** | `ToolThrow Q` / `Alt Q` (**40 FPS**, `0.20s`) | `ToolBoomerang.json`：**`flyOutCurveDuration=0.8s`**、`flySpinSpeed=-2000°/s`、`flyOutPosition=(10,5)`、`X: 0→1(t=0.5)→-0.2(t=1)`、`Y: 0→1`（**前冲上扬再弧线回旋**） | `Curve Claw Fly` (**20 FPS**, 3f) + `Curve Claw Stick` (**20 FPS**, 4f=`0.20s`) | `straight_pin_throw_3.wav` |
| 8 | **曲镰** | `ToolThrow Q` / `Alt Q` (**40 FPS**, `0.20s`) | 同 `ToolBoomerang.json`（`0.8s` 往返曲线，`-2000°/s` 旋转） | `Curve Claw UPG Fly` (**20 FPS**, 4f) + `Curve Claw UPG Stick` (**20 FPS**, 4f=`0.20s`) | `straight_pin_throw_4.wav` |
| 9 | **投掷环** | `ToolThrow Q` / `Alt Q` (**40 FPS**, `0.20s`) | `ToolRing.json`：**`speed=50`**（`ToolRing.cs` 命中敌人直接折射弹向下一名敌人 + `ptRingTrail` 拖尾） | `T_shakra_ring.png` 高速旋转 + 金色拖尾线 + 每次弹跳火花 | `shakra_throw_disc.wav` |
| 10 | **爆燃囊** | `ToolThrow Q` / `Alt Q` (**40 FPS**, `0.20s`) | `ThrowVelocity=(14, 20)`（高抛物线慢球）；`bomb_tool_control.json [Explode Antic]` `Wait=0.07s` | `Bomb Lit` (**15 FPS**, 4f) → `Bomb ExplodeAntic` (**15 FPS**, 2f=`0.13s`) → `Bomb Explode` (**20 FPS**, 3f=`0.15s`) + 震屏 | 引爆瞬间：`explosion_pimpilo.wav` |
| 11 | **盐爆弹** | `ToolThrow Q` / `Alt Q` (**40 FPS**, `0.20s`) | `ThrowVelocity=(14, 20)`（同爆燃囊抛物线）；`[Set Dust]` 切换盐爆弹贴图 | `Dust Bomb Lit` (**12 FPS**, 2f) → `Dust Bomb ExplodeAntic` (**15 FPS**, 2f=`0.13s`) → `Dust Bomb Explode` (**20 FPS**, 3f=`0.15s`) | 引爆瞬间：`salt_satchel_damage_effect_01.wav` |
| 12 | **螺切刃** | `ToolThrowAlt Q` (**40 FPS**, `0.20s`) | `ConchProjectileCollision.cs`：高速直钻 + 锐角弹射 | `Conch Shot` (**18 FPS**, 3f, 朝右) 主钻 + 弹射克隆飞向副目标 | `conch_projectile_ricochet.wav` |
| 13 | **机轮刃** | `ToolThrow Q` / `Alt Q` (**40 FPS**, `0.20s`) | `ThrowVelocity=(20, 16)`；先展开后滚转 | **`Wheel Unfold` (50 FPS, 16f=`0.32s`)** → **`Wheel Spin` (15 FPS, 6f)** 冲入敌阵 + **`Wheel Sparks` (20 FPS, 5f)** | `sawtooth_circlet_slash.wav` |
| 14 | **编织者丝弹** | **`WebShot Antic W` (16 FPS, 7f=`0.44s`) → `WebShot Fire` (12 FPS, 2f=`0.17s`)** | `tool_attacks.json [WebShot Antic W]` → `[WebShot W Fire]` → `[Snipe Ray]`（三把丝弹中**唯一有 7 帧蓄力前摇**的贯穿光束！） | 同步叠加枪身 `WebShot Antic Gun Weaver` (16 FPS, 7f) → 枪口 `WebShot Fire Weaver` (**12 FPS**, 3f=`0.25s`) + 贯穿白光束 `Snipe Ray` | 开火瞬间：`hornet_weaver_silk_shot.wav`（蓄力可选 `hornet_weaver_silkshot_antic.wav`） |
| 15 | **熔炉之女丝弹** | **`WebShot Antic` (12 FPS, 1f=`0.08s`) → `WebShot Fire` (12 FPS, 2f=`0.17s`)** | `tool_attacks.json [WebShot Antic F]` → `[WebShot F Fire]`（**极快 1 帧举枪即射**，炮弹速度 `45` + 后坐） | 同步叠加枪口 `WebShot Fire Forge` (**12 FPS**, 3f=`0.25s`) + `Web_Shot_Bullets__0003_shot_forge.png` 重炮命中爆裂 | 开火瞬间：`hornet_weaver_silk_shot.wav` |
| 16 | **建筑师丝弹** | **`WebShot Antic` (12 FPS, 1f=`0.08s`) → `WebShot Fire` (12 FPS, 2f=`0.17s`)** | `tool_attacks.json [WebShot Antic A]` → `[WebShot A Fire]`（**极快 1 帧举枪 3 连发**） | 同步叠加枪口 `WebShot Fire Architect` (**12 FPS**, 3f=`0.25s`) + 3 发 `Web_Shot_Bullets__0002_shot_architect.png` | 开火瞬间：`hornet_weaver_silk_shot.wav` |

---

## 三、Phase 3C · 全部 8 张红工具《丝之歌》源码真值映射表（全部路径已核实）

| # | 工具名 | 原版本体动作（精确帧数 & 原版 FPS） | 完整多段 VFX（精确目录 & FPS） | 原版音效（`D:\silksong_dump\AudioClip\`） |
| :---: | :--- | :--- | :--- | :--- |
| 17 | **掘洞钻** (`Screw Attack`) | `Screw_Attack_Start` (**3f @ 18 FPS**=`0.167s`) → `Screw_Attack_Loop` (**4f @ 15 FPS**=`0.267s`) → `Screw_Attack_End` (**1f @ 15 FPS**)，源 `03_tools_and_synergies\Screw_Attack\vfx\`（`332×497`） | `Screw_Attack_Impact` (**4f @ 18 FPS**, `69×117`) | `coral_conch_driller_attack_launch.wav`（启动）+ `coral_conch_driller_drill_spin_loop.wav`（截 `0.45s` + 淡出） |
| 18 | **齿轮蜂** (`Cogwork Flier`) | `ToolThrowAlt Q` (**8f @ 40 FPS**=`0.200s`，`ThrowAnim=1`) | 独立随从实体（**红色机械齿轮蜂**，非黄色小虫！）：`02_tk2d_collections\Knight Hatchling Cln\`：`hatch_to_fly0000..0005.png`（展开 6f）、`hatch_fly0000..0005.png`（盘旋 6f @ 16 FPS）、`hatch_charge0000..0003.png`（蓄力 4f）、`hatch_dash.png`（冲撞 1f）、`burst0000..0005.png`（命中爆裂 6f），均朝左需水平翻转朝右 | 召唤：`cogwork_fly_activate.wav`；冲撞：`cogwork_fly_dash_1.wav` |
| 19 | **电枢球 · 流星锤形态** (`Voltvessel Bola`) | `ToolThrow Q` / `Alt Q` (**8f @ 40 FPS**，`ThrowAnim=0`，**非标枪形态** `Lightning_Rod_Throw`！) | 飞行旋转双球流星锤：`Lightning_Rod\vfx\Lightning_Bola` (**4f @ 20 FPS**，高抛物线旋转砸向目标)；命中蓄电：`Lightning_Antic_Ring` (**3f @ 15 FPS**)；球形紫电爆发：`01_unity_sprites\Atlases\Lightning\lightning_rod_bursts_0000_1.png`（球形紫电核心）+ `0001_1.png` / `0002_1.png`（高频闪烁紫电弧，Additive） | 蓄电：`lightning_antic.wav`；紫电球爆裂：`projectile_zap_burst.wav` |
| 20 | **念珠炮** (`Rosary Cannon`) | **`Rosary_Cannon_Charge`**（**6f @ 18 FPS**=`0.333s`, `595×409`）→ **`Rosary_Cannon_Shoot`**（**5f @ 18 FPS**=`0.278s`, `304×251`），源 `03_tools_and_synergies\Rosary_Cannon\vfx\` | 可见红金念珠弹（原 `Rosary_Cannon_Projectile_Shoot` 为空帧！）：`02_tk2d_collections\Tools Cln\rosary_cannon_shots_extra_0000_1.png` ～ `0002_1.png`（珠头朝左需水平翻转朝右）；碎裂：`Rosary_Cannon_Projectile_Break_1` / `Break_2` | `rosary_cannon_shoot_loop.wav`（截 `0.45s` + 淡出） |
| 21 | **燧石板** (`Flintstone`) | **`Flint_Strike_Ground_Pt1`**（**6f @ 15 FPS**=`0.400s`, `281×307`）→ **`Flint_Strike_Ground_Pt2`**（**8f @ 15 FPS**=`0.533s`, `281×307`），源 `03_tools_and_synergies\Flintstone\vfx\` | 叠加火光：`Flint_Strike_Effect_Pt1` (**6f @ 15 FPS**, `857×519`) + `Flint_Strike_Effect_Pt2` | 前摇：`hornet_flintstone_ignite_antic.wav`；引燃：`hornet_flintstone_ignite.wav` |
| 22 | **陷阱设置器** (`Snare`) | **`Snare_Set_Start`**（**4f @ 12 FPS**=`0.333s`）→ **`Snare_Set_Land`**（**5f @ 12 FPS**=`0.417s`）→ **`Snare_Set_End`**（**2f @ 12 FPS**=`0.167s`），源 `03_tools_and_synergies\Snare\vfx\` | 地面符文：`01_unity_sprites\Atlases\Tools\soul_snare_ground_symbol_01.png` + `Soul_Snare_Set_Effect_Loop0000..0003.png`（4f @ 14 FPS） | 落地：`hornet_snare_pt2_setup_initial_ground_impact.wav`；就绪：`hornet_snare_pt4_setup_ready.wav`；爆裂：`hornet_snare_trap_burst.wav` |
| 23 | **跳蚤秘酿** (`Flea Brew`) | **`Charge_Up`**（**10f @ 18 FPS**=`0.556s`, `387×329`，源 `01_crests\Hunter\body\Charge_Up`） | **`Charge_Up_Burst`**（**10f @ 18 FPS**=`0.556s`, `133×269`，源 `01_crests\Hunter\vfx\Charge_Up_Burst`） | `hornet_flea_brew_effect_trigger.wav` |
| 24 | **生质液瓶** (`Plasmium`) | **`Syringe_Antic`**（**5f @ 12 FPS**）→ **`Syringe_Hit`**（**3f @ 15 FPS**）→ **`Syringe_End`**（**1f @ 12 FPS**），源 `03_tools_and_synergies\Syringe\vfx\`（`360×393`，**严禁用 `_G`！`_G` 是纯发光叠加层无大黄蜂本体**） | **`Syringe_Flash`**（**3f @ 15 FPS**, `478×25`）+ 蓝色闪光 | 注射：`lifeblood_burst.wav`；过载回盾：`ui_lifeblood_regen.wav` |

---

## 四、Phase 2C · 八大纹章专属 `[纹章]攻击`《丝之歌》真值映射表（全部已扫像素 & 开图验真身）

> 全部原版序列帧均朝左，挂载在 `HornetCreatureVisuals` 的 `%SpriteRoot`（`facingRight=true` 时 `scale.x = -1`）下自动朝右；独立飞出剑气（萨满 `SlashEffect`）挂在 `CombatVfxContainer` 需 `FlipH = true` 朝右飞向目标。

| # | 纹章 | 本体目录 & 原版 FPS（全非空） | 刀光 VFX 目录 & 原版 FPS（含空帧标注） | 原版音效（`D:\silksong_dump\AudioClip\`） | 演出特色 |
| :---: | :--- | :--- | :--- | :--- | :--- |
| 1 | **猎手** (`Hunter`) | `01_crests\Hunter\body\Slash` (**5f @ 20 FPS**, `708×251`) | `01_crests\Hunter\vfx\SlashEffect` (**4f @ 20 FPS**, `708×251`, `000..002` 可见, `003` 空) | `hornet_sword_1.wav` | 前冲迅猛挥针 + 白色宽弧新月刀光 |
| 2 | **收割者** (`Reaper`) | `01_crests\Reaper\body\Slash` (**7f @ 20 FPS**, `708×409`) | `01_crests\Reaper\vfx\SlashEffect` (**6f @ 24 FPS**, `577×317`, `000..001` 前摇空, `002..004` 可见, `005` 空) | `hornet_reaper_slash_1.wav` | 前冲沉重弯身镰弧上挑斩 |
| 3 | **漫游者** (`Wanderer`) | `01_crests\Wanderer\body\Slash` (**5f @ 25 FPS**, `708×251`) | `01_crests\Wanderer\vfx\SlashEffect` (**4f @ 25 FPS**, `708×251`, `000..002` 可见, `003` 空) | `hornet_wanderer_sword_1.wav` / `hornet_wanderer_sword_2.wav` | 前冲极速 2 连刺（连播 2 次 + 交替音效） |
| 4 | **野兽** (`Warrior`) | `01_crests\Warrior\body\Slash` (**5f @ 20 FPS**, `595×409`) | `01_crests\Warrior\vfx\SlashEffect` (**5f @ 26 FPS**, `993×469`, `000` 前摇空, `001..003` 三爪光, `004` 空) | `hornet_beast_claw_1.wav` | 猛兽俯身前扑 + 凌厉三道白爪撕裂 |
| 5 | **女巫** (`Witch`) | `01_crests\Witch\body\Slash` (**8f @ 25 FPS**, `708×409`) | `01_crests\Witch\vfx\SlashEffect` (**7f @ 25 FPS**, `595×279`, `000..002` 前摇空, `003..005` 青灰藤弧, `006` 空) | `hornet_witch_slash_1.wav` | 前冲甩藤大幅横扫 |
| 6 | **建筑师** (`Toolmaster`) | `01_crests\Toolmaster\body\Slash` (**6f @ 20 FPS**, `734×360`) | `01_crests\Toolmaster\vfx\SlashEffect` (**7f @ 24 FPS**, `708×251`, `000..001` 前摇空, `002..005` 螺旋钻光, `006` 空) | `hornet_architect_stab_1.wav` / `_2.wav` / `_3.wav` | 前冲 3 段螺旋钻针连刺 |
| 7 | **萨满** (`Shaman`) | `01_crests\Shaman\body\Dash_Attack_Slash` (**6f @ 18 FPS**, `471×318`) | 独立飞出剑气：`01_crests\Shaman\vfx\SlashEffect`（取非空 `002..009` **8f @ 30 FPS**, `320×433`, `FlipH = true` 朝右飞向目标） | `hornet_shaman_slash_alt_C_1.wav` | **原地挥剑发出墨蓝月牙剑气飞斩目标**（无需肉身前冲） |
| 8 | **远航者** (`Seafarer`) | `01_crests\Seafarer\body\Slash` (**6f @ 24 FPS**, `877×529`) | 奇数次：`01_crests\Seafarer\vfx\SlashEffect` (**6f @ 24 FPS**, `877×529`, `000..002` 空, `003..005` 海蓝锯齿刺)<br>偶数次：`01_crests\Seafarer\vfx\Slash_Tear_Effect` (**4f @ 26 FPS**, `877×529`, 全 4 帧海蓝大撕裂波) | 奇：`hornet_seafarer_slash_1.wav`<br>偶：`hornet_seafarer_rend_slash_1.wav` | 奇数次鱼叉钩刺；偶数次破甲海蓝撕裂斩 |

## 五、Phase 2D · 八大纹章专属 `[纹章]蓄力斩`《丝之歌》真值映射表（全部已查 `hornet_nail_arts.json` + 扫像素 + 开图验真身）

| # | 纹章蓄力斩 | 原版本体源目录 & 真值 FPS（全非空） | 原版特效源目录（仅取非空可见帧） | 原版音效（`D:\silksong_dump\AudioClip\`） | 演出特色 |
| :---: | :--- | :--- | :--- | :--- | :--- |
| 1 | **猎手蓄力斩** | `Hunter\body\Slash_Charged` (**13f @ 25 FPS**, `760×349`) | 蓄力爆发：`Hunter\vfx\NA_Charged_Effect` (**10f @ 20 FPS**) + 2 次大弧交叉斩（复用 `crest_hunter_slash_vfx`, `scale=1.55×`） | `hornet_hunter_needleart_slash_1.wav`<br>`hornet_hunter_needleart_slash_2.wav` | 先冲到位，双连旋身大斩（两声交叉双斩） |
| 2 | **收割者蓄力斩** | `Reaper\body\Slash_Charged` (**10f @ 15 FPS**, `760×349`) | `Reaper\vfx\Dash_Upper_Effect` (**4f @ 14 FPS**, `518×523`, 全非空巨型亮白弯月上挑大镰弧) | `hornet_reaper_needle_art.wav` | 沉重蓄力冲锋 + 巨型亮白大镰上挑斩 |
| 3 | **漫游者蓄力斩** | `Wanderer\body\Slash_Charged` (**12f @ 18 FPS**, `672×333`) | `Wanderer\vfx\Slash_Charged_Effect` (**9f @ 16 FPS**, `000..008`, 剔除 `009` 空帧，漫天多道穿刺剑影) | `hornet_wanderer_needle_art.wav` | 狂风暴雨 5 连穿刺剑影连击 |
| 4 | **野兽蓄力斩** | `Warrior\body\Slash_Charged` (**9f @ 15 FPS**, `579×491`) | 常态：`Warrior\vfx\Slash_Charged_Effect` (**12f @ 22 FPS**, 全非空)<br>狂暴（野兽缚丝）：`Warrior\vfx\Slash_Charged_Effect_Rage` (**12f @ 22 FPS**, 猩红巨爪) | `hornet_beast_needle_art.wav` | 猛兽腾空猛扑 + 巨幅多爪狂撕（缚丝态猩红巨爪） |
| 5 | **女巫蓄力斩** | `Witch\body\Slash_Charged` (**8f @ 25 FPS**) → `Witch\body\Slash_Charged_Loop` (**6f @ 25 FPS**) | `Witch\vfx\Revenge_SlashEffect` (**6f @ 16 FPS**, `001..006`, 剔除 `000` 空帧，在敌阵中心连扫 2 圈) | `hornet_witch_needle_art.wav` | 冲入敌阵中心高速旋风连转 6 段全体藤斩 |
| 6 | **建筑师蓄力斩** | `Toolmaster\body\Slash_Charged` (**11f @ 18 FPS**, `708×282`) | `Toolmaster\vfx\DashStabEffect_Charged` (**5f @ 16 FPS**, `000..004`, 剔除 `005` 空帧，超级螺旋钻头光) | `hornet_architect_charge_attack.wav` | 超长钻针蓄力穿透 5 连螺旋钻击 |
| 7 | **萨满蓄力斩** | `Shaman\body\Slash_Charged` (**13f @ 25 FPS**, `511×361`) | 独立飞出巨型圆盘剑气：`Shaman\vfx\SlashEffect_Dash` (**9f @ 24 FPS**, `002..010`, 剔除 `000..001` 空帧, `FlipH=true`) | 发：`hornet_shaman_needle_art.wav`<br>中：`hornet_shaman_needle_art_impact.wav` | **原地蓄力挥出超大墨蓝圆盘水平冲击波飞斩目标** |
| 8 | **远航者蓄力斩** | `Seafarer\body\Needle_Art_Antic` (**3f @ 12 FPS**) → `Seafarer\body\Needle_Art_Attack` (**10f @ 20 FPS**) | `Seafarer\vfx\Dash_Attack_Tear_Effect` (**4f @ 14 FPS**, `000..003`, 剔除 `004` 空帧，超大海蓝破甲撕裂波) | `hornet_seafarer_needleart_slash.wav` | 蓄势重刺 + 巨幅海蓝撕裂斩波（强制真实伤害） |

## 六、六白卡 `_Zap` 目录速查
- 白卡 `_Zap`：`02_silk_skills\Silk_Charge\body\*_Zap`、`03_tools_and_synergies\Finger_Blade\vfx\*_Zap`


## 七、大黄蜂受击动作（Recoil）、受击音效 PathID 溯源与多段攻击触发规则

### 1. 本体动作真值

| 项目 | 真值 / 路径 |
| :--- | :--- |
| 原版动画名 | `Recoil`（`HeroAnimationController.cs:464 → Play("Recoil")`） |
| 本体动作名 | `hornet_hurt`（`HornetCreatureVisuals.HurtAnimName`） |
| 帧数 / 帧率 | **9 帧 @ 24.24 FPS**（`loop = false`，总时长约 `0.37s`，播完自动回 `Idle`） |
| 输出序列帧 | `silksong_mod/images/creature_visuals/hornet/hornet_hurt/hornet_hurt_00.png` ～ `hornet_hurt_08.png` |
| 帧序映射 | `00/01 ← Hornet_wound0000`；`02/03 ← Hornet_wound0001`；`04/05 ← Hornet_wound0002`；`06/07 ← Hornet_wound0003`；`08 ← Hornet_wound0004`（源：`D:\silksong_dump\_all_extracted\02_tk2d_collections\Knight\`） |
| 画布 / 对齐 | 613×343（与 `hornet_defend_00.png` 同画布）；内容水平中心 X=314.5，脚底 Alpha 底边 Y=261；源帧 1:1、不水平翻转，由 `hornet.tscn` 自动镜像朝右 |
| 默认 Hit 动画 | `Characters/Hornet.cs` 的 `hitName` 必须保持 `null`（原版格挡也会触发 Hit，故受击完全由 `AfterDamageReceived` 精确控制） |

### 2. 受击音效 PathID 溯源（禁止凭文件名猜测）

**物理受击音 `HeroAudioController.takeHit`**：
- `HeroAudioController.cs`：`case HeroSounds.TAKE_HIT: takeHit.Play();`
- `HeroAudioController.json`：`takeHit.m_PathID = -7790525902047012658`（`heroloading_assets_all.bundle` 中 `AudioSource`，GameObject 名 `TakeHit`，`m_audioClip.PathID=0`，实际通过 `m_Resource` 引用）
- `m_Resource = { m_FileID: 27, m_PathID: -5379806817114772036 }` → `herosfxstatic_assets_all.bundle` 中 `AudioClip` 名称 **`hero_damage_less_harsh`**
- 提取文件：`D:\silksong_dump\AudioClip\hero_damage_less_harsh.wav`（1.1s / 48000Hz / 2ch / 16bit / 峰值 `-1.8 dBFS`；与 `hero_damage.wav` 字节完全一致，MD5 均为 `830a792edd9938163af274859c16700f`）
- 接入：覆盖 `silksong_mod/audio/sfx/hornet_hurt.wav`，播放偏移 `-2 dB`

**大黄蜂受击人声 `Wound Hornet Voice`（7 条）**：

| 顺序 | Clip PathID | 原版 AudioClip 名 | 提取 wav | 时长(s) | 峰值(dBFS) | 均值(dB) |
| :---: | :---: | :---: | :--- | ---: | ---: | ---: |
| 1 | `3289900571349962567` | `w1` | `w1.wav` | 0.24 | -7.2 | -21.7 |
| 2 | `-5018545311692859477` | `w2` | `w2.wav` | 0.32 | -7.5 | -22.0 |
| 3 | `912816188165647163` | `w3` | `w3.wav` | 0.40 | 0.0 | -16.3 |
| 4 | `1038093484560707464` | `w4` | `w4.wav` | 0.28 | -7.3 | -26.9 |
| 5 | `8943600942873009816` | `w5` | `w5.wav` | 0.36 | -5.3 | -21.4 |
| 6 | `-4923158733724278471` | `w6` | `w6.wav` | 0.20 | 0.0 | -14.5 |
| 7 | `-205271889457068797` | `w7` | `w7.wav` | 0.32 | -7.9 | -21.0 |

- 全部源文件规格 48000Hz / 2ch / 16bit，来源 `herosfxstatic_assets_all.bundle`。
- 全部 7 条复制至 `silksong_mod/audio/sfx/hornet_hurt_voice_01.wav` ～ `hornet_hurt_voice_07.wav`，受击时按固定循环索引轮换（不使用任何随机数），播放偏移 `-4 dB`（避免 `w3` / `w6` 的 0 dBFS 峰值爆音）。

**重伤表 `hornet_wound_heavy.json`（9 条，已溯源核名，当前不直接接入）**：

| 顺序 | Clip PathID | 原版 AudioClip 名 | 时长(s) | 峰值(dBFS) | 均值(dB) |
| :---: | :---: | :---: | ---: | ---: | ---: |
| 1 | `-2822752281584538095` | `w_big_01` | 0.48 | -8.0 | -18.8 |
| 2 | `2182149657724474553` | `w_big_02` | 0.56 | -9.7 | -22.1 |
| 3 | `4323110003571464362` | `w_big_03` | 0.44 | -8.5 | -21.6 |
| 4 | `-8832751748694910110` | `w_big_04` | 0.52 | -9.2 | -21.4 |
| 5 | `-6219619748208455805` | `w_big_05` | 0.36 | -8.4 | -18.1 |
| 6 | `2279145146992600107` | `w_big_06` | 0.36 | -9.6 | -22.0 |
| 7 | `-7303786349115261013` | `w_big_07` | 0.44 | -8.5 | -22.1 |
| 8 | `7130013103732823575` | `w_big_08` | 0.48 | -8.4 | -22.5 |
| 9 | `3238004626041796354` | `w_big_09` | 0.40 | -8.4 | -22.1 |

- 来源 `sfxstatic_assets_shared.bundle`（`sfxdynamic_assets_shared.bundle` 亦有引用），对应提取文件 `D:\silksong_dump\AudioClip\w_big_01.wav` ～ `w_big_09.wav`。

### 3. 受击触发与多段攻击聚合规则（WeaverSpindle）

- `AfterDamageReceived` 守卫保持 `HornetPlasmiumRules.DidLoseHpOrPlasmiumArmor(target, result)`：仅实际掉血（含【无实体】1 血、生质护甲被扣）进入，完全格挡 / 虚化 / 缓冲 / 弹反 / 裂痕面具抵消失效。
- 临时标记（非 `[SavedProperty]`，战斗起止清零）：
  - `_inIncomingEnemyAttack`：`BeforeAttack(AttackCommand)` 判定为敌方攻击且目标包含/可能命中本玩家时置 true、同时 `_pendingHurtPresentation=false`；
  - `_pendingHurtPresentation`：敌方攻击任一段实际掉血（`IsEnemyAttackDamage`）时仅置 true，不立即播放。
- `AfterAttack(PlayerChoiceContext, AttackCommand)`：整次攻击（含所有多段）结束后，若曾标记掉血且持有者存活、战斗未结束，仅播放 1 次 `hornet_hurt` + 物理音 + 1 条语音；全格挡/全抵消则 0 次。
- 非攻击掉血（中毒 / 荆棘 / 自伤）：不进入敌方攻击聚合，存活且战斗未结束时立刻播放 1 次。
- 致命一击导致死亡 / 战斗结束：不播放；连续极短触发时动作可重播，物理音与人声成对做 80ms 节流防破音。
