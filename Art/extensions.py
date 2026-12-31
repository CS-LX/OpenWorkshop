# Compact modular tooling, in the same iron, zinc and dark enamel as the original line.
def casing(label,at,w,h,d,side='enamel',top='satin',r=.032):
    press(label,at,'Y',chamfer(w,d,min(r,w*.24,d*.24)),h,side,('iron',top))

def pedestal():
    casing('Foot',(0,.047,0),.89,.094,.914,'iron','zinc')
    casing('Ribbed bed',(0,.171,0),.804,.176,.816,'apron','metal')
    for side in (-1,1):
        casing('Web',(side*.303,.377,-.16),.103,.38,.456,'cast')
        lathe('Cross bearing',(side*.314,.5,-.18),'X',[(-.069,.162),(.069,.162),(.085,.134)],'steel',('bolt','bolt'))
        lathe('Input flange',(side*.399,.5,0),'X',[(-.099,.105),(.099,.105)],'iron',('bolt','bolt'))
        for z in (-.32,.32): fastener((side*.341,.26,z))
    casing('Index strip',(0,.267,.328),.38,.023,.145,'iron','direction')

start('Timer')
pedestal()
casing('Trip sleeve',(0,.5,.315),.285,.24,.31,'petrol','cast')
casing('Bracket',(0,.336,.324),.202,.167,.243,'iron')
start('TimingDisc')
lathe('Indexed cam',(0,0,0),'X',[(-.144,.21),(.144,.21)],'shaftsteel',('rim','rim'),20)
lathe('Spline',(0,0,0),'X',[(-.25,.074),(.25,.074)],'iron',('bolt','bolt'))
# A raised quarter-sector moves the spring follower.
press('Quarter lobe',(0,0,0),'X',[(.18*math.cos(t),.18*math.sin(t)) for t in (0,pi/2)]+
      [(.285*math.cos(i*pi/16),.285*math.sin(i*pi/16)) for i in range(8,-1,-1)],.247,'stroke',('stroke','stroke'))
start('TimingPin')
lathe('Cable piston',(0,0,0),'Z',[(0,.063),(.47,.063)],'machined',('iron','bolt'))
start('Crank')
pedestal()
for side in (-1,1):
    casing('Slide way',(side*.148,.437,.293),.074,.344,.355,'steel','zinc')
start('CrankWeb')
for side in (-1,1):
    lathe('Crank cheek',(side*.143,0,0),'X',[(-.054,.242),(.054,.242)],'iron',('rim','rim'),16)
    lathe('Trunnion',(side*.234,0,0),'X',[(-.052,.09),(.052,.09)],'machined')
lathe('Offset journal',(0,0,-.18),'X',[(-.205,.047),(.205,.047)],'stroke',('bolt','bolt'))
start('BigEnd')
press('Connecting rod',(0,0,.23),'X',chamfer(.47,.092,.025),.082,'steel',('satin','satin'))
for z in (0,.46):
    lathe('Rod eye',(0,0,z),'X',[(-.058,.074),(.058,.074)],'machined',('bolt','bolt'))
start('CrankSlide')
casing('Sliding block',(0,0,0),.21,.168,.078,'petrol','metal')
start('StrokePin')
lathe('Stroke piston',(0,0,.25),'Z',[(-.25,.041),(.25,.041)],'machined')
start('StrokeRod')
for z in (-.27,.27):
    casing('Guide sole',(0,.048,z),.58,.096,.279,'iron','steel')
    casing('Stanchion',(0,.269,z),.178,.362,.162,'enamel')
    lathe('Linear bushing',(0,.5,z),'Z',[(-.087,.05),(-.087,.109),(-.069,.122),(.069,.122),(.087,.109),(.087,.05)],['iron','steel','petrol','steel','iron','groove'],closed=True)
start('SlideBar')
lathe('Extension',(0,0,0),'Z',[(-.50,.041),(.50,.041)],'machined')
lathe('Index stripe',(0,0,-.16),'Z',[(-.018,.042),(.018,.042)],'stroke',('iron','iron'))
start('FeedShoe')
casing('Crossfeed shoe',(0,.546,0),.487,.146,.058,'iron','steel')

