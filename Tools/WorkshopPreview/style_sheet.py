"""Build the art guide's visual comparison from unmodified host renders."""
from pathlib import Path
import os
from PIL import Image, ImageDraw, ImageFont

root = Path(__file__).resolve().parents[2]
preview = root / 'bin' / 'Preview'
fonts = Path(os.environ['WINDIR']) / 'Fonts'
bg, card = (31, 35, 39), (42, 47, 51)
paper, note, accent = (238, 241, 240), (194, 204, 207), (139, 211, 180)
page = Image.new('RGB', (1368, 1408), bg)
draw = ImageDraw.Draw(page)


def label(x, y, s, size, color=paper, bold=False, anchor='lt'):
    font = ImageFont.truetype(str(fonts / ('msyhbd.ttc' if bold else 'msyh.ttc')), size)
    draw.text((x, y), s, font=font, fill=color, anchor=anchor)


def panel(x, y, w, h):
    draw.rectangle((x, y, x + w - 1, y + h - 1), fill=card)


label(36, 28, '工业时代  /  反黑盒', 24, accent, True)
label(36, 73, '从方块到产线', 44, bold=True)
label(1330, 105, '部件对照    /    相同机位和光照', 23, note, anchor='rm')
# Reference numbers follow References() in Program.cs. Both icons use the same scale.
for column, (title, ids, caption) in enumerate([
    ('生存战争', (0, 1), '看体块、像素尺度和明暗分面'),
    ('工业时代 2', (8, 15), '看钢板折边、暗槽和进料口'),
    ('反黑盒', (23, 28), '看露出的机构和工件通道'),
]):
    x = 36 + column * 438
    panel(x, 147, 420, 294)
    label(x+21, 165, title, 26, bold=True)
    for j, i in enumerate(ids):
        with Image.open(preview / f'ref-{i:02d}.png') as src:
            page.paste(src.convert('RGB').resize((182, 182), Image.Resampling.LANCZOS),
                       (x+20+j*196, 199))
    label(x+21, 394, caption, 22, note)

# Pixel coordinates below refer to the regular fixture's 960 × 640 operator view.
# Leave all three target areas visible. The overlay is confined to this document.
with Image.open(root / 'Art' / 'Operator.png') as src:
    if src.size != (960, 640):
        raise ValueError('Review the new player camera before relocating the three callouts.')
    page.paste(src.crop((0, 110, 960, 640)), (36, 463))
panel(1012, 463, 320, 530)
label(1035, 492, '玩家站在操作侧', 27, bold=True)
for i, (origin, target, title, lines) in enumerate([
    ((205, 364), (332, 449), '先看工件', ('浅色钢板落在深绿带面，', '轮廓和行进方向都清楚。')),
    ((719, 154), (644, 326), '再看接触', ('冲头下方留出观察口，', '铜锭受压的位置清楚可见。')),
    ((275, 284), (436, 358), '最后追出口', ('蓝底箭头标出侧路，转盘', '上的白箭头表示当前出口。')),
], 1):
    x, y = origin[0]+36, origin[1]+353
    u, v = target[0]+36, target[1]+353
    for thickness, color in [(5, bg), (2, paper)]:
        draw.line((x, y, u, v), fill=color, width=thickness)
    draw.ellipse((u-6,v-6,u+6,v+6), outline=paper, fill=bg, width=2)
    draw.ellipse((x-21,y-21,x+21,y+21), fill=bg, outline=accent, width=3)
    label(x, y-1, str(i), 23, paper, True, 'mm')
    top = 562 + (i-1)*143
    label(1035, top, f'0{i}   {title}', 24, accent, True)
    for j, line in enumerate(lines):
        label(1035, top+42+31*j, line, 21, note)

panel(36, 1015, 1296, 353)
label(59, 1040, '侧视检查    /    杆身与引擎、飞轮同轴', 26, bold=True)
label(1307, 1056, '轴心高度  0.5 格', 22, accent, True, 'rm')
with Image.open(preview / 'Transmission' / 'engine-axis.png') as src:
    page.paste(src.convert('RGB').crop((0, 51, 1152, 333)), (108, 1081))
page.save(root / 'docs' / '美术对照.png', optimize=True)
