# 仪式兽

> 本页记录仪式兽设计与本次测试分支的实现规则。
> **联机同步测试**：未完成\
> **本敌人有强化意图，但 `d` 不跟强化走**：每一招跑哪一档是设计时排好的，见文末「本场战斗全局设定」。纯强化意图本身**不进弹场**（绑定 `—`）。\
> **实现**：原版 `CeremonialBeast` Harmony patch，入口为 `Patches/CeremonialBeastDanmakuPatches.cs`，无独立 mod 怪物。\
> 遭遇：`CeremonialBeastBoss`。核心：跺地获得「横冲直撞」150——HP 首次 ≤150 时击晕并清空力量。\
> **魂色**：`id` 61～64 都是橙魂。

## 意图调整

| 招式 | 意图 | 效果 | 弹幕 `id` |
|------|------|------|-----------|
| 跺地 | 增益 | 获得「横冲直撞」150 | **—** |
| 横冲直撞 | 攻势+增益 | 造成 12 点伤害 + 自身 2 力量 | **61** |
| 击晕 | 击晕 | 因横冲直撞阈值触发 | **—** |
| 野兽咆哮 | 减益+攻势 | 昏眩 1 + 接触 12 | **62** |
| 踩踏 | 攻势 | 造成 9 点伤害 | **63** |
| 碾碎 | 攻势+增益 | 造成 11 点伤害 + 自身 3 力量 | **64** |

**循环：**
- 一阶段：跺地 → 横冲直撞 → 横冲直撞 → …
- HP≤150 触发击晕 → 野兽咆哮 → 踩踏 → 碾碎 → 野兽咆哮 → …

- **跺地 / 击晕**不进弹场。
- **横冲直撞 / 碾碎**含力量，照原版加力量，进弹场。力量不改变 `d`。
- **野兽咆哮**：意图是耳鸣加 12 点接触伤害，有弹幕。结算不再另打一次。

