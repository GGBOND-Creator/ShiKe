# 参与开发

Windows 工程打开 Shike.sln，Linux 工程打开 `src/Linux/Shike.Linux.csproj`。优先用一个不依赖当前日期的测试描述行为，再改对应模块。

- 时间计算放进 Core。把当前时间作为参数传入，不在算法里读取系统时钟。UI 主要负责收集输入、显示预览和提交用户确认。
- 日程数据结构涉及旧版兼容。新增字段时为旧存档提供默认值，不随意改动已存储的字段名。
- 消息识别测试使用虚构的联系人和内容。屏幕读取必须保持用户选区、进程和对话标题校验。
- 复杂分支用有含义的函数名拆开，注释解释约束和取舍。提交前执行 `dotnet format whitespace Shike.sln` 和 `./build.ps1 -Test`。
- 更改窗口捕获或提醒后，在有简体中文 OCR 的 Windows 电脑上执行 `./build.ps1 -DesktopTest`。发布前执行 `./build.ps1 -Pack` 和发行包解压测试。

Linux 使用 .NET 10 SDK 和 [CI](.github/workflows/linux.yml) 中的中文字体、图形与 OCR 依赖。执行以下命令可在独立的 X11 桌面测试再打包。测试创建临时数据目录，不会读取用户的日程和接口密钥。

~~~sh
dotnet restore tools/LinuxTests/Shike.Linux.Tests.csproj --locked-mode
dotnet publish tools/LinuxTests/Shike.Linux.Tests.csproj -c Release --no-restore -o artifacts/linux-tests
xvfb-run -a -s "-screen 0 1600x1200x24" artifacts/linux-tests/Shike.Linux.Tests
bash build-linux.sh
~~~

提交问题时请附操作系统版本、程序版本、可复现步骤、预期和实际结果。请使用合成的消息或示例计划，不要包含真实聊天或个人数据。

## AI 计划的测试

常规构建和 CI 使用虚构的示例回复，覆盖取消、冲突、选择性写入、存盘失败回滚和隐私边界。桌面测试另用本机回环服务验证 HTTP 请求。调整协议时同步检查 `src/Desktop/Ai/plan.schema.json`、`src/Core/AiBatch.cs` 和 `tests/ApiChecks.cs`。时间范围、闰年和周期日程的测试见 `tests/CalendarRangeChecks.cs` 与 `tests/RecurrenceChecks.cs`。

如需验证真实服务，构建后手动运行 `./tests/bin/Release/net48/Shike.Tests.exe --live-ai`。该命令会使用当前 Codex 登录和额度，发送一条虚构的读书会需求，并通过临时加密文件验证写入和读取。请勿在默认 CI 或打包脚本中开启。
