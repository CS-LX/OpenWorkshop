"""Bearing faces, rack trolley, rope tackle and a seven-stage telescoping ram."""
def sockets():
    for side in (-1,1):
        lathe('Register',(side*.391,.5,0),'X',[(-.074,.158),(.074,.158)],'iron',('rim','rim'),12)
        lathe('Shaft socket',(side*.467,.5,0),'X',[(-.028,.091),(.028,.091)],'steel',('bolt','bolt'),10)

def skid():
    casing('Mounting sole',(0,.071,0),.935,.142,.94,'cast','zinc')
    for x in (-.375,.375):
        for z in (-.375,.375): fastener((x,.146,z))

for name in ('Turntable','Hinge'):
    start(name)
    skid()
    sockets()
    if name=='Turntable':
        casing('Right angle box',(0,.366,0),.752,.462,.675,'enamel','steel')
        lathe('Thrust race',(0,0,0),'Y',[(.53,.327),(.674,.327),(.692,.442),(.811,.442)],['petrol','steel','iron'],('steel','knurl'),24)
        casing('Fixed zero',(0,.751,.447),.064,.091,.037,'stroke','stroke',.006)
    else:
        casing('Trunnion',(0,.439,-.117),.755,.609,.564,'enamel','vent')
        lathe('Horizontal bush',(0,.5,0),'Z',[(.148,.263),(.204,.311),(.293,.311)],['steel','iron'],('cast','rim'),16)
        for x in (-.326,.326):
            press('Cheek',(x,0,0),'X',[(-.413,.144),(.332,.144),(.102,.638),(-.158,.712)],.081,'cast',('zinc','zinc'))
        for x in (-.42,.42):
            fastener((x,.547,.176),'X')
        casing('Fixed index',(0,.817,.235),.077,.047,.093,'stroke','stroke')
start('IndexFlange')
casing('Turntable rail',(0,-.028,0),.962,.056,.134,'iron','steel',.008)
lathe('Output platter',(0,0,0),'Y',[(-.204,.26),(-.14,.26),(-.14,.424),(-.044,.424),(-.023,.365),(0,.365)],['steel','machined','petrol','steel','zinc'],('iron','grate'),24)
for i in range(8):
    angle=i*pi/4
    lathe('Milled socket',(.285*math.sin(angle),.001,.285*math.cos(angle)),'Y',[(-.003,.033),(.001,.033)],'cast',('bolt','bolt'),8)
casing('Rotating index',(0,-.09,.422),.072,.088,.025,'stroke','stroke',.004)

# The rail head and the carriage share the same running height.
def rack():
    for x in (-.31,.31):
        casing('Runner',(x,.132,0),.089,.173,1,'iron','steel')
        casing('Ground way',(x,.216,0),.122,.048,1,'machined','zinc',.006)
    casing('Tooth bed',(0,.144,0),.156,.091,1,'cast','cast')
    for i in range(8):
        casing('Tooth',(0,.21,(i-3.5)/8),.152,.057,.064,'steel','machined',.008)
    for z in (-.334,.334): casing('Tie',(0,.047,z),.823,.094,.139,'petrol','cast')

for name in ('Rack','EndStop','RackDrive'):
    start(name)
    rack()
    if name=='EndStop':
        for x in (-.424,.424):
            casing('Trip flag',(x,.128,.15),.136,.232,.348,'stroke','stroke')
        casing('Stop bar',(0,.122,.15),.911,.081,.083,'cast','steel')
    if name=='RackDrive':
        for x in (-.424,.424):
            casing('Drive side plate',(x,.326,0),.108,.566,.461,'enamel','steel')
        sockets()
# Eight teeth at one eighth block pitch. Clock the first tooth into the gap at z=0.
start('RackPinion')
profile=[]
for i in range(8):
    for angle,radius in ((-.192,.125),(-.099,.176),(.099,.176),(.192,.125)):
        a=i*pi/4+angle
        profile.append((radius*math.sin(a),-radius*math.cos(a)))
