# 拳击构装体姿势预览

使用 Godot 4.5.1 .NET、仓库的 Spine 扩展、已安装游戏的资源包和本分支导出的模组包。预览单独创建角色，只读取游戏里的骨架、待机轨道和身体贴图。双手由着色器绘制。预览不会载入玩家存档或执行战斗。

在仓库根目录运行，先将 `$Godot` 设为 Godot 可执行文件路径，将 `$Game` 设为游戏目录。

```powershell
& $Godot --path tests/Construct --audio-driver Dummy --script res://preview.gd -- `
    "$PWD/spine_godot_extension.gdextension" "$Game/SlayTheSpire2.pck" "$PWD/export/BBT_STR.pck"
```

| 按键 | 检查内容 |
| --- | --- |
| 1 | 正面护脸，检查手背朝外，双手略有高低 |
| 2 / 3 | 定格构装体的右直拳 / 左直拳，检查拳峰朝向镜头，拇指收在下方，另一手留在脸侧 |
| 空格 / S | 播放或暂停 / 切换四分之一速度 |
| ← / → | 后退或前进一帧，检查转腕与护臂的衔接 |
| Esc | 退出 |

预览以 60 帧每秒为基准，每轮 240 帧。第 64 和 184 帧显示拳头伸到最远处。这些帧号只供检查姿势。
