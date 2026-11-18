# Windows x64 构建与工坊打包

构建会读取游戏目录的 `release_info.json`，核对程序集提交号和 `mod_manifest.json` 声明的最低版本。验证指定版本时传入 `Sts2ExpectedVersion`。并存的游戏安装可用 `Sts2Path` 指定。

```powershell
dotnet build BBT_STR.csproj -c Release -p:Sts2ExpectedVersion=0.113.0 -p:ModsPath=D:/modding/workspace/build-local/release-check/mods/
```

在 PowerShell 7.3 或以上运行打包脚本。将 `$godot` 指向 Godot 控制台程序，将 `$pck` 指向本次选定的 PCK。可以使用游戏 `mods/BBT_STR` 中已验证的包。资源有变更时，先用仓库中的 Windows Desktop 预设导出对应的 PCK。

```powershell
$destinations = @('D:/modding/steam_str', 'D:/modding/ModUploader/BBT_STR/content')
./tools/Prepare-Workshop.ps1 -BuildDirectory D:/modding/workspace/build-local/release-check/mods/BBT_STR -PckPath $pck -Godot $godot -Destination $destinations
./tools/Prepare-Workshop.ps1 -Verify -Destination $destinations
```

打包时在无窗口 Godot 中检查 PCK，再同步 DLL、PCK、清单及松散音频。外部上传入口 `ModUploader/modupload.bat` 会先校验实际上传目录的文件哈希。目录中有文件变化时，重新打包后再运行上传入口。

最低支持安装和实际发布安装各做一次启动验收。使用独立游戏目录和测试档，确认日志显示 RitsuLib 与 BBT_STR 都已加载，并走到主菜单、开战、暂停、图鉴和战败。测试联机时，两端使用相同的 DLL 与 PCK。
