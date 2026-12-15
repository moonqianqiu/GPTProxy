# assets

`chatgpt-logo.svg` — ChatGPT / OpenAI 标识的官方 SVG 路径（24×24 viewBox，单色）。

`chatgpt-logo-256.png` — 把上面的 SVG 渲染成 256px 后，放在深色圆角底（`#0D0D0D`，圆角 58/256）上的效果图，仅用于预览。

`../src/GPTProxy.Core/Assets/ChatGpt.ico` — 由上面两步生成的多尺寸图标（16/24/32/48/64/128/256），作为嵌入资源随程序发布，创建桌面快捷方式时释放到程序目录。

重新生成（需要 `cairosvg` 和 `Pillow`）：

```bash
python3 -c "import cairosvg; cairosvg.svg2png(url='assets/chatgpt-logo.svg', write_to='/tmp/knot.png', output_width=1024, output_height=1024)"
python3 - <<'PY'
from PIL import Image, ImageDraw
knot = Image.open('/tmp/knot.png').convert('RGBA')
size, inner = 256, 168
tile = Image.new('RGBA', (size, size), (0, 0, 0, 0))
ImageDraw.Draw(tile).rounded_rectangle([0, 0, size-1, size-1], radius=58, fill=(13, 13, 13, 255))
glyph = knot.resize((inner, inner), Image.LANCZOS)
white = Image.new('RGBA', (inner, inner), (0, 0, 0, 0))
white.paste(Image.new('RGBA', (inner, inner), (255, 255, 255, 255)), (0, 0), glyph.split()[3])
tile.alpha_composite(white, ((size-inner)//2, (size-inner)//2))
tile.save('src/GPTProxy.Core/Assets/ChatGpt.ico', format='ICO',
          sizes=[(16,16),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)])
PY
```

图标是 OpenAI 的商标，这里只用于标明本工具启动的是 ChatGPT。