start('Elevator')
casing('Chain lift base',(0,.067,0),.959,.134,.978,'iron','zinc')
for sign in (-1,1):
    x=sign*.392
    casing('Guide upright',(x,.926,0),.119,1.63,.114,'enamel','metal')
    for z in (-.104,.104):
        casing('Duplex chain',(x,.955,z),.054,1.38,.032,'groove','dark')
    for y in (.265,1.645):
        casing('Bearing carrier',(x,y,0),.169,.278,.286,'petrol','steel')
        fastener((x,y+.139,0))
    casing('Direction tread',(x,.17,.314),.157,.079,.301,'steel','direction')
start('LiftTray')
casing('Lift frame',(0,.36,0),.625,.108,.93,'iron','pan')
for z in (-.36,-.18,0,.18,.36):
    casing('Carrier slat',(0,.438,z),.61,.052,.164,'steel','roller')
for sign in (-1,1):
    casing('Chain cleat',(sign*.342,.345,-.104),.124,.153,.084,'stroke','steel')
start('ChainWheel')
lathe('Drive sprocket',(0,0,0),'X',[(-.099,.087),(-.079,.113),(.079,.113),(.099,.087)],['iron','knurl','iron'],('rim','rim'),12)
lathe('Hub',(0,0,0),'X',[(-.106,.046),(.106,.046)],'steel',('bolt','bolt'),8)
start('ChainPin')
lathe('Roller chain rivet',(0,0,0),'X',[(-.042,.025),(.042,.025)],'shaftsteel',('steel','steel'),8)
start('Chute')
# 45 degree chute: both end edges meet the adjoining deck at y=.464.
def incline(name,x,w,y0,y1,mat):
    press(name,(x,0,0),'X',[(-.5,y0),(.5,y0-1),(.5,y1-1),(-.5,y1)],w,mat,('zinc','zinc'))
incline('Low friction slide',0,.703,.39,.464,'satin')
for sign in (-1,1):
    incline('Folded cheek',sign*.388,.094,.334,.618,'cast')
    incline('Polished lip',sign*.388,.104,.618,.646,'steel')
    casing('Mounting flange',(sign*.441,.212,-.339),.104,.127,.288,'petrol','direction')

start('Fixture')
table(die=True)
casing('Vise bed',(0,.359,0),.67,.191,.89,'cast','pan')
casing('Anvil insert',(0,.444,0),.532,.04,.755,'iron','machined')
for z in (-.214,.214):
    lathe('Opposed lead screw',(0,.399,z),'X',[(-.419,.042),(.419,.042)],'knurl',('bolt','bolt'))
start('ClampJaw')
casing('Clamping dog',(0,.481,0),.082,.123,.422,'petrol','steel')
casing('Replaceable jaw',(0,.553,0),.081,.031,.416,'machined','knurl')
for name,logo in (('StampHead','flatmark'),('CrushHead','toothmark')):
    start(name)
    casing('Bed',(0,.087,0),.869,.174,.882,'apron','zinc')
    casing('Right angle wedge case',(0,.452,-.081),.738,.689,.528,'enamel','metal')
    lathe('Stroke inlet',(0,.5,-.394),'Z',[(-.105,.104),(.098,.104)],'steel',('bolt','iron'))
    press('Tool emblem',(0,.798,-.117),'Y',chamfer(.365,.257,.017),.009,'iron',('steel',logo))
    for x in (-.204,.204):
        lathe('Gib',(x,0,.271),'Y',[(.132,.047),(.91,.047),(.919,.062),(.962,.062)],['shaftsteel','iron','steel'],('steel','bolt'))
