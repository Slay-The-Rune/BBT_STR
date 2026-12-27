# 录制与排错

## 本机入口

在 PowerShell 使用 64 位 Python 3.11+、.NET SDK 9+、当前 Windows 游戏和已安装的 BBT_STR。独立版只复制 BBT_STR。录制仍声明 RitsuLib 依赖的旧版时，游戏的 mods 目录中应有且只有一份 RitsuLib。可用 `--game` 或 `STS2_GAME` 指定。FFmpeg 可用 `--ffmpeg`、`STS2_FFMPEG`、PATH、Codex 用户目录下的 `tools/sts2-danmaku-capture/ffmpeg.exe` 或 Python 的 `imageio-ffmpeg`。需要支持 libx264、libx264rgb、AAC、ebur128、alimiter 的现代构建。

本机若已通过 `--check`，无需重装工具。新机器缺 Python 依赖时，可在工作目录外建专用虚拟环境，用该环境的 Python 执行后续命令。

```powershell
$venv = Join-Path $HOME '.codex/tools/sts2-capture-env'
python -m venv $venv
$python = Join-Path $venv 'Scripts/python.exe'
& $python -m pip install numpy imageio-ffmpeg
& $python $record --check
```

克隆仓库时可直接从 `.agents/skills/sts2-danmaku-capture` 使用。安装到用户级时把整个技能目录复制到 `$CODEX_HOME/skills` 或默认的 `$HOME/.codex/skills`，不要覆盖有本地修改的同名技能。

## 多尼斯异鸟真人录制

双击技能目录下的 `Byrdonis.cmd`。默认使用已安装的 BBT_STR 和用户目录下的 `Videos/Byrdonis`。也可在技能目录执行以下命令，录入和导出使用相同的目录。

```powershell
python scripts/byrdonis.py --game $env:STS2_GAME --out "$HOME/Videos/Byrdonis"
python scripts/byrdonis.py --game $env:STS2_GAME --out "$HOME/Videos/Byrdonis" --render
```

使用支持 BQ 五房的版本。每次启动都在临时游戏副本的 mods 下编译录制探针，隔离账户、存档与设置。按 Steam、离线的顺序查找弹幕设置，每组优先使用最近修改的文件。仅导入四方向、跳跃、冲刺和抓墙绑定。可用 `--controls` 指定本机 danmaku_settings.json。找不到文件时用模组默认值。F5–F9、Tab 和主键盘数字 1–5 留给录制器，请避开冲突的自定义绑定。

1. 在游戏窗口顶部选房。默认选第一间未录制的房间。按 F5 开始，前面已录好的房间自动回放，目标房间交回操作。等待时不用出牌。Tab 切换半速练习，影片始终正常速度。
2. 录制中按 F6 重试本房。先前尝试作废，重建本房的机关、入口与拾取状态。进入最终演出、死亡、重新选择已经过去的回合时可能重启隔离游戏，自动回放此前的操作。
3. 通过出口后按 F8 检查本房，F6 重录，F7 确认并选中下一房，再按 F5 继续。主键盘 1–5 选择已保存的房间重录。新路线可能改变后续入口，确认替换时旧路线整份放入同目录的 `history`，之后的房间需要重新录制。
4. 确认页按 F9 会保存本房并出片，选房页按 F9 导出已保存的连续房间。每次在新的 `影片` 子目录生成带战斗音效版、无声版、核对图、报告和路线。仅需无声版可传 `--silent`。录入时静音，无需同时运行视频编码器。

`路线` 按游戏程序集、模组 DLL 和 PCK 校验值区分版本。每个 `route.json` 保存实际移动步的七个动作位（左、右、上、下、跳、冲、抓）、房间内碰撞中心、受击时机、结束生命和半速标记。临时退出前按 F7 保存。恢复归档时关闭录制器，在同一版本下先备份当前路线，再将对应历史文件复制为 `route.json`。

导出从 A 房开始自然出招，单人固定 60 Hz，同一种子初始化异鸟巡逻，每步比较坐标并逐房核对出口、受击与生命。发现漂移停止导出，查看报错中的房间并从该房重录。固定帧回放不代表联机或任意帧率下的结果。操作路线、成片和本机键位只留在本地。

要让 Agent 对单次影片的路线再次出片，保留同目录的 `version.json`，用 `python scripts/capture.py --encounter BYRDONIS_ELITE --inputs ./route.json --out ./new-film`。回合数从路线读取，使用隔离副本的默认键帽，原始动作不受键位影响。兼容 `--no-hit`。常规 `turn/frame/keys` 脚本仍按原语义执行。

## 决定录什么

