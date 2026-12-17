# GPTProxy

[![Release](https://img.shields.io/github/v/release/moonqianqiu/GPTProxy?style=flat-square&label=release)](https://github.com/moonqianqiu/GPTProxy/releases)
[![CI](https://github.com/moonqianqiu/GPTProxy/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/moonqianqiu/GPTProxy/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/license-MPL--2.0-orange?style=flat-square)](LICENSE)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/Windows-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](https://github.com/moonqianqiu/GPTProxy/releases)

一个只服务 ChatGPT 桌面版的 Windows 本地代理启动器：用 `--proxy-server` 让客户端本体走本地代理，同时让 ChatGPT 内部的 Rust / Node 组件也能联网，而不会殃及系统里其它程序。

不开启系统代理，不安装驱动，不接管网络，不需要管理员权限。

| 浅色 | 深色 |
| --- | --- |
| ![主界面（浅色）](assets/screenshots/light.png) | ![主界面（深色）](assets/screenshots/dark.png) |

## 核心特点

- **只影响 ChatGPT**：不开系统代理、不装驱动、不请求管理员权限，退出后不在系统里留东西。
- **真的检查代理**：先测 TCP 端口，再发 `CONNECT chatgpt.com:443` 验证转发能力。
- **兼容两种安装方式**：支持 Microsoft Store 的 MSIX 版和独立安装版，自动探测并带 `--proxy-server` 启动。
- **环境变量自动还原**：MSIX 版只在启动的一两秒内临时写入代理变量，随后按快照还原；异常残留可一键清理。
- **便携 + 原生 Fluent 界面**：配置、日志和快照都放在 exe 同目录；基于 .NET 10 内置 Fluent 主题，支持跟随系统 / 浅色 / 深色并记住选择。

## 下载与要求

从 [Releases](https://github.com/moonqianqiu/GPTProxy/releases) 下载最新版本。需要 Windows 10 1809+ / Windows 11 x64、ChatGPT Windows 桌面版，以及一个正在运行的本地 HTTP 代理（Clash、Mihomo、v2rayN 等）。

| 发布包 | 大小 | 说明 |
| --- | --- | --- |
| `GPTProxy-win-x64-v*.zip` | 约 350 KB | 框架依赖单文件，解压只有一个 `GPTProxy.exe`，需要已安装 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)，运行时不向临时目录解压 |
| `GPTProxy-standalone-win-x64-v*.zip` | 约 59 MB | 自包含单文件，不需要安装运行时，首次启动会把原生组件解压到临时目录，启动稍慢 |

## 快速开始

1. 下载并解压到一个**有写入权限**的文件夹（不建议直接放进 `Program Files`）。
2. 双击 `GPTProxy.exe`，填写本地代理地址（默认 `127.0.0.1:7897`），点「测试连通性」。
3. 点「启动 ChatGPT」，ChatGPT 会带代理参数启动，临时环境变量随即还原。
4. 需要桌面一键启动时点「创建桌面快捷方式」；界面里的「?」有完整使用说明。

## 文档

| 文档 | 内容 |
| --- | --- |
| [使用指南](doc/usage.md) | 完整功能、使用步骤、程序目录文件与命令行参数 |
| [工作原理与隐私安全](doc/how-it-works.md) | 环境变量临时写入与还原机制、隐私说明、明确不做的事项 |
| [构建与发布](doc/development.md) | 源码构建、项目结构、CI / Release 与两种发布包的区别 |
| [关于本项目](doc/about.md) | 与上游项目的关系、更名历史、图标声明与 License |

## License

[MPL-2.0](LICENSE)