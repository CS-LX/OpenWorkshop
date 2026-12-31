# Load frame. The four side openings have a central saddle for a clamping shoe.
start('Truss')
for y in (.077,.923):
    casing('Perimeter plate',(0,y,0),.997,.154,.997,'cast','grate' if y>.5 else 'steel')
for x in (-.426,.426):
    for z in (-.426,.426):
        casing('Square post',(x,.5,z),.137,.708,.137,'steel','zinc',.014)
        for y in (.194,.806):
            casing('Post collar',(x,y,z),.146,.084,.146,'petrol','iron',.012)
for side in (-1,1):
    for axis in ('Z','X'):
        at=(0,.5,side*.434) if axis=='Z' else (side*.434,.5,0)
        press('Cross member',at,axis,chamfer(.758,.131,.013),.103,'cast',('satin','satin'))
        press('Centre saddle',at,axis,chamfer(.241,.207,.032),.131,'iron',('bolt','bolt'))

# The socket bolts to local -Y. The jaws face +Y, with broad exposed handles
# so a locked shoe also reads when viewed from the side or upside down.
start('Latch')
casing('Backing plate',(0,.053,0),.738,.106,.738,'cast','zinc')
for x in (-.291,.291):
    for z in (-.291,.291):
        fastener((x,.108,z))
lathe('Barrel',(0,.415,0),'Y',[(-.315,.27),(-.218,.27),(-.178,.209),(.177,.209),(.221,.246)],['iron','steel','petrol','steel'],('iron','iron'),12)
lathe('Threaded sleeve',(0,.734,0),'Y',[(-.107,.171),(.147,.171)],'knurl',('cast','cast'),12)
casing('Clamping shoe',(0,.915,0),.707,.091,.707,'enamel','steel')
for closed in (False,True):
    start('JawLocked' if closed else 'JawOpen')
    for side in (-1,1):
        x=side*(.153 if closed else .284)
        casing('Grip pad',(x,.975,0),.133,.05,.485,'iron','knurl',.008)
        lathe('Star nut',(side*.229,.431,0),'X',[(-.049,.109),(.049,.109)],'zinc',('bolt','bolt'),8)
        grip='stroke' if not closed else 'steel'
        if closed:
            casing('Latched handle',(side*.271,.323,0),.104,.291,.1,grip,grip)
        else:
            casing('Raised handle',(side*.348,.433,0),.299,.095,.108,grip,grip)

# A fork and ring spanner. A dark grip, unpainted jaw flats and a through bore.
start('Spanner')
press('Shank',(0,.466,0),'Z',chamfer(.088,.67,.017),.058,'cast',('steel','steel'))
press('Grip',(0,.396,0),'Z',chamfer(.139,.368,.033),.092,'iron',('petrol','petrol'))
lathe('Ring end',(0,.138,0),'Z',[(-.047,.061),(-.047,.123),(.047,.123),(.047,.061)],'steel',('rim','rim'),8,True)
press('Jaw heel',(0,.784,0),'Z',chamfer(.346,.154,.052),.098,'cast',('steel','steel'))
for x in (-.132,.132):
    press('Open jaw',(x,.891,0),'Z',chamfer(.084,.204,.021),.095,'cast',('zinc','zinc'))
