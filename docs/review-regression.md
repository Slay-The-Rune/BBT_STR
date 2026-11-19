# 审查修复的构建和验收

## 构建与回归

使用 .NET 9 SDK、Slay the Spire 2 0.113.0 或以上版本，以及对应游戏版本的 RitsuLib 0.6.11。联机时两端使用同一份 BBT_STR 1.0.4 构建和资源包。

```sh
dotnet build BBT_STR.csproj -c Release "-p:Sts2Path=<游戏安装目录>" -p:ExpectedSts2Version=0.113.0 -p:DeployModOnBuild=false
dotnet run --project tests/BBT_STR.Regression/BBT_STR.Regression.csproj -c Release "-p:Sts2Path=<游戏安装目录>"
```

构建从游戏的 `release_info.json` 读取版本与提交号，核对清单下限和引用程序集。省略 `ExpectedSts2Version` 时检查下限及提交号。回归程序使用游戏的包序列化器，覆盖宽框坐标、两轴互换检测、30/60/144 FPS 的发送间隔、弹体身份、已知命中等待、迟到结算和重复命中。

## 工坊内容

普通构建默认把 DLL、清单及松散音频复制到游戏的模组目录。工坊内容使用通过游戏内资源检查的 `BBT_STR.pck`，并记录该文件的 SHA-256。用 Python 3.11 或以上版本准备两份内容目录。

```sh
python tools/prepare_workshop.py prepare --source "<游戏 mods/BBT_STR>" --pck "<验证过的 BBT_STR.pck>" --pck-sha256 "<验证记录中的 SHA-256>" --destination "<steam_str>" --destination "<ModUploader/BBT_STR/content>"
python tools/prepare_workshop.py verify --source "<游戏 mods/BBT_STR>" --pck "<验证过的 BBT_STR.pck>" --pck-sha256 "<验证记录中的 SHA-256>" --destination "<steam_str>" --destination "<ModUploader/BBT_STR/content>"
```

上传前执行 `verify`。它比较两个目标目录中每个文件的 SHA-256，并检查缺失和额外文件。 `prepare` 会备份已有目标内容。

## 游戏内验收

- 在最低支持版本和计划发布版本分别启动、开战、暂停和读档。测试普通暂停退出、苔藓存档写入失败与重试，以及鸟怪房间退出。核对苔藓保存成功后能读回蛋树状态。
- 双端使用不同帧率，覆盖同场多怪、关框时迟到命中、连续两次缩小、同时触发时停，以及全灭投票时未投玩家或唯一投票者断线。逐端记录 HP、状态、回合同步校验和。
- 开框间隔和魂出现期间分别卸载房间或切换地图，检查旧演出结束后下一场能正常输入。复跑黏液分裂、探索房间进出和构装体强化激光。
