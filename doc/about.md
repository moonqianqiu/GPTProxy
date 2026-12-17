# 关于本项目

## 与上游的关系

早期实现参考过 [`xztsummer/chatgpt-proxy-manager`](https://github.com/xztsummer/chatgpt-proxy-manager)，但代码、界面和功能均已重新设计：从 v2.1.8 起是一次完全重写（改用 WPF + .NET 8，重新设计 Core 分层、环境变量快照与还原、连通性检测和界面，并去掉 macOS、快捷方式接管、临时系统代理、多代理/托盘/自启等非核心功能）；更早的版本也已经脱离该仓库，当前代码与该仓库没有任何关系，仓库同样不在它的 fork network 里。当前最新版本已升级到 WPF + .NET 10。

重写后的 v2.1.x 仍叫「ChatGPT 代理助手」，从 v2.2.0 起程序名、快捷方式与发布包统一更名为 GPTProxy。

当前 GPTProxy 代码为完全独立重写，不包含上游项目代码。项目当前采用 MPL-2.0 协议；v2.4.2 及更早版本曾按 MIT 协议发布。

## 图标声明

快捷方式图标使用 ChatGPT / OpenAI 的标识，该标识归 OpenAI 所有，这里仅用于标明本工具启动的是 ChatGPT；`assets/` 下的源文件取自公开的官方标识 SVG。

## License

[MPL-2.0](../LICENSE)