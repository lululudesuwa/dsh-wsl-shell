# Changelog

本项目按 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/) 的风格记录变更，版本号遵循 [Semantic Versioning](https://semver.org/lang/zh-CN/)。

## [Unreleased]

## [0.2.0] - 2026-12-28

### Added

- 按用户安装的 Inno Setup 安装包（无需管理员权限）：安装到 `%LOCALAPPDATA%\Programs\DSH WSL Shell`，创建开始菜单快捷方式、可选桌面快捷方式，提供“设置 → 应用”卸载入口；升级或卸载前会自动请求正在运行的壳退出，不删除 `%LOCALAPPDATA%\DSH WSL Shell` 下的用户数据。
- `package.ps1` / `package.sh` 统一打包脚本：校核版本号、标签和 CHANGELOG 一致性，生成便携 zip、安装包、`SHA256SUMS.txt` 与 `release-notes.md`。
- 发布流程增加标签与版本一致性校验、`[Unreleased]` 暂存检查、SHA-256 校验和、基于 CHANGELOG 的发布说明。

### Changed

- 发布资产统一为 `dsh-wsl-shell-v<version>-windows-x64.zip`、`dsh-wsl-shell-v<version>-windows-x64-setup.exe` 与 `SHA256SUMS.txt`；分支与 Pull Request 构建也会产出安装包和校验和。
- 标签发布可重复运行：已有 GitHub Release 会覆盖上传资产并更新发布说明，不再因重复运行失败。
- 更新 GitHub Actions 依赖到 `actions/checkout@v5` 与 `actions/upload-artifact@v5`。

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
