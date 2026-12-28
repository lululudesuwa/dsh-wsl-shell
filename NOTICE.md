# 第三方组件与品牌资源

本项目代码以 MIT 许可证发布（见 [LICENSE](LICENSE)）。以下内容不适用该许可或另有许可：

## Microsoft Edge WebView2 SDK

- 版本：1.0.4402.50
- 来源：<https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4402.50>
- 仓库内文件：`third_party/webview2/Microsoft.Web.WebView2.Core.dll`、`Microsoft.Web.WebView2.WinForms.dll`、`WebView2Loader.dll`（x64）
- 许可：Microsoft 的 BSD 风格许可，全文见 `third_party/webview2/LICENSE.txt`；构建时复制为 `dist/NOTICE-WebView2.txt`。
- 用途：在 WinForms 窗口中承载 DSH Web UI。

## DSH 图标与名称

- `assets/icon-512.png` 取自 DeepSeek Harness Web 前端（`@deepseek-ai/dsh-web-frontend/dist/icon-512.png`），`assets/app.ico` 由它缩放生成；用于 exe、窗口和托盘图标。
- DeepSeek Harness、DeepSeek 的名称与图标归其权利人所有，**不在本项目的 MIT 许可范围内**。
- 本项目是非官方的第三方工具，与 DeepSeek 没有关联，也不受其认可或赞助。

## .NET Framework

- 构建时使用 Windows 自带的 .NET Framework 4.x 编译器（`csc.exe`），程序运行在系统自带的 .NET Framework 4.x 上；发布包不包含 .NET Framework 运行时。

## Inno Setup

- 仅构建时用于生成 Windows 安装包（`installer.iss`），不随程序分发。Inno Setup 由其作者按自己的许可发布，见 <https://jrsoftware.org/isinfo.php>。