press('Eight tooth pinion',(0,0,0),'X',profile,.218,'machined',('petrol','petrol'))
for x in (-.112,.112):
    lathe('Hub',(x,0,0),'X',[(-.012,.091),(.012,.091)],'cast',('rim','rim'),12)
    lathe('Phase pin',(x,.095,0),'X',[(-.009,.018),(.009,.018)],'stroke',('stroke','stroke'),8)
start('Trolley')
for x in (-.289,.289):
    casing('Slide bearing',(x,.332,0),.163,.184,.621,'petrol','cast')
    casing('Truck riser',(x,.591,0),.14,.394,.292,'steel','zinc')
casing('Push beam',(0,.832,0),.752,.166,.458,'enamel','steel')
casing('Carrier plate',(0,.955,0),.856,.09,.735,'cast','grate')
for x in (-.352,.352):
    casing('Slide face',(x,.562,0),.034,.132,.23,'petrol','stroke',.008)
    fastener((x,.562,.04),'X')
lathe('Trolley axle',(0,.376,0),'X',[(-.371,.05),(.371,.05)],'steel',('bolt','bolt'),10)

start('Winch')
skid()
sockets()
for x in (-.307,.307):
    casing('Reel cheek',(x,.435,0),.094,.597,.533,'enamel','vent')
    lathe('Drum bearing',(x,.61,0),'X',[(-.061,.113),(.061,.113)],'petrol',('rim','rim'))
casing('Cross brace',(0,.242,0),.56,.168,.449,'cast','steel')
for x in (-.298,.298):
    casing('Bridge pier',(x,.774,.167),.087,.337,.149,'cast','steel')
casing('Crown beam',(0,.935,.304),.684,.103,.389,'petrol','zinc')
casing('Fairlead mark',(0,.993,.283),.209,.016,.256,'iron','direction',.004)
start('Pulley')
for x in (-.152,.152):
    press('Pulley hanger',(x,0,0),'X',[(-.356,.902),(-.08,.902),(-.132,.546),(-.27,.546)],.071,'enamel',('steel','steel'))
    lathe('Sheave pin',(x,.61,-.19),'X',[(-.058,.073),(.058,.073)],'iron',('bolt','bolt'))
casing('Suspension beam',(0,.937,-.147),.465,.113,.706,'petrol','zinc')
start('Sheave')
lathe('Cable groove',(0,0,0),'X',[(-.099,.213),(-.057,.213),(-.036,.19),(.036,.19),(.057,.213),(.099,.213)],['steel','iron','braid','iron','steel'],('rim','rim'),20)
for x in (-.101,.101):
    lathe('Witness',(x,.101,.131),'X',[(-.005,.021),(.005,.021)],'stroke',('stroke','stroke'),6)
start('WireRope')
lathe('Braided cable',(0,0,0),'Z',[(0,.029),(1,.029)],'wire',('iron','iron'),8)
start('Clevis')
lathe('Swage',(0,0,0),'Y',[(.008,.129),(.069,.129),(.114,.068),(.224,.068)],['steel','stroke','petrol'],('iron','rim'),10)
casing('Lifting bridge',(0,.023,0),.962,.046,.155,'iron','zinc',.008)

start('Piston')
skid()
sockets()
lathe('Cylinder',(0,.5,0),'Z',[(-.466,.289),(-.389,.344),(.241,.344),(.293,.371),(.43,.371)],['steel','enamel','iron','petrol'],('vent','rim'),16)
for x in (-.267,.267):
    for y in (.25,.75):
        lathe('Tie bolt',(x,y,0),'Z',[(-.411,.031),(.462,.031)],'steel',('bolt','bolt'),6)
for i in range(7):
    start('Tube'+str(i))
    r=.299-i*.034
    lathe('Nested tube',(0,0,0),'Z',[(-.946,r),(-.067,r),(-.067,r+.016),(0,r+.016)],['machined' if i%2==0 else 'steel','iron','petrol'],('cast','rim'),12)
start('PistonFace')
casing('Thrust bridge',(0,0,-.029),.962,.132,.058,'mill','steel',.008)
lathe('Push pad',(0,0,0),'Z',[(-.095,.112),(-.047,.237),(0,.237)],['steel','stroke'],('iron','grate'),12)
