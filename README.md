# ChatGPT 代理助手

让 ChatGPT 桌面版（MSIX 包 `OpenAI.Codex`）**直接走本地代理启动**，不需要开系统代理，也不需要 TUN 模式。

Windows 专用，WinUI 3 界面，.NET 8。

## 功能

| 能力 | 说明 |
| --- | --- |
| 带代理启动 | 通过 COM 激活接口把 `--proxy-server` 传给 ChatGPT 的 Chromium 外壳，保留包标识，登录 / 通知 / 自动更新不受影响 |
| 环境变量补齐 | 写入用户级 `HTTP_PROXY` / `HTTPS_PROXY` / `ALL_PROXY` / `NO_PROXY`，覆盖内部的 Rust / Node 组件；写入前保存原值，还原时按原值恢复 |
| 真实连通性测试 | 先探测端口，再用 HTTP `CONNECT chatgpt.com:443` 打通道，而不是只看端口是否监听 |
| 状态面板 | 只看三件事：ChatGPT 是否安装、代理端口是否监听、是否已有实例在运行 |
| 桌面启动器 | 可选在桌面创建「ChatGPT（本地代理）」快捷方式，双击即以代理方式启动；不接管系统自带的 ChatGPT 快捷方式 |
| 运行日志 | 关键步骤写入 `ChatGptProxy.exe` 同目录的 `app.log`，界面内可展开查看 |

明确不做：系统代理、TUN、快捷方式接管、托盘常驻、开机自启、多代理配置。

## 原理

ChatGPT 桌面版内部有两套网络栈：Chromium 外壳只认系统代理或启动参数 `--proxy-server`，Rust / Node 组件只认环境变量。MSIX 应用的快捷方式又不能附加启动参数，所以本工具用 `IApplicationActivationManager` 带参数激活应用，同时写入用户级环境变量，两半网络栈都覆盖到。

## 对系统的改动

全部在用户级，不需要管理员，随时可还原：

| 位置 | 内容 | 何时 |
| --- | --- | --- |
| `HKCU\Environment` | `HTTP_PROXY` / `HTTPS_PROXY` / `ALL_PROXY` / `NO_PROXY` | 启动 ChatGPT 时写入，点「还原」恢复原值 |
| 桌面 | 「ChatGPT（本地代理）.lnk」，指向本程序 `--launch` | 勾选时创建，还原时删除 |
| `ChatGptProxy.exe` 同目录 | `settings.json`、`environment-snapshot.json`、`app.log` | 首次运行后创建，删掉即清理 |

**关于环境变量**：它们是用户级变量，之后新启动的、主动读取环境变量代理的程序（git、npm、pip、curl、.NET、Rust 工具等）都会走这个代理；已在运行的程序、Windows 服务、系统更新和浏览器不受影响。`NO_PROXY` 会在保留你已有条目的基础上，追加本机与内网网段。关闭界面里的「写入用户环境变量」可以跳过这一步，但 ChatGPT 的部分请求可能无法联网。

设置、快照和日志都写在 `ChatGptProxy.exe` 同目录，因此请把程序放在有写入权限的文件夹（例如 `D:\Tools\ChatGptProxy`），不要直接放进 `C:\Program Files`。从旧版升级时，首次启动会把 `%LOCALAPPDATA%\ChatGptProxy` 里的 `settings.json` 和 `environment-snapshot.json` 搬移到新目录，只迁移一次，不覆盖已有文件。

## 使用

1. 安装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)（x64）。
2. 启动本地代理客户端（Clash Verge、mihomo、sing-box 等），记下 HTTP 混合端口，默认 `127.0.0.1:7897`。
3. 运行 `ChatGptProxy.exe`，确认代理地址，点「测试连通性」。
4. 点「启动 ChatGPT」。首次会写入环境变量并按需创建桌面快捷方式。

### 还原

点「还原（清理环境变量）」：按启动前的快照恢复四个环境变量，删除本工具创建的桌面快捷方式，可选同时关闭 ChatGPT。之后删除 `ChatGptProxy.exe` 同目录的 `settings.json`、`environment-snapshot.json`、`app.log` 即可完全清理。

## 命令行

```text
ChatGptProxy.exe --launch   # 静默带代理启动（桌面快捷方式使用）
ChatGptProxy.exe --test     # 测试连通性，退出码 0 通过 / 2 未通过
```

## 构建

CI 在 GitHub Actions 的 `windows-latest` 上完成编译、单测与发布（见 `.github/workflows/build.yml`）。本地构建需要 Windows + .NET 8 SDK：

```powershell
dotnet test src/ChatGptProxy.Core.Tests/ChatGptProxy.Core.Tests.csproj -c Release
dotnet publish src/ChatGptProxy.App/ChatGptProxy.App.csproj -c Release -p:Platform=x64 -o publish
```

发布结果是**非打包**的文件夹（Windows App SDK 自包含），目标机只需装 .NET 8 Desktop Runtime。

## 已知限制

- 登录页由默认浏览器打开，而浏览器只认系统代理。需要重新登录时，请临时开启一次系统代理；本工具不再自动修改系统代理。
- 任务栏固定的原 ChatGPT 图标仍会直连启动，建议改为固定本工具创建的桌面快捷方式。
- 未做代码签名，首次运行可能出现 SmartScreen 提示。
- Windows 10 1809+ / Windows 11；Mica 材质仅在 Windows 11 生效，其余系统回退为普通背景。

## 目录结构

```
src/
  ChatGptProxy.Core/        探测、启动、环境变量快照、连通性测试（无 UI 依赖）
  ChatGptProxy.App/         WinUI 3 界面
  ChatGptProxy.Core.Tests/  xUnit 单元测试
.github/workflows/          CI
```

## 许可

[MIT](LICENSE)
