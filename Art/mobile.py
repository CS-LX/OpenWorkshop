"""Travelling bevel gearboxes, landing shoes and end effectors. +Z faces the work."""
start('Carrier')
for y in (.073,.927):
    casing('Deck flange',(0,y,0),.994,.146,.994,'iron','grate',.025)
for x in (-.407,.407):
    for z in (-.407,.407):
        casing('Through bolt stay',(x,.5,z),.136,.708,.136,'petrol','steel',.015)
casing('Oil case',(0,.5,0),.669,.655,.669,'enamel','steel')
for axis in ('X','Z'):
    for sign in (-1,1):
        end=(sign*.408,.5,0) if axis=='X' else (0,.5,sign*.408)
        lathe('Bearing',end,axis,[(-.062,.224),(.062,.224)],'iron',('zinc','zinc'),12)
start('DriveKey')
lathe('Index ring',(0,0,0),'Z',[(-.016,.165),(-.003,.165),(.002,.154)],['cast','steel'],('iron','steel'),12)
lathe('Dog clutch',(0,0,0),'Z',[(-.014,.131),(.014,.131)],'iron',('steel','petrol'),10)
press('Rectangular key',(0,0,.017),'Z',chamfer(.181,.053,.01),.017,'steel',('zinc','machined'))

for name in ('PowerDock','ItemDock'):
    start(name)
    skid()
    casing('Receiver',(0,.45,-.073),.796,.616,.734,'enamel','direction')
    for x in (-.34,.34):
        casing('Guide shoe',(x,.48,.357),.096,.493,.27,'petrol','zinc',.012)
    if name=='PowerDock':
        lathe('Shaft in',(0,.5,0),'Z',[(-.5,.11),(-.463,.11),(-.463,.214),(-.409,.214)],['steel','petrol','cast'],('bolt','rim'))
        lathe('Spring joint',(0,.5,0),'Z',[(.268,.23),(.344,.23),(.344,.18),(.461,.18)],['iron','steel','knurl'],('iron','zinc'))
    else:
        casing('Discharge lip',(0,.496,-.45),.571,.388,.097,'cast','steel')
        casing('Hatch',(0,.484,.364),.575,.451,.162,'iron','zinc')
        for x in (-.227,.227):
            casing('Buffer',(x,.494,.461),.061,.391,.071,'stroke','stroke',.006)
start('Shutter')
casing('Gate',(0,-.156,0),.373,.312,.044,'petrol','steel',.009)
for h in (-.249,-.161,-.073):
    casing('Stamped rib',(0,h,.022),.334,.015,.012,'steel','zinc',.002)

def machine(name):
    start(name)
    casing('Tool foot',(0,.059,0),.87,.118,.842,'cast','zinc',.023)
    for x in (-.366,.366):
        for z in (-.341,.341): fastener((x,.123,z))

machine('Mill')
casing('Roller bed',(0,.279,0),.674,.326,.722,'petrol','cast')
for x in (-.368,.368):
    casing('Cheek plate',(x,.475,0),.105,.707,.796,'enamel','steel',.016)
    for z in (-.183,.183):
        lathe('Pillow block',(x,.621,z),'X',[(-.083,.111),(.083,.111)],'cast',('bolt','bolt'),10)
for z in (-.368,.368):
    casing('Guard',(0,.722,z),.636,.24,.048,'steel','stroke',.008)
start('MillRoll')
lathe('Form roll',(0,0,0),'X',[(-.322,.131),(-.29,.161),(.29,.161),(.322,.131)],['steel','knurl','steel'],('iron','iron'),16)
for a in range(6):
    casing('Roll bar',(0,.161*math.sin(a*pi/3),.161*math.cos(a*pi/3)),.568,.023,.023,'steel','zinc',.004)

