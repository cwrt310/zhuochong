# 小巴桌宠

推荐从 [GitHub Releases](https://github.com/cwrt310/zhuochong/releases) 选择已发布的版本，下载名称以 Xiaoba-v 开头的 ZIP。若还没有发布包，可按下文从源码构建。独立版与 Codex 外观可以分开用。

解压发行包后，双击 `Windows/XiaobaDesktop.exe`。摸头、拖动松手、探头、犯困和消息中心均由 Windows 独立版提供。仅需 Codex 外观时，阅读包内 README.txt 后运行 `Codex/安装小巴.ps1`。

**独立 Windows 桌宠**可以常驻桌面，接收软件推送，搜索已读和未读消息。双击构建出的 `XiaobaDesktop.exe` 启动。右键能点播摸鱼、打盹等动作，脚本也能用 `--play` 点播、用 `--notify-json` 发消息。[查看启动、构建和消息接入说明](desktop/README.md)。

**Codex 本地图集**位于 [`work/xiaoba/native`](work/xiaoba/native)，包含 `pet.json` 和 `spritesheet.webp`。v2 图集为 8 列 × 11 行，单格 192×208，包含歪头眨眼待机等九种动画状态及十六个注视方向。宿主决定动作触发时机和播放速度。使用账号同步的宠物时，本地安装和账号更新是两步独立操作。

Windows 上运行 `work/安装小巴.ps1`，会将小巴复制到当前用户的 `.codex/pets/xiaoba`（设置了 `CODEX_HOME` 时使用该目录），并在 `config.toml` 中选中、显示小巴。首次安装时脚本会备份原配置为 `config.before-xiaoba.toml`，后续运行不会覆盖这份备份。安装后如未立即显示，在 Codex 的 Settings > Pets 中刷新。

从源码安装 Codex 本地外观时，保留 `work/Update-XiaobaConfig.ps1`、安装脚本和 `work/xiaoba/native/` 的相对位置。然后在仓库根目录运行下面的命令。

```powershell
& '.\work\安装小巴.ps1'
```

仓库的 **Code → Download ZIP** 下载的是工程源码。历史素材 ZIP 也不包含当前 Windows 程序。给朋友分享时请使用发行包。

## 构建、验证和发版

在 Windows 上使用 Python 3.11 以上版本。构建 Windows 单文件只需运行 `./desktop/build.ps1`。打包程序会检查版本号、图集校验值、ZIP 文件清单和内容，并输出到 `dist`。

```powershell
python -m unittest discover -s tests -v
python work/release.py
```

以 [Program.cs](desktop/Program.cs) 的 AssemblyVersion 为版本来源，AssemblyFileVersion 与之保持一致。两处均填写四段版本号，末段为 0。在 [CHANGELOG.md](CHANGELOG.md) 顶部填写相同版本的三段式标题，例如 `## v1.1.0`。更换原生图集时，先校验动作图，再同步更新安装脚本中的 SHA-256。

[GitHub Actions](.github/workflows/windows.yml) 在分支推送、PR 和手动运行时测试并上传构建产物。只有向远端推送与版本一致的 `vX.Y.Z` 标签才会触发正式发布。发布任务下载当次已通过测试的包，复核 SHA-256 后创建 Release。检查发布页的 ZIP、校验文件和更新说明。普通分支推送不公开发布。

安装脚本支持带注释或引号的 `[desktop]` 表、缩进和带引号的设置项，以及没有末尾换行的配置。其他设置和多行字符串会保留；重复安装不会重写相同配置。配置通过同目录临时文件替换，首次备份仍保留。如果配置使用根级 `desktop.xxx` 或内联表写法，脚本会在复制宠物前提示改为 `[desktop]` 表；重复表、重复设置项及不支持的多行目标值也会停止安装。

开发者可用 Python 3.11+ 运行安装回归测试：`python -m unittest discover -s tests -v`。测试只操作临时目录，用 `tomllib` 检查配置结果，并检查首次备份与重复安装行为。默认使用 Windows PowerShell 5.1；设置 `XIAOBA_TEST_POWERSHELL=pwsh` 可切换 PowerShell 7。测试进程单独使用 `-ExecutionPolicy Bypass` 来执行临时复制的本项目脚本，不修改系统执行策略。安装本身不依赖 Python。

[`outputs/xiaoba/completed-contact.png`](outputs/xiaoba/completed-contact.png) 是九种动作的总览，可用 `python work/render_xiaoba_contact.py work/xiaoba/native/spritesheet.webp outputs/xiaoba/completed-contact.png` 重新生成。
