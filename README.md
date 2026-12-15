# 可划 · Kehua

一款为 Windows 设计的中文桌面日历。把今天的事收进屏幕边缘，鼠标移过去看进度，展开就能处理日程。需要规划整个月、查会议记录，或者让本地 AI 助手帮忙排期时，再打开完整日历。

**[下载安装包（Windows x64）](https://github.com/zierwang-source/Kehua/releases/latest/download/Kehua-Setup.exe)** · [版本说明与校验值](https://github.com/zierwang-source/Kehua/releases/latest)

[日历源码](https://github.com/zierwang-source/Kehua/tree/main/assistant) · [会议助手源码](https://github.com/zierwang-source/Kehua/tree/main/Meeting-Assistant) · [下载 v1.2.1 完整源码 ZIP](https://github.com/zierwang-source/Kehua/archive/refs/tags/v1.2.1.zip)

## 第一次使用

1. 下载并运行 `Kehua-Setup.exe`，按提示安装。默认安装到当前用户目录，可选择创建桌面快捷方式。
2. 双击桌面上的「可划」，点击日历右上角的「＋」。只填标题并保存，就能创建全天日程。
3. 关闭「全天」，点开始或结束时间。滚动小时和分钟，或者切换到手动输入。输入 `9` 表示 09:00，`930` 表示 09:30，`1530` 表示 15:30。按 Enter 确认，Esc 收起选择器。
4. 点击「提醒」设置通知时间。例如，选一个周五，新建“填写下周工作计划”，设置 16:00 提醒，在「更多设置」里选择「每周」。
5. 关闭日历窗口后，可划继续在托盘运行。右键托盘图标可重新打开日历或退出程序。提醒需要应用在运行。

## 桌面挂件

| 想做什么 | 操作 |
| --- | --- |
| 查看今日进度 | 鼠标移到屏幕边缘的色条，查看悬浮球上的已完成数和总数 |
| 展开日程 | 点击悬浮球展开摘要，再点摘要查看列表，点「更多」打开日历 |
| 调整位置 | 拖动悬浮球到屏幕左右边缘，松手后收起 |
| 处理事件 | 打开事件详情，标记完成、编辑或取消。延期一天需要确认 |
| 切换会议助手 | 在展开栏点击「切到会议」，点击会议助手进入页面，随时可切回日历 |
| 找回挂件 | 双击系统托盘中的可划图标，或从托盘菜单选择「显示可划」 |

日历右上角「菜单 → 设置」统一管理主题、挂件和动效。默认使用分段进度球，另有晨雾、手账、铅笔素描、松绿线圈本、水彩、拼贴六套主题。可以让挂件跟随主题，也能单独选择花开、帆船、拼图猫或三维雨水瓶等样式。

## 日历和排期

- 年、月、周、日四种视图，支持农历、节日、跨日事件和选中日期的日程列表。
- 月视图底部的横条可展开或收起当天列表。点击日程查看详情，右键打开快捷操作。
- 重复周期支持每天、每个工作日、每周、每月和每年。通过菜单里的「周期提醒」管理规则。
- 想登录 Windows 后自动启动，可按 Win + R 输入 `shell:startup`，在打开的目录创建指向 `%LOCALAPPDATA%\Programs\Kehua\可划.exe` 的快捷方式。目标不带参数时仅启动挂件，附加 `--calendar` 会打开日历。删除该启动快捷方式可关闭自启。

## 会议助手

点击日历顶部「会议助手」进入会议页面。在「管理」中切换知识库、会议记录和检索页面。知识库支持搜索问题、查看答案和导入 Excel 问答对。

- **转写**可接入 ima 独立转写窗口，或配置自己的阿里云百炼 Qwen 服务，选择系统声音、麦克风等音频来源。
- **会中问答**支持本地匹配及配置后的语义检索、模型回答。按 Ctrl + Alt + J 可以触发立即回答。当前内置提示词侧重销售和经销商沟通场景。
- **会后回看**使用「结束并保存」，然后在会议记录中查看转写。切换悬浮球只改变桌面入口，结束会议请使用会议页内的操作。

使用云端服务前请取得与会者同意。按所选功能，音频、问题和相关资料可能发送给配置的服务商，并产生费用。安装包不提供 API 密钥。服务配置和数据流见[会议助手文档](Meeting-Assistant/README.md)。

## 连接本地 AI 助手（可选）

安装 [uv](https://docs.astral.sh/uv/)，启动可划。在支持标准输入输出 MCP 的客户端中，把启动命令设为 `uv`，参数依次为 `run` 和安装目录中 `可划MCP.py` 的绝对路径。脚本需要 Python 3.11 或更高版本，首次启动由 uv 解析依赖。

例如，在 Codex 的配置文件里加入以下内容，将用户名和安装目录替换为实际值。

```toml
[mcp_servers.kehua]
command = "uv"
args = ["run", 'C:\Users\你的用户名\AppData\Local\Programs\Kehua\可划MCP.py']
```

| 工具 | 用途 |
| --- | --- |
| `tasks` | 按日期范围和状态查询日程，也可以按完成日期查看 |
| `add_tasks` | 确认名称、日期、时间、提醒和重复周期后批量添加事件 |

可以这样说：“查一下下周三的日程，帮我找一个空闲的下午安排一小时复盘，提前把计划列给我确认。”客户端通过本机命名管道与可划通信。日程按电脑本地时间解释，查询结果会返回给所连接的客户端。

## 系统与数据

适用 Windows 10 1809 及以上的 x64 系统和 Windows 11。需要 .NET Framework 4.8，会议页面使用 Microsoft Edge WebView2 Runtime 和 Windows PowerShell 5.1。普通日历功能可离线使用。

| 内容 | 默认位置 |
| --- | --- |
| 应用 | `%LOCALAPPDATA%\Programs\Kehua` |
| 日程和偏好 | `%LOCALAPPDATA%\KehuaDemo\demo.sqlite` |
| 会议资料和设置 | `%LOCALAPPDATA%\MeetingDesk\Data` |

备份前从托盘退出应用，复制对应的数据目录。会议记录和音频保存在本机，配置中的密钥与当前 Windows 账号绑定。换机后需要重新配置服务。升级前结束并保存正在进行的会议，退出可划，再运行新版安装程序。

## 从源码构建

仓库中的 `assistant` 和 `Meeting-Assistant` 是两个同级目录。前者为 C# / WPF 日历，后者包含会议服务、React 页面和桌面悬浮窗。

准备 PowerShell 7、Visual Studio 2022 C++ 桌面开发工具、Windows SDK、.NET Framework 4.8 开发包、Node.js 24、npm 和 Inno Setup 7。构建脚本按默认安装路径查找工具。首次构建需联网取得依赖。

在仓库根目录运行以下 PowerShell 命令。

```powershell
pwsh -File .\Meeting-Assistant\build.ps1
Set-Location .\assistant
pwsh -File .\build.ps1
pwsh -File .\打包.ps1
```

开发程序为 `assistant\可划.exe`，发行安装包为 `assistant\可划安装包.exe`。发布页将同一个安装包命名为 `Kehua-Setup.exe`。开发版支持 `--test` 后跟独立临时目录运行界面测试。使用 `uv run .\test_mcp.py` 检查 MCP 接口。

## 开源许可

可划的日历主程序、桌面挂件、MCP 接口和会议助手统一采用 [GNU Affero General Public License v3.0（AGPL-3.0）](LICENSE)。此授权也适用于 v1.2.1 发布的可划自有代码。

第三方组件与素材各自遵循原有许可。图标许可见 [Lucide LICENSE](assistant/Lucide-LICENSE.txt)，会议助手的许可副本见 [Meeting-Assistant/LICENSE](Meeting-Assistant/LICENSE)。