start('ToolSlide')
casing('Guided slide',(0,.849,.273),.559,.127,.162,'cast','satin')
start('FlatPunch')
press('Offset forming beam',(0,0,0),'X',[(.25,.818),(1.15,.852),(1.12,.931),(.25,.939)],.305,'steel',('press','press'))
casing('Narrow die',(0,.805,1),.43,.116,.205,'machined','steel')
start('ToothPunch')
press('Ribbed striking beam',(0,0,0),'X',[(.25,.816),(1.16,.852),(1.12,.909),(.25,.939)],.341,'iron',('press','press'))
casing('Tooth holder',(0,.819,1),.425,.084,.245,'cast','steel')
for z in (-.08,0,.08):
    press('Carbide edge',(0,0,1+z),'X',[(-.033,.78),(.033,.78),(.009,.747),(-.009,.747)],.411,'machined',('steel','steel'))

# Rail drives share a socket height with the existing power network.
for name in ('Hoist','Traverse'):
    start(name)
    casing('Anchor base',(0,.09,0),.939,.18,.921,'cast','zinc')
    casing('Enclosed reduction',(0,.329,-.063),.789,.331,.682,'enamel','steel')
    for sign in (-1,1):
        lathe('Input register',(sign*.362,.5,0),'X',[(-.059,.179),(.059,.179)],'cast',('rim','rim'))
        casing('Rack guide',(sign*.292,.462,.278),.135,.535,.236,'petrol','steel')
        fastener((sign*.292,.746,.278))
    casing('Direction key',(0,.51,.158),.293,.042,.179,'iron','direction')
    if name=='Hoist':
        for x in (-.296,.296):
            casing('Sheave post',(x,.627,-.212),.11,.58,.144,'zinc','satin')
        lathe('Guide pin',(0,.801,-.212),'X',[(-.375,.054),(.375,.054)],'steel',('bolt','bolt'))
    else:
        casing('Return cover',(0,.562,-.229),.604,.202,.331,'iron','vent')
    casing('Nose socket',(0,.135,.382),.419,.241,.23,'petrol','steel')
start('WinchDrum')
lathe('Rope barrel',(0,0,0),'X',[(-.232,.163),(-.195,.163),(-.195,.122),(.195,.122),(.195,.163),(.232,.163)],['stroke','steel','braid','steel','stroke'],('rim','rim'),16)
start('RackWheel')
lathe('Rack pinion',(0,0,0),'X',[(-.206,.146),(.206,.146)],'knurl',('rim','rim'),14)
for sign in (-1,1):
    lathe('Drive mark',(0,.091,0),'X',[(sign*.208-.009,.025),(sign*.208+.009,.025)],'stroke',('stroke','stroke'),8)
start('Platform')
casing('Load frame',(0,.092,0),.994,.18,.994,'iron','cast')
casing('Stipple deck',(0,.208,0),.976,.064,.976,'zinc','grate')
for x in (-.395,.395):
    for z in (-.395,.395):
        lathe('Recess',(x,.239,z),'Y',[(-.003,.048),(.001,.048)],'iron',('iron','bolt'),8)
for i in range(4):
    start('RailStage'+str(i))
    w=.231-.035*i
    casing('Nested rail',(0,0,.5),w,w,1,'steel' if i%2 else 'cast','machined')
    casing('Wiper band',(0,0,.97),w+.015,w+.015,.057,'iron','iron')
start('LiftFoot')
casing('Heel',(0,.103,.76),.265,.182,.541,'iron','steel')

# The last stage seats against the deck over a broad plate. Shoulder and socket
# travel with that plate, so the load path remains legible from the underside.
start('LiftSaddle')
casing('Spreader',(0,-.029,0),.764,.078,.564,'steel','zinc')
lathe('Piston seat',(0,-.118,0),'Y',[(-.063,.104),(.002,.104),(.052,.171)],'petrol',('rim','steel'),12)
for x in (-.301,.301):
    for z in (-.199,.199):
        fastener((x,-.071,z))
start('RackSaddle')
casing('Drawbar plate',(0,.122,-.031),.599,.196,.088,'steel','zinc',.013)
casing('Tongue',(0,.122,-.113),.187,.174,.158,'petrol','steel',.013)
for x in (-.232,.232):
    fastener((x,.122,-.078),'Z')
