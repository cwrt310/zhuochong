# 小巴 · Windows 独立桌宠

双击 `XiaobaDesktop.exe` 即可启动。动画和图标都在程序内，断网、退出 Codex 或关闭消息来源后，小巴仍会在桌面活动。程序使用 Windows 自带的 .NET Framework 4.8。

点头顶，小巴会闭眼歪头、冒出一颗小心心。点身体挥手，双击跳跃，拖动松手后会顺着移动方向晃一下站稳。下次启动时会记住位置。双击托盘图标可找回小巴。

右击可选「摸鱼」「打个盹」「摸摸头」或「更多动作」。小巴通常休息 16 到 31 秒才自己玩。互动后会开心一会儿，一分钟没碰她会好奇地探头，四分钟没互动会犯困。悬停可以看心情。这里只计小巴自身的互动时间，情绪不写入磁盘。关闭右键菜单的「空闲时自己玩」就只保留待机、手动互动和消息反馈。这个开关在本次运行期间有效。

窗口仍为 100 × 108 个逻辑像素。动画每 15 毫秒取一个样本，播放时按实际渲染时间选帧，连续的相同画面共用贴图。挥手约 2.67 秒，跳跃约 1.93 秒，摸鱼约 8.1 秒。实际显示帧率取决于机器和显示器。

## 找回之前的消息

蓝底信封表示还有未读消息，点开可查看最新的三条。点「全部未读」查看更早的未读记录。点开正文、点「已读」或成功发起来源跳转后，消息会从信封移走。气泡自动消失或手动收起时，消息仍留在未读列表。消息中心可筛选全部、未读、失败。长标题悬停显示全文。

右键「免打扰 1 小时」暂停气泡和主动动作。新消息会直接进入未读记录，不会唤起已退出的小巴。可以提前恢复，恢复时不逐条重放。暂停状态在重启后仍有效。外部程序传来的消息、链接和记录会保留在本机，请避免发送私密正文或含凭据的链接。

点「搜索全部消息」可找回已读和未读记录。也可以右击小巴或托盘图标，选择「消息中心」，或用 `XiaobaDesktop.exe --messages` 打开。打开列表或搜索不会改变已读状态，点选具体消息查看正文时才会标记。旧版没有阅读记录，已有消息初始按未读处理。

输入来源、标题或正文中的关键词即可搜索，多个词用空格隔开。右上角可以筛选来源。结果按接收时间从新到旧排列，点选一条可以阅读和复制正文。`Ctrl+F` 回到搜索框，`Esc` 关闭消息中心。新消息到达时列表会更新。

消息记录只保存在当前用户的 `%LOCALAPPDATA%\XiaobaDesktop`。等待展示的消息也可立即检索。升级前已经被旧版移除的消息无法补回。

## 让其他软件点播动作

调用 `XiaobaDesktop.exe --play fishing` 让小巴摸鱼。已启动时复用原窗口，关闭时先启动再播放。点播不会写入消息记录。支持下列动作名。

| 动作 | 参数 |
| --- | --- |
| 挥手、跳跃、摸鱼、打盹 | `waving`、`jumping`、`fishing`、`nap` |
| 摸头、探头打招呼 | `pat`、`invite` |
| 工作、等待、检查成果、受挫 | `running`、`waiting`、`review`、`failed` |
| 向左跑、向右跑、恢复待机 | `running-left`、`running-right`、`idle` |

## 让其他软件发消息

支持运行外部命令的软件或脚本可以调用同一个 EXE。四个参数依次为来源、标题、正文和可选状态。以下 PowerShell 示例假定当前目录中有这个 EXE。

```powershell
.\XiaobaDesktop.exe --notify "构建工具" "编译完成" "生成了 3 个文件。" review
.\XiaobaDesktop.exe --notify "播放器" "开始播放" "下一首是你收藏的歌曲。" running
```

状态可以是 `running`（工作）、`waiting`（等待）、`review`（完成）、`failed`（受挫），省略时按完成处理。参数应由调用方作为独立字符串传入。来源最长 64 个字符，标题 120 个，正文 1500 个。退出码 0 表示已经入队，2 表示参数无效，1 表示写入或启动失败。

在命令末尾加上 `--url "https://example.com/tasks/123"` 可以指定「回到来源」的目标。将示例网址换成实际文档或任务的链接。小巴接受 HTTP 和 HTTPS 链接，点击时交给系统默认浏览器打开。

也可以调用 `--notify-json`，把一个 UTF-8 JSON 对象写进标准输入并关闭输入流。上限为 32 KiB。`source` 和 `title` 必填，`text`、`state`、`url` 可选。下面的 Python 和 Codex 示例约定将 EXE 放在 `%LOCALAPPDATA%\XiaobaDesktop\`。如果直接在解压或构建目录使用，请把两个示例里的程序路径换成实际绝对路径。

```python
import json
import os
from pathlib import Path
import subprocess

pet = Path(os.environ["LOCALAPPDATA"]) / "XiaobaDesktop" / "XiaobaDesktop.exe"
message = {"source": "项目脚本", "title": "任务完成", "text": "报告已生成。", "state": "review"}
subprocess.run([str(pet), "--notify-json"], input=json.dumps(message, ensure_ascii=False).encode("utf-8"), check=True)
```

小巴关闭时，发送消息会唤起小巴。多条消息按入队文件名顺序逐条展示，鼠标悬停可以继续阅读，长消息可以滚动。右击可收起气泡。等候展示的消息存放在 `inbox`，收起气泡后的未读消息存放在 `history`，点开或标为已读的记录存放在 `read`。已读状态在重启后保留。

这是应用主动推送的接口。对于仅提供插件或事件回调的软件，可在回调中调用上述命令。具体软件需要配置其消息事件。程序不自动读取 Windows 通知中心。

## Codex 回答完成提醒

可以将已安装的 `XiaobaDesktop.exe --codex-stop` 注册为本机 Codex 的 `Stop` 命令钩子。每次触发后，小巴会显示并保存「Codex 已回答」。有合法会话编号时，记录中只增加该编号，点「回到来源」就会请求本机 Codex 打开原会话。编号缺失或输入超过 1 MiB 时只显示普通提醒。小巴不保存提示词、回复正文或项目路径。原有的 `notify` 设置可继续使用。

在用户级 `hooks.json` 的 `hooks.Stop` 数组中添加以下一项，将示例路径替换为自己的绝对路径。首次启用时，在 Codex CLI 的 `/hooks` 中查看并信任该条命令。也可以从同一处停用。[Codex 钩子说明](https://learn.chatgpt.com/docs/hooks)

```json
{
  "hooks": [
    {
      "type": "command",
      "command": "\"C:/Users/YOUR_NAME/AppData/Local/XiaobaDesktop/XiaobaDesktop.exe\" --codex-stop",
      "timeout": 10
    }
  ]
}
```

## 从源码构建

在 64 位 Windows 上运行 `desktop/build.ps1`，会在 `outputs/xiaoba/desktop` 生成单文件程序。仓库自带构建所需的透明动画图。要从项目的平滑预览重新导出这些图，运行 `python desktop/export_art.py outputs/xiaoba/public-review/preview.html`（需要 Pillow）。
