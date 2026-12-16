# GPTProxy

一个只服务 ChatGPT 桌面版的 Windows 本地代理启动器：用 `--proxy-server` 让客户端本体走本地代理，同时让 ChatGPT 内部的 Rust / Node 组件也能联网，而这两步都不会殃及系统里其它程序。

不开启系统代理，不安装驱动，不接管网络，不需要管理员权限。

---

## 它解决什么问题

ChatGPT Windows 客户端本身不提供代理设置。常见做法是开系统代理或 TUN，但那样会影响整机所有程序；而部分代理工具的系统代理只覆盖浏览器，ChatGPT 内部的 Rust / Node 组件照样连不上。

本工具只做三件事：

1. 找到已安装的 ChatGPT 桌面版；
2. 检测本地代理端口是否真的能转发；
3. 用 `--proxy-server` 参数启动 ChatGPT，并在启动那一两秒临时写入用户级环境变量，进程建好后立即还原。

---

## 功能

- **定位 ChatGPT**：优先查 MSIX 包仓库，找不到再回退到 5 个常见安装目录，兼容 Microsoft Store 打包版和独立安装版。
- **代理连通性检测**：先测 TCP 端口，再发 HTTP `CONNECT chatgpt.com:443`，确认代理真的能转发，而不是只看端口是否打开。
- **带代理启动**：MSIX 版通过 COM `IApplicationActivationManager` 激活，独立版直接拉起 exe，参数都是 `--proxy-server=http://host:port`；已在运行时切换到前台。
- **代理不一致实例处理**：检测到 ChatGPT 在跑但没走代理、或命令行里的代理地址与当前设置不一致，界面标出实际地址，并询问是否关闭后按当前设置重启。
- **临时环境变量**：MSIX 版在启动时把 `HTTP_PROXY`、`HTTPS_PROXY`、`ALL_PROXY`、`NO_PROXY` 写入 `HKCU\Environment`，进程创建完就按快照还原；独立版不写注册表，只把这四个变量注入 ChatGPT 子进程。两种情况变量都只在启动的一两秒存在，不会把之后打开的命令行程序一起带进代理。
- **保留用户 `NO_PROXY`**：在用户已有规则后追加 `localhost`、回环地址和内网网段，不覆盖用户自己的配置。
- **桌面快捷方式**：由「创建桌面快捷方式」按钮显式管理，创建后原地变为「移除桌面快捷方式」；名字是「PChatGPT」，描述是「本地代理启动 ChatGPT」，图标用 ChatGPT 的官方标识——仓库里内置了一份 16/24/32/48/64/128/256 七种尺寸的 ico（源文件见 `assets/chatgpt-logo.svg`），创建快捷方式时释放到程序目录，因此各种缩放下都清晰，也不依赖本机是否装过 ChatGPT。只动自己创建的那个，不接管系统里已有的 ChatGPT 快捷方式；启动时不会自动创建，也不会自动改已有快捷方式的图标，全靠这两个按钮。
- **环境变量状态可读**：顶部第三个状态标签显示真实状态——`未占用` / `启动后已还原` / `有残留`（黄色），独立安装版显示「不写注册表」。
- **清理残留**：按快照还原异常退出时留下的变量、删除自己创建的快捷方式；没有可清理内容时按钮置灰。检测不到残留但环境里还留着代理时，顶部单独给出提示。
- **单实例保护**：同一时间只保留一个主界面；启动流程带跨进程互斥，避免连续双击快捷方式时两个实例互相把对方写入的值当成用户原值。
- **便携数据**：`settings.json`、`environment-snapshot.json`、`app.log` 都放在 `GPTProxy.exe` 同目录。
- **界面一致**：主窗口与所有提示框（使用说明、确认框）共用一套样式，不出现系统 MessageBox；控件外观基于 .NET 10 内置 Fluent 主题（不引入第三方 UI 库），标题栏按钮可在「跟随系统 / 浅色 / 深色」三档间切换，选择保存在 `settings.json` 的 `ThemeMode` 字段。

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

1. **探测应用**：读 MSIX 包仓库里的包信息（`AppxManifest.xml` 拿 AUMID、版本与可执行文件），找不到再依次试 5 个常见安装目录。
2. **探测端口**：对配置的 `host:port` 做 TCP 连接；通过后再发 `CONNECT chatgpt.com:443`，验证代理的转发能力。
3. **临时写入环境变量**（仅 MSIX 版）：第一次启动时把四个变量的原值存进 `environment-snapshot.json`，再写入当前代理地址。快照里同时记下“这次写的是什么”，还原时才能区分“我们写的”和“用户后改的”。
4. **启动 ChatGPT**：MSIX 版用 `IApplicationActivationManager` 带 `--proxy-server=http://host:port` 激活；独立版直接以该参数启动 exe，并把变量注入子进程环境。
5. **还原**：等进程真正建完（约 0.8 秒）后读快照恢复原值；变量在工具之外被改过则保留现值，并在日志里说明。还原成功即删除快照，避免下次启动按过期基线判断。

界面上的「清理残留」处理的是异常退出留下的残留变量与快照，正常使用不会留下东西。

---

## 系统要求

