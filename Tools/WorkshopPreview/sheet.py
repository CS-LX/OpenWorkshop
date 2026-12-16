"""Compose the quick reference from game-rendered block icons, without retouching their materials."""
from pathlib import Path
from PIL import Image, ImageFont, ImageDraw
import os, sys
root=Path(__file__).resolve().parents[2]
source=root/'bin'/'Preview'
fonts=Path(os.environ['WINDIR'])/'Fonts'
def font(px,bold=False): return ImageFont.truetype(str(fonts/('msyhbd.ttc' if bold else 'msyh.ttc')),px)
bg=(31,35,39); card=(42,47,51); white=(235,237,234); muted=(188,198,201); accent=(125,195,164)
out=Image.new('RGB',(1176,2103),bg)
d=ImageDraw.Draw(out)
d.text((37,25),'工业时代  /  反黑盒',font=font(26,True),fill=accent)
d.text((37,66),'十七种部件，从传动到联锁',font=font(40,True),fill=white)
d.text((1135,102),'工位搭建手册    01',font=font(20),fill=muted,anchor='rs')
data=[
    (20,'手摇驱动座','点击蓄力，潜行换挡'),
    (29,'冷拉钢传动杆','沿轴线接长，可竖向传动'),
    (21,'万向联轴座','潜行换挡，六向箱可分动'),
    (30,'铸钢飞轮座','储存转动能量，缓冲冲压'),
    (31,'机械输出法兰','引擎动力送回工业时代 2'),
    (23,'偏心冲头','顶盖箭头对准相邻台面'),
    (24,'不锈钢平砧','配冲头，两次压成板'),
    (25,'合金齿砧','配冲头，三次碎成矿粉'),
    (22,'镀锌辊道','直送，或配冲头横推'),
    (27,'橡胶轮取料台','从背后的箱子逐件取料'),
    (28,'绿面连续带','同向接长，共用首尾滚筒'),
    (26,'摆臂分流台','交替分路，或按样品分拣'),
    (32,'滚轮探杆','经过即触发，也可以只测积料'),
    (33,'机械推拉索','转弯、分支和跨层布线'),
    (36,'刚性控制连杆','两端推拉，隔开并行线路'),
    (34,'离合拨叉','分离轴爪，松开恢复原挡'),
    (35,'升降挡停器','让工件停下，带面继续走')]
for j,(idx,name,description) in enumerate(data):
    x,y=36+(j%3)*372,146+(j//3)*321
    d.rectangle((x,y,x+358,y+307),fill=card)
    folder=source/'Control'
    im=Image.open(folder/f'ref-{idx:02d}.png').convert('RGB')
    out.paste(im.crop((0,16,256,231)),(x+51,y+1))
    d.text((x+14,y+11),str(j+1).zfill(2),font=font(16,True),fill=accent)
    d.text((x+179,y+211),name,font=font(26,True),fill=white,anchor='mt')
    d.text((x+179,y+257),description,font=font(20),fill=muted,anchor='mt')
x,y=36+2*372,146+5*321
d.rectangle((x,y,x+358,y+307),fill=card)
d.text((x+22,y+32),'第一条联锁',font=font(25,True),fill=accent)
for i,line in enumerate(['把探杆贴在出料带侧面。','背后连接挡停器或拨叉。','潜行空手点探杆切换积料','模式。清空出口，看它复位。']):
    d.text((x+22,y+95+41*i),line,font=font(20),fill=white)
out.save(root/'Art'/'Parts.png',optimize=True)
if '--parts-only' in sys.argv: sys.exit(0)

# Same cameras and host lighting on both modes. Keep the underside visible.
fixture=source/'Transmission'
if (fixture/'all-ports.png').exists():
    board=Image.new('RGB',(1084,1058),bg)
    d=ImageDraw.Draw(board)
    d.text((29,19),'工业时代  /  反黑盒',font=font(23,True),fill=accent)
    d.text((28,53),'万向联轴座的两种接法',font=font(38,True),fill=white)
    d.text((1053,90),'潜行空手点击换挡',font=font(21),fill=muted,anchor='rs')
    views=[('direct','直通','双轴承沿轴线传动'),
           ('six','六向分动','蓝色端盖标出空接口'),
           ('under','从底面看','两条底脚之间也能接杆'),
           ('all-ports','六面接满','接入后露出可转动的轴头')]
    for i,(name,title,caption) in enumerate(views):
        x,y=24+i%2*524,122+i//2*462
        d.rectangle((x,y,x+511,y+448),fill=card)
        image=Image.open(fixture/(name+'.png')).convert('RGB')
        board.paste(image.resize((444,361),Image.Resampling.LANCZOS),(x+34,y+1))
        d.text((x+16,y+12),str(i+1).zfill(2),font=font(19,True),fill=accent)
        d.text((x+256,y+358),title,font=font(26,True),fill=white,anchor='mt')
        d.text((x+256,y+400),caption,font=font(20),fill=muted,anchor='mt')
    board.save(root/'Art'/'Coupling.png',optimize=True)
    Image.open(fixture/'frame-145.png').save(root/'Art'/'Transmission.png',optimize=True)

# These views use exactly the same parts, UVs and transforms as the playable block.
factory=source/'Factory'
if (factory/'frame-150.png').exists() and (factory/'frame-118.png').exists():
    Image.open(factory/'inside.png').save(root/'Art'/'Factory.png',optimize=True)
    board=Image.new('RGB',(1376,1112),bg)
    d=ImageDraw.Draw(board)
    d.text((30,20),'工业时代  /  反黑盒',font=font(23,True),fill=accent)
    d.text((29,55),'从顶梁到立柱',font=font(38,True),fill=white)
    d.text((1344,93),'双跨车间    /    106 件工坊部件',font=font(22),fill=muted,anchor='rs')
    views=[('overhead','01   顶梁吊装','底脚向上，轴线沿顶梁延伸'),
           ('wall','02   墙面分动','横轴在分动箱处接入竖轴'),
           ('frame-118','03   离合接合','轴爪咬合，带动下方冲头'),
           ('frame-150','04   离合断开','轴爪分开，外侧接头仍留在轴承里')]
    for i,(name,title,caption) in enumerate(views):
        x,y=28+(i%2)*672,125+(i//2)*490
        d.rectangle((x,y,x+647,y+466),fill=card)
        im=Image.open(factory/(name+'.png')).convert('RGB')
        if i>=2: im=im.crop((192,120,960,600))
        board.paste(im.resize((648,405),Image.Resampling.LANCZOS),(x,y))
        d.text((x+16,y+434),title,font=font(25,True),fill=white,anchor='lm')
        d.text((x+628,y+435),caption,font=font(21),fill=muted,anchor='rm')
    board.save(root/'Art'/'Mounts.png',optimize=True)
