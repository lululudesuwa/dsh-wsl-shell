# Changelog

本项目按 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/) 的风格记录变更，版本号遵循 [Semantic Versioning](https://semver.org/lang/zh-CN/)。

## [Unreleased]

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
