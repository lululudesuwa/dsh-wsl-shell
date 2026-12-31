# 第三方组件与品牌资源

本项目代码以 MIT 许可证发布（见 [LICENSE](LICENSE)）。以下内容不适用该许可或另有许可：

## Microsoft Edge WebView2 SDK

- 版本：1.0.4402.50
- 来源：<https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4402.50>
- 引入方式：通过 `DshWslShell.csproj` 的 `PackageReference` 从 NuGet 还原；发布包中的 WebView2 DLL 由该包提供。
- 仓库内文件：仅保留许可文本 `third_party/webview2/LICENSE.txt`；构建时复制为 `dist/NOTICE-WebView2.txt`。
- 许可：Microsoft 的 BSD 风格许可。
- 用途：在 WPF 主窗口中承载 DSH Web UI；设置对话框仍使用 WinForms。

## DSH 图标与名称

- `assets/icon-512.png` 取自 DeepSeek Harness Web 前端（`@deepseek-ai/dsh-web-frontend/dist/icon-512.png`），`assets/app.ico` 由它缩放生成；用于 exe、窗口和托盘图标。
- DeepSeek Harness、DeepSeek 的名称与图标归其权利人所有，**不在本项目的 MIT 许可范围内**。
- 本项目是非官方的第三方工具，与 DeepSeek 没有关联，也不受其认可或赞助。

## .NET 8

- 构建需要 .NET 8 SDK；发布包以 self-contained 方式包含 .NET 8 运行时与 WPF 组件。.NET 由 Microsoft 按 MIT 许可发布，见 <https://github.com/dotnet/runtime/blob/main/LICENSE.TXT>。

## Inno Setup

- 仅构建时用于生成 Windows 安装包（`installer.iss`），不随程序分发。Inno Setup 由其作者按自己的许可发布，见 <https://jrsoftware.org/isinfo.php>。
