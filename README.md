# 拾刻 · Shike

一个可拖动的 Windows 桌面日程助手。把会议固定下来，让报告准备、学习和生活琐事排进空档。你可以先预览时间，再决定是否开启提醒。

![拾刻周计划，展示一周的虚构样例](docs/week.png)

## 三分钟试用

1. 完整解压 Windows x64 发行包，运行 `Shike.exe`。旧版正在运行时，先从托盘退出旧版。
2. 点「日历」，右上角切换周、月、年。在「可用时间」设定日常可安排任务的时段。留空表示休息。
3. 在「日历 → 周期计划」输入“每周三下午两点读书会”，点「识别并核对」。再添加一项需要 45 分钟的准备工作，选「找空档」，填写最晚完成时间。
4. 在预览中核对建议，点「确认安排」。点日程改期、在浮窗勾选完成，或用「自动排程」重新考虑未完成的弹性任务。

## 调整窗口和补充日程

拖动标题栏移动窗口。鼠标移到四条边或四个角，出现双向箭头后按住左键拖动。浮窗、精简条、日历、编辑器和 AI 页面分别记住大小。想重置时，点「提醒设置 → 恢复默认窗口大小」。[调整后的浮窗](docs/resized-home.png)

点「添加」或点已有日程，在「地点」填地址或线上会议室，在「详细信息」分行写准备材料、分工或其他备注。填写后点「确认提醒」或「保存修改」。仅补充文字会保留原时间、提醒和完成状态。周期安排可点具体场次单独修改，也可以在「周期计划 → 修改后续」中统一更新。

![编辑地点和多行详细信息的示例](docs/details.png)

## 周、月、年计划

周视图从周一开始，可编辑具体时段。月历显示自然月。年历连续显示 **前 5 个月、当月、后 6 个月**，每月自动向前滚动一格。左右箭头可逐月浏览，「回到本月」恢复默认范围。点月份进入月历，点日期进入对应周。深绿色为今天，浅绿色为有安排的日期。[月历及底部对话示例](docs/month.png)

![年度概览](docs/year.png)

AI 对话、AI 计划和自动排程可选择「未来一周」「未来一个月」或「年历剩余时间」。年度规划从现在起到默认年历最后一天结束。例如当前是 2026 年 12 月，则显示 2026 年 7 月至 2027 年 6 月，只给现在至 2027 年 6 月 30 日的时间排新任务。向前或向后浏览不改变这个范围。已有的长期规则继续重复。日期跟随 Windows 本地时间和时区。

长期计划支持每天、每周、周一至周五。可单独移动或跳过一次，也可修改后续或停止重复。[周期计划示例](docs/routines.png)

## 在底部对话框调整日程

配置 API 或检测到本机 Codex 后默认展开。点「AI 对话」收起或展开，重启后沿用你的选择。点「年历剩余时间」切换对话规划范围。输入“把明天的读书会改到下午三点”，回车发送，Shift + Enter 换行。遇到同名日程，点「关联日程」选择场次。核对前后时间再点「确认改期」。改期保留原时长、提醒和备注。多项建议可逐项勾选，删除和停止重复需要手动操作。

![底部对话及单次改期预览](docs/chat.png)

## 连接 AI

点「AI 计划 → 接口设置」，选一种服务。可以随时切换。密钥只在本机应用内填写。

