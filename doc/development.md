# 构建与发布

## 从源码构建

需要 Windows + .NET 10 SDK（WPF 只能在 Windows 上完整运行，Linux 可借助 `EnableWindowsTargeting` 编译）：

```powershell
dotnet restore GPTProxy.sln
dotnet build GPTProxy.sln -c Release
dotnet test src/GPTProxy.Core.Tests/GPTProxy.Core.Tests.csproj -c Release
```

### 标准包：框架依赖单文件

```powershell
dotnet publish src/GPTProxy.App/GPTProxy.App.csproj -c Release -r win-x64 --self-contained false -o publish -p:PublishSingleFile=true
```

产物是单个 `GPTProxy.exe`（约 800 KB），目标机器需要已安装 .NET 10 Desktop Runtime。发布目录里可能同时生成 `.pdb` 调试符号文件，发行时不需要，打包前删掉即可。

- 框架依赖单文件**不支持** `EnableCompressionInSingleFile`（会报 `NETSDK1176`），不过本身不到 1 MB，也不需要压缩。
- 运行时不会向临时目录解压任何文件：托管程序集直接从 exe 内的 bundle 加载，WPF 原生库使用本机已安装的共享运行时。
- 程序自己的配置、日志仍会生成在 `GPTProxy.exe` 同目录。

### 独立版：自包含单文件

```powershell
dotnet publish src/GPTProxy.App/GPTProxy.App.csproj -c Release -r win-x64 --self-contained true -o publish-standalone `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

产物是单个 `GPTProxy.exe`（发布 zip 约 60 MB），目标机器无需安装 .NET。由于启用了原生库自解压，首次启动会把原生组件解压到 `%TEMP%\.net\...` 一类的临时目录，启动会比框架依赖版稍慢。

> WPF 不支持裁剪（trimming）和 NativeAOT，不建议往这两个方向调整发布参数。

## 两种发布包的区别

| 发布包 | 发布方式 | 产物 | 需要 .NET 10 桌面运行时 | 压缩包大小 | 运行时是否解压临时目录 |
| --- | --- | --- | --- | --- | --- |
| `GPTProxy-win-x64-v*.zip` | 框架依赖 + 单文件 | 单个 exe | 需要 | 约 350 KB | 否 |
| `GPTProxy-standalone-win-x64-v*.zip` | 自包含 + 单文件 + 压缩 + 原生库自解压 | 单个 exe | 不需要 | 约 59 MB | 是（首次启动解压原生库） |

## 项目结构

```text
src/
  GPTProxy.Core/        无 UI 依赖的核心逻辑：探测、启动、环境变量快照与还原、连通性检测
  GPTProxy.App/         WPF 界面与启动入口（Diagnostics/ 下是 --shot 用的渲染与文本度量）
  GPTProxy.Core.Tests/  xUnit 单元测试
doc/                    使用、原理、构建与项目说明文档
assets/
  screenshots/          README 与文档使用的界面截图
.github/workflows/
  ci.yml                PR 编译 + 测试；main 额外发布与冒烟
  release.yml           tag v* 时独立构建并创建 Release
```

## CI / Release

- **PR**：只编译、跑单元测试，不发布、不上传产物。
- **push main**：编译、单测、发布、`--test` 与 `--ui-smoke` 冒烟；默认不上传产物。
- **手动触发 `ci`**：可勾选 `upload_artifact`，产物保留 7 天。
- **push tag `v*`**：`release.yml` 独立构建、冒烟、打包标准包与独立版两个 zip，并创建 GitHub Release。