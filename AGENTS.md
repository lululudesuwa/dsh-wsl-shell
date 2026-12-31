# DSH WSL Shell — 工作约定

## 目录职责

- `src/*.cs`、`src/*.xaml`：全部 C# / XAML 源码（.NET 8、WPF、WebView2；设置对话框复用 WinForms）。
- `src/App.xaml` / `src/App.xaml.cs`：入口、单实例互斥体、命令行参数与全局异常处理。
- `src/MainWindow.xaml` / `src/MainWindow.xaml.cs`：主窗口、WPF `WindowChrome` 自绘细标题栏、托盘、WebView2、DSH 生命周期与窗口位置记忆。
- `src/TitleBar.cs`：WinForms `TitleBarButton` 与旧标题栏实现；设置对话框仍使用其中的 `TitleBarButton`，主窗口不再使用 `TitleBar` 类。
- `build.ps1` / `build.sh`：应用构建脚本，调用 `dotnet publish` 生成 `dist/`。
- `package.ps1` / `package.sh`：打包与发布准备脚本，调用 `build.ps1` 并生成 `artifacts/`（便携 zip、安装包、`SHA256SUMS.txt`、`release-notes.md`）。
- `installer.iss`：Inno Setup 安装包脚本（按用户安装、无管理员权限；由 `package.ps1` 传入版本号构建）。
- `ui/*.html`、`assets/app.ico`：嵌入资源；占位符与页面逻辑在 `src/WebPages.cs`。
- `assets/icon-512.png`、`assets/app.ico`：图标源文件与生成的多尺寸 ico；图标来源与许可说明在根目录 `NOTICE.md`。
- `third_party/webview2/`：WebView2 许可文本 `LICENSE.txt`；二进制由 NuGet 包 `Microsoft.Web.WebView2` 1.0.4402.50 提供。
- `.github/workflows/build.yml`：CI；push / PR 构建，推送 `v*` 标签时自动创建 GitHub Release。
- `dist/`：本地产物，已被 `.gitignore` 忽略；不要手动提交或修改，Release 由 CI 打包。
- `artifacts/`：打包产物，同样被忽略；发布资产由 `package.ps1`/CI 生成。
- 运行时数据在 `%LOCALAPPDATA%\DSH WSL Shell\`（`settings.json`、`logs\shell.log`、`WebView2\`），不在项目目录内。
- 项目固定放在 `~/projects/dsh-wsl-shell`。

## 构建

WSL 中：

```bash
./build.sh
```

Windows PowerShell 中：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

打包（生成 zip + 安装包 + 校验和 + 发布说明；需要 Inno Setup 6.3+，或加 `-SkipInstaller` 只出 zip）：

```bash
./package.sh
```

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\package.ps1
```

构建使用 .NET 8 SDK 的 `dotnet publish`，目标为 `net8.0-windows`、`win-x64`、自包含发布。项目是 SDK 风格工程，`src/*.cs` 默认自动纳入编译；新增 XAML 页面需要在 `DshWslShell.csproj` 中添加对应的 `Page` 或 `ApplicationDefinition`。`EnableDefaultPageItems=false` 是刻意设置，不要依赖自动包含 XAML。

`build.ps1` 等 PowerShell 脚本需同时兼容 Windows PowerShell 5.1 与 PowerShell 7（CI 使用 `pwsh`）。调用 `dotnet` 等原生程序时直接传参，不要手工加引号；`.ps1` 文件保留 UTF-8 BOM 以兼容中文与 Windows PowerShell 5.1。`build.ps1` 会优先探测 `%USERPROFILE%\.dotnet\dotnet.exe`，再查 `DOTNET_ROOT`、`PATH` 与 `C:\Program Files\dotnet\dotnet.exe`，也支持 `-DotNetPath`。

## 版本与发布

