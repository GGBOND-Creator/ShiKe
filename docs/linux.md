# 拾刻 · Linux 桌面版

适用于 x86-64、glibc、X11 或带 XWayland 的 Wayland 桌面。发行包内置 .NET 运行时。Linux 和 Windows 分开保存数据，安装 Linux 版不会改动 Windows 上的日程、设置或密钥。

## 安装

在 [GitHub Releases](https://github.com/GGBOND-Creator/ShiKe/releases) 下载对应平台的文件和同名 `.sha256`，在下载目录打开终端。以下用 2.8.0 举例。

Ubuntu、Debian 系列优先使用 `.deb`，APT 会安装依赖、中文字体和本地识别组件。

~~~sh
sha256sum -c Shike-2.8.0-linux-amd64.deb.sha256
sudo apt install ./Shike-2.8.0-linux-amd64.deb
shike
~~~

也可在应用菜单里搜索「拾刻」或 Shike。运行 `sudo apt remove shike` 可以卸载程序，用户目录的数据保留。

其他兼容的 x86-64 桌面可以使用便携包。解压后保留整个目录，以普通用户身份启动。

~~~sh
sha256sum -c Shike-2.8.0-linux-x64.tar.gz.sha256
tar -xzf Shike-2.8.0-linux-x64.tar.gz
cd Shike-2.8.0-linux-x64
./shike
~~~

便携包需要系统的 X11 客户端库、Fontconfig、FreeType、ICU、OpenSSL 3 和中文字体。图片功能使用 Tesseract 的 `chi_sim` 和 `eng` 语言包。Ubuntu 可用 `sudo apt install fonts-noto-cjk tesseract-ocr tesseract-ocr-chi-sim tesseract-ocr-eng` 补装。弹窗独立于音效，声音需要 `canberra-gtk-play` 和桌面音效主题。

## 快速使用

- 拖动左上角移动窗口，拖动四边或角落调整大小。点击向上箭头可收成一行。最小化后仍会提醒，关闭窗口会退出程序。提醒需要电脑唤醒且拾刻正在运行，时间来自当前电脑。
- 点击「＋ 添加」输入事项、地点、详情和提前提醒时间。也可以点「导入」，粘贴“每周二晚上七点开组会”，提取后在「待确认」逐条核对。编辑周期日程只影响这一次，在「设置」里可停止后续重复。
- 「今日执行」可以完成事项或推迟十分钟。Ctrl + N 添加新日程，输入框外按 Ctrl + Z 撤销最近的操作。最近 20 次操作记录保留到退出。
- 「日历」有周、月、年三个视图。年历显示当前月之前五个月、当前月及之后六个月。新任务只排在未来。设置每天的可用时段后，添加时勾选「按截止时间找空档」，再点「自动排程」预览和确认。
- 从 QQ、微信复制文字或截图，按 Ctrl + V 粘贴到拾刻，或拖入图片和计划文件。Linux 版只处理主动导入的内容。指定窗口自动采集、Windows 全局热键和托盘功能仍由 Windows 版提供。
- 在「设置 → AI 接口设置」选择 Codex CLI、OpenAI 兼容服务（含自定义中转地址）或 DeepSeek。可收起底部对话框，拖动分隔条修改高度。拖入或粘贴截图后先校对本机识别出的文字，再决定是否发送。需要改期时打开原日程，点击「在 AI 对话中调整本次时间」。只有确认预览才会写入。
- 应用数据默认在 `~/.local/share/Shike`，密钥在 `~/.config/shike/local.key`。如已配置 XDG 目录则跟随 XDG。备份需分别妥善保存数据和密钥，丢失密钥后拾刻无法恢复存档。请勿直接复制 Windows 加密文件。

## 终端

安装包使用 `shike-plan`，便携目录使用 `./shike-plan`。`shike --cli` 也能调用同一套命令。下例使用便携目录内的虚构计划，实际排程前先修改日期。

~~~sh
./shike-plan check examples/week.md
./shike-plan preview examples/week.md
./shike-plan queue examples/week.md
./shike-plan status year
./shike-plan series
~~~

投递后请回到桌面端核对草稿。命令行可在没有图形环境时使用。仅安装 .deb 时，示例位于 `/usr/lib/shike/examples/week.md`。