- `--turns N` 是从第一个出牌回合开始推进的数目。每次只结束回合，避免出牌改变敌方阵容。默认普通遭遇为 1，The Kin 为 12。确知第 2、5 轮没有弹幕，可加 `--skip-empty 2,5`，它只声明预期空回合，不能剪掉实际拍到的回合。缺少预期画面会报错。
- `--seed 20261121` 给游戏的 fight 命令指定遭遇随机种子。整局初始种子、装饰性粒子等仍可能不同。复拍保留相同安装版本、阵容、种子和输入记录。
- `--dm 0,1 --difficulty 0` 表示第一回合自然出招，第二回合消费 1 号弹幕的第 0 档。编号和档位查 `Combat/DanmakuPatternRegistry.cs` 及相应注册方法。一组编号共用一个档位，默认 1。没有该档、没有消费、与遭遇不匹配时应修正录制方案。不同遭遇需要对应怪物和开框逻辑，不能假定任意组合成立。
- `--titles titles.txt` 接受 UTF-8 文本，每个玩家回合一行，含声明的空回合。只有实际拍到的回合生成章节。默认 Kin 使用原章节名，其他用回合号。
- `--silent` 仅导出无声 MP4。通常一次运行同时交付有声与无声，无需再录一遍。

## 脚本走位

`--inputs route.json` 使用相对于本回合第一个入镜画面的帧号。回合从 1 开始，帧号从 0 开始。60 个渲染帧为 1 秒。每条记录给出完整按住的键，按 `turn,frame` 递增，松键用空数组。每回合重新起算。支持 `Left Right Up Down Z X Shift`，实际动作取决于游戏的按键映射。例子仅演示输入格式。

```json
[
  {"turn":1,"frame":64,"keys":["Right"]},
  {"turn":1,"frame":76,"keys":[]},
  {"turn":1,"frame":96,"keys":["Left","Up"]},
  {"turn":1,"frame":110,"keys":[]}
]
```

```powershell
python $record --encounter BOWLBUGS_NORMAL --turns 1 --inputs ./route.json --out D:/modding/captures/bowl-route-02
```

- 无按键的首拍可用于观察，不当作自动通关。用 `report.json` 的 `hit_events`、`hp_changes`、章节起始帧和画面定位碰撞。按键须在弹幕输入已可用时生效，给转盾、加速度和移动距离留时间。开场帧、结尾帧也计入片段，不能简单把招式的逻辑帧乘二。回合内按键脚本只在列出的回合取代 Kin 自动操作，未列出的回合沿用 `--auto kin` 或 `--auto none`。未执行的输入会报错。
- `--no-hit` 同时核对 `DanmakuDeathSource.BeginDanmakuDamage` 记录的命中结算、生命下降和 Kin 漏挡。`hit_events` 的 `turn` 和 `frame` 可定位零伤害命中。绕开公共结算入口的特殊招式还需看实际画面和专属判定。超过现有按键能力的敌人，在技能的工作副本中参考 `scripts/probe/Program.cs.txt` 的 `DriveKin` 添加该敌人的输入控制，勿篡改碰撞、血量和敌方演出。主游戏不需要加载录制器。
- `--perfect N` 要求有 N 次 Kin 接触且每次都获得游戏的完美判定，同时要求无伤。固定录制时钟让灵魂和转盾沿用模组 1/60 秒的步长，磁盘回读慢时不会让红魂多走。该模式仅用于录制。

## 技术检查

以 `$take` 指向本次新输出目录。可按秒取样一小段，下面的示例只生成检视图，不修改成片。

```powershell
$clip = Get-ChildItem -LiteralPath $take -Filter '*.mp4' | Select-Object -First 1
$ff = Join-Path $HOME '.codex/tools/sts2-danmaku-capture/ffmpeg.exe'
& $ff -v error -ss 2 -i $clip.FullName -vf "fps=8,scale=640:360,tile=2x4" -frames:v 1 -q:v 2 (Join-Path $take 'detail.jpg')
```

- `--driver gl` 是默认路径。黑屏或渲染后端问题先用一轮 `--driver d3d12` 或 `--driver vulkan` 对照。录制必须有图形设备。不要用无窗口渲染器、屏幕截图插帧或修改原窗口来凑帧率。
- 过程使用隐藏窗口、禁用 Steam 的本机单人副本和独立 APPDATA。默认临时目录在 `D:/modding/tmp`（不存在则用系统临时目录），可用 `--work-root` 更改。为游戏副本和无损中间文件留足空间，12 回合建议预留约 7 GB。完成后自动清理本次临时副本，排错才加 `--keep-work`，记录打印出的随机路径。只清理自己创建并核实过的目录。
- 如果卡住，查看 `game.log` 的最后一个 `QA player turn` 与 `FILM`，以及 `encoder.log`。启动问题核对模组依赖、兼容的游戏版本及首次教程。确认在正常推进时才按需提高 `--timeout`（秒）。不要关掉用户的游戏。若模组内部接口变化，检查日志中的方法名并修订技能副本。
- `scripts/sfx.py` 仅重放入镜帧触发的受支持敌方攻击音效及审核过的模组单次音效。每帧 800 个 48 kHz 双声道采样，先扣除 FMOD 预载时间，再限制峰值。查报告中的 `sfx.skipped`，出牌、菜单等框外事件应排除。若关键动作无声，核对调用链和本地音效类型，再补受支持的战斗事件。持续循环、第三方音频和未监测的调用不会自动收录。不要把音乐目录或全部音频加入列表。音效渲染失败时检查无声片并说明缺项，不把无声片当作双版本完成。
- `review.jpg`、`report.json` 留给审查，不能把报告中的 `controls=none` 解读为真人操作。用户要求宣传素材也只意味着在本地交付可剪辑的文件。
