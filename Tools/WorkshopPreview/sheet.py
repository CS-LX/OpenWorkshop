"""Compose the quick reference from game-rendered block icons, without retouching their materials."""
from pathlib import Path
from PIL import Image, ImageFont, ImageDraw
import os
root=Path(__file__).resolve().parents[2]
source=root/'bin'/'Preview'
fonts=Path(os.environ['WINDIR'])/'Fonts'
def font(px,bold=False): return ImageFont.truetype(str(fonts/('msyhbd.ttc' if bold else 'msyh.ttc')),px)
bg=(31,35,39); card=(42,47,51); white=(235,237,234); muted=(188,198,201); accent=(125,195,164)
out=Image.new('RGB',(1176,1140),bg)
d=ImageDraw.Draw(out)
d.text((37,25),'工业时代  /  反黑盒',font=font(26,True),fill=accent)
d.text((37,66),'九种部件，三种冲头用法',font=font(40,True),fill=white)
d.text((1135,102),'工位搭建手册    01',font=font(20),fill=muted,anchor='rs')
data=[
    (20,'手摇驱动座','点击蓄力，潜行换挡'),
    (21,'万向联轴座','点顶面转向，点侧面离合'),
    (23,'偏心冲头','顶盖箭头对准相邻台面'),
    (24,'不锈钢平砧','配冲头，两次压成板'),
    (25,'合金齿砧','配冲头，三次碎成矿粉'),
    (22,'镀锌辊道','直送，或配冲头横推'),
    (27,'橡胶轮取料台','从背后的箱子逐件取料'),
    (28,'绿面连续带','同向接长，共用首尾滚筒'),
    (26,'摆臂分流台','交替分路，或按样品分拣')]
for j,(idx,name,description) in enumerate(data):
    x,y=36+(j%3)*372,146+(j//3)*321
    d.rectangle((x,y,x+358,y+307),fill=card)
    im=Image.open(source/f'ref-{idx:02d}.png').convert('RGB')
    out.paste(im.crop((0,16,256,231)),(x+51,y+1))
    d.text((x+14,y+11),str(j+1).zfill(2),font=font(16,True),fill=accent)
    d.text((x+179,y+211),name,font=font(26,True),fill=white,anchor='mt')
    d.text((x+179,y+257),description,font=font(20),fill=muted,anchor='mt')
out.save(root/'Art'/'Parts.png',optimize=True)