| 服务 | 设置 |
| --- | --- |
| OpenAI / 中转站 | 填入 Base URL、模型 ID 和相应服务的密钥。可选 [Chat Completions](https://developers.openai.com/api/reference/resources/chat/subresources/completions/methods/create) 或 [Responses](https://developers.openai.com/api/docs/guides/text/)。支持完整请求地址，填写后按路径自动匹配协议。 |
| [DeepSeek](https://api-docs.deepseek.com/) | 使用固定的官方地址，可以修改模型 ID，与兼容接口的密钥分开保存。 |
| [Codex](https://developers.openai.com/codex/noninteractive/) | 需要安装并登录 Codex CLI。拾刻不附带 CLI，无需在拾刻另填 API 密钥。 |

中转站请用对应的专用密钥，先核对页面显示的完整请求地址。只填域名时自动附加 `/v1`，路径前缀按原样保留。修改地址将清空原密钥。点「测试连接」会发送一条虚构任务，可能消耗额度。再点「保存并使用」。[查看设置示例](docs/relay.png)

## 让 AI 生成并写入计划

在浮窗或日历中点「AI 计划」，输入“明天下午三点开组会，上午留 45 分钟整理实验数据”。选好规划范围，点击「生成计划」。核对时间、时长和提前提醒，取消不需要的勾选，再点「写入日程」。每次最多 40 项，建议年度规划先列每月目标，再分月细化。

![虚构的组会准备计划和时间冲突示例](docs/ai-plan.png)

点击发送或生成后，所选服务会收到输入内容、当前日期时间和规划范围。勾选「附上空闲时段」会额外发送空档起止时间。底部对话若关联了事项，还会发送该项的标题、时间和时长。具体见[安全说明](SECURITY.md)。其他本地功能可独立使用。

## 五种录入方式

| 入口 | 用法 |
| --- | --- |
| 手动录入 | 支持时长、分类、提前提醒、连续七天、连续四周或长期重复。每次可以单独改期。 |
| AI 计划 | 自然语言生成周、月、年安排。也可从图片核对页带入已编辑的文字。冲突项会标明原因。 |
| 图片识别 | 点「导入图片」、拖放一张图，或在浮窗主页按 Ctrl + V 粘贴截图。对照原图校对文字，可直接复制或提取待办。 |
| QQ 和微信 | 可复制文字或截图，按 Ctrl + Alt + D。也可绑定对话名和可见的消息区，由 Windows OCR 定期识别。自动提取的消息始终先进入待确认。 |
| Markdown 和 Codex | 导入 [示例计划](examples/week.md) 或由对话助手生成同格式文件。命令行支持检查、预览和投递草稿。可选 [Codex 技能](skills/shike-planner/SKILL.md) 随发行包提供，默认不安装。 |

**图片导入**　支持 PNG、JPEG、BMP、GIF 和 TIFF，一次一张，动图和多页文件只读取首帧。文件上限 32 MB，图片上限 2500 万像素。长截图自动分段。图片在本机内存中处理，提取出的日期和时间需要核对。[查看识别界面](docs/image-import.png)

**运行条件**　Windows 10/11 x64、.NET Framework 4.8。图片和截图识别还需要 Windows 简体中文 OCR 组件。普通图片提取与聊天识别在本机完成。只有软件运行且电脑唤醒时才能及时弹出提醒。

**隐私边界**　应用只检查用户框选的可见区域。标题图像改变、窗口被遮挡或最小化时停读。重启需重新绑定。同名同外观的聊天可能无法区分，识别结果请人工核对。程序不读取聊天数据库，不代发消息。具体限制见[使用说明](使用说明.txt)和[安全说明](SECURITY.md)。

## 从源码构建

使用 PowerShell 7、.NET SDK 8 或更高版本、.NET Framework 4.8 Developer Pack、Windows SDK 10.0.19041、22621 或 26100。其他版本可以通过 MSBuild 属性 `WindowsKitVersion` 指定。工程没有第三方 NuGet 包依赖。

~~~powershell
./build.ps1 -Test
./build.ps1 -DesktopTest -Pack
~~~

第一条命令运行离线测试和示例校验。第二条另行验证本机 OCR 和合成聊天窗口，会短暂显示测试画面，需要交互桌面和中文识别组件。仅打包可执行 `./build.ps1 -Pack`。发行包和 SHA-256 校验值位于 `dist/`。

## 用对话生成计划

在发行目录打开 PowerShell，将示例中的日期修改为默认年历中尚未过去的一天。

~~~powershell
./shike-plan.exe check ./examples/week.md
./shike-plan.exe preview ./examples/week.md
./shike-plan.exe queue ./examples/week.md
./shike-plan.exe status
./shike-plan.exe status month
./shike-plan.exe status year
./shike-plan.exe series
~~~

`check` 只检查文件。预览会计算年历剩余时间内的候选变更。投递后回到浮窗主页接收草稿，打开「日历 → 自动排程」选择相应范围核对。命令行不会直接启用提醒。详见[文件格式与排程规则](docs/planning.md)。

## 代码地图

| 位置 | 职责 |
| --- | --- |
| [Core](src/Core) | 日程模型、消息识别、排程、文件校验、提醒判断和加密存储 |
| [Desktop](src/Desktop) | WPF 浮窗、日历、托盘、热键、屏幕选区、OCR、底部对话和 AI 接口 |
| [Cli](src/Cli) | 供人和自动化工具使用的命令行 |
| [tests](tests) | 日程、批量确认、兼容性、隐私和桌面交互回归测试 |

从 [Scheduler.cs](src/Core/Scheduler.cs) 和 [SchedulingChecks.cs](tests/SchedulingChecks.cs) 可以顺着一个例子理解时间是怎样排出来的。开发规范见[贡献指南](CONTRIBUTING.md)。

AI 计划依次经过[整理需求](src/Core/AiRequest.cs)、[请求 Codex](src/Desktop/Ai/CodexPlanner.cs)、[检查与写入](src/Core/AiBatch.cs)。[界面](src/Desktop/Window/AiPlanner.cs)负责展示建议和收集勾选结果。[相关测试](tests/AiPlanningChecks.cs)展示了模拟回复和真实接入两种方式。

## 许可与参考

拾刻源码以 [MIT](LICENSE) 许可发布。排程设计参考 [StudyPlanner](https://github.com/ryukirin/study-planner) 公开的文件格式，消息核对流程参考 [拾序](https://github.com/zerbit-nb/ShiXu)，周视图参考 [日序](https://github.com/Shinku-Eis/daymark)。本仓库独立实现这些功能，不附带上述项目的源码、可执行文件、第三方聊天适配器或模型。