- 版本号来源：`src/AssemblyInfo.cs` 的 `AssemblyVersion`（`X.Y.Z.0`）/ `AssemblyFileVersion`（同上）/ `AssemblyInformationalVersion`（`X.Y.Z`，可带 `-prerelease`），并同步更新 `CHANGELOG.md` 的 `## [X.Y.Z] - YYYY-MM-DD` 小节；发布标签前 `[Unreleased]` 必须为空。`package.ps1` 会校验这些一致性。
- 主分支是 `main`。发布前确认工作区干净、`./build.sh` 成功、验证清单通过。
- GitHub 仓库的创建、remote 配置和推送由用户自己处理；除非用户明确要求，不要自行创建远端、添加 remote 或推送代码。
- 建议的发布步骤：更新版本与 CHANGELOG → 运行 `./package.sh` 验证 → 提交 → 打签名的 `vX.Y.Z` 标签 → 推送 `main` 与标签。推送 `v*` 标签后，工作流会校验标签与版本号/CHANGELOG，构建并创建（或覆盖更新）GitHub Release，资产名为 `dsh-wsl-shell-vX.Y.Z-windows-x64.zip`、`dsh-wsl-shell-vX.Y.Z-windows-x64-setup.exe` 与 `SHA256SUMS.txt`，发布说明来自 `CHANGELOG.md`。
- 许可证：MIT（仅覆盖本项目代码）；第三方组件与 DSH 图标声明见 `NOTICE.md`。不要删除许可文件；`build.ps1` 会把它们复制进 `dist\`。
- 提交身份由启动环境注入（agent 使用 GitHub App `lulu-dsh-agent[bot]`，安装 token 认证，不再使用 machine user / SSH 签名）；不要改全局 git 配置，也不要在仓库里覆盖 `user.name` / `user.email` / 签名设置。

## 约束

- **GlazeWM 平铺**：主窗口的位置和大小由窗口管理器决定。不要把 `MinimumSize` 调大（当前 360×280 DIP），不要加自定义全屏或主动改窗口边框/尺寸去对抗平铺。只有没有窗口管理器接管时才使用初始尺寸与窗口记忆；恢复记忆时要把越界窗口收回到屏幕工作区。
- **集成标题栏**：主窗口不要改回系统标题栏；保留常驻细标题栏（22 DIP），WebView2 必须完整显示在标题栏下方，标题栏不得覆盖 WebView 内容。标题栏底色与启动页/错误页深色背景保持一致，底部保留 1px 细分隔线。标题栏、窗口按钮、拖动、双击最大化、最小化/关闭到托盘由 `src/MainWindow.xaml(.cs)` 的 `WindowChrome` 实现；最大化工作区限制通过 `WM_GETMINMAXINFO` 钩子与 `AdjustWindowRectEx` 计算非客户区边距。改动窗口样式后必须验证 GlazeWM 仍能正常平铺，且最大化/全屏不覆盖任务栏。
- **token 保密**：DSH 输出进入日志、诊断尾部、错误页之前必须经过 `Log.Redact`；登录 URL 只保存在内存中，不写文件、不进日志。
- **只杀自己启动的 DSH**：按启动脚本打印的 PID 发信号，并在 WSL 内核对 `/proc/<pid>/cmdline` 含 `dsh`；清理遗留实例时还要匹配环境变量 `DSH_WSL_SHELL_INSTANCE=1`，不能结束用户在 tmux 里另开的 DSH。
- 启动脚本由 C# 生成后以 base64 送进 WSL；写入时用 `\n`，`BashPipe` 已统一 CRLF，不要绕过它。
- 服务器事件在后台线程触发；更新 WPF 控件必须通过 `Dispatcher.BeginInvoke` 回到 UI 线程，更新 WinForms 设置对话框控件必须 `BeginInvoke` 到 UI 线程。
- 增删设置字段时同步 `ShellSettings`（`Normalize`、`Clone`）、`SettingsDialog`、`README.md`。
- 主窗口由 WPF 按 DPI 缩放；窗口位置/大小记忆按物理像素保存，读写时通过缩放换算。设置对话框仍按系统 DPI 手动缩放到物理像素。不要移除 manifest 的 DPI 设置或改变已测试的 DPI 行为。
- 不要提交 `dist/`、`*.zip`、日志或 `%LOCALAPPDATA%` 下的运行时数据。
- 修改行为时同步更新 `README.md` 的功能/限制说明和 `CHANGELOG.md`。
- 安装包行为由 Inno Setup 脚本 `installer.iss` 定义；更新/卸载时会请求运行中的壳 `--exit`，不删除用户数据目录。

## 常用修改位置

- 启动/停止 WSL DSH、端口选择、日志尾部：`src/DshServer.cs`
- 窗口、托盘、WebView2 事件、导航、单实例/退出：`src/MainWindow.xaml(.cs)`、`src/App.xaml(.cs)`
- 设置对话框布局与校验：`src/SettingsDialog.cs`
- 启动页/错误页：`ui/splash.html`、`ui/error.html` + `src/WebPages.cs`
- 主窗口集成标题栏与窗口控制：`src/MainWindow.xaml(.cs)`、`src/NativeMethods.cs`
- 配置默认值与持久化：`src/ShellSettings.cs`
- 单实例、命令行参数：`src/App.xaml.cs`
- 构建与依赖：`DshWslShell.csproj`、`build.ps1`
- 安装包与打包发布：`installer.iss`、`package.ps1`、`.github/workflows/build.yml`

## 验证清单

1. `./build.sh` 成功；`dist/` 包含 `DSH WSL Shell.exe`、`DSH WSL Shell.dll`、`DSH WSL Shell.runtimeconfig.json`、`WebView2Loader.dll`、`Microsoft.Web.WebView2.Core.dll`、`Microsoft.Web.WebView2.WinForms.dll`、`Microsoft.Web.WebView2.Wpf.dll`、`NOTICE-WebView2.txt`、`NOTICE.md`、`LICENSE.txt`、`README.md`。
   打包时 `./package.sh` 还应产出 `artifacts/` 下的 zip、setup exe、`SHA256SUMS.txt`、`release-notes.md`，且安装包静默安装/卸载正常（卸载不删除 `%LOCALAPPDATA%\DSH WSL Shell\` 下的用户数据）。
2. 从 Windows 本地副本启动：日志出现 `DSH web is ready`，WebView2 进入已登录 DSH（不是登录/连接页）。
3. 关闭窗口 → 进程仍在、壳 DSH 仍在监听；再次运行 exe → 仍只有一个进程且窗口回来。
   集成标题栏：常驻显示且 WebView2 完整位于标题栏下方；拖动（浮动模式）、双击最大化/还原、最小化/还原按钮、关闭按钮、再次运行 exe 唤回均正常；GlazeWM 平铺下窗口仍正常占满 tile；窗口最大化及 GlazeWM fullscreen 切换后不覆盖工作区外的任务栏/顶栏。
4. `--exit` → 进程与壳 DSH 都消失；用户自己启动的 DSH（无环境标记）仍在。
5. 设置：缺少 `{port}` 的命令被拦截；无效命令保存 → 自动重启 → 错误页有诊断和“重试”；改回默认命令 → 自动重启正常。
6. `grep -a 'token=' logs/shell.log` 只出现 `<redacted>`。
7. 崩溃恢复：强杀壳进程后重新启动，旧的壳 DSH 被清理，新实例正常。
8. 发布前：`git status --short` 干净（仅忽略的 `dist/`、`artifacts/`），`.github/workflows/build.yml` 语法正确，版本号与 CHANGELOG 一致且 `[Unreleased]` 为空，`./package.sh -ExpectedTag vX.Y.Z` 通过。

## 环境注意

- 不要把 exe 留在 `\\wsl.localhost\...` 直接用 `Start-Process` 自动化启动：Windows 的网络位置安全检查会让它挂起且不生成进程。测试时复制到 `%TEMP%` 等 Windows 本地目录。
- 本机显示为 2560×1600、175% 缩放（168 DPI）；设置对话框与主窗口初始化按 DPI 换算。GlazeWM 在运行时，窗口 bounds 是平铺/最大化后的结果，不是壳的初始尺寸；要用 DPI-aware 的 `GetWindowRect` 测量。
- 3080 上可能有用户自己的 DSH（例如本会话）；测试时绝不能结束它。壳的端口探测会自然改用 3081 等空闲端口。
- **视觉验证由用户完成**：不要用自动化鼠标、键盘或窗口操作去点击、移动、最大化或改变壳窗口状态；只做无侵入的启动、日志与进程检查，把窗口交互和视觉效果留给用户确认。
- GitHub 账号 `lululudesuwa` 与 agent 的 GitHub App bot `lulu-dsh-agent[bot]` 分开；不要混用提交身份。