`difficulty` 简称 **d**。规则见 [`deltarune.md`](https://github.com/Bianbiantou/BBT_STR_docs/blob/main/deltarune.md)「与 STS2 意图衔接」。

### 意图表实现备注

> 原版参考（反编译）：PC 上 `D:\modding\workspace\somethingmaybeuseful\sts2\src\Core\Models\Monsters\CeremonialBeast.cs`，类 `MegaCrit.Sts2.Core.Models.Monsters.CeremonialBeast`。下面的招式 id、数值和动画名都是从这份文件里抄的，不是猜的。

| 招式 | 原版 `MoveState` id | 原版意图 | 原版数值（普通 / `DeadlyEnemies` 进阶） | 本 mod 目标 | 怎么改 |
|------|------------------|----------|------------------------------------------|-------------|--------|
| 跺地 | `STAMP_MOVE`（`StampMove`） | `BuffIntent` | 施加 `PlowPower` `PlowAmount` = 150 / 160 | 不变 | 不改 |
| 横冲直撞 | `PLOW_MOVE`（`PlowMove`） | `SingleAttackIntent(PlowDamage)` + `BuffIntent` | `PlowDamage` = 18 / 20，`PlowStrength` = 2 | 12 伤害 + 2 力量 | Postfix `PlowDamage` 的 getter，`__result = 12` |
| 击晕 | `STUN_MOVE`（`StunnedMove`，由 `SetStunned()` 进入） | `StunIntent` | — | 不变 | 不改 |
| 野兽咆哮 | `BEAST_CRY_MOVE`（`BeastCryMove`） | `DebuffIntent` | 施加 `RingingPower` 1 | 耳鸣 1 + 接触 12 | `GenerateMoveStateMachine` 的 Postfix 改成 `DebuffIntent` + `SingleAttackIntent(12)`。12 是星星的接触伤害，结算不再另打一次。原版 `RingingPower` 仍是“本回合只能打 1 张牌” |
| 踩踏 | `STOMP_MOVE`（`StompMove`） | `SingleAttackIntent(StompDamage)` | `StompDamage` = 15 / 17 | 9 伤害 | Postfix `StompDamage` 的 getter，`__result = 9` |
| 碾碎 | `CRUSH_MOVE`（`CrushMove`） | `SingleAttackIntent(CrushDamage)` + `BuffIntent` | `CrushDamage` = 17 / 19，`CrushStrength` = 3 / 4 | 11 伤害 + 3 力量 | Postfix `CrushDamage` 的 getter，`__result = 11`；力量不改 |

- 这三个伤害值都是 `private int` 只读属性，用 `AccessTools.PropertyGetter(typeof(CeremonialBeast), "PlowDamage")` 这类方式挂 Postfix 就行。`GenerateMoveStateMachine()` 构造 `SingleAttackIntent` 时也是读这几个 getter，所以同一个 Postfix 会同时改掉意图上显示的数字和实际伤害，不需要再单独改意图。
- 循环不需要改：原版状态机本来就是 `STAMP_MOVE → PLOW_MOVE → PLOW_MOVE → …`，`STUN_MOVE → BEAST_CRY_MOVE → STOMP_MOVE → CRUSH_MOVE → BEAST_CRY_MOVE → …`，与上表一致。HP（252 / 262）也不改。
- 弹幕绑定：`PLOW_MOVE` → 61，`BEAST_CRY_MOVE` → 62，`STOMP_MOVE` → 63，`CRUSH_MOVE` → 64；`STAMP_MOVE` 和 `STUN_MOVE` 不绑定。
- 弹幕接管 `PlowMove` 时，保留原版的开头和结尾：开头 `SfxCmd.Play(ceremonial_beast_plow)`、`TriggerAnim("Plow")`、`InMidCharge = true`；原版中段的 `DamageCmd.Attack(PlowDamage)`、`RadialBlur`、`vfx_attack_blunt`、`ScreenShake` 由弹幕代替；结尾照原版播 `ceremonial_beast_plow_end`、`InMidCharge = false`，最后 `PowerCmd.Apply<StrengthPower>(2)`。`InMidCharge` 为真时原版会屏蔽普通受击动画，鹿在冲刺中死亡也会走 `plow_end_die`，所以这个标志要跟着冲撞的起止设置。具体接管写法参照现有敌人的 patch（例如 `Patches/InkletDanmakuPatches.cs`）。
- `d` 不读强化计数，所以 `STAMP_MOVE` 的 `BuffIntent` 不会把第一次横冲直撞推成 `d=1`。第一次横冲直撞固定是 `d=0` 教学。
- **待确认**：12 / 9 / 11 是普通难度的数。进阶（`DeadlyEnemies`）下原版各高 2 点，是否也按 14 / 11 / 13 处理，需要作者决定。

## Pattern 规格

| `id` | `d` | 状态 |
|------|-----|------|
| 61 | 0 | 规格已定 · 待实现（红魂→橙魂教学） |
| 61 | 1–3 | 三连撞、分身四连撞、带心形四角星的分身五连撞 |
| 62 | 0 | 已实现 · 四角星模板随机三块 + 吼叫特写，待实机 |
| 62 | 1 | 已实现 · 864×576 封闭框敲钟，待实机 |
| 63 | 0 | 已实现 · 滚屏碎石列 4 踩，待实机 |
| 63 | ≥1 | 已实现 · 6 踩、列距 270、每列 3 蓝石，待实机 |
| 64 | 0 | 已实现 · 封闭框压扁、俯冲撞底，待实机 |
| 64 | ≥1 | 已实现 · 每踩多压 20%、碎石更密，待实机 |

## `id=61` `d=0` — 横冲直撞

当前实现把变身的两段停顿缩为各 0.2 秒，变身到交出操作约 1.87 秒。拼刀后在击退之外留 4 逻辑帧，受击后在回位之外留 2 逻辑帧。

> **作者原始需求（原文保留，下面的规格全部从这段展开，含义不变）**
>
> 红魂状态进入战斗 战斗框也是方形的 当鹿冲撞时即将逼近灵魂时（应该是正好一个橙魂冲撞的距离） 让时间流速变得极慢（不是时停） 立刻给红魂特写（抄黄魂建筑师特写） 闪白 逆时针旋转90度 尖头朝右 然后闪耀变橙魂 如果没动 就加上Z键（抄黄魂建筑师特写） 以此提示长按Z可以蓄力冲撞 鹿在这整场战斗的弹幕回合内 只要进入了战斗框 就给它DR式的蓝色覆盖层(详见OrangeSoul) 冲撞撞到鹿时 战斗框变大成橙魂基本状态下的战斗框 撞击特效详见OrangeSoul 对齐DR 鹿被弹回原地 回合结束\
> 尽量复用原版杀戮尖塔2素材/动画\
> 注意 鹿一直是在战斗框图层上面的

### 0. 总览与约定

这一档是整场战斗里第一次横冲直撞，负责把红魂教成橙魂。整段演出的骨架对齐 DR 第五章 Flowey 的冲刺教学 `FloweryDashTutorial`（`dc.type = 637`，控制器 `obj_debug_orangeheartcontroller` 的 `difficulty == 7` 分支）；鹿的冲撞、蓝色覆盖层和被弹开的手感对齐 Flowey 的出拳对象 `obj_orangeheart_floweryjarona`（`mode == 0`）。一回合只冲一次，顺序是：鹿冲过来 → 慢动作 + 红魂特写 → 魂变橙 → 玩家冲刺撞开鹿 → 框展开成橙魂框 → 鹿回原位 → 回合结束。

- **帧**：本节的“帧”一律指 30fps 逻辑帧（`DanmakuOrangeSoulGameplay.LogicFps`），“秒”指真实时间。
- **DR px**：原作 640×480 房间里的像素。换算到屏幕时乘 `DanmakuOrangeSoulAssets.PixelScale`（= 2），这和橙魂 20×20 的心画成 40×40 是同一个倍率。
- **建议**：标了“建议”的数值是根据 DR 推出来或补上的，DR 没有直接对应的原值，需要作者确认。没标的都有出处。
- **DR 脚本出处**：仓库 [`OrangeSoul/`](https://github.com/Bianbiantou/BBT_STR_docs/blob/main/OrangeSoul/README.md) 的导出，与 <https://code.deltarune.wiki/ch5/> 上的同名脚本核对过，数值一致（两边只是反编译格式不同）。
- **依赖**：橙魂玩法、扁框、音效加载都来自 PR #12（分支 `cursor/orange-soul-spec-71b5`），本档必须在它之上实现。

### 1. 开场：红魂、方框、鹿起手

1. 回合开始时和普通红魂回合一样：标准方形战斗框，红魂可以自由移动。弹场里没有其它弹幕。
2. 鹿直接用原版 `CeremonialBeast` 的 Spine 本体，不另画图。参照 `Combat/DanmakuInkletActors.cs`（`DanmakuInkletActor`：“把场上墨宝的骨骼临时搬进战斗框，结束时送回原位”）的做法，把骨骼节点临时搬到战斗框之上的图层，记下原来的全局位置、缩放、旋转、`Modulate`、`ZIndex`，回合结束原样送回。
3. 起手复用原版 `PlowMove` 的前半段：播 `event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_plow`，`TriggerAnim("Plow")`，`InMidCharge = true`；等 15 帧（原版 `Cmd.Wait(0.5f)`）；在鹿身上加原版 `NHorizontalLinesVfx.Create(new Color("BFFFC880"), 1.2, movingRightwards: false)`；再等 15 帧后开冲。起手合计 30 帧，正好等于 DR Jarona 出拳前的 `waittime = 30`。`d=0` 不闪白，闪白预警是 `d=1` 才加的。
4. 冲撞时鹿水平向左冲向魂，速度 20 DR px/帧（屏幕 40 px/帧）。出处：Flowey 出招表 `myattackchoice = 0`（Jarona Easy，`dc.type = 620`）设 `attack_speed = 20`，Jarona Step 的 `con == 1` 里每帧 `x -= attack_speed`。
5. 竖直方向每帧 `y = lerp(y, 目标y, 0.4)`，目标是让鹿的判定框竖直中心对准魂中心。出处同上：`y = lerp(y, obj_orangeheart.y - 60, 0.4)`。
6. 鹿的判定框（建议）：鹿头和角的最前端一块 40×40 DR px（屏幕 80×80）的矩形，贴在鹿朝左的最前缘。整只鹿的贴图不参与碰撞。DR Jarona 的判定也只是一块 40×40（Create 里 `bbox = {x1: 0, x2: 40, y1: 40, y2: 80}`）。

### 2. 触发慢动作

- **触发条件**：鹿判定框左缘到魂判定框右缘的水平距离第一次 ≤ 131 DR px（屏幕 262 px）。鹿每帧走 20，可能一步越过阈值，触发那一帧把鹿的 x 校正到正好 131 处，保证后面的距离是确定的。
- **为什么是 131**：作者说的“正好一个橙魂冲撞的距离”取 100 DR px。DR `obj_orangeheart` Create 里 `minimumdistance = 40`、`chargedistance = 60`，魂自己往前冲的最远距离就是 40 + 60 = 100。默认的推镜头冲刺（`chargetype = 1`）满蓄时多推的距离按 Step 里 `fakecamxspeedadditional = -(2 + chargetimer)` 和逐帧 `lerp_ease_out` 算出来约 77 DR px，是同一个量级。慢动作的 4 帧斜坡里鹿还会再走约 31 DR px，所以在 131 处触发，斜坡结束时鹿刚好停在离魂 100 处。
- **流速**：4 帧内从 1 线性降到 0.022，然后一直保持，直到玩家冲刺或被撞。0.022 来自 DR 教学：控制器在这一刻把基础滚屏速度从 −16 拉到 −0.35（`scr_lerpvar("fakecamxspeedbase_original", fakecamxspeedbase_original, -0.35, 39)`），0.35 / 16 ≈ 0.022。DR 那里缓了 39 帧，是因为墙还离得很远；这里鹿只差一个冲刺距离，所以缩成 4 帧（建议）。慢动作期间鹿每帧只走约 0.44 DR px（屏幕约 26 px/秒），看得出它还在动，不是时停。
- **慢动作只作用于“世界”**：鹿的位移、鹿的 Spine 动画（对 AnimationState 设 `time_scale`，写法参照 `Combat/DanmakuInkletActors.cs` 里的 `state.Set("time_scale", …)`）、本回合计时。魂、特写演出、Z 键提示和音效都按真实时间走。不要用 `Engine.TimeScale` 做慢动作，也不要照搬黄魂 CG 的 `FreezeTime()`，否则魂的蓄力逻辑会被一起放慢或冻住。
- 触发的同一帧关掉魂的输入（`SetInputEnabled(false)`），红魂停在原地，之后也不能上下移动（DR 教学 `canmovevertically = false`）。
- 音效：播 `snd_noise`（黄魂 CG 每一步都用 `DanmakuTutorialSounds.PlayNoise()`）。DR 这一刻播的是 `motor_swing_down`，`BBT_STR/audios/sounds` 里没有，见第 11 节。

### 3. 红魂特写（照抄黄魂建筑师 CG）

要复用的代码：`Events/ArchitectYellowCg.cs` 和 `Events/ArchitectYellowCg.Juice.cs`（`origin/main` 已有）。按下表的顺序照搬，时长都是真实时间。

| # | 步骤 | 照搬的方法 | 时长 | 说明 |
|---|------|------------|------|------|
| 1 | 收框并压暗 | `FrameSoulAsync()` | 0.75 秒（约 22 帧），`EaseOutCubic` | 在魂的位置另起一个特写小框（`DanmakuArena.ScenePath` 实例，边长 `TangentOuter()`），从 2.35 倍缩到 1 倍贴住魂；全屏 `CutoutShader` 压暗从 0 到 `CutoutDim = 0.62`，魂的形状处挖空。原战斗框不动，被压暗层盖住。DR 的对应物是控制器 Draw 里的 spotlight：半透明黑幕（alpha 0.5），圆孔半径 640→50（8 帧，out）再 50→45（52 帧）。 |
| 2 | 闪白 | `FlashWhiteAsync(0f)` | 10 帧 | `WhiteFlashShader` 白色剪影，alpha 1→0（对应 DR `scr_oflash`）。 |
| 3 | 停顿 | `HoldAsync(0.45f)` | 0.45 秒 | |
| 4 | 逆时针转 90° | `RotateSoulAsync(0f, TipRight)` | 10 帧，`EaseOutCubic`，开头播 `snd_noise` | `TipRight = -Mathf.Pi / 2f`，在 Godot 里是逆时针，尖头由朝下转成朝右。只转这一次，不要黄魂的第二次 `RotateSoulAsync(TipRight, TipUp)`。DR 教学也是这一步：魂用 `spr_orangeheart_centered`，`image_angle = -90`，`image_blend = c_red`，再 `scr_lerpvar("image_angle", -90, 0, 25, -1, "out")`。 |
| 5 | 停顿 | `HoldAsync(14f / 30f)` | 14 帧 | 黄魂在闪耀前的同一段停顿。 |
| 6 | 闪耀变橙 | 把 `ShineYellowAsync()` 改写成橙色版 | `siner` 0→42、速度 52/秒，约 0.81 秒 | 魂贴图换成 `DanmakuOrangeSoulAssets.HeartWhite(0)` 乘 `GmOrange`（`#FF8000`），旋转归 0（橙心原图尖头本来就朝右）。两层环 `_soulRingFast` / `_soulRingSlow` 换成橙心贴图，`ApplyShine` 公式和 `ShineRingSpread = 0.38` 不变。音效照黄魂：`PlayGreatShine(0.8f)`、`PlayGreatShine(1f)`、`PlayClosetImpact()`。DR 教学这一刻是 `snd_play(snd_great_shine, 1, 0.8)`、`scr_shakescreen(10)`、`scr_afterimage_grow()`，所以再加一次屏幕抖动，起始幅度 10 DR px（屏幕 20 px），逐帧衰减。压暗层的 `soul_tex` 同时换成橙心。 |

不照搬的部分：`DescendAsync()`（闪电）、`FreezeTime()` / `ReleaseTime()`、`PlayShootAsync()` 里的黄魂射击和斩开闪电、`FadePresentationAsync()` 的 0.7 秒淡出、建筑师台词。

闪耀结束的那一帧，魂进入“橙魂教学态”：可以蓄力（DR `cancharge = true`），不能上下移动，不滚屏，也不画灰杆（DR `scrolling = false`、`do_lines = false`），战斗框仍是方形。蓄力表现完全用 PR #12 的橙魂：四向蓄力环 `spr_yheart_charge`，`snd_chargeshot_charge` 循环、音高从 0.25 起随蓄力升到 1，`chargetimer` 走到 16 算蓄满。

### 4. Z 键提示（照抄黄魂建筑师 CG）

- 复用黄魂 CG 的整套提示：`BuildPrompt()`、`TickPrompt()`、`TickIdlePrompt()`、`TickEchoPrompt()`、`TickChargePrompt()`、`PlaceCue()`、`SpringCue()`、`OnKeyImpact()`，着色器 `KeyPressShader` 和 `RingShader`，贴图 `res://BBT_STR/images/ui/KeyZ.png`，参数全部用 `ArchitectYellowCg.Juice` 里的常量（`PromptIdleDelaySec = 2.15`、`KeyLoopHz = 1.35`、`PromptAppearPerSec = 4.2`、`PromptFadePerSec = 2.8` 等）。建议把这些从 `ArchitectYellowCg` 抽成一个公共类（比如 `Combat/DanmakuZKeyPrompt.cs`），蓄力进度由调用方传进来：黄魂传 `DanmakuYellowSoulGameplay.Charge01`，这里传 `chargetimer / 16`。
- **何时出现**：闪耀结束后开始计“没按 Z”的时间，满 2.15 秒还没按，就淡入循环按键动画（对应原话“如果没动就加上 Z 键”）。玩家按住 Z 时切到蓄力圈（`TickChargePrompt()`），圈的进度就是蓄力比例，蓄满后脉冲加抖动。松开冲刺后，提示按 `PromptFadePerSec` 淡出并 retire，这回合不再出现。
- **位置**（建议）：放在特写小框的正上方（键中心在框顶以上 52 px 再加半个键高），不放黄魂原来的框右侧，因为鹿从右边过来，放右边会和鹿叠在一起。

### 5. 冲刺与撞击

- **出手**：松开 Z 立刻冲刺。点按也算，DR 并不要求蓄满，没蓄满时会把 `chargetimer` 收成 `8 + chargetimer * 0.5`。音效照 `obj_orangeheart_Step_0`：松开时 `snd_explosion_mmx3`（音量 0.5、音高 2）；因为此时还没在滚屏，再播一次 `snd_explosion_mmx3`（1, 1）。
- 同一帧，世界流速从 0.022 直接回到 1，不缓（DR 第一次冲刺时直接把 `fakecamxspeedbase` 设成 −11）。特写压暗和特写小框在 6 帧内淡掉（建议；黄魂原来的 0.45 秒和 0.7 秒太慢，会拖住撞击）。
- **一定撞得上**：此时鹿离魂不到 100 DR px，按 20 px/帧最多 5 帧就到。冲刺判定 `dashing` 从松开起持续到推镜头衰减结束，再加 `stopdashbuffer = 4` 帧，按 Step 算点按约 11 帧、满蓄约 14 帧，所以鹿一定会在冲刺中撞上。判定规则照 DR：鹿判定框与魂相交并且 `dashing` 为真，就是撞开；相交但 `dashing` 为假，就是玩家被撞（第 7 节）。
- **强撞 / 弱撞**：撞上那一帧如果 `|fakecamxspeedadditional| > 13` 算强撞（大约要蓄 12 帧以上），否则算弱撞。下面凡是写“强撞”的数值都按这个判断。

撞击演出照 DR `obj_orangeheart_floweryjarona_Step_0` 的 `con == 1 → 4` 和 `obj_orangeheart_hazard_Create_0` 里的 `do_hit_event()`。下表的帧从撞上那一帧算起，表里的缩放都是 DR 值，画到屏幕上要再乘 `PixelScale`。

| 帧 | 事件 |
|----|------|
| 0 | 鹿的 x 贴到魂右侧（DR `x = obj_orangeheart.x + 20`）。播 `snd_swing`。鹿 `TriggerAnim("PlowHit")`（原版受击动画，播完自己回 `idle_loop`）。魂的冲刺状态清零（`dashstate`、`dashing`、`chargecon`、`chargetimer` 归 0）。顿帧：弱撞 6 帧、强撞 8 帧（`do_hitstop(6)` / `do_hitstop(8)`），魂和世界都停住，鹿在原位置随机抖 ±4 DR px（DR `x = remx + random_range(-4, 4)`）。屏幕抖动：弱撞用 `scr_shakescreen()` 的默认值 4，强撞 10。 |
| 0 | 命中点取鹿前缘和魂中心的中点。放 `spr_thrash_slash` 第 0 帧：角度在 ±(5°～30°) 里随机，alpha 0.8，xscale 0.65、yscale 6（强撞两者都 ×2），2 帧内 yscale 缩到 0 后销毁。同时放 `spr_explosive_shockwave` 第 0 帧：alpha 0.8，缩放 2→0，2 帧。 |
| 6 | 出现两道竖向冲击波残影：`spr_explosive_shockwave`，角度随机取 90° 或 270°，从第 2 帧播到第 5 帧，xscale 2.5→6、yscale 0.75→1.5、alpha 0.85→0；一道用 6 帧，另一道用 12 帧，并以 12 DR px/帧向右飘。同时撒 6 粒白色方块（`spr_whitepixel` 放大 2 或 4，方向随机，速度 12～24、横向分量 ×0.35 后再加 6，寿命 8～24 帧，alpha 0.85→0）。DR 这里固定延迟 6 帧（`scr_script_delayed(…, 6)`），不随强撞变化。 |
| 6 / 8（顿帧结束） | 鹿 `damage_flash` 8 帧（建议画成白色剪影 alpha 1→0；DR 只给了计数器，绘制代码不在收录的脚本里）。播 `snd_punchheavythunder`（音高 1.2），强撞再加 `snd_parry_fast_nodelay`。蓝色覆盖层立即去掉（DR `fogalf = 0`）。击退：横速 `26 + |fakecamxspeedadditional| × 0.41 + random(3)` DR px/帧向右，竖速在 −5～5 里随机，摩擦 2，约 13 帧滑出约 180 DR px。战斗框在同一帧开始展开（第 6 节）。 |
| 击退停下后 | 鹿用 30 帧 ease-out 回到自己原来的位置（DR 控制器 `scr_lerpvar("x", x, xstart, 30, 1, "out")`），y 一起回去。到位后 `InMidCharge = false`，播原版 `ceremonial_beast_plow_end`。 |
| 回到原位后 15 帧 | 回合结束（DR 教学收尾 `global.turntimer = 15`）。之后照原版给鹿 +2 力量。 |

- 鹿被撞开不掉血，DR 撞开 Flowey 也不伤他。
- 拼刀成功给玩家 6% TP。`d=0`、`d=1`、`d=2` 及以上都是这个数，佳轩已定。DR 撞开时是 `scr_tensionheal(12 * moar_tension)`（`obj_orangeheart_floweryjarona` Step 第 217 行），按张力上限 250 计，12/250 ≈ 4.8%；强撞在顿帧结束时另有 `scr_tensionheal(10 * moar_tension)`（第 383 行）。本 mod 不照这两笔，每次成功都给 6%。代码还没改。

### 6. 战斗框展开成橙魂框

- 从顿帧结束那一帧开始，方框变成 PR #12 的橙魂扁框：`DanmakuArena.SetOrangeFrame(true)`，目标尺寸用 `ComputeOrangeSoulOuterSize()`，再 `ApplyOrangeSoulDownOffset()`，这些在 `DanmakuArenaHost` 里已经有现成的调用顺序。左右边框隐藏，只留上下绿边；图层交给 `SyncArenaLayerForOrangeBox()`。
- 动画照 DR 控制器 `scrolling == 1` 分支：宽度用 12 帧 ease-out 拉到全宽（`image_xscale` 0→10，12 帧）；高度用 12 帧 ease-out 冲到目标的 1.1 倍，再用 4 帧 ease-in 回到目标（`image_yscale` 0→3.3→3）。灰杆延迟 16 帧后，用 30 帧把透明度从 0 拉到 PR #12 的正常值（DR `do_lines` 0→0.25）；杆高按 `scale_factor` 0→1.1（12 帧）→1（4 帧）。
- 这 12 帧里魂平移到橙魂出生点（`DanmakuOrangeSoulGameplay.PlaceLogicPosition()` / `LockedX()`，即框中心往左 75 DR px 按比例换算），竖直位置夹进新框。展开完成后恢复上下移动，开始滚屏。
- 展开后不再生成任何东西，只等鹿回原位后结束回合。

### 7. 玩家被撞 / 一直不冲刺

- **一直不冲刺**（建议的超时）：不另设计时器，让慢动作自己收尾。按上面的时间轴，闪耀结束时鹿离魂约 60 DR px，再以 0.44 px/帧爬过去要约 137 帧，也就是闪耀结束后约 4.6 秒（慢动作触发后约 7.7 秒）撞到魂。Z 键提示在闪耀后 2.15 秒出现，玩家还有约 2.4 秒反应。按住 Z 不放也照样会被撞，只有松开才算冲刺。DR 教学的做法相同：世界停在 −0.35 的极慢速度，玩家一直不冲，墙就慢慢撞过来，Flowey 说完“What, you can't even hold and release Z!?”后 `global.turntimer = 5` 结束回合。
- **被撞**（没在冲刺时相交，包括超时和松手太晚）照 DR Step 的 `playerhit` 分支：
  - 伤害等于本招的 `damagePerBullet`，即横冲直撞的意图伤害（基础 12）；走 `DanmakuSoul` 正常的受伤和无敌帧（PR #12：24 帧上限）。
  - 魂：`shakeheart = 14`；先用 6 帧 ease-out 被推向左 80 DR px，再用 12 帧 ease-in 回原位；角度 0→30°（6 帧）→0（12 帧）；向左后方撒 6 粒橙色方块（`spr_whitepixel` 乘 `c_orange`，放大 3 或 5，方向 135°～225°，第 a 粒寿命 `20 - (1 + a × 3)` 帧，alpha 0.85→0）。
  - 音效与抖动：`snd_punchmed`（音高 0.75），`scr_shakescreen(32)`，魂在无敌中时不抖。
  - 鹿：蓝色覆盖层立即去掉，并被弹回：横速 `18 + random(1.5)` DR px/帧向右，竖速在 1～5 里随机（鹿在框下半部时取 −5～−1），摩擦 0.65；停下后同样用 30 帧回原位。
  - 如果还在慢动作里，流速立刻回到 1；特写和 Z 键提示在 6 帧内淡掉。魂若已经变橙就保持橙色，不退回红色（建议）。
  - 战斗框保持方形，不展开。只有撞开鹿才展开。
  - 回合结束：DR 被撞后 `global.turntimer = 5`，5 帧后就结束；这里改为等鹿回到原位再结束（建议），免得鹿还在半路回合就切走了。
- `d=0` 只有这一次冲撞，没有第二次机会。这一招结算完鹿 +2 力量。按指定表，下一次横冲直撞是 `d=1`。
- 慢动作前魂不可能被撞：红魂开场虽然能动，但鹿的 y 会按 0.4 的系数追上魂，而且触发距离大于 0，所以鹿一定先进入触发距离。

### 8. 蓝色覆盖层（仪式兽所有弹幕回合通用）

- **规则**：仪式兽的弹幕回合（`id` 61、62 的各档；63、64 鹿在框外，不叠）里，真身和假身离橙魂不超过三次冲撞距离（3 × 100 DR，即 600 屏幕像素，量的是魂判定中心到鹿形状包围盒的最近距离）时叠蓝色覆盖层，远了就去掉。出圈多留 30 像素，站在边上不会闪。只在橙魂下生效。
- **和白闪的关系**：预告闪白和蓝雾共用一份材质。白雾开着时白雾优先；白雾收回 0 时再按距离决定蓝不蓝。所以被撞开、撞到玩家那一刻如果还在三次冲撞距离以内，闪完白会回到蓝色，这一点和 DR 的 `fogalf = 0` 不同。
- **代码**：`DanmakuCeremonialBeastRig.NearFog.cs` 每帧统一量一次，不需要每个 runner 自己调用。钟这类别的可冲撞物件用 `DanmakuCeremonialBeastRig.CreateDashableFogMaterial()` 拿同一套蓝雾。
- **DR 出处**：`obj_orangeheart_floweryjarona_Step_0` 在开始出拳那一帧写 `fogalf = 0.8; fogcol = 10045696;`。GameMaker 颜色是 BGR，10045696 = `0x994900`，即 RGB `#004999`（同一脚本别处也直接写了 `#004999`）。`obj_orangeheart_floweryjarona_Draw_0` 在 `draw_self()` 之后，用 `gpu_set_fog(true, fogcol, 0, 0)` 以 alpha `fogalf` 把本体再画一遍纯色剪影，再切 `bm_add` 画第二遍，最后恢复 `bm_normal`。没有渐入，一设就是 0.8。
- **实现**：给鹿的 Spine 节点挂一个 CanvasItem `ShaderMaterial`，用一次绘制近似 DR 的两遍：`c = mix(tex.rgb, fog, a); c += fog * a;`，alpha 保持 `tex.a`，其中 `fog = #004999`、`a = 0.8`。可以把 PR #12 `DanmakuOrangeSoulGameplay.FogMaterial()`（现在写死成黄色）改成带 `fog_color` / `fog_alpha` uniform 的通用版本来复用。如果 Spine 节点不吃 `Material`，退一步在鹿上方叠一份同步骨骼的剪影副本（建议）。不要用 `Modulate` 硬染，`Modulate` 只能乘，做不出加色那层亮蓝。
- `d=1` 起的白闪预警用同一个着色器，只把颜色换成白色（DR `fogcol = 16777215`，即 `c_white`）。

### 9. 图层

从下到上依次是：战斗场景（原版立绘、玩家）→ 战斗框（`DanmakuArena`）→ 鹿（搬过来的 Spine 本体加蓝色覆盖层）→ 特写压暗层 → 特写小框、魂、闪白、闪耀环、撞击特效 → Z 键提示。

- 鹿整个回合都压在战斗框上面（作者要求）。普通战斗框是 `ZIndex = 0`、挂在房间子节点末尾，鹿要盖过它，必须像 `DanmakuInkletActor` 那样临时搬节点，回合结束原样送回。
- 特写期间鹿和其它东西一起被压暗。DR 的 spotlight 也会把 Flowey 一起压暗。
- 撞击特效画在鹿的上面。

### 10. 时间轴总表

以慢动作触发为 T = 0。慢动作阶段只有鹿的位移按 0.022 倍走，表里的帧数都是真实时间。

| T（帧） | 事件 |
|---------|------|
| −30 ～ 0 | 鹿起手 30 帧（`Plow` 动画、横线 VFX），然后以 20 DR px/帧冲来 |
| 0 | 距离 ≤ 131 DR px，触发慢动作；关输入；`snd_noise` |
| 0 ～ 4 | 流速 1 → 0.022，鹿停在约 100 DR px 处 |
| 0 ～ 22 | 特写小框收拢，压暗 0 → 0.62 |
| 22 ～ 32 | 闪白 |
| 32 ～ 46 | 停顿 0.45 秒 |
| 46 ～ 56 | 逆时针转 90°，尖头朝右 |
| 56 ～ 70 | 停顿 14 帧 |
| 70 ～ 94 | 闪耀变橙；`snd_great_shine` 0.8 和 1.0；抖屏 |
| 94 | 进入橙魂教学态，可以蓄力；开始计“没按 Z”的时间（此时鹿离魂约 60 DR px） |
| 94 + 65 ≈ 159 | 仍没按 Z 就出现 Z 键提示 |
| 松开 Z 的那一帧 | 冲刺；流速回到 1；特写 6 帧淡掉；≤ 5 帧后撞上（第 5 节） |
| 不冲刺时约 231 | 鹿碰到魂，走被撞分支（第 7 节） |

撞开时，从撞上那一帧算起：顿帧 6 / 8 帧 → 击退约 13 帧，框同时展开 16 帧 → 鹿回位 30 帧 → 再过 15 帧结束回合，合计约 64～66 帧（约 2.2 秒）。

### 11. 素材与音效

**贴图**

| 用途 | 资源 | 状态 |
|------|------|------|
| 鹿本体与动画 | 原版 `CeremonialBeast` Spine（`idle_loop`、`plow`、`plow_end`、`hurt`） | 直接用原版，触发名 `Plow` / `PlowHit` / `EndPlow` |
| 鹿起手横线 | 原版 `NHorizontalLinesVfx`（`BFFFC880`） | 原版 |
| 红魂、白闪、闪耀环、压暗、Z 键 | 黄魂 CG 现有资源，`res://BBT_STR/images/ui/KeyZ.png` | 已有 |
| 橙心、蓄力环、残光、影子 | `BBT_STR/images/danmaku/soul/orange/`（`spr_orangeheart_white`、`spr_yheart_charge`、`spr_orangeheart_dash`、`spr_seth_shadow` 等） | PR #12 已有 |
| 撞击斩痕 | `spr_thrash_slash`（3 帧，32×96） | 要从 [`OrangeSoul/sprites/`](https://github.com/Bianbiantou/BBT_STR_docs/blob/main/OrangeSoul/sprites/README.md) 拷进 `images/danmaku/soul/orange/` |
| 撞击冲击波 | `spr_explosive_shockwave`（6 帧，45×45） | 同上，要拷 |
| 方块粒子 | `spr_whitepixel`（1×1），也可直接用已有的 `spr_pxwhite` | 可复用 |

**音效**（`BBT_STR/audios/sounds`）

| DR 音效 | 用在哪 | 状态 |
|---------|--------|------|
| `snd_noise` | 特写每一步 | 已有（main） |
| `snd_great_shine`（.ogg） | 闪耀 | 已有（main） |
| `snd_closet_impact`（.ogg） | 闪耀 | 已有（main） |
| `snd_chargeshot_charge` | 蓄力循环 | 已有（main） |
| `snd_explosion_mmx3` | 松开冲刺 | 已有（PR #12 分支） |
| `snd_swing` | 撞上第 0 帧 | 已有（main） |
| `snd_punchheavythunder` | 顿帧结束 | **缺**，需从 Ch5 `data.win` 导出；临时可用 `heavier_impact.wav` |
| `snd_parry_fast_nodelay` | 强撞顿帧结束 | **缺**；临时可用 `parry.wav` |
| `snd_punchmed` | 玩家被撞 | **缺**；临时可用 `hurt.wav` |
| `motor_swing_down` | 慢动作开始 | **缺**；临时只播 `snd_noise` |

原版 FMOD 事件：起手 `ceremonial_beast_plow`，回位 `ceremonial_beast_plow_end`（`event:/sfx/enemy/enemy_attacks/ceremonial_beast/…`）。

### 12. 待作者确认

1. DR 教学在闪耀后先把魂染成 `c_yellow`，要等第一次冲刺才变成白心乘 `c_orange`。这里按原话在闪耀时就变橙。
2. 转 90° 用的是黄魂 CG 的 10 帧；DR 教学用 25 帧 ease-out。要更像 DR 就改成 25 帧。
3. 压暗用黄魂 CG 的心形挖空（0.62）；DR 用的是圆形 spotlight（0.5，半径 640→50→45）。
4. Z 键提示从框右侧挪到了框上方，因为鹿从右边来。
5. 判定框大小（40×40 DR px）和贴在鹿的哪个部位，需要对着原版骨骼看一眼再定。
6. 伤害 `damagePerBullet` 是取基础 12，还是取当前意图显示的数字（含力量加成），要和其它敌人的约定保持一致。
7. 缺的 4 个音效是导出 DR 原件，还是长期用替代音。
8. 展开后的滚屏基速用 DR 教学首次冲刺的 −11，还是 PR #12 默认的 −16（这一回合只剩约 2 秒，差别不大）。

## 横冲直撞强化档（61,1–3）

- **61,1**：橙魂扁框，真身冲撞三次。
- **61,2**：开场召唤一个半透明分身，真身与分身交替冲撞四次。
- **61,3**：同样召唤一个分身，按真、分身、真、真、分身冲撞五次。每次分身冲撞结束时，从该位置的背后放出八颗四角星。星弹先向右飞，分成上下两路，画出横向的心形后继续向左。轨迹固定，和灵魂的位置无关。

分身出现时淡入。每次出手前，只有即将冲锋的一侧白闪并响铃。白闪在 8 逻辑帧内退完，白闪与起手共计 10 帧。回位后直接接下一次预警。拼刀成功给 6% TP。最后一冲后，尚在场的心形星弹会飞完再关框。

## `id=62` `d=0` — 野兽咆哮

采用橙魂，以四角星模板、吼叫声波和假拼刀特写组成一轮弹幕。哪一轮用这一档见「本场战斗全局设定」。

**四角星阶段**

- 中带由三块模板组成，从左到右的顺序每次随机。块与块之间的空隙相同，高度不变。示意（数字是模板中心，左右顺序会被打乱）：

```
|                        2(顺时针)               2(逆时针)                          [激发特写的距离]
|灵魂          1(顺)     1(逆)                                         3(上)         3(下)     [激发特写的距离]    仪式兽
|                                    2(逆时针)                                     [激发特写的距离]
```

- **时钟块**：一根顺时针、一根逆时针的 1 号时钟式，枢轴在水平中轴上。针长让外端那颗的中心正好落在贴顶、贴底的魂的中心上，针竖直时贴边也躲不过，只能从另一半圈过。名义内高上针长约 213 像素。起始角度让针在空闲滚屏下枢轴过魂时正好竖直朝上；冲刺改了滚屏速度，过魂时的角度就不一定了。
- **公转块**：三组 2 号公转式，圆心排成尖朝下的大三角。左上顺时针，右上逆时针，正下逆时针。每组半径、圆心间距、上下深度沿用旧版（半径是净空带半径的 1.3 × 1.2，左右两组相距 6.5 倍半径），角速度按半径放大补偿，圆变大并不转得更快。
- **传送带块**：一条向上、一条向下的 3 号传送带式。
- **间距**：块与块之间、时钟块里两根针之间、传送带块里两条之间，都留一根针长（约 213 像素）的空当。量的是扫过范围的外缘，不是中心距。
- 中带水平滚屏与公转、时针的角速度都乘 0.88 放缓；传送带只慢水平，竖直速度不变。
- 第一块的左缘是回卷结束锚：倒带越过这里时回合结束。最后一块的右缘再往前 0.42 个外宽是鹿的接触点。
- 玩家接触中带或边框四角星受到 12 点伤害。上下边框星现在是真实弹幕，沿框边跟随假镜头滚动，回卷时一起反向，越出一端后从另一端接回；每帧按当前框高定位，尺寸变化也贴着上下边。边框星同样不可擦、不可消。
- **擦弹反馈**：取消整场强制显示擦弹环；反馈只由实际接触触发并在离开后淡出。本招中带和边框星的擦弹值均为 0，不提供全图擦弹或 TP。

**吼叫与假拼刀特写**

- 吼叫声波紧贴仪式兽，与本体保持同层，不出现脱节。
- 假拼刀时进入橙魂特写，隐藏宽战斗框，保留长条框，背景保持不透明纯黑。
- 三层声波浪依次经过，每层都把灵魂轻轻向左推一点，形成连续受压的演出。吼叫和特写本身不扣血。

**结束结算**
弹幕结束后施加 1 层眩晕，不再额外结算一次攻击伤害。

## `id=62` `d=1` — 野兽咆哮（敲钟）

- **战斗框**：864 × 576 的封闭框（1080 × 720 的 80%），四边都有框边，不滚屏、没有灰杆。在默认居中位置上再下移 48 像素，底部停在手牌区之上，放不下就收到贴着手牌。开框前就请求这个尺寸和下移，出场动画里就是对的。
- **橙魂**：出生在框的几何中心，默认向右飞。这是橙魂的「自由飞行」：速度仍是 `_base + _additional`（空闲 −5 DR/逻辑帧，约 300 屏幕像素/秒），蓄力拖慢、冲刺前推都照旧，只是落在心的 X 上而不是世界上。上下照常移动。心顶到左右框边就自动掉头，不顿帧。
- **开局无敌**：进场给灵魂 0.5 秒。框心的时钟式枢轴星会压在出生点上，这半秒用来飞出去。橙魂受击无敌上限是 0.8 秒，这次更短，不会被截掉。
- **钟**：贴左右内沿，不再放在三等分点。钟心离内框边是「框边星边长 + 钟的一半 + 36」，864 外宽时两口钟中心大约相距 592 像素。上下匀速往返（110 像素/秒），左钟先向上，右钟先向下，到框边星的内侧折返。贴图 `images/danmaku/bullet/ceremonial-beast/bell_frames/bell_left|bell_right/*_00..19.png`，画成 96 像素见方，判定取中间 70%。钟是可冲撞物件，叠和鹿同一套 DR 式蓝雾，所以看起来是浅蓝色的。钟不伤人。
- **敲钟**：蓄力冲撞（`IsDashing`）碰到钟才算敲，普通飞过去只是穿过。敲到时播 20 帧摆动（30 帧/秒）和对应一侧的钟声（`audios/sounds/bell_left.wav` / `bell_right.wav`），并在钟心放一圈和野兽咆哮相同的眩晕波纹（`vfx/vfx_scream`）。波纹留在敲中的位置，不跟着钟继续滑。心的前进方向翻转，并顿帧 4 个逻辑帧。魂离开过这口钟才能再敲。
- **撞击接口**：翻转和顿帧走 `DanmakuOrangeSoulGameplay.ReverseFlight(hitstopFrames)`：打断冲刺，前进方向、空闲速度和尖头一起翻过来，再调 `BeginHitstop(frames)`。顿帧到点自己松开，心、蓄力和读 `IsFrozen` 的东西（四角星、钟）一起停。滚屏模式下翻的是世界滚动方向。以后别的撞击也走这两个接口。
- **框边星**：四条内框边排满固定四角星，显示 40 像素、判定 30 像素，相邻判定之间留 10 像素。星心离框边 20 像素，判定碰得到贴边的魂。接触打 12。不可消。
- **中心**：每次开场在三种模板里随机抽一种，方向也随机。1 号是一根针长 176 像素的时钟式，枢轴在框心。2 号是半径 120 像素的公转式。3 号是正中一列传送带，出生时缝对准灵魂。框缩小后星阵按同样的 80% 收过，扫过范围仍停在两口钟之间，碰不到钟。星不可消，接触打 12。
- **时长**：14 秒（顿帧不计时），之后停 0.2 秒结束。结算和 `d=0` 相同，施加 1 层眩晕。
- 鹿不进框，也不抬层。

## `id=63` `d=0` — 踩踏

代码：`DanmakuCeremonialBeastStompPattern`，碎石是 `DanmakuCeremonialBeastRubbleBullet`，扬尘和撞碎粒子是 `DanmakuCeremonialBeastRubbleFx`。

- **战斗框**：普通的橙魂滚动长条框（全屏宽，下移 120）。空闲滚屏放慢到 −8 DR/逻辑帧（约 480 屏幕像素/秒），原来的 −16 太快，碎石列一闪就过。可玩区开裁剪，框外的碎石不画。
- **鹿**：开框前就抬到框上（和 `id=62` `d=0` 同一个层级），开场时站到框顶边正中，脚压进框边 6 像素，真的站在框上面。框上方放不下时按比例缩小（最小 0.45 倍）。鹿离魂再近也不叠蓝雾，这一招冲不到它。
- **踩踏**：鹿原地播原版的 `Attack` 动画并放原版攻击音效，0.5 秒后算落脚：屏幕中震，生成一批碎石列。开场 0.5 秒踩第一下，一共踩 4 次。两次踩踏的间隔等于「这一批列数 × 列距 ÷ 空闲滚屏速度」（至少 1.4 秒），所以下一批的第一列刚好接在上一批最后一列后面。
- **附着星**：两档都在上下框边使用与 `id=62 d=0` 相同的大小错落四角星。沿框边随滚屏循环，尺寸变化时重新贴边；接触打踩踏伤害，不可擦、不可消，顿帧时一起停。
- **碎石列的位置**：从灵魂中心往前 420 像素排第一列，之后按列距 330 像素一直排到框右缘前 30 像素。1920 宽的屏幕一次大约 3 列。
- **碎石列的样子**：贴图仍用原版四帧碎石，单块 44 像素，判定高 54 像素。列内每块石头独立运动，间距随各自的抛物线变化。
- **被震出的表现**：落脚时框边喷小碎屑和贴边扬尘，每块出土或脱落时再补一小股碎屑。每块按自身初速、重力（2600 的 0.88～1.12 倍）和旋转独立运动，判定跟着实际轨迹走。落下列首块触到框底时播放一次震动和声音，石块继续下落。粒子跟随滚屏，顿帧时一起停。
- **升起列**：第一块先从框底露出 10 像素预告，其余石头埋在地表附近。滚到离魂 380 像素内时，高处的石头先以较大冲量弹出。各块在约 0.6～0.7 秒到达不同顶点，随即继续沿抛物线下落，直到落出战斗框。相邻顶点的参考间距按框高均分，最多 68 像素。
- **落下列**：一块先从框顶露出 10 像素，预告至少 0.35 秒。按当前滚屏速度估算，距离灵魂约 0.75 秒时开始逐块释放，冲刺中的估算速度以空闲滚屏速度为上限。每隔 0.08 秒松脱一块，以向下 100～210 像素/秒的初速持续下落，穿过框底后移除。生成时离魂至少 600 像素的列有 35% 概率从框顶下落。
- **蓝石**：每列连续 4 块叠可冲撞的蓝雾（和钟同一套材质），位置在这一列里随机，聚成一截口，不撒满整列。冲刺（`IsDashing`）中碰到就击碎：从撞点沿冲刺方向喷出 22 块 3～9 像素的小碎片和少量拉长的尘雾，形成侧向冲击锥；方向集中在冲击轴附近，中心碎片更快，外缘更慢，随后自转、减速并受重力下坠，不再用原版向上均匀散开的整套 `vfx_rock_shatter`。播放 `snd_knight_boxbreak`，魂直接穿过去，顿 2 个逻辑帧，不掉头。冲刺中碰蓝石不扣血；不冲刺时蓝石和普通碎石一样伤人。
- **伤害**：碎石接触打踩踏伤害（9，DeadlyEnemies 11）。每块碎石对同一个玩家只结算一次。
- **结束**：踩完 4 次并等最后一批碎石清场后，停 0.35 秒结束。没有额外结算。

## `id=63` `d≥1` — 踩踏（强化档）

- 踩 6 次。
- 列距缩到 270 像素。
- 每列只有连续 3 块蓝石。
- 其余和 `d=0` 相同。

## `id=64` `d=0` — 碾碎

代码：`DanmakuCeremonialBeastCrushPattern`。

- **战斗框**：720 × 456 的封闭框，四边都有框边，不滚屏、没有灰杆。开场底边停在手牌区上方 160 像素，这段空留给灵魂把底边往下踹；顶边不低于屏幕。可玩区开裁剪。鹿把框顶往下压时底边不动；灵魂撞底时框顶不动、底边往下移。改高度之后要重写控件尺寸，否则 Godot 会把高度长在错误的那一边。
- **底边**：框底边画成蓝色（可冲撞的意思）。
- **橙魂（俯冲锁高）**：入场即朝下，画出的底边悬停在框底上方 48 像素，左右键横移，上下键不起作用。俯冲速度仍随蓄力增加，松手时额外保存原始蓄力比例（补偿轻蓄力之前的 0～1）。撞底先把比例放入命中队列，再打断冲刺、顿 3 个逻辑帧；招式逐次通过 `TryTakeDiveFloorHit(out charge01)` 读取，按蓄力决定撞开距离。每帧向悬停位置收回 10 像素，框底被踹下去时悬停高度一起下移。
- **鹿**：和 `id=63` 一样站在框顶正中，框顶压下来它跟着往下走。踩踏动画加速到 2.16 倍，较之前节奏加快 20%。不叠蓝雾。
- **踩踏**：节奏加快 20%：开场约 0.417 秒起每 0.375 秒踩一下，每一下放原版攻击音效，约 0.208 秒后落脚：屏幕轻震，框顶往下压 46 像素（约 0.11 秒压到），再从框顶掉 1 块随机碎石（35% 的机会多掉 1 块）。开场缝大约 300 像素，不撞底的话六七脚就压到人。
- **框顶的星**：与 `id=62 d=0` 共用大小错落的附着四角星设计，只贴顶边，不给底边贴星。封闭框不继承横向滚屏，框顶下压时按当前边沿跟随。接触打碾碎伤害，不可擦、不可消；底边保留蓝色可冲撞边。
- **撞底**：底边下移距离与松手时的原始蓄力比例线性挂钩：`16 + 48 × charge01` 像素，轻点约 16、半蓄力 40、满蓄力 64。不超过开场高度，框顶不动；底边走到手牌区或屏幕外仍可继续撞击。播放 `snd_impact` 和轻震，撞点用新的小碎片冲击锥向框内反喷，强蓄力喷得更远。粒子属于封闭框，不继承横向滚屏速度；框顶下压时会补偿坐标原点变化。
- **不再碾**：可玩区只剩 40 像素（画出的灵魂那么高）时，鹿不再起脚。底边被踹开、框又高过这条线之后继续碾。
- **碎石**：从框顶随机位置掉落（初速约 80，重力 1500 像素/秒²），单块 40 像素、判定 70%，各自旋转翻滚。脱落时喷小碎屑和扬尘，落到框底用 `DanmakuCeremonialBeastRubbleFx` 的小碎片、重力回弹和扬尘碎掉，完全替换旧的 `vfx_rock_shatter` 场景。接触打碾碎伤害，不可击碎。
- **伤害**：星和碎石都打碾碎伤害（11，DeadlyEnemies 13）。
- **时长**：踩 7 秒。11 秒时两边一起把框顶和框底推出屏幕。等场上碎石落完（最多再等 2 秒），停 0.35 秒结束。
- **入场朝向**：尖头从飞入第一帧就是朝下。内置心图默认朝右，俯冲锁高在开框前就把这张图转到朝下，橙魂绘制接上时不再闪一帧朝右。
- **结束结算**：照原版给鹿加力量，3 层（DeadlyEnemies 4 层）。前缀替换了整个 `CrushMove`，这一下在补丁里补。


## `id=64` `d≥1` — 碾碎（强化档）

- 每一下多压 20%（55.2 像素）。踩踏间隔不变。
- 每一下掉 2 块碎石（35% 的机会多掉 1 块）。
- 其余和 `d=0` 相同。

## 本场战斗全局设定

**可冲撞物件的蓝色图层**

- 可冲撞的物件都像 DR 一样叠蓝色图层（`#004999`，alpha 0.8）。目前是 `id=62` `d=1` 的钟、`id=63` 的蓝石，`id=64` 的框底边画成蓝色。
- 仪式兽的真身和假身只在离魂三次冲撞距离以内才变蓝。规则和代码见 `id=61` `d=0` 的第 8 节。`id=63`、`id=64` 例外：鹿站在框外冲不到，不叠蓝雾。

**难度指定**

本场战斗的 `d` 在设计时就排好了，和强化、力量都不挂钩。每只仪式兽各记各的，存在 `CeremonialBeastDanmakuPatches` 的计数表里，战斗结束就扔掉。

- **横冲直撞（61）**：第几次横冲直撞（从 0 数）取 `0, 1, 2, 3, 2, 3, …`。
- **野兽咆哮 → 踩踏 → 碾碎（62, 63, 64）**：三招算一轮。每次野兽咆哮开一轮，踩踏、碾碎沿用这一轮。

| 轮次 | 62 | 63 | 64 |
|------|----|----|----|
| 0 | 0 | 0 | 0 |
| 1 | 1 | 1 | 1 |
| 2、4、6 … | 0 | 1 | 0 |
| 3、5、7 … | 1 | 0 | 1 |

- 公式：轮次 0 全是 0，轮次 1 全是 1；之后 `odd = cycle % 2`，62 和 64 取 `odd`，63 取 `1 − odd`。
- 击晕前不会出现 62～64；第一次野兽咆哮是轮次 0。
- 调试面板的 dm 强制难度仍然优先，只顶替这一次；被顶替的那一招照样占一个计数。
- 某一档还没注册时按 `ComputeEffectiveDifficulty` 退到已有的最高档；`id` 没注册就走原版招式。61～64 都已注册，按上表取档。
