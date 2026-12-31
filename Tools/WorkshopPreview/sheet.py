"""Compose the quick reference from game-rendered block icons, without retouching their materials."""
from pathlib import Path
from PIL import Image, ImageFont, ImageDraw
import os, sys
root=Path(__file__).resolve().parents[2]
source=root/'bin'/'Preview'
fonts=Path(os.environ['WINDIR'])/'Fonts'
def font(px,bold=False): return ImageFont.truetype(str(fonts/('msyhbd.ttc' if bold else 'msyh.ttc')),px)
bg=(31,35,39); card=(42,47,51); white=(235,237,234); muted=(188,198,201); accent=(125,195,164)
out=Image.new('RGB',(1546,2402),bg)
d=ImageDraw.Draw(out)
d.text((37,25),'工业时代  /  反黑盒',font=font(26,True),fill=accent)
d.text((37,66),'28 种部件，从手摇送料到拼装平台',font=font(40,True),fill=white)
d.text((1508,102),'工位搭建手册    01',font=font(20),fill=muted,anchor='rs')
data=[
    (20,'手摇驱动座','打开面板上弦、换挡'),
    (29,'冷拉钢传动杆','沿轴线接长，可竖向传动'),
    (21,'万向联轴座','面板换挡，六向箱可分动'),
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
    (35,'升降挡停器','让工件停下，带面继续走'),
    (37,'可调盘形凸轮','每圈拉索一次，点顶面调相位'),
    (38,'曲柄滑块座','侧面接轴，向前往复推送'),
    (39,'往复传力杆','沿行程接长，箭头保持同向'),
    (40,'链式提升机','上方留空，向前升高一格'),
    (41,'重力滑槽','下方留空，向前降低一格'),
    (42,'对中夹具台','侧装工作头，沿箭头进出料'),
    (43,'平面压板头','两击压板，背面接曲柄'),
    (44,'齿形破碎头','三击碎矿，夹具逐件出料'),
    (45,'立式升降座','顶面升降，原位点背面调行程'),
    (46,'水平推移座','沿箭头平移，点顶面换向'),
    (47,'拼装台板','铺成矩形，长宽各一至三格')]
for j,(idx,name,description) in enumerate(data):
    x,y=36+(j%4)*372,146+(j//4)*321
    d.rectangle((x,y,x+358,y+307),fill=card)
    folder=source/'Motion'
    im=Image.open(folder/f'ref-{idx:02d}.png').convert('RGB')
    im.thumbnail((212,212),Image.Resampling.LANCZOS)
    out.paste(im,(x+73,y+1))
    d.text((x+14,y+11),str(j+1).zfill(2),font=font(16,True),fill=accent)
    d.text((x+179,y+211),name,font=font(26,True),fill=white,anchor='mt')
    d.text((x+179,y+257),description,font=font(20),fill=muted,anchor='mt')
out.save(root/'Art'/'Parts.png',optimize=True)
# All six panels are host renders from the same packaged mesh set.
scenes=[
    ('Stroke-08','曲柄横推','凸轮拉索，往复杆带动推板'),
    ('Lift-12','跨层回料','托盘升一格，工件顺滑槽下行'),
    ('StampHead-10','平面压板头','夹爪对中，钢锭两击成板'),
    ('CrushHead-07','齿形破碎头','换头保留夹具，三击碎矿'),
    ('Hoist-travel-22','立式升降座','六块台板一起升降'),
    ('Traverse-travel-22','水平推移座','同一组台板沿箭头平移')]
board=Image.new('RGB',(1152,1404),bg)
d=ImageDraw.Draw(board)
for i,(key,title,caption) in enumerate(scenes):
    x=16+(i%2)*568
    y=16+(i//2)*462
    im=Image.open(source/'Motion'/(key+'.png')).convert('RGB')
    d.rectangle((x,y,x+551,y+445),fill=im.getpixel((0,0)))
    board.paste(im.resize((552,355),Image.Resampling.LANCZOS),(x,y))
    d.text((x+20,y+357),f'{i+1:02d}',font=font(23,True),fill=accent)
    d.text((x+66,y+350),title,font=font(31,True),fill=white)
    d.text((x+66,y+396),caption,font=font(23),fill=muted)
board.save(root/'Art'/'Expansion.png',optimize=True)
if '--parts-only' in sys.argv: sys.exit(0)

# Same cameras and host lighting on both modes. Keep the underside visible.
fixture=source/'Transmission'
if (fixture/'all-ports.png').exists():
    board=Image.new('RGB',(1084,1058),bg)
    d=ImageDraw.Draw(board)
    d.text((29,19),'工业时代  /  反黑盒',font=font(23,True),fill=accent)
    d.text((28,53),'万向联轴座的两种接法',font=font(38,True),fill=white)
    d.text((1053,90),'打开面板选择挡位',font=font(21),fill=muted,anchor='rs')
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
