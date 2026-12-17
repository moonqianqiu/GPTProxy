# assets

- `chatgpt-logo.svg` — ChatGPT / OpenAI 标识的官方 SVG 路径（24×24 viewBox，单色）。
- `chatgpt-logo-256.png` — 生成结果的预览：深色圆角底（`#0D0D0D`，圆角 58/256）+ 白色标识。
- `make-icon.py` — 生成脚本，产出 `src/GPTProxy.Core/Assets/ChatGpt.ico`（16/24/32/48/64/128/256 七种尺寸）。
- `screenshots/` — README 与文档使用的界面截图：`light.png`、`dark.png`（v2.4.2 主界面）和 `dialog-dark.png`（深色帮助对话框）。

## 重新生成

```bash
pip install cairosvg pillow
python3 assets/make-icon.py
```

ICO 是脚本自己拼的，没有用 Pillow 的 ico 编码器：Windows 只对 256×256 那一档认 PNG 压缩条目，更小的尺寸必须是 BMP（DIB）条目，否则资源管理器和 GDI 取图会拿到错色或错位的数据。脚本里 16–128 写成 32 位 BGRA 的 DIB（含 AND 掩码），256 写成 PNG。

图标是 OpenAI 的商标，这里只用于标明本工具启动的是 ChatGPT。