- Windows 10 1809 或更高版本 / Windows 11，x64；
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)（仅轻量版需要）；
- ChatGPT Windows 桌面版；
- 一个正在运行的本地 HTTP 代理（Clash、Mihomo、v2rayN 等）。

发布包有两种：

| 包 | 大小 | 说明 |
| --- | --- | --- |
| `GPTProxy-win-x64-v*.zip` | 约 345 KB | 框架依赖，需要已安装 .NET 10 Desktop Runtime |
| `GPTProxy-standalone-win-x64-v*.zip` | 约 59 MB | 自包含单文件，不需要运行时，首次启动会解压原生组件到临时目录，启动稍慢 |

---

## 使用

1. 从 [Releases](https://github.com/moonqianqiu/GPTProxy/releases) 下载对应包。
2. 解压到一个**有写入权限**的文件夹（别放 `Program Files` 下，除非确认该目录可写）。
3. 双击 `GPTProxy.exe`。
4. 填写本地代理地址，默认 `127.0.0.1:7897`，点「测试连通性」。
5. 点「启动 ChatGPT」，成功后 ChatGPT 带代理起来，环境变量随即还原。
6. 需要桌面一键启动时点「创建桌面快捷方式」；同一按钮会变为「移除桌面快捷方式」。
7. 若上次异常退出留下残留，顶部会提示“环境变量里还留着代理”，「清理残留」同时变为可点，点击即按快照恢复原值。
8. 标题栏左侧的「?」里有环境变量写入时机、快捷方式和清理残留的说明。

程序目录下会出现：

| 文件 | 说明 |
| --- | --- |
| `settings.json` | 代理地址等配置 |
| `environment-snapshot.json` | 环境变量原始值，用于还原；还原成功后即删除 |
| `PChatGPT.ico` | 快捷方式用的图标（从内置资源释放，多尺寸） |
| `app.log` | 运行日志，超过 1 MB 滚动为 `app.log.old` |

---

## 命令行

```text
GPTProxy.exe --launch        # 静默启动 ChatGPT（供快捷方式使用）
GPTProxy.exe --test          # 只做连通性测试；0=通过，2=失败
GPTProxy.exe --ui-smoke      # 创建窗口、改端口、点测试按钮后退出（CI 用）
GPTProxy.exe --shot=out.png  # 把主界面渲染成 PNG，并记录文本元素实测高度（排查排版用）
```

---

## 从源码构建

需要 Windows + .NET 10 SDK（WPF 只能在 Windows 上完整运行，Linux 可借助 `EnableWindowsTargeting` 编译）：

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

产物是单个 `GPTProxy.exe`（约 65 MB），目标机器无需安装 .NET。

### 项目结构

```text
src/
  GPTProxy.Core/        无 UI 依赖的核心逻辑：探测、启动、环境变量快照与还原、连通性检测
  GPTProxy.App/         WPF 界面与启动入口（Diagnostics/ 下是 --shot 用的渲染与文本度量）
  GPTProxy.Core.Tests/  xUnit 单元测试
.github/workflows/
  ci.yml                PR 编译 + 测试；main 额外发布与冒烟
  release.yml           tag v* 时独立构建并创建 Release
```

---

## CI / Release

- **PR**：只编译、跑单元测试，不发布、不上传产物。
- **push main**：编译、单测、发布、`--test` 与 `--ui-smoke` 冒烟；默认不上传产物。
- **手动触发 `ci`**：可勾选 `upload_artifact`，产物保留 7 天。
- **push tag `v*`**：`release.yml` 独立构建、冒烟、打包轻量版与独立版两个 zip，并创建 GitHub Release。

---

## 隐私与安全

- 不联网、不上传数据、不含遥测；
- 只读写当前用户的 `HKCU\Environment`（仅 MSIX 版需要，独立版不写注册表），不请求管理员权限；
- 不修改系统代理、不安装服务或驱动；
- 环境变量只在启动 ChatGPT 的一两秒内存在，进程树继承后即还原，之后打开的 git / npm / pip / curl 读不到；
- 还原按快照进行；用户在工具之外改过的值保留现值，不会被冲掉；
- 还原成功后立刻删除快照，不会拿过期基线覆盖你后来自己设的代理。

---

## 与上游的关系

早期实现参考过 [`xztsummer/chatgpt-proxy-manager`](https://github.com/xztsummer/chatgpt-proxy-manager)，但代码、界面和功能均已重新设计：从 v2.1.8 起是一次完全重写（改用 WPF + .NET 8，重新设计 Core 分层、环境变量快照与还原、连通性检测和界面，并去掉 macOS、快捷方式接管、临时系统代理、多代理/托盘/自启等非核心功能）；更早的版本也已经脱离该仓库，当前代码与该仓库没有任何关系，仓库同样不在它的 fork network 里。当前最新版本已升级到 WPF + .NET 10。

重写后的 v2.1.x 仍叫「ChatGPT 代理助手」，从 v2.2.0 起程序名、快捷方式与发布包统一更名为 GPTProxy。

原项目与本项目都采用 MIT 协议，`LICENSE` 中保留原作者的版权声明。

快捷方式图标使用 ChatGPT / OpenAI 的标识，该标识归 OpenAI 所有，这里仅用于标明本工具启动的是 ChatGPT；`assets/` 下的源文件取自公开的官方标识 SVG。

---

## License

MIT