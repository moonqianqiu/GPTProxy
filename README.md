# GPTProxy

一个只服务 ChatGPT 桌面版的 Windows 本地代理启动器：把本地 HTTP 代理地址交给 ChatGPT，并在启动瞬间临时写入用户级代理环境变量，让 ChatGPT 内部的 Rust / Node 组件也能正常联网；ChatGPT 启动完成后立即按原始值还原。

**v2.1 系列是 WPF + .NET 8 的完全重写版本**，从 v2.2.0 起产品更名为 GPTProxy（程序名、快捷方式、发布包同步改名），不是任何仓库的分支。项目以 MIT 协议开源，早期实现参考过 [`xztsummer/chatgpt-proxy-manager`](https://github.com/xztsummer/chatgpt-proxy-manager)，但代码、界面和功能均已重新设计。

---

## 它解决什么问题

ChatGPT Windows 客户端本身不提供代理设置。常见的做法是开启系统代理或 TUN，但这会影响整机所有程序，而且部分代理工具的系统代理只覆盖浏览器，ChatGPT 内部的 Rust / Node 组件仍然连不上。

本工具只做三件事：

1. 找到已安装的 ChatGPT 桌面版；
2. 检测本地代理端口是否可用；
3. 用 `--proxy-server` 参数启动 ChatGPT，并在启动瞬间临时写入用户级环境变量（启动完成后立即还原）。

它不开启系统代理，不安装驱动，不接管网络，也不需要管理员权限。

---

## 功能

- **定位 ChatGPT**：支持 Microsoft Store / MSIX 打包版和独立安装版。
- **代理连通性检测**：先测 TCP 端口，再发 HTTP `CONNECT` 请求确认代理真的能转发，而不是只看端口是否打开。
- **带代理启动**：通过 COM `IApplicationActivationManager` 激活 MSIX 应用，或直接启动独立版 exe；已运行时切换到前台。
- **代理不一致实例处理**：检测到 ChatGPT 已运行但没走代理、或代理地址与当前设置不一致时，界面标出实际地址并提示是否关闭后按当前设置重启。
- **临时环境变量**：MSIX 版在启动时把 `HTTP_PROXY`、`HTTPS_PROXY`、`ALL_PROXY`、`NO_PROXY` 写入 `HKCU\Environment`，ChatGPT 进程创建完就按快照还原；独立版不写注册表，只把这四个变量注入 ChatGPT 子进程。两种情况变量都只在启动的那一两秒存在，不会把之后打开的命令行程序一起带进代理。
- **统一图标**：exe、窗口、任务栏与桌面快捷方式使用同一枚图标（深绿圆角底 + 白色折线箭头：从本地出发、经代理转发）。
- **保留用户 `NO_PROXY`**：在用户已有规则后追加 `localhost`、回环地址和内网网段，不覆盖用户自己的配置。
- **桌面快捷方式**：由「创建桌面快捷方式」按钮显式管理，创建后可原地切换为「移除桌面快捷方式」；只创建和删除自己的快捷方式，不接管系统里的 ChatGPT 快捷方式，启动时不会自动创建。
- **单实例保护**：同一时间只保留一个主界面；启动流程带跨进程互斥，避免连续双击快捷方式时两个实例互相把对方写入的环境变量当成用户原值。
- **便携数据**：`settings.json`、`environment-snapshot.json`、`app.log` 全部放在 `GPTProxy.exe` 同目录。
- **命令行**：支持 `--launch` 静默启动、`--test` 连通性自检、`--ui-smoke` 界面冒烟测试、`--shot=<路径>` 把界面渲染成 PNG。

### 明确不做

- 多代理配置、端口自动探测、托盘常驻、开机自启；
- 按应用分流、代理健康监控与失败回退；
- 系统代理、TUN、驱动、服务；
- 接管系统已有的 ChatGPT 快捷方式；
- 20 秒临时系统代理；
- macOS 版本；
- 旧版本数据迁移。

---

## 工作原理

1. **探测应用**：查询 MSIX 包信息，找不到时再检查常见安装目录和注册表。
2. **探测端口**：对配置的 `host:port` 做 TCP 连接；通过后发送 `CONNECT example.com:443`，验证代理转发能力。
3. **临时写入环境变量**（仅 MSIX 版）：第一次启动时把四个变量的原值保存到 `environment-snapshot.json`，写入当前代理地址；ChatGPT 进程创建后立即按快照还原。独立版跳过这一步，改为启动子进程时直接注入。
4. **启动 ChatGPT**：MSIX 版使用 `IApplicationActivationManager` 带 `--proxy-server=http://host:port` 激活；独立版直接以该参数启动 exe。
5. **还原**：读取快照，恢复原值；如果变量在工具之外被其它程序改过，则保留现值并在日志中说明。日常启动会在第 4 步之后自动完成这一步；界面上的「清理残留」按钮用于处理异常退出留下的残留变量和快照，只在检测到确实有残留时才可点击。

---

## 系统要求

- Windows 10 1809 或更高版本 / Windows 11，x64；
- [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)（框架依赖，不随包附带）；
- ChatGPT Windows 桌面版；
- 一个正在运行的本地 HTTP 代理（例如 Clash、Mihomo、v2rayN 等）。

> 发布包有两种，按需选择：
>
> - **轻量版** `GPTProxy-win-x64-v*.zip`：约 226 KB，需要系统已安装 **.NET 8 Desktop Runtime**；
> - **独立版** `GPTProxy-standalone-win-x64-v*.zip`：约 63 MB，单文件自包含，不需要安装 .NET 运行时，首次启动会解压原生组件到临时目录，启动稍慢。
>
> 这是 .NET 桌面应用常见的发布方式：轻量包给已装运行时的用户，独立包给不想装运行时的用户。

---

## 使用

1. 从 [Releases](https://github.com/moonqianqiu/chatgpt-proxy/releases) 下载对应包：
   - 已安装 .NET 8 Desktop Runtime：选 `GPTProxy-win-x64-v*.zip`；
   - 不想安装运行时：选 `GPTProxy-standalone-win-x64-v*.zip`。
2. 解压到一个**有写入权限**的文件夹（不要放在 `Program Files` 下，除非你确认该目录可写）。
3. 双击 `GPTProxy.exe`。
4. 填写本地代理地址，默认 `127.0.0.1:7897`；点击「测试连通性」。
5. 点击「启动 ChatGPT」。启动时按需临时写入环境变量，ChatGPT 进程创建完成后立即还原。
6. 需要从桌面一键启动时，点击「创建桌面快捷方式」；不再需要时同一按钮变为「移除桌面快捷方式」，点击即可删除（只会删除指向本程序的快捷方式）。
7. 如果程序异常退出留下了环境变量或快照，「清理残留」会变为可点击，顶部也会提示“环境变量里还留着代理”，点击即按快照恢复原值并清掉快照；平时它是灰色的。
8. 左上角标题旁的「?」里有环境变量写入时机、快捷方式和清理残留的说明。

程序目录下会出现：

| 文件 | 说明 |
| --- | --- |
| `settings.json` | 代理地址等配置 |
| `environment-snapshot.json` | 环境变量原始值，用于还原 |
| `app.log` | 运行日志，超过 1 MB 自动滚动为 `app.log.old` |

---

## 命令行

```text
GPTProxy.exe --launch      # 静默启动 ChatGPT（供快捷方式使用）
GPTProxy.exe --test        # 只做连通性测试；0=通过，2=失败
GPTProxy.exe --ui-smoke    # 创建窗口、改端口、点击测试按钮后退出（CI 用）
GPTProxy.exe --shot=out.png  # 把主界面渲染成 PNG，并记录文本元素的实测高度（排查排版用）
```

---

## 从源码构建

需要 Windows + .NET 8 SDK（WPF 只能在 Windows 上完整运行，Linux 可借助 `EnableWindowsTargeting` 编译）：

```powershell
dotnet restore GPTProxy.sln
dotnet build GPTProxy.sln -c Release
dotnet test src/GPTProxy.Core.Tests/GPTProxy.Core.Tests.csproj -c Release
dotnet publish src/GPTProxy.App/GPTProxy.App.csproj -c Release -r win-x64 --self-contained false -o publish
```

轻量版产物在 `publish/`，包含 `GPTProxy.exe`、`GPTProxy.dll`、`GPTProxy.Core.dll`、`System.Management.dll` 和运行时配置文件。

独立版：

```powershell
dotnet publish src/GPTProxy.App/GPTProxy.App.csproj -c Release -r win-x64 --self-contained true -o publish-standalone `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

产物是单个 `GPTProxy.exe`（约 66 MB），不需要目标机器安装 .NET。

### 项目结构

```text
src/
  GPTProxy.Core/        无 UI 依赖的核心逻辑
  GPTProxy.App/         WPF 界面与启动入口
  GPTProxy.Core.Tests/  xUnit 单元测试
.github/workflows/
  ci.yml                    PR 编译 + 测试；main 额外发布和冒烟
  release.yml               tag v* 时独立构建并创建 Release
```

---

## CI / Release

- **PR**：只编译和跑单元测试，不发布、不上传产物。
- **push main**：编译、单测、发布、`--test` 与 `--ui-smoke` 冒烟；默认不上传 artifact。
- **手动触发 `ci`**：可勾选 `upload_artifact`，产物保留 7 天。
- **push tag `v*`**：`release.yml` 独立构建、冒烟、打包轻量版和独立版两个 zip，并创建 GitHub Release。

---

## 隐私与安全

- 不联网、不上传数据、不含遥测；
- 只读写当前用户注册表 `HKCU\Environment`（仅 MSIX 版需要，独立版不写注册表），不请求管理员权限；
- 不修改系统代理、不安装服务或驱动；
- 环境变量只在启动 ChatGPT 的一两秒内存在，ChatGPT 的进程树继承后即还原；之后打开的命令行程序（git / npm / pip / curl 等）读不到这些变量；
- 还原时按快照恢复；如果用户在工具之外改过变量，保留用户现值；
- 还原成功后快照文件即刻删除，不会拿过期基线去覆盖你后来自己设的代理。

---

## 与上游的关系

本项目最初参考了 `xztsummer/chatgpt-proxy-manager` 的思路，从 v2.1.8 起已经是一次完全重写：

- 从 WinUI 3 + Windows App SDK 迁移到 **WPF + .NET 8**；
- 重新设计 Core 分层、环境变量快照/恢复、代理连通性检测和界面；
- 删除 macOS、快捷方式接管、临时系统代理、多代理/托盘/自启等非核心功能；
- 仓库已离开原 fork network，main 只保留重写后的历史。

原项目采用 MIT 协议；本项目同样使用 MIT，并在 `LICENSE` 中保留原作者的版权声明。

---

## License

MIT
