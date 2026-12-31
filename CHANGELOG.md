# Changelog

本项目按 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/) 的风格记录变更，版本号遵循 [Semantic Versioning](https://semver.org/lang/zh-CN/)。

## [Unreleased]

## [0.4.0] - 2026-12-31

### Changed

- 主窗口从 WinForms 自绘无边框窗口迁移到 WPF（.NET 8）+ WebView2 WPF 控件，使用 WPF/Windows 原生标题栏与窗口框架；设置对话框改用 WinForms 原生 `FixedDialog` 标题栏。最大化、还原、任务栏避让、DPI 缩放和 GlazeWM 平铺交给系统处理，不再自绘标题栏或处理 `WM_GETMINMAXINFO`。
- 移除了自绘标题栏、自定义窗口按钮、`WindowChrome`、`WM_GETMINMAXINFO` 钩子和边框边距计算；设置入口保留在托盘菜单“设置…”与 `--settings` 参数。
- `build.ps1` 改为调用 `dotnet publish` 生成 win-x64 自包含 WPF 程序；自动探测本机 .NET 8 SDK（支持 `-DotNetPath`），不再使用 `csc.exe`，并继续把 README、LICENSE、NOTICE 与 WebView2 许可文件复制到 `dist\`。
- `package.ps1` 增加对 WPF 主程序、运行时配置与 WebView2 WPF/WinForms DLL 的产物校验，并支持把 `-DotNetPath` 传给构建脚本。
- CI 在打包前通过 `actions/setup-dotnet@v4` 安装 .NET 8 SDK；WebView2 改为由 NuGet 包 `Microsoft.Web.WebView2` 1.0.4402.50 提供，仓库只保留许可文本。
- 发布包改为 self-contained .NET 8 应用，体积增大（`dist\` 约 148 MB，便携 zip 约 65 MB）。
- 设置窗口美化：圆角输入框与按钮、焦点高亮、对齐优化与主题化复选框；托盘菜单改为跟随深色/浅色主题的菜单。

### Fixed

- 修复 WSL 发行版下拉列表把 `wsl.exe -l -q` 输出按错误编码解码导致的中文乱码。

## [0.3.2] - 2026-12-31

### Changed

- 标题栏改回常驻细标题栏（22 DIP 高、底部 1px 细分隔线、更小的按钮与图标），不再自动隐藏；设置、最小化、最大化/还原、关闭按钮保持常显。
- 启动与打开时的性能优化：移除标题栏自动隐藏的轮询定时器；窗口布局只在尺寸变化时调整 WebView2 并跳过相同边界，避免重复布局/尺寸通知；WSL 遗留实例清理改为单次 `grep -lzxF /proc/[0-9]*/environ` 批量查找，减少逐进程 `tr|grep` 派生；关闭 WebView2 自动填充与密码保存。

### Fixed

- 修复 GlazeWM 平铺/全屏最大化时窗口超出工作区、遮挡任务栏的问题：最大化状态下按系统非客户区边距扩展窗口外框，使可见内容区精确填充当前显示器工作区（与原生标题栏窗口的行为一致），并覆盖 GlazeWM 的 fullscreen 切换。

## [0.3.1] - 2026-12-31

### Changed

- 标题栏改为自动隐藏浮层：默认隐藏，WebView2/DSH 界面铺满整个窗口；鼠标移到窗口顶部时显示应用标题与设置/最小化/最大化/关闭按钮，移开后自动隐藏；拖动、双击最大化/还原与原生缩放保持可用。

### Fixed

- 修复主窗口 WebView2 从窗口顶部开始并被集成标题栏遮住顶部内容的问题；DSH 界面现在从标题栏下方开始显示。

## [0.3.0] - 2026-12-30

### Added

- 紧凑版集成标题栏（高度由 34 DIP 降至 26 DIP，按钮与图标同步缩小），新增设置按钮，可直接打开壳设置。
- 重做设置窗口：与应用一致的深色/浅色主题、集成式自绘标题栏、圆角分组卡片、自绘下拉框与内联校验提示；WSL 发行版列表改为后台读取，打开设置窗口不再阻塞界面。
- 启动页与错误页使用实际应用图标，并统一品牌排版、按钮悬停/按下状态与深色细节。
- 启动流程改为并行：WebView2 初始化与 WSL 中的 DSH 启动同时进行，DSH 先就绪时会等待 WebView2 完成后立即进入。

### Changed

- 精简 WSL 启动脚本的遗留进程清理：一次扫描收集旧实例 PID，减少启动和重启时的进程扫描与等待。
- 缓存标题栏图标字体查找结果，减少界面初始化时的字体枚举开销；DSH 输出日志的 token 脱敏每行只执行一次。

## [0.2.0] - 2026-12-28

### Added

- 应用内集成标题栏（`src/TitleBar.cs`）：去掉系统标题栏色带，标题栏与启动页、错误页和 DSH 界面使用同一深色/浅色底色；显示应用图标与标题，提供悬停/按下/非激活状态的最小化、最大化/向下还原、关闭按钮，支持拖动、双击最大化/还原、原生窗口缩放、最大化工作区限制与高 DPI 缩放，并为按钮提供工具提示和可访问名称。
- 按用户安装的 Inno Setup 安装包（无需管理员权限）：安装到 `%LOCALAPPDATA%\Programs\DSH WSL Shell`，创建开始菜单快捷方式、可选桌面快捷方式，提供“设置 → 应用”卸载入口；升级或卸载前会自动请求正在运行的壳退出，不删除 `%LOCALAPPDATA%\DSH WSL Shell` 下的用户数据。
- `package.ps1` / `package.sh` 统一打包脚本：校核版本号、标签和 CHANGELOG 一致性，生成便携 zip、安装包、`SHA256SUMS.txt` 与 `release-notes.md`。
- 发布流程增加标签与版本一致性校验、`[Unreleased]` 暂存检查、SHA-256 校验和、基于 CHANGELOG 的发布说明。

### Changed

- 调整深色主题主窗口背景与启动页/错误页配色为同一组中性深灰（`#191a1c` / `#202227`），使集成标题栏与页面内容无缝衔接。
- 发布资产统一为 `dsh-wsl-shell-v<version>-windows-x64.zip`、`dsh-wsl-shell-v<version>-windows-x64-setup.exe` 与 `SHA256SUMS.txt`；分支与 Pull Request 构建也会产出安装包和校验和。
- 标签发布可重复运行：已有 GitHub Release 会覆盖上传资产并更新发布说明，不再因重复运行失败。
- 更新 GitHub Actions 依赖到 `actions/checkout@v5` 与 `actions/upload-artifact@v5`。

### Fixed

- 修复 `build.ps1` 在 PowerShell 7 下给 `csc.exe` 参数手工加引号导致 `CS2021`、GitHub Actions 的 Package 步骤失败的问题；构建脚本现在同时兼容 Windows PowerShell 5.1 与 PowerShell 7，并已用 PowerShell 7 复跑完整打包与校验步骤。

## [0.1.0] - 2026-12-28

首个可发布版本。

### Added

- WinForms + WebView2 原生 Windows 壳，自动在 WSL 中启动 `dsh web`，捕获一次性 token 登录 URL 并自动进入 DSH Web UI。
- 自动选择空闲端口（默认从 3080 开始），不干扰用户已有的 DSH 实例。
- 单实例运行；关闭窗口隐藏到托盘，DSH 继续运行；托盘菜单支持显示、重启、在浏览器中打开、设置、查看日志和退出。
- 设置窗口：WSL 发行版、起始端口、启动超时、启动命令、关闭到托盘；配置持久化到 `%LOCALAPPDATA%\DSH WSL Shell\settings.json`。
- 启动失败/超时的错误页（脱敏诊断输出、重试、打开日志目录）；DSH 意外退出提示。
- 退出/重启时按 PID 优雅停止自己启动的 DSH；启动时清理崩溃遗留的壳 DSH 实例。
- WebView2 独立的用户数据目录、系统 DPI 适配、深色标题栏、跟随系统主题的启动页/错误页。
- `--settings`、`--exit` 命令行参数。
- GitHub Actions 构建工作流，以及推送 `v*` 标签时自动创建 Release zip 的流程。
