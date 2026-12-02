# 纯逻辑回归

安装 .NET 9 SDK 后，在仓库根目录的 PowerShell 运行：

```powershell
powershell -NoProfile -File ./tests/run.ps1
```

这些入口引用仓库中的生产源码。游戏接口使用替身。Room 通过 NuGet 引用 GodotSharp 的数学类型。运行回归无需安装游戏或 Godot 编辑器。

- `Combat` 检查并行开关框和阶段持有的开场配置，覆盖首个进入者选定共享布局、开场与运行中取消、旧招式及尾弹延迟退出、下一阶段与下一战恢复默认尺寸和魂模式；同时检查缩小同步、全队回合结算和 CD 百吉饼发放。
  PR73-05 的招式回归直接编译生产 Plow/Cry/Mawler runner、PlowSession 和 Corridor；两个红魂教学在变橙前并行进入，检查加入者正常推进及清除慢动作。Mawler 检查实际初始化后选定布局、魂位置和 bounds 不变。Cry 检查实际特写 finally 迟于后继 BeginSimulation 时不恢复共享节点，且独占演出仍释放；另检查正常清理与同阶段模拟换代。Godot 节点、渲染、输入和游戏服务仍为替身，不代表实机验证。
- `Hits` 检查权威命中、联机队列和弹体去重。
- `Save` 检查探寻事件状态和暂停保存。
- `Seek` 检查营地探寻奖励、失败重试、重复领取和联机发放。
- `Room` 检查蔚蓝房间进度和仪式兽采样后的碰撞。

传入游戏目录时，同一入口还会核对敌人回合和暂停菜单接口，并用原版序列化器检查位置、时停、命中和缩小消息。可指定精确游戏版本。

```powershell
powershell -NoProfile -File ./tests/run.ps1 -Sts2Path '<游戏安装目录>' -Sts2ExpectedVersion 0.114.0
```

原版升级时，用实际安装版本运行上述检查，验证敌人回合状态机的敌人快照、出招和校验收尾位置，再跑双端 `Combat`。三个位置必须全部匹配才启用补丁。纯逻辑回归覆盖回调顺序、并行出招和战斗取消，双端回归核对原版校验及发牌。

## Windows 游戏双端回归

联机回归以全员在线为前提，按[联机审查规则](../docs/code-review.md)选择用例。

使用 PowerShell 7、完整游戏安装、对应源码导出的模组 PCK 和 RitsuLib 目录。输出目录须尚未创建，至少预留一份游戏所需的磁盘空间。原版 LAN 主机使用 UDP 33771，每次只运行一组。

~~~powershell
pwsh -NoProfile -File ./tests/run-live.ps1 -Sts2Path '<游戏安装目录>' -ModPck '<BBT_STR.pck>' -RitsuLibPath '<STS2-RitsuLib 安装目录>' -WorkDirectory '<新的输出目录>'
~~~

- 默认 `Combat` 场景覆盖方柱构装体、史莱姆、红宝石劫掠者、缩小甲虫、飞蝇菌子和全灭投票。两端在同一份游戏副本上运行，用各自独立的测试存档。史莱姆每个敌人回合须共用一次开框，脚本比较双端每轮玩家血量和原版校验值。
- `-Scenario Beast -Windowed` 运行仪式兽横冲直撞教学及强化循环，核对每次白闪、冲锋、心形星弹和双端结算，并记录弹幕阶段的帧时间。默认无窗口模式也会检查 Godot 节点的雾材质、父节点和绘制层级恢复。
- `-Scenario Pause` 从主机的原版暂停菜单保存并退出，验证返回主菜单。
- `-Scenario Bagel` 让主客机设置不同的全局音量，两次调用同一场战斗的 CD 百吉饼战后钩子，核对两端只发一次金币。

日志和 `build.json` 记录测试结果、游戏版本、源码提交及 DLL 和 PCK 的哈希。使用 `-Windowed` 可以检查画面。历史存档和其他模组的组合需要另行验收。

## 联机版本

1.0.4 更新了发射点和弹体编号。原版房间按影响玩法的模组版本核对双方，进同一房间的玩家须使用相同版本，验收时也须用同一份 DLL 和 PCK。
