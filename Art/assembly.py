# Hollow welded square sections. Put the spanning shoe on the mating part,
# leaving unused faces open even when several frames form a longer chassis.
start('Truss')
rail=.09
reach=(1-rail)/2
for y in (rail/2,1-rail/2):
    for side in (-reach,reach):
        press('Longitudinal',(side,y,0),'Z',chamfer(rail,rail,.006),1,'mill',('mill','mill'))
        press('End rail',(0,y,side),'X',chamfer(rail,rail,.006),1-2*rail,'mill',('mill','mill'))
for x in (-reach,reach):
    for z in (-reach,reach):
        press('Upright',(x,.5,z),'Y',chamfer(rail,rail,.006),1-2*rail,'mill',('mill','mill'))

# The socket bolts to local -Y. The jaws face +Y, with broad exposed handles
# so a locked shoe also reads when viewed from the side or upside down.
start('Latch')
for z in (-.291,.291):
    casing('Bridge foot',(0,.032,z),.969,.064,.106,'mill','steel',.008)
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
