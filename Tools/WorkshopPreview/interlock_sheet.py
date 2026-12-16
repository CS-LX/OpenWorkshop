"""Assemble the operating guide and a captioned film directly from the -Control fixture."""
from pathlib import Path
import os, subprocess, sys
from functools import lru_cache
from PIL import Image, ImageDraw, ImageFont

root = Path(__file__).resolve().parents[2]
src = root / 'bin' / 'Preview' / 'Control'
out = root / 'Art'
bg = (31,35,39)
card = (42,47,51)
white, muted, accent = (239,241,240), (189,201,204), (139,211,180)

@lru_cache(None)
def font(size, bold):
    return ImageFont.truetype(str(Path(os.environ['WINDIR'])/'Fonts'/('msyhbd.ttc' if bold else 'msyh.ttc')), size)

def label(g, x, y, text, size, color=white, bold=False, anchor='lt'):
    g.text((x,y),text,font=font(size,bold),fill=color,anchor=anchor)

def still(name, w):
    with Image.open(src/(name+'.png')) as im:
        return im.convert('RGB').resize((w,5*w//8),Image.Resampling.LANCZOS)

def guide():
    board = Image.new('RGB',(1368,1112),bg)
    g = ImageDraw.Draw(board)
    label(g,32,23,'工业时代  /  反黑盒',23,accent,True)
    label(g,31,64,'一块钢板，停下两处机构',41,white,True)
    label(g,1335,95,'机械联锁    /    双跨车间',23,muted,anchor='rm')
    board.paste(still('held-line',896),(32,133))
    g.rectangle((948,133,1335,692),fill=card)
    for n,(xy,tip,title,lines) in enumerate([
        ((233,419),(332,435),'探杆感知积料',('收料箱满，钢板托住滚轮。','持续 0.35 秒后探杆拉紧。')),
        ((573,450),(681,299),'挡停器暂停进料',('推拉索跨过传动轴，挡板落下。','取料台暂停，绿带继续送出。')),
        ((300,120),(338,207),'拨叉分离支线',('轴爪脱开，飞轮滑停。','铜板线和另外四台风机照常运行。'))
    ],1):
        x,y=xy[0]+32,xy[1]+133
        a,b=tip[0]+32,tip[1]+133
        for width,col in ((5,bg),(2,white)): g.line((x,y,a,b),fill=col,width=width)
        g.ellipse((a-5,b-5,a+5,b+5),fill=bg,outline=white,width=2)
        g.ellipse((x-20,y-20,x+20,y+20),fill=bg,outline=accent,width=3)
        label(g,x,y-1,str(n),22,white,True,'mm')
        dy=164+(n-1)*149
        label(g,971,dy,f'0{n}    {title}',26,accent,True)
        for j,line in enumerate(lines):label(g,971,dy+47+33*j,line,20)
    g.line((971,595,1313,595),fill=(77,86,89),width=2)
    label(g,971,624,'腾出箱位，三处自动复位。',23,white,True)
    for i,(key,caption) in enumerate([('probe','滚轮搭在钢板上'),('stop','挡板落到取料带上'),('fork','轴爪之间出现间隙')]):
        x=32+440*i
        g.rectangle((x,715,x+423,1047),fill=card)
        board.paste(still('held-'+key,424),(x,715))
        label(g,x+18,1002,f'0{i+1}',21,accent,True)
        label(g,x+67,1001,caption,23,white,True)
    label(g,33,1071,'宿主独立预览    /    同一时刻的俯视剖面与三个局部机位',19,muted)
    board.save(out/'Interlock.png',optimize=True)

def film():
    # The two inset cameras advance on the very same physics ticks as the main camera.
    enc=subprocess.Popen(['ffmpeg','-nostdin','-y','-loglevel','error','-f','rawvideo','-pix_fmt','rgb24',
        '-s','1152x816','-r','30','-i','-','-an','-c:v','libx264','-threads','4','-crf','16',
        '-pix_fmt','yuv420p','-movflags','+faststart',str(out/'Interlock.mp4')],stdin=subprocess.PIPE)
    stages=[(22,'机械联锁','一只出口探杆，同时控制进料和一根支轴。'),
            (42,'积料','钢板抵达箱口。滚轮持续受压 0.35 秒才拉索。'),
            (70,'拉紧','同一时刻，挡板落下，支线离合脱开。'),
            (110,'拨叉','轴爪分开。输入轴继续转，飞轮逐渐停下。'),
            (153,'挡停','取料台暂停取料，出料带仍在转。'),
            (251,'分路','左侧停止取料，右侧铜板仍在加工。'),
            (268,'等待','工件就在滚轮下方。出口还没有空位。'),
            (286,'释放','腾出箱位，钢板进入箱子，推拉索回松。'),
            (315,'接合','拨叉回位，支轴重新带动飞轮。'),
            (346,'恢复','挡板抬起，取料台重新送入钢锭。'),
            (396,'继续生产','清空积料后，最终收回钢板和铜板各 8 块。')]
    try:
        for f in range(396):
            picture=Image.new('RGB',(1152,816),bg)
            g=ImageDraw.Draw(picture)
            key=f'{f:03d}'
            if 22<=f<70 or 251<=f<286:
                picture.paste(still('frame-'+key,840).crop((0,0,760,525)),(0,95))
                for i,(view,caption) in enumerate([('blade','取料台'),('jaw','离合')]):
                    picture.paste(still(view+'-'+key,376),(776,64+i*314))
                    label(g,784,322+i*314,caption,21,muted)
                label(g,18,646,'出料端  /  同步机位',22,muted)
            else:
                picture.paste(still('frame-'+key,1152),(0,0))
            _,tag,title=next(row for row in stages if f<row[0])
            label(g,28,752,tag,29,accent,True)
            label(g,219,756,title,24,white)
            g.rectangle((0,811,round(1152*(f+1)/396),815),fill=accent)
            for _ in range(30 if f in (0,395) else 2 if f in range(29,49) or f in range(263,279) else 1):
                enc.stdin.write(picture.tobytes())
    finally:
        enc.stdin.close()
    if enc.wait():raise RuntimeError('ffmpeg did not finish')

if __name__=='__main__':
    guide()
    if '--stills' not in sys.argv:film()
