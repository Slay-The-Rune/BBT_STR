# 纯逻辑回归

安装 .NET 9 SDK 后，在仓库根目录的 PowerShell 运行：

```powershell
powershell -NoProfile -File ./tests/run.ps1
```

这些入口引用仓库中的生产源码。游戏接口使用替身。Room 通过 NuGet 引用 GodotSharp 的数学类型。运行回归无需安装游戏或 Godot 编辑器。

- `Combat` 检查并行开关框、旧战斗取消、尾弹引用、缩小同步和回合结算顺序。
- `Hits` 检查权威命中、联机队列和弹体去重。
- `Save` 检查探寻事件状态和暂停保存。
- `Seek` 检查营地探寻奖励、失败重试、重复领取和联机发放。
- `Room` 检查蔚蓝房间进度和仪式兽采样后的碰撞。

传入游戏安装目录时，同一入口还会用原版序列化器跑位置、时停、命中和缩小的往返检查，并构建用于检查的模组 DLL。

```powershell
powershell -NoProfile -File ./tests/run.ps1 -Sts2Path '<游戏安装目录>'
```

房间节点、画面表现、实际网络传输和游戏存档集成需要在游戏中验证。