machine('Drill')
casing('Pillar',(0,.35,-.197),.61,.461,.431,'petrol','iron')
lathe('Reduction spindle',(0,.526,0),'Z',[(-.467,.214),(-.378,.274),(-.081,.274),(-.012,.198),(.033,.198)],['iron','enamel','zinc','cast'],('fan','rim'),12)
start('DrillBit')
lathe('Bit',(0,0,0),'Z',[(0,.165),(.105,.165),(.109,.103),(.37,.063),(.467,.009)],['knurl','iron','steel','machined'],('iron','steel'),12)
# Twin helical lips. Triangulate each ruled strip to retain true face lengths in UV space.
for sign in (-1,1):
    pts=[]; facets=[]
    def face(ids,surface):
        facets.append((ids,Chart(surface),project([vec(pts[i]) for i in ids])))
    for j in range(21):
        angle=j*.34
        z=.112+.0141*j
        r=.098-.00205*j
        for radius,dz in ((r,-.017),(r+.043,-.009),(r+.043,.008),(r,.018)):
            pts.append((sign*radius*math.cos(angle),sign*radius*math.sin(angle),z+dz))
        if j==0: continue
        for k,surface in enumerate(('steel','machined','petrol','iron')):
            u=4*(j-1)+k; v=4*(j-1)+(k+1)%4
            face([u,v,v+4],surface)
            face([u,v+4,u+4],surface)
    face([0,1,2,3],'iron')
    face([80,81,82,83],'zinc')
    part('Twist flute',pts,facets)

machine('Saw')
casing('Counterweight',(0,.373,-.217),.556,.508,.39,'petrol','vent')
for x in (-.197,.197):
    casing('Fork',(x,.463,.028),.124,.359,.497,'enamel','stroke',.017)
    lathe('Arbor',(x,.48,.158),'X',[(-.117,.126),(.117,.126)],'cast',('bolt','bolt'))
start('SawWheel')
profile=[]
for i in range(18):
    for phase,r in ((0,.288),(.15,.342),(.19,.342),(.23,.288)):
        a=i*pi/9+phase
        profile.append((r*math.cos(a),r*math.sin(a)))
press('Crosscut saw',(0,0,0),'X',profile,.045,'machined',('satin','satin'))
lathe('Mandrel',(0,0,0),'X',[(-.095,.095),(-.04,.136),(.04,.136),(.095,.095)],['cast','steel','cast'],('bolt','bolt'))
for i in range(6):
    a=i*pi/3
    lathe('Cooling port',(0,.225*math.cos(a),.225*math.sin(a)),'X',[(-.024,.03),(.024,.03)],'iron',('iron','iron'),8)

machine('Grab')
casing('Feed cylinder',(0,.379,-.175),.621,.506,.461,'enamel','vent')
casing('Slideway',(0,.457,.041),.796,.179,.201,'petrol','steel',.012)
lathe('Leadscrew',(0,.457,.158),'X',[(-.393,.032),(.393,.032)],'knurl',('bolt','bolt'))
start('Finger')
casing('Slide block',(0,0,.04),.15,.214,.136,'petrol','steel',.012)
casing('Jaw',(0,0,.124),.098,.154,.432,'steel','stroke',.018)
casing('Rubber tip',(0,0,.315),.135,.244,.088,'rubber','iron',.009)

machine('Tiller')
casing('Hydraulic pump',(0,.321,-.17),.586,.405,.465,'petrol','vent')
casing('Neck',(0,.491,.089),.352,.696,.346,'enamel','steel')
lathe('Pivot',(0,.7,.124),'X',[(-.204,.103),(.204,.103)],'cast',('bolt','bolt'))
start('HoeArm')
casing('Outrigger',(0,0,0),.18,.141,1,'cast','zinc',.012)
start('HoeDrop')
lathe('Slide',(0,0,0),'Y',[(-1,.059),(0,.059)],'steel',('iron','zinc'))
start('HoeCollar')
lathe('Slide wiper',(0,0,0),'Y',[(-.085,.093),(.065,.093)],'petrol',('iron','steel'),12)
start('Tines')
lathe('Harrow',(0,0,0),'X',[(-.325,.071),(.325,.071)],'petrol',('bolt','bolt'))
for i in range(5):
    x=(i-2)*.141
    press('Cultivator tooth',(x,0,0),'X',[(-.046,-.216),(.053,-.084),(.048,.062),(-.036,.062)],.047,'cast',('steel','steel'))
