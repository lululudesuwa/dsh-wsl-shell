# 安全策略

## 报告问题

请通过 GitHub 仓库 Security 标签页的 “Report a vulnerability” 私下报告，不要公开提交带有 token 的启动 URL、cookie 或未脱敏日志。DSH 的启动 URL 等同于临时凭据。

## 范围

属于本项目范围的问题包括：

- 日志、错误页、设置或崩溃报告中泄漏 DSH token；
- 启动命令、设置或路径处理导致的命令注入；
- 进程控制问题（错误地结束非本壳启动的 DSH、残留进程）；
- WebView2 配置导致的不安全导航或凭据暴露。

以下问题请向对应上游报告：DeepSeek Harness 本体、Microsoft Edge WebView2 Runtime、Windows 或第三方插件。
