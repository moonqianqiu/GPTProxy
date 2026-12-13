# ChatGPT 代理助手

让 ChatGPT 桌面版（MSIX 包 `OpenAI.Codex`）**直接走本地代理启动**，不需要开系统代理，也不需要 TUN 模式。

Windows 10/11 专用，.NET 8 + WinUI 3。

[![ci](https://github.com/moonqianqiu/chatgpt-proxy/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/moonqianqiu/chatgpt-proxy/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/moonqianqiu/chatgpt-proxy?label=release&style=flat-square&color=4f8cff)](../../releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-3ddc97.svg)](LICENSE)

## 关于本项目

这是 ChatGPT 桌面版本地代理启动器的**完全重写版**：界面、架构、启动流程、环境变量快照与还原、测试和 CI 都重新设计。当前仓库是独立项目，不是任何仓库的分支，也不再沿用旧版实现。

早期方案参考过 [xztsummer/chatgpt-proxy-manager](https://github.com/xztsummer/chatgpt-proxy-manager) 的问题拆解与实现思路，包括 MSIX 应用带参数激活、Chromium 与 Rust/Node 双网络栈、用户级环境变量补齐。当前代码为独立重写；如果你在找原项目，请访问上面的链接。

本项目使用 MIT 许可，`LICENSE` 中保留了原项目的版权声明。

## 它解决什么问题

ChatGPT 桌面版内部有两套网络栈：

| 组件 | 走什么网络 | 认什么代理配置 |
| --- | --- | --- |
| Chromium 外壳（界面） | Chromium 网络栈 | 只认系统代理或启动参数 `--proxy-server` |
| Rust / Node 组件（模型与会话） | 各自的 HTTP 客户端 | 认 `HTTP_PROXY` / `HTTPS_PROXY` 等环境变量 |

MSIX 应用的快捷方式不能附加启动参数，所以只改环境变量时，界面仍可能卡在启动画面；只开系统代理或 TUN，又会把整台机器的流量一起带走。

本工具的做法：

1. 通过 COM 的 `IApplicationActivationManager` 带 `--proxy-server` 激活 ChatGPT，保留包标识，登录、通知、自动更新不受影响。
2. 写入用户级 `HTTP_PROXY` / `HTTPS_PROXY` / `ALL_PROXY` / `NO_PROXY`，覆盖 Rust / Node 组件。
3. 写入前先快照原值，点“还原”时按原值恢复；`NO_PROXY` 会保留你已有的规则，再追加本机与内网网段。
4. 只创建自己的桌面启动器，不接管系统自带的 ChatGPT 快捷方式。

## 功能

| 能力 | 说明 |
| --- | --- |
| 带代理启动 | COM 激活打包应用并透传 `--proxy-server`，不破坏包标识 |
| 环境变量补齐 | 覆盖 Rust / Node 组件；写入前快照，支持精确还原 |
| 真实连通性测试 | 先探测端口，再用 HTTP `CONNECT chatgpt.com:443` 打通道 |
| 状态面板 | ChatGPT 是否安装、代理端口是否监听、是否已有实例在运行 |
| 桌面启动器 | 可选创建「ChatGPT（本地代理）」快捷方式，双击即带代理启动 |
| 运行日志 | 写入 `ChatGptProxy.exe` 同目录的 `app.log`，界面内可展开 |

明确不做：系统代理、TUN、快捷方式接管、托盘常驻、开机自启、多代理配置、按应用分流、健康监控、macOS 版。

## 对系统的改动

全部在用户级，不需要管理员，随时可还原：

| 位置 | 内容 | 何时 |
| --- | --- | --- |
| `HKCU\Environment` | `HTTP_PROXY` / `HTTPS_PROXY` / `ALL_PROXY` / `NO_PROXY` | 启动 ChatGPT 时写入，点「还原」恢复原值 |
| 桌面 | 「ChatGPT（本地代理）.lnk」，指向本程序 `--launch` | 勾选时创建，还原时删除 |
| `ChatGptProxy.exe` 同目录 | `settings.json`、`environment-snapshot.json`、`app.log` | 首次运行后创建，删掉即清理 |

### 环境变量会影响哪些程序

这四个变量是**用户级**的，影响范围是“之后新启动、并且主动读取代理环境变量”的程序：

- 会受影响：`git`、`curl`、`npm`、`pip`、Go、Rust 工具、部分 Java/.NET 工具，以及部分 Electron/Node 应用。
- 不受影响：已经在运行的程序（环境块在启动时已固定）、Windows 服务、以 SYSTEM 或其他账户运行的计划任务、Windows 更新、WinHTTP/IE 系统代理设置。
- 浏览器一般走系统代理或自身代理设置，不读这四个变量。
- `ALL_PROXY` 目前写成 `http://...`；只认 HTTP 代理的工具没问题，少数把 `ALL_PROXY` 当作 SOCKS 地址的工具可能报错。

`NO_PROXY` 会保留你已有的条目，再追加 `localhost`、`127.0.0.1`、`::1` 和常见内网网段。关闭界面里的「写入用户环境变量」可以跳过这一步，但 ChatGPT 的部分请求可能无法联网。

设置、快照和日志都写在 `ChatGptProxy.exe` 同目录，因此请把程序放在有写入权限的文件夹（例如 `D:\Tools\ChatGptProxy`），不要直接放进 `C:\Program Files`。旧版 `%LOCALAPPDATA%\ChatGptProxy` 不再读取，也不会自动迁移。

## 使用

1. 打开 [Releases](../../releases/latest)，下载 `ChatGptProxy-win-x64-v*.zip` 并解压到一个有写入权限的文件夹。
2. 安装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)（x64）。
3. 启动本地代理客户端（Clash Verge、mihomo、sing-box 等），记下 HTTP 混合端口，默认 `127.0.0.1:7897`。
4. 运行 `ChatGptProxy.exe`，确认代理地址，点「测试连通性」。
5. 点「启动 ChatGPT」。首次会写入环境变量并按需创建桌面快捷方式。

### 还原

点「还原（清理环境变量）」：按启动前的快照恢复四个环境变量，删除本工具创建的桌面快捷方式，可选同时关闭 ChatGPT。之后删除 `ChatGptProxy.exe` 同目录的 `settings.json`、`environment-snapshot.json`、`app.log` 即可完全清理。

## 命令行

```text
ChatGptProxy.exe --launch   # 静默带代理启动（桌面快捷方式使用）
ChatGptProxy.exe --test     # 测试连通性，退出码 0 通过 / 2 未通过
```

## 构建与发布

编译和发布都交给 GitHub Actions：

- `.github/workflows/ci.yml`：PR 只跑单测；push main 跑单测、发布和启动冒烟，但默认不上传产物；手动触发时可勾选 `upload_artifact` 下载构建结果（保留 7 天）。
- `.github/workflows/release.yml`：推送 `v*` tag 时独立完整构建，自动创建 GitHub Release 并附上 `ChatGptProxy-win-x64-v*.zip`。

构建流程：

1. `dotnet test` 跑 42 个单元测试。
2. `msbuild /t:Publish` 发布非打包的 x64 文件夹（Windows App SDK 自包含）。
3. 启动冒烟测试：检查 `resources.pri`、`--test` 退出码和 `app.log` 是否写入 exe 同目录。
4. Release 流程清理运行时文件、压缩成 zip 并上传到 GitHub Release。

发布结果是非打包文件夹，目标机只需装 .NET 8 Desktop Runtime x64。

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

## 致谢与许可

- 思路参考：[xztsummer/chatgpt-proxy-manager](https://github.com/xztsummer/chatgpt-proxy-manager)。感谢原项目对 MSIX 激活、双网络栈和环境变量方案的整理。
- 本项目为独立重写，与原作者无隶属关系。
- 代码使用 [MIT](LICENSE) 许可；`LICENSE` 保留原项目版权声明。
