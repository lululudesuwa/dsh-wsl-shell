# DSH WSL Shell

把 WSL 里的 DeepSeek Harness（DSH）Web UI 放进独立 Windows 窗口的桌面壳。

使用 C# / WPF（.NET 8）与 Microsoft Edge WebView2 承载界面，不打包 Electron，也不复制 DSH 前端源码。壳负责启动 WSL 中的 DSH、完成登录、托盘驻留与进程清理；主窗口使用 WPF/Windows 原生标题栏，设置窗口复用 WinForms。

> 非官方项目，与 DeepSeek 没有关联。DSH 的名称与图标归其权利人所有；详见 [NOTICE.md](NOTICE.md)。
>
> **当前版本**：`0.4.0` · [下载 Release](https://github.com/lululudesuwa/dsh-wsl-shell/releases) · [更新日志](CHANGELOG.md) · [许可证](LICENSE)

## 目录

- [特性](#特性)
- [快速开始](#快速开始)
- [系统要求](#系统要求)
- [使用](#使用)
- [设置与数据](#设置与数据)
- [工作原理与安全](#工作原理与安全)
- [窗口与平铺窗口管理器](#窗口与平铺窗口管理器)
- [从源码构建](#从源码构建)
- [项目结构与技术栈](#项目结构与技术栈)
- [兼容性与验证](#兼容性与验证)
- [常见问题](#常见问题)
- [许可与声明](#许可与声明)

## 特性

- **一键启动**：在 WSL 中运行 `dsh web --no-open --port …`，从输出中取得带一次性 token 的登录地址并在内嵌窗口中打开，自动完成登录。
- **不抢占已有实例**：自动在 Windows 与 WSL 两侧寻找空闲端口（默认从 3080 起）；不会接管或结束你在 tmux 等终端里启动的 DSH。
- **原生桌面体验**：单实例窗口、托盘驻留、独立的 WebView2 用户数据目录；关闭窗口默认隐藏到托盘，DSH 继续运行。
- **原生窗口框架**：主窗口使用系统原生标题栏与窗口框架，最大化、还原、最小化、关闭、任务栏避让、DPI 缩放和 GlazeWM 平铺都交给系统处理；标题栏跟随系统深色/浅色主题。
- **设置窗口**：WinForms 原生标题栏与分组卡片，与主界面一致的深色/浅色主题；圆角输入框、主题化复选框和圆角按钮。WSL 发行版列表在后台加载，校验错误直接显示在窗口内。
- **并行启动**：WebView2 初始化与 WSL 中的 DSH 启动同时进行，DSH 就绪后直接进入界面；启动脚本单次扫描清理遗留的壳实例。
- **进程管理**：退出或重新启动时按 PID 优雅停止自己启动的 DSH（SIGINT → SIGTERM → SIGKILL）；启动时清理上次崩溃遗留的壳实例。
- **凭据保护**：token 只保存在内存中；日志与错误页中的 `token=` 会脱敏。
- **高 DPI 与平铺窗口管理器**：按系统 DPI 缩放界面；窗口几何交给窗口管理器（在 GlazeWM 下验证）。
- **品牌化启动页与错误页**：启动页、错误页与设置窗口使用应用图标，统一字体层级、按钮状态与深色背景细节。

## 快速开始

### 安装包（推荐）

1. 从 [Releases](https://github.com/lululudesuwa/dsh-wsl-shell/releases) 下载 `dsh-wsl-shell-v<version>-windows-x64-setup.exe`。
2. 运行安装程序：默认按当前用户安装到 `%LOCALAPPDATA%\Programs\DSH WSL Shell`，不需要管理员权限，也不会弹出 UAC；安装程序创建开始菜单快捷方式，可勾选创建桌面快捷方式。
3. 卸载：在 Windows“设置 → 应用 → 已安装的应用”中卸载 “DSH WSL Shell”，或运行 `%LOCALAPPDATA%\Programs\DSH WSL Shell\unins000.exe`。卸载不会删除 `%LOCALAPPDATA%\DSH WSL Shell\` 下的设置、日志与 WebView2 数据；需要彻底清理时手动删除该目录。
4. 覆盖安装新版本时，安装程序会自动请求正在运行的壳从托盘正常退出（同时停止壳自己启动的 DSH），再替换文件；用户数据保持不变。

静默安装 / 卸载：

```powershell
.\dsh-wsl-shell-v<version>-windows-x64-setup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART
& "$env:LOCALAPPDATA\Programs\DSH WSL Shell\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART
```

### 便携版 zip

1. 从 Releases 下载 `dsh-wsl-shell-v<version>-windows-x64.zip`。
2. 解压到 Windows 本地目录，例如 `C:\Users\<你>\Apps\DSH WSL Shell\`。
3. 双击 `DSH WSL Shell.exe`。

### 首次启动

首次启动会显示启动页；DSH 就绪后自动进入界面（首次加载插件可能需要几十秒）。关闭窗口默认隐藏到托盘；托盘右键 →“退出”才会真正停止 DSH 并退出。

设置入口在托盘菜单“设置…”；也可以使用 `--settings` 在启动时直接打开设置窗口。

> 不要直接从 `\\wsl.localhost\...` 或网络共享运行 exe：Windows 会把网络位置的可执行文件当作外部来源，可能弹出安全警告，或导致自动化启动卡住。
>
> 安装包和可执行文件均未做代码签名，从网络下载后首次运行可能出现 SmartScreen 提示，需要选择“更多信息 → 仍要运行”。

### 校验下载

`SHA256SUMS.txt` 每行是 `<sha256>  <文件名>`，可直接与 PowerShell 的结果比对：

```powershell
Get-FileHash .\dsh-wsl-shell-v<version>-windows-x64-setup.exe -Algorithm SHA256
Get-FileHash .\dsh-wsl-shell-v<version>-windows-x64.zip -Algorithm SHA256
```

## 系统要求

### 运行

- Windows 10 1809+ 或 Windows 11，x64。
- Microsoft Edge WebView2 Runtime（Windows 11 自带；缺失时壳会提示并给出下载入口：<https://developer.microsoft.com/microsoft-edge/webview2/>）。
- WSL2 中已安装并可使用 `dsh`（`dsh web` 可正常工作）。壳通过 `bash -lc` 执行启动命令；找不到 `dsh` 时会尝试加载 `~/.nvm/nvm.sh` 或 nvm 版本目录，非 nvm 安装可修改“启动命令”。

发布包为 win-x64 自包含程序，运行时不需要另装 .NET。

### 构建

- .NET 8 SDK（`dotnet`）。
- 首次还原会从 NuGet 获取 `Microsoft.Web.WebView2` 1.0.4402.50。
- 生成安装包时需要 Inno Setup 6.3+；只构建或只出便携 zip 时不需要。

## 使用

### 命令行参数

| 参数 | 行为 |
| --- | --- |
| `--settings`（或 `/settings`） | 启动完成后打开设置窗口 |
| `--exit`（或 `/exit`） | 通知已运行的实例正常退出；没有运行中的实例时直接结束 |

### 托盘菜单

| 菜单项 | 作用 |
| --- | --- |
| 显示 DSH | 唤回隐藏或最小化的主窗口 |
| 重新启动 DSH | 停在当前 DSH 后重新启动；运行中会先确认 |
| 在浏览器中打开 | 把当前 DSH 登录地址交给默认浏览器 |
| 设置… | 打开设置窗口；修改端口、发行版、超时或启动命令后会按需重启 DSH |
| 打开日志目录 | 打开 `%LOCALAPPDATA%\DSH WSL Shell\logs` |
| 退出 | 停止壳自己启动的 DSH 并退出应用 |

## 设置与数据

设置保存在 `%LOCALAPPDATA%\DSH WSL Shell\settings.json`：

| 字段 | 默认值 | 说明 |
| --- | --- | --- |
| WSL 发行版 | 使用默认发行版 | 选择运行 DSH 的 WSL 发行版 |
| 起始端口 | 3080 | 0 表示由 DSH 自动选择；否则从该端口起找空闲端口 |
| 启动超时（秒） | 180 | 10–3600；超时后可重试 |
| 启动命令 | `dsh web --no-open --port {port}` | `{port}` 会被替换为实际端口；在 WSL 中以 bash 执行 |
| 关闭窗口时最小化到托盘 | 开启 | 关闭窗口后 DSH 继续在后台运行 |

壳的运行时数据都在 `%LOCALAPPDATA%\DSH WSL Shell\`：

- `settings.json`：设置与窗口记忆
- `logs\shell.log`（超过 2 MB 轮换为 `.1`）：运行日志，token 已脱敏
- `WebView2\`：内嵌浏览器的独立用户数据（含 DSH 登录 cookie）

壳不修改 `~/.dsh` 下的 DSH 配置；它启动的 DSH 与普通 `dsh web` 一样使用同一个 DSH home 与数据。若默认端口已被占用（例如 tmux 中的 DSH），壳会在下一个空闲端口启动自己的实例；两者共用数据但属于不同 host，建议同一时间只使用一个。

## 工作原理与安全

- 启动脚本以 base64 传给 WSL，避免 CRLF 与引号问题。脚本先设置 PATH / nvm，清理旧的壳 DSH 实例，然后在 WSL 侧用 `/dev/tcp` 从候选端口里找空闲端口（候选端口已在 Windows 侧探测过），最后 `exec dsh web …`。
- 壳读取 stdout/stderr，识别 `DSH_SHELL_PID=<pid>` 与带 `token=` 的 loopback URL；就绪后在 UI 线程让 WebView2 导航。
- 登录 cookie 由 DSH 在 WebView2 的用户数据目录中持久化；每次启动仍会用本次进程的新 token 自动登录。
- 停止 DSH 时按 PID 发送信号，并在 WSL 内核对 `/proc/<pid>/cmdline` 包含 `dsh`；之后等待 `wsl.exe` 退出，必要时退到 TERM / KILL。清理崩溃遗留实例时还要求环境变量 `DSH_WSL_SHELL_INSTANCE=1`，因此不会误杀用户自己在 tmux 里启动的 DSH。
- 单实例使用 `Local\DshWslShell.SingleInstance` 互斥体；第二个实例通过命名事件 `…Activate` / `…ExitRequest` 与首实例通信。
- 启动页与错误页是嵌入的 HTML，通过 WebMessage 回传“重试 / 打开日志 / 在浏览器中打开”。

### 安全说明

- 带 token 的登录地址等同于临时凭据：壳只在内存中保存它，不写入设置或日志；错误页与日志中的 URL 都会脱敏。
- 托盘菜单里的“在浏览器中打开”会把当前登录地址交给默认浏览器，请只在自己的电脑上使用。
- 壳以普通用户权限运行，不请求管理员权限，不修改系统或 WSL 配置。

## 窗口与平铺窗口管理器

- 窗口位置和大小由窗口管理器决定。在 GlazeWM 等平铺窗口管理器下，壳的窗口会被正常平铺；壳不会调用 API 强行设置边框或尺寸来对抗平铺。
- 主窗口没有固定尺寸，`MinimumSize` 仅为 360×280 DIP（按系统 DPI 换算），足以让窗口管理器把窗口切到半屏、四分之一屏等较窄的 tile。
- 壳没有自定义全屏（F11）功能。
- 没有被窗口管理器接管时，壳以 1280×840 DIP 作为首次打开尺寸（受屏幕工作区限制），并记住上次退出时的位置和大小；恢复时会把越界窗口收回屏幕工作区。
- 设置窗口是固定尺寸的模态窗口（按系统 DPI 缩放）。
- 主窗口使用系统原生标题栏与窗口框架；最大化、还原、任务栏避让和 GlazeWM fullscreen 切换交给 Windows/WPF 处理。
- 如果想让壳不被 GlazeWM 等窗口管理器管理，请按你的窗口管理器配置方式（例如 GlazeWM 的 `window_rules`）自行处理；壳本身不修改任何窗口管理器配置。

## 从源码构建

构建需要 .NET 8 SDK；首次还原会从 NuGet 获取 WebView2 SDK（`Microsoft.Web.WebView2` 1.0.4402.50）。

克隆仓库后，在 WSL 中（需要能调用 Windows 的 `powershell.exe`）：

```bash
cd dsh-wsl-shell
./build.sh
```

或在 Windows PowerShell 中：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

脚本调用 `dotnet publish DshWslShell.csproj -c Release -r win-x64 --self-contained true -o dist`，生成包含 .NET 8 运行时、WPF 和 WebView2 WPF/WinForms DLL 的自包含程序；随后把 README、LICENSE（作为 `LICENSE.txt`）、NOTICE.md 和 WebView2 许可文件复制到 `dist\`。每次构建都会清空重建 `dist\`。

`build.ps1` 会优先使用 `%USERPROFILE%\.dotnet\dotnet.exe`，再查找 `DOTNET_ROOT`、`PATH` 和 `C:\Program Files\dotnet\dotnet.exe`；也可以用 `-DotNetPath` 指定 `dotnet.exe` 的路径。找不到带 SDK 的 dotnet 时会明确报错。

### 打包与发布

`package.ps1` 会调用 `build.ps1`，校核 `src\AssemblyInfo.cs` 的版本号与 `CHANGELOG.md` 对应小节，并检查 `dist\` 中的可执行文件、运行时配置、WebView2 DLL 和许可文档，然后在 `artifacts\` 生成：

- `dsh-wsl-shell-v<version>-windows-x64.zip`：便携版；
- `dsh-wsl-shell-v<version>-windows-x64-setup.exe`：按用户安装的 Inno Setup 安装包；
- `SHA256SUMS.txt`：上述文件的 SHA-256 校验和；
- `release-notes.md`：包含下载说明与 CHANGELOG 章节的发布说明。

在 Windows PowerShell 中：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\package.ps1
```

在 WSL 中：`./package.sh`。

| 参数 | 说明 |
| --- | --- |
| `-ExpectedTag vX.Y.Z` | 额外校验标签与版本号、`[Unreleased]` 是否为空 |
| `-SkipBuild` | 复用现有 `dist\` |
| `-SkipInstaller` | 只生成便携 zip |
| `-IsccPath <path>` | 指定 `ISCC.exe`；也支持 `ISCC_PATH` 环境变量 |
| `-DotNetPath <path>` | 传给构建脚本的 `dotnet.exe` 路径 |

生成安装包需要 Inno Setup 6.3+ 的 `ISCC.exe`；默认会查找常见安装位置、`PATH`、`-IsccPath` 和 `ISCC_PATH`。

发布新版本的步骤：

1. 同步更新 `src\AssemblyInfo.cs` 的 `AssemblyVersion`、`AssemblyFileVersion`、`AssemblyInformationalVersion` 和 `CHANGELOG.md` 的 `## [version] - YYYY-MM-DD` 小节（清空 `[Unreleased]`）。
2. 运行 `package.ps1` 本地验证产物，或用 `-ExpectedTag vX.Y.Z` 检查标签与版本一致。
3. 提交改动，创建签名标签 `vX.Y.Z`，推送 `main` 与标签。

推送和 Pull Request 会触发 [.github/workflows/build.yml](.github/workflows/build.yml) 在 `windows-latest` 上打包并上传 zip、安装包、校验和与发布说明；推送 `v*` 标签时还会校验标签与版本号、`CHANGELOG.md` 小节是否存在且 `[Unreleased]` 已清空，然后自动创建 GitHub Release，附上 zip、安装包和 `SHA256SUMS.txt`，发布说明取自 `CHANGELOG.md`。重复运行同一标签的工作流会覆盖更新已有 Release 的资产与说明。

## 项目结构与技术栈

```
dsh-wsl-shell/
├─ DshWslShell.csproj     .NET 8 WPF 项目、NuGet 依赖与嵌入资源
├─ src/                   C# / XAML 源码
│  ├─ App.xaml(.cs)       入口、单实例与命令行参数
│  ├─ MainWindow.xaml(.cs) 主窗口、原生标题栏、托盘与 WebView2
│  └─ SettingsDialog.cs   WinForms 设置窗口
├─ ui/                    启动页 / 错误页（嵌入资源，UTF-8）
├─ assets/                应用图标（来源见 NOTICE.md）
├─ third_party/webview2/  WebView2 许可文本（二进制由 NuGet 包提供）
├─ build.ps1 / build.sh   应用构建脚本
├─ package.ps1 / package.sh  打包与发布准备脚本
├─ installer.iss          Inno Setup 安装包脚本
├─ .github/workflows/     CI 构建与标签发布
├─ dist/                  构建产物（git 忽略；Release 由 CI 打包）
├─ artifacts/             打包产物（git 忽略）
├─ LICENSE                MIT（仅覆盖本项目代码）
├─ NOTICE.md              第三方组件与品牌资源声明
├─ CHANGELOG.md
├─ SECURITY.md
├─ README.md
└─ AGENTS.md              工作约定与验证清单
```

| 层 | 实现 |
| --- | --- |
| 主窗口 | WPF（.NET 8）+ 原生标题栏与窗口框架 |
| 内嵌浏览器 | Microsoft Edge WebView2（WPF 控件） |
| 设置窗口 | WinForms（`FixedDialog`、自定义主题内容） |
| WSL 集成 | `wsl.exe` 启动 `bash -lc`，解析 PID 与一次性 token URL |
| 托盘 | WinForms `NotifyIcon` + 主题化右键菜单 |
| 打包 | Inno Setup 6.3+、PowerShell、GitHub Actions |

## 兼容性与验证

在 Windows 11 x64 + WSL2 Ubuntu 24.04 + DSH 0.4.0-rc.1 + WebView2 Runtime 159 上实际运行（测试时桌面上运行着 GlazeWM 平铺窗口管理器，显示缩放 175%）：

- 0.4.0 使用 WPF 原生标题栏与窗口框架；主窗口启动、WebView2 自动登录、关闭到托盘、`--exit` 正常退出和清理自己的 DSH 均已验证。
- 设置窗口可打开和关闭；WSL 发行版列表在后台加载，输出按 UTF-8 / UTF-16 自动识别，不再出现中文乱码。
- 设置窗口使用圆角输入框、焦点高亮与主题化复选框；托盘菜单跟随系统深色/浅色主题。
- 最大化、还原和 GlazeWM 平铺交给系统处理；最大化时遵循工作区，顶部 YASB 与底部任务栏保持可见。
- `build.ps1`、`package.ps1` 与 CI 已切到 `dotnet publish`；`v0.4.0` 标签触发的 GitHub Actions 构建成功，Release 资产齐全。
- 旧 WinForms 实现（0.3.x）的历史变更见 [CHANGELOG.md](CHANGELOG.md)。

已知限制 / 未覆盖：

- 仅在 DSH 0.4.0-rc.1 上验证。壳依赖 `dsh web` 的输出格式（`dsh web: <url>?token=…`）与进程命令行，其它版本可能需要调整。
- 仅在 x64 上构建；未提供 ARM64 原生产物。
- 0.4.0 起发布为自包含 .NET 8 应用，`dist\` 约 148 MB、便携 zip 约 65 MB、安装包约 48 MB。
- 没有在关闭平铺窗口管理器的环境下验证初始 1280×840 尺寸与窗口记忆恢复。
- 托盘菜单使用 WinForms `NotifyIcon`，依赖 Windows 标准系统托盘行为；退出清理逻辑由 `--exit` 覆盖。
- 不包含自动更新；安装包与可执行文件均未做代码签名。
- 0.4.0 安装包的覆盖升级/卸载流程尚未在本机完整复验；0.2.0 安装包曾验证过静默安装/卸载。

## 常见问题

### 默认端口 3080 被占用怎么办？

壳会在 Windows 与 WSL 两侧继续寻找下一个空闲端口，不会接管或结束你在 tmux 等终端里启动的 DSH。也可以在设置里修改起始端口；设为 0 表示由 DSH 自动选择。

### 提示找不到 WebView2 Runtime？

安装 Microsoft Edge WebView2 Runtime；壳的提示框内也提供下载入口。

### 提示找不到 `dsh`？

确认 WSL 中 `dsh web` 能正常运行。壳会尝试加载 `~/.nvm/nvm.sh` 或 nvm 版本目录；非 nvm 安装可以在设置里修改启动命令。

### 关闭窗口后应用还在后台？

这是默认行为：关闭窗口只隐藏到托盘，DSH 继续运行。取消勾选“关闭窗口时最小化到托盘”后，关闭窗口会正常退出并停止壳自己启动的 DSH。

### 设置在哪里打开？

托盘右键 →“设置…”，或者用 `--settings` 参数启动。设置窗口是模态对话框。

### 为什么不能直接从 WSL 路径运行？

Windows 会把 `\\wsl.localhost\...` 或网络共享上的可执行文件当作外部来源，可能弹出安全警告，或导致启动卡住。复制到 Windows 本地目录后再运行。

## 许可与声明

- 本项目代码以 MIT 许可证发布，见 [LICENSE](LICENSE)。
- Microsoft Edge WebView2 SDK 通过 NuGet 包 `Microsoft.Web.WebView2` 1.0.4402.50 引入，使用 Microsoft 的 BSD 风格许可，见 [third_party/webview2/LICENSE.txt](third_party/webview2/LICENSE.txt)；构建时复制为 `dist\NOTICE-WebView2.txt`。
- 应用图标取自 DSH Web 前端；DeepSeek Harness、DeepSeek 的名称与图标归其权利人所有，不在 MIT 许可范围内。
- 本项目是非官方的第三方工具，与 DeepSeek 没有关联，也不受其认可或赞助。详见 [NOTICE.md](NOTICE.md)。

安全问题的报告方式见 [SECURITY.md](SECURITY.md)。
