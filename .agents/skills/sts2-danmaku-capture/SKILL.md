---
name: sts2-danmaku-capture
description: 在 Windows 上录制杀戮尖塔 2 的 Slay the Rune（BBT_STR）弹幕回合。支持多尼斯异鸟蓝魂真人操作、分房保存与自动出片，也用于指定遭遇、弹幕编号、按键路线、完美格挡和 1080p60 纯净录屏请求。
---

# 弹幕实机录制

在弹幕制作的交付阶段主动选用这套流程。只做设计讨论、排查源码或用户明确不需要录像时跳过。以用户指定的阵容、分支、回合和内容为准。

## 开拍前

- 从目标项目的 `tests/Live/Program.cs`、遭遇定义和弹幕注册表确定 `fight` ID、意图顺序和需要的回合数。优先录实际战斗循环。指定某一招时才用 `--dm`，区分预览和自然出招。
- 检查游戏 `mods/BBT_STR` 中的 DLL、PCK 和素材确实对应本次要审的版本。刚改过代码或素材，先按项目流程编译部署，核对部署结果。单独要求录像时直接用已安装版本。录制器只在独立游戏副本的 mods 目录编译，别把它安装到玩家使用的游戏。
- 将 `$skill` 设为本文件的所在目录。示例从项目根目录使用仓库内的脚本。可将环境变量 `STS2_GAME` 设为已部署模组的游戏目录。用可写的**新目录**接收成片，保留以前的版本。

```powershell
$skill = Join-Path $PWD '.agents/skills/sts2-danmaku-capture'
if (!(Test-Path -LiteralPath $skill)) { $skill = Join-Path $HOME '.codex/skills/sts2-danmaku-capture' }
$record = Join-Path $skill 'scripts/capture.py'
python $record --check
```

若依赖缺失、游戏不在默认位置、需要输入路线或重录，读 [录制与排错](references/recording.md)。预检通过后继续执行，不停在计划或命令示例。

## 录制

多尼斯异鸟需要玩家亲自操作或重录房间时，双击技能目录下的 `Byrdonis.cmd`，详见[真人录制](references/recording.md#多尼斯异鸟真人录制)。已有保存路线时可用 `python "$skill/scripts/byrdonis.py" --render` 从同一项目导出。使用同一份 `--game` 和 `--out`。也可将带有同目录 `version.json` 的 `route.json` 交给 `capture.py --encounter BYRDONIS_ELITE --inputs`，工具会识别蓝魂动作步并核对版本。

普通遭遇可先试拍一回合，检查画面并按动作调整按键。下面两个例子只运行与任务匹配的一个，替换输出目录和遭遇参数。

```powershell
python $record --encounter BOWLBUGS_NORMAL --turns 1 --out D:/modding/captures/bowl-review-01
python $record --encounter THE_KIN_BOSS --turns 12 --perfect 132 --out D:/modding/captures/kin-01
```

- 其他敌人默认不按键。根据初拍画面和招式脚本编写 `--inputs`，复测到动作能看清、该展示的分支都出现。审查受击时保留真实结果。宣传用片优先无伤，路线成熟后加 `--no-hit`。不要靠锁血、改伤害、跳过招式凑结果。
- 只有 The Kin 内置自动路线。包含第 4 回合选左击掌、第 8 回合选右截镖、红魂走位和抵盾前约 3.5 个逻辑帧转盾。132 是该版普通三人阵容首轮十二回合的检查值，变更出招或减员后重新核算。
- 镜头按实际渲染逐帧录，保留开框、魂飞行、撞击顿帧、折框、收势和回飞。回飞后保留 4 帧心形轮廓的收势，剪掉玩家出牌和等待。默认使用原生 1920×1080、恒定 60 FPS，保留正常战斗 HUD，隐藏测试提示。章节只写进 MP4，不给画面加文案、遮罩、水印或音乐。

## 验收和交付

1. 等待进程结束。读 `report.json`，核对版本哈希、章节、回合血量、脚本输入、`hit_events` 与音效覆盖。预览可能发生零伤害命中，血量不变也要看判定。工具自动检查连续帧时间、章节关键帧、解码、音频峰值、两版视频画面校验。失败要查明原因并修复重录，部分产物要说明缺项。
2. 查看 `review.jpg`，每行是一个回合的首、中、尾帧。另看关键动作和切点附近的连续帧，尤其是预告、出招、接触、反馈、复位。有声片听一段密集交锋及一次关键落点。检查遮挡、弹窗、闪切、动作被截断、错音或削波。不能只看文件属性。
3. 只要无声片时使用 `--silent`，交付这一个文件。默认给用户两个本地 MP4 链接，先带战斗音效版，再无声剪辑版。简述时长、规格、回合和实测结果，说明自动操作、强制预览、受击及音效缺项。音效按本次触发帧离线同步，未采集系统音频。固定步长录像用于审查演出，不能证明真人难度、实际帧率或联机延迟。
4. 仅交付本地文件。除非用户另行授权，不上传宣传片、不发布、不把录屏、存档、游戏资源或二进制纳入代码提交。
