# DeepSeek Harness GUI

这是一个非官方客户端，与 DeepSeek 无关。它使用 [Wivaryn](https://github.com/wivaryn/wivaryn)
提供的系统 WebView 托管能力，在 Windows x64 桌面窗口中运行官方 DeepSeek Harness Web 界面。
主程序以 NativeAOT 发布；首次启动时自动下载 Node.js 绿色版并安装 dsh、npm 和 pnpm，
无需在目标电脑预先安装 Node.js 或 .NET。首次启动需要网络和足够的磁盘空间。
发布目录只包含 `deepseek-harness-gui.exe`，可直接双击运行。
Windows 仍需 Microsoft Edge WebView2 Runtime；若系统没有，请从
[微软官网](https://developer.microsoft.com/microsoft-edge/webview2/)安装。

应用图标提供 Windows `.ico`、Linux `.png` 和 macOS `.icns` 三种格式，位于 `assets/`。

## 运行效果

![Windows 运行效果](screenshots/win.png)

![Windows DeepSeek Harness 界面](screenshots/win-dsh.png)

## 构建

需要 Windows x64、.NET 8 或更高版本的 SDK、Visual C++ x64 生成工具和 Windows SDK，
以及访问 NuGet 的网络。NativeAOT 必须安装 C++ 桌面开发工具链。

```powershell
.\scripts\build-portable.ps1
```

## 自动发布

在 GitHub Actions 中手动运行 **Release Windows**，选择要发布的分支并输入版本号
（例如 `v1.0.0` 或 `v1.0.0-beta.1`）。构建成功后，工作流会为所选提交创建同名标签，
并创建包含 Windows x64 便携版 ZIP 的 GitHub Release；带后缀的版本会标记为预发布。
工作流需要仓库的 Actions 具有内容写入权限。若标签已存在，只有它指向同一提交时才能重试；
已有的 Release 不会自动覆盖。

## 使用与数据

首次使用时在界面的“设置 → 模型”中配置 API Key，并选择工作区。程序沿用当前用户已有的
dsh 数据和 `DSH_HOME` 配置，不会把数据迁移到绿色版目录；WebView2 数据保存在
`%LOCALAPPDATA%\deepseek-harness-gui\WebView2`。本程序使用 dsh 的 `web` profile，
不使用官方 Electron 桌面版专有的 `desktop` profile。

下载的运行环境缓存在 `%LOCALAPPDATA%\deepseek-harness-gui\runtime`，同一用户后续启动无需重复下载；
删除该目录后会在下次启动时重新下载。旧版随包附带的完整运行环境仍可使用。
运行环境目录中的 `dsh.cmd` 可用于命令行；窗口图标缓存在 `%LOCALAPPDATA%\deepseek-harness-gui\assets`。
已有完整运行环境时不显示下载安装进度，仅短暂提示服务启动；只有需要安装时才显示安装进度。

服务仅监听 `127.0.0.1` 的随机端口，窗口通过 dsh 输出的带令牌地址登录；
若用户自定义的 web 配置禁用了启动地址输出或将地址改为非本机地址，程序会报错。
同一个用户同时启动多个实例会共享 dsh 数据，请避免对同一配置或工作区进行冲突操作。

DeepSeek 账号登录会在主窗口内的弹层中显示官方登录页。由于官方页面禁止嵌入 iframe，
弹层使用独立的原生 WebView 显示登录页面；登录凭据直接提交给官方页面。

## 与官方桌面版的差异

官方 DSH 桌面版的安装占用约为 2.3 GB，以下为一台 Windows 电脑上的参考值；实际路径和大小会因用户及安装环境而异：

| 组成部分 | 路径 | 大小 |
| --- | --- | ---: |
| 桌面应用主程序 | `%LOCALAPPDATA%\Programs\DeepSeek Harness` | 约 1.05 GB |
| Node.js 运行时 | `%LOCALAPPDATA%\node` | 约 1.16 GB |
| 用户数据/缓存 | `%APPDATA%\@deepseek-ai\dsh-desktop` | 约 9.8 MB |
| 更新器 | `%LOCALAPPDATA%\@deepseek-aidsh-desktop-updater` | 约 16.6 MB |
| **合计** |  | **约 2.3 GB** |

其中主程序约 1 GB，主要是 Electron 打包的 Chromium 内核；Node.js 运行时约 1.2 GB，包含 Node.js v22 和
全局 CLI 工具（如 claude、dsh、pnpm）。新装官方桌面版时建议预留 2.5 GB 磁盘空间。

本项目不是 Electron 桌面版：界面由系统 WebView2 Runtime 承载，Node.js 运行环境则按需下载并缓存在
`%LOCALAPPDATA%\deepseek-harness-gui\runtime`，因此官方桌面版上述占用不等同于本项目的安装占用。

本项目在一台 Windows 电脑上的实测如下（仅统计发布目录和运行时缓存，不含源码及 WebView2 用户数据）：

| 组成部分 | 路径 | 文件大小 | 磁盘占用 |
| --- | --- | ---: | ---: |
| 发布目录 | `publish\deepseek-harness-gui` | 约 10.1 MB | 约 10.1 MB |
| Node.js 运行环境缓存 | `%LOCALAPPDATA%\deepseek-harness-gui\runtime` | 约 1.22 GB | 约 1.36 GB |
| **合计** |  | **约 1.24 GB** | **约 1.38 GB** |

该实测总量低于官方桌面版约 2.3 GB；首次启动仍需下载并缓存运行环境，实际占用会因文件系统和运行环境版本而异。

DeepSeek Harness 是开发预览版，可执行命令、修改文件并访问网络；请审查操作和插件，
备份重要数据，并阅读上游[安全说明](https://github.com/deepseek-ai/deepseek-harness/blob/master/SAFETY.zh.md)。
