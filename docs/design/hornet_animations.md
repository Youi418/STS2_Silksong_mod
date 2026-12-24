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

## 四、八大纹章专属攻击与六白卡 `_Zap` 目录速查
- 八大纹章：`D:\silksong_dump\_hornet_full_library\01_crests\<Hunter|Reaper|Wanderer|Warrior|Toolmaster|Shaman|Seafarer|Witch>\body\Slash` + `vfx\SlashEffect`
- 白卡 `_Zap`：`02_silk_skills\Silk_Charge\body\*_Zap`、`03_tools_and_synergies\Finger_Blade\vfx\*_Zap`
