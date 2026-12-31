"""Manufacturing profiles. Pivot frames and clearances match Motion.PoseParts."""
# Every rotary input and output meets the centre of the mating block face.
AXIS = .5
def foundation():
    sweep('Cast sole and register',(0,0,-.089),'Y',chamfer(.964,.753,.054),
          [(0,.954),(.041,1),(.092,1),(.114,.936),(.197,.936),(.218,.90)],
          ['iron','edge','metal','apron','edge'],('iron','satin'))

def table(belt=False,die=False,web=False):
    # Press-braked side members, closed cross section with turned-up edges and a return flange.
    for sign in (-1,1):
        profile=[(.336,.0),(.489,.0),(.489,.045),(.447,.064),(.447,.254),(.493,.282),
                 (.493,.432),(.473,.453),(.348,.453),(.331,.431),(.331,.313),(.363,.29),
                 (.397,.29),(.397,.058),(.336,.047)]
        press('Folded side rail',(0,0,0),'Z',[(x*sign,y) for x,y in profile],1 if web else .999,
              {'*':'zinc',0:'iron',2:'edge',3:'sill',5:'rail',6:'edge',7:'direction',9:'groove',12:'iron'},
              ('steel','steel'))
        for z in (() if web else (-.392,.392) if belt or die else (-.39,-.195,0,.195,.39)):
            lathe('Roller journal',(sign*.495,.376,z),'X',[(-.005,.025),(.005,.025)],'dark',('bolt','bolt'),8)
    for z in (-.348,.348):
        press('Box stretcher',(0,.16,z),'X',chamfer(.118,.15,.023),.814,'iron')
    press('Oil return pan',(0,.255,0),'Y',chamfer(.783,.954,.049),.04,'groove',('iron','pan'))

start('Drive')
foundation()
sweep('Gearmotor casting',(0,.511,0),'Z',chamfer(.881,.593,.064),
      [(-.426,.94),(-.397,1),(-.361,1),(-.35,.981),(.208,.981),(.221,1),(.254,1),(.275,.935)],
      ['edge','steel','iron',{'*':'enamel',2:'vent',4:'cover',6:'vent'},'edge','steel','zinc'],
      ('fan','cover'))
lathe('Front bearing',(0,AXIS,.266),'Z',[(0,.247),(.036,.247),(.046,.215),(.046,.116),(.061,.116)],
      ['iron','zinc','metal','dark'],('iron','satin'),16)
press('Recessed contact strip',(0,.807,.048),'Y',chamfer(.213,.087,.016),.018,'iron',('iron','panel'))
start('Handwheel')
lathe('Rolled rim',(0,0,.04),'Z',[(-.027,.26),(-.037,.271),(-.037,.295),(-.023,.31),
      (.024,.31),(.039,.294),(.039,.27),(.023,.26)],
      ['dark','iron','steel','rim','metal','iron','steel','dark'],sides=20,closed=True)
cross=[]
for j in range(4):
    for x,y in ((-.063,.064),(-.028,.249),(-.032,.274),(.032,.274),(.028,.249)):
        a=-j*pi/2
        cross.append((x*math.cos(a)-y*math.sin(a),x*math.sin(a)+y*math.cos(a)))
press('Cast four-spoke spider',(0,0,.047),'Z',cross,.039,'iron',('cast','cast'))
lathe('Keyed handwheel boss',(0,0,0),'Z',[(-.014,.086),(.068,.086),(.083,.073),(.083,.046),(.105,.046)],
      ['cast','edge','metal','iron'],('iron','bolt'))
lathe('Free-running handle',(0,.278,0),'Z',[(.065,.018),(.105,.018),(.116,.033),(.178,.033),(.186,.027)],
      ['machined','dark','knurl','dark'],('iron','dark'),10)

start('Shaft')
# Split sole plates leave a clear passage for a downwards line shaft.
for x in (-.272,.272):
    sweep('Bed runner',(x,0,0),'Y',chamfer(.184,.75,.028),
          [(0,.94),(.018,1),(.061,1),(.086,.91)],['iron','steel','edge'],('iron','zinc'))
start('BearingPair')
sweep('Two-port pillow block',(0,0,0),'Y',chamfer(.712,.696,.043),
      [(.078,.973),(.099,1),(.145,1),(.172,.944)],['iron','apron','steel'])
for z in (-.233,.233):
    profile=[(-.306,.163),(.306,.163),(.306,.237),(.239,.288),(.185,AXIS+.081),
             (.135,AXIS+.138),(.079,AXIS+.163),(-.079,AXIS+.163),(-.135,AXIS+.138),
             (-.185,AXIS+.081),(-.239,.288),(-.306,.237)]
    press('Split bearing saddle',(0,0,z),'Z',profile,.157,'enamel',('cast','cast'))
    lathe('Bearing race',(0,AXIS,z),'Z',[(-.094,.128),(-.083,.153),(.083,.153),(.094,.128)],
          ['steel','iron','steel'],('groove','groove'))
# Fixed output indicator on the forward bearing cap. Each jaw is machined separately.
press('Outlet index',(0,AXIS+.166,.233),'Y',chamfer(.159,.149,.014),.01,'iron',('iron','headmark'))
start('Jaw')
lathe('Keyed half coupling',(0,0,0),'Z',[(-.386,.088),(-.372,.098),(-.139,.098),
      (-.139,.134),(-.123,.154),(-.048,.154),(-.034,.139),(-.034,.083),(-.022,.083)],
      ['steel','machined','metal','edge','witness','iron','cast','steel'],('bolt','steel'),16)
start('Spider')
lathe('Elastomer insert',(0,0,0),'Z',[(-.034,.13),(-.021,.142),(.021,.142),(.034,.13)],
      ['iron','rubber','iron'],('dark','dark'),16)
start('Planetary')
# Narrow, fixed ratio carrier. Its flared end identifies the slower shaft.
lathe('Stepped ratio carrier',(0,0,0),'Z',[(-.041,.149),(-.035,.173),(-.014,.173),
      (-.006,.193),(.029,.193),(.041,.177)],['steel','iron','edge','zinc','steel'],('cast','cast'),16)
start('Manifold')
# Cast cruciform transfer case. Six identical bolt circles, clear of the four corner webs.
sweep('Bevel transfer case',(0,0,0),'Y',chamfer(.469,.469,.048),
      [(-.218,.92),(-.197,1),(-.175,1),(-.166,.983),(.151,.983),(.16,1),(.198,1),(.218,.92)],
      ['steel','iron','edge','enamel','edge','steel','zinc'],('cast','enamel'))
for sx in (-1,1):
    for sz in (-1,1):
        # Splayed cast legs land on the runners without obstructing the lower socket.
        lug=[(.175,-.188),(.177,-.13),(.229,-.13),(.255,-.205),(.29,-.345),
             (.331,-.375),(.331,.081-AXIS),(.213,.081-AXIS),(.213,-.325)]
        press('Corner foot',(0,0,.169*sz),'Z',[(sx*x,y) for x,y in lug],.094,'cast',('steel','steel'))
start('Socket')
lathe('Six-way port',(0,0,0),'Z',[(.195,.087),(.195,.147),(.236,.147),(.24,.161),(.26,.161),
      (.267,.153),(.267,.123),(.294,.123),(.301,.113),(.301,.087)],
      ['dark','iron','steel','zinc','edge','steel','cast','edge','groove','dark'],sides=12,closed=True)
start('Blank')
lathe('Removable dust cap',(0,0,0),'Z',[(.272,.082),(.301,.082),(.301,.111),
      (.314,.111),(.323,.1),(.323,.082),(.319,.074)],
      ['dark','iron','iron','steel','satin','iron'],('dark','cap'),12)
start('Axle')
lathe('Splined stub',(0,0,0),'Z',[(.161,.079),(.417,.079),(.427,.101),(.467,.101),(.479,.08),(.5,.08)],
      ['machined','steel','key','metal','machined'],sides=12)
# The shaft meets a low table through a short end bearing. Keep the rotating stub
# outside the material lane, above the existing folded side rail.
start('TableBearing')
press('Offset bearing seat',(0,0,.42),'Z',[(-.12,-.17),(.12,-.17),(.12,.037),
      (.067,.106),(-.067,.106),(-.12,.037)],.114,'steel',('cast','cast'))
start('OverheadBearing')
# Pass over the full-height press arm and land the posts away from its centre line.
for x in (-.442,.442):
    press('Bridge post',(x,.70,.361),'Y',chamfer(.081,.115,.012),.52,'cast',('iron','steel'))
press('Bridge beam',(0,.964,.361),'X',chamfer(.121,.048,.012),.952,'zinc',('steel','steel'))
press('Bearing arm',(0,.964,.196),'Y',chamfer(.145,.355,.025),.048,'cast',('iron','zinc'))
lathe('Top journal',(0,0,0),'Y',[(.939,.105),(.946,.127),(.976,.127),(.985,.107)],
      ['steel','iron','edge'],('steel','groove'))
start('TableStub')
lathe('Short journal',(0,0,0),'Z',[(.455,.081),(.479,.092),(.491,.092),(.5,.08)],
      ['iron','steel','machined'],('iron','machined'),12)

# The rotating outer skin covers a smaller, stationary core at normal draw distance.
start('Rod')
lathe('Shaft core',(0,AXIS,0),'Z',[(-.491,.059),(-.483,.068),(.483,.068),(.491,.059)],
      ['iron','steel','iron'],('groove','groove'),12)
start('RodBar')
lathe('Cold finished shaft',(0,0,0),'Z',[(-.5,.073),(-.493,.081),(.493,.081),(.5,.073)],
      ['edge','shaftsteel','edge'],('bolt','bolt'),12)
start('Ferrule')
lathe('Clamping ferrule',(0,0,0),'Z',[(-.088,.093),(-.078,.109),(-.022,.109),(-.018,.104),
      (.018,.104),(.022,.109),(.078,.109),(.088,.093),(.088,.082),(-.088,.082)],
      ['steel','iron','metal','groove','metal','iron','steel','edge','dark','edge'],sides=12,closed=True)

start('Flywheel')
for z in (-.262,.262):
    sweep('Flywheel pedestal',(0,0,z),'Y',chamfer(.665,.205,.037),
          [(0,.93),(.02,1),(.078,1),(.096,.91)],['iron','steel','edge'],('iron','satin'))
    shape=[(-.254,.086),(.254,.086),(.254,.151),(.193,.201),(.136,AXIS+.05),
           (.078,AXIS+.122),(-.078,AXIS+.122),(-.136,AXIS+.05),(-.193,.201),(-.254,.151)]
    press('Plummer block',(0,0,z),'Z',shape,.147,'cast',('enamel','enamel'))
    lathe('Sealed bearing',(0,AXIS,z),'Z',[(-.096,.119),(-.081,.138),(.081,.138),(.096,.119)],
          ['edge','steel','iron'],('groove','groove'))
start('Rotor')
lathe('Inertia ring',(0,0,0),'Z',[(-.093,.231),(-.116,.252),(-.116,.3),(-.097,.319),
      (.097,.319),(.116,.3),(.116,.252),(.093,.231)],
      ['iron','steel','edge','inertia','edge','steel','iron','groove'],sides=20,closed=True)
arms=[]
for j in range(5):
    a=-j*2*pi/5
    for x,y in ((-.071,.076),(-.036,.201),(-.048,.246),(.042,.246),(.031,.204)):
        arms.append((x*math.cos(a)-y*math.sin(a),x*math.sin(a)+y*math.cos(a)))
press('Dished five-spoke web',(0,0,0),'Z',arms,.098,'iron',('cast','cast'))
lathe('Keyed arbor',(0,0,0),'Z',[(-.398,.085),(-.11,.085),(-.1,.119),(.1,.119),(.11,.085),(.398,.085)],
      ['machined','steel','cast','steel','machined'],('bolt','bolt'))
start('Outlet')
sweep('PTO foot',(0,0,0),'Y',chamfer(.721,.684,.042),
      [(0,.95),(.024,1),(.082,1),(.105,.902),(.126,.803),(.239,.803),(.26,.76)],
      ['iron','steel','edge','iron','cast','edge'],('iron','satin'))
sweep('PTO mounting case',(0,AXIS,0),'Z',chamfer(.538,.514,.064),
      [(-.277,.923),(-.249,1),(-.211,1),(-.202,.977),(.193,.977),(.208,1),(.255,1),(.268,.91)],
      ['edge','cast','iron',{'*':'enamel',2:'vent',6:'vent'},'iron','cast','edge'],('service','service'))
press('Direction plate',(0,AXIS+.258,0),'Y',chamfer(.233,.327,.021),.018,'steel',('iron','headmark'))
lathe('Output flange',(0,AXIS,0),'Z',[(.252,.172),(.277,.196),(.324,.196),(.34,.23),(.371,.23),(.382,.221)],
      ['edge','cast','steel','iron','zinc'],('iron','flange'),16)
start('OutputKey')
lathe('Flanged take-off shaft',(0,0,0),'Z',[(-.402,.094),(-.292,.094),(-.275,.112),(.389,.112),
      (.396,.13),(.439,.13),(.448,.092),(.5,.092)],['machined','steel','iron','edge','witness','metal','machined'],
      ('bolt','bolt'),12)
start('Roller')
table()
start('Drum')
# 13:5 drive. Ten chords per revolution must advance a blank 1.25 blocks per shaft turn.
drum_radius=1.25/(2.6*20*math.sin(pi/10))
lathe('Cold drawn roller',(0,0,0),'X',[(-.348,.049),(-.318,drum_radius),(-.266,drum_radius),
      (.266,drum_radius),(.318,drum_radius),(.348,.049)],
      ['dark','satin','roller','satin','dark'],sides=10)

for name in ('Platen','Breaker'):
    start(name)
    table(die=True)
    sweep('Bolster casting',(0,0,0),'Y',chamfer(.665,.61,.042),
          [(.029,.91),(.284,.91),(.314,1),(.39,1),(.402,.961)],
          ['iron','steel','edge','steel'],('iron','groove'))
    if name=='Platen':
        sweep('Ground die',(0,0,0),'Y',chamfer(.639,.573,.019),
              [(.402,1),(.451,1),(.461,.968)],['steel','edge'],('iron','ground'))
    else:
        teeth=[(-.28,.38),(.28,.38),(.28,.404)]
        for j in range(5): teeth.extend([(.224-j*.112,.463),(.168-j*.112,.404)])
        press('Broached tooth plate',(0,0,0),'X',teeth,.612,{'*':'groove',**{i:'steel' for i in range(2,12,2)}},('iron','iron'))
    for x in (-.495,.495):
        emblem='flatmark' if name=='Platen' else 'toothmark'
        press('Die index',(x,.359,0),'X',chamfer(.382,.125,.012),.006,'iron',(emblem,emblem))

start('Feeder')
table(belt=True)
for sign in (-1,1):
    profile=[(.403,.431),(.484,.431),(.484,.64),(.418,.707),(.228,.707),
             (.187,.68),(.187,.664),(.403,.664)]
    press('Bent wheel hood',(0,0,-.238),'Z',[(sign*x,y) for x,y in profile],.494,
          {'*':'enamel',1:'vent',3:'cover',6:'iron',7:'groove'},('service','service'))
    press('Sliding journal rail',(sign*.265,.678,-.254),'Y',chamfer(.217,.122,.016),.066,'iron',('iron','steel'))
start('Pinch')
nip_radius=(136/DENSITY)/(3.5*24*math.sin(pi/12))
lathe('Rubber nip wheel',(0,0,0),'Y',[(-.092,.086),(-.08,nip_radius),(.068,nip_radius),(.079,.087),
      (.079,.055),(.091,.055),(.091,.03),(.128,.03)],['dark','knurl','rubber','steel','iron','steel','dark'],('iron','bolt'))
start('Belt')
table(belt=True,web=True)

# An open-ended web is manufactured as a return bend or a straight half-span.
# Each segment has a closed cross-section, identical mating coordinates and true strip UVs.
radius=.078
pulley=.5-6*radius*math.sin(pi/12)
# One revolution of the drive shaft pulls two blocks of web. Use a 5:1 take-up
# pulley and match its 12 contact chords exactly to the inside of the web.
pitch_radius=2/(5*24*math.sin(pi/12))
start('Tensioner')
lathe('Take-up pulley',(0,0,0),'X',[(-.5,.027),(-.348,.027),(-.348,pitch_radius),
      (.348,pitch_radius),(.348,.027),(.5,.027)],['steel','iron','roller','iron','steel'],('bolt','bolt'),12)
def web_segment(bend):
    start('GreenNose' if bend else 'GreenReach')
    def profile(r):
        if not bend: return [(0,r),(.5,r)]
        return [(0,r)]+[(pulley+r*math.sin(i*pi/6), r*math.cos(i*pi/6)) for i in range(7)]+[(0,-r)]
    points=[(x,y,z) for x,r in ((-.325,radius),(.325,radius),(.325,pitch_radius),(-.325,pitch_radius))
            for z,y in profile(r)]
    n=len(profile(radius))
    faces=[]
    for k,material in enumerate(('pvc','groove','rubber','groove')):
        chart=Chart(material)
        offset=0
        for j in range(n-1):
            t=(k+1)%4
            ids=[k*n+j,k*n+j+1,t*n+j+1,t*n+j]
            if k in (0,2):
                u=offset+math.dist(points[ids[0]],points[ids[1]])
                uv=[(offset,0),(u,0),(u,.65),(offset,.65)]
                offset=u
            else: uv=[(points[i][2],points[i][1]) for i in ids]
            faces.append((ids,chart,uv))
    for j in (0,n-1):
        ids=[j+k*n for k in range(4)]
        faces.append((ids,Chart('rubber'),project([vec(points[i]) for i in ids])))
    part('PVC return bend' if bend else 'PVC straight span',points,faces)
web_segment(True)
web_segment(False)

def belt_shell(name,finish):
    # 136 pixels per full revolution. One continuous strip around the drive and tail drums.
    start(name)
    radius=.078
    d=(136/DENSITY-24*radius*math.sin(pi/12))/4
    def path(r):
        return [(d*sign+r*math.sin(i*pi/6),.384+r*math.cos(i*pi/6))
                for sign,first in ((1,0),(-1,6)) for i in range(first,first+7)]
    path_outer=path(radius)
    points=[]
    for x,r in ((-.325,radius),(.325,radius),(.325,.064),(-.325,.064)):
        points.extend([(x,y,z) for z,y in path(r)])
    n=len(path_outer)
    faces=[]
    for k in range(4):
        chart=Chart([finish,'groove','rubber','groove'][k])
        offset=0
        for j in range(n):
            h=(j+1)%n
            t=(k+1)%4
            ids=[k*n+j,k*n+h,t*n+h,t*n+j]
            if k in (0,2):
                u=offset+math.dist(points[ids[0]],points[ids[1]])
                uv=[(offset,0),(u,0),(u,.65),(offset,.65)]
                offset=u
            else:
                uv=[(points[i][2],points[i][1]) for i in ids]
            faces.append((ids,chart,uv))
    part('Spliced conveyor web',points,faces)
belt_shell('RubberBelt','mat')
start('Junction')
table()
lathe('Thrust bearing',(0,0,0),'Y',[(.276,.266),(.318,.294),(.385,.294),(.401,.273),(.42,.273)],
      ['iron','cast','steel','dark'],('iron','iron'),16)
for x in (-.286,.286):
    press('Outfeed rest',(x,.409,0),'Y',chamfer(.092,.496,.024),.081,'steel',('iron','satin'))
start('Gate')
lathe('Indexing disc',(0,0,0),'Y',[(-.031,.215),(-.022,.237),(.016,.237),(.030,.223)],
      ['cast','steel','edge'],('iron','turntable'),16)
# Two flush guide strips rotate with the deck. A raised rear fence would cut through incoming stock.
for x in (-.176,.176):
    press('Guide strip',(x,.030,0),'Y',chamfer(.034,.209,.014),.006,'steel',('iron','satin'))
start('Branch')
press('Branch index',(0,0,.406),'Y',chamfer(.19,.131,.014),.014,'iron',('iron','branch'))

start('Ram')
# A recessed crankcase gives the little end .014 clearance above the bottom plate at BDC.
sweep('Crankcase sole',(0,0,0),'Y',chamfer(.964,.936,.054),
      [(0,.954),(.023,1),(.04,.96)],['iron','steel'],('iron','pan'))
for sign in (-1,1):
    sweep('Crankcase rail',(sign*.33,0,0),'Y',chamfer(.261,.894,.035),
          [(.035,1),(.092,1),(.116,.932),(.201,.932),(.218,.89)],
          ['metal','edge','apron','edge'],('iron','satin'))
    press('End sill',(0,.125,sign*.378),'Y',chamfer(.425,.116,.025),.18,'cast',('iron','iron'))
# One continuous C-shaped upright with a rear web. Clearance in front of the crank is open.
section=[(-.366,-.322),(-.307,-.389),(.307,-.389),(.366,-.322),(.366,.08),(.325,.131),
         (.195,.131),(.174,.089),(.174,-.218),(.133,-.266),(-.133,-.266),(-.174,-.218),
         (-.174,.089),(-.195,.131),(-.325,.131),(-.366,.08)]
sweep('Portal frame',(0,0,0),'Y',section,[(.208,1.04),(.266,1.04),(.293,1),(.899,1),(.929,.965)],
      ['steel','edge',{'*':'cast',1:'vent',3:'service',15:'service',7:'iron',9:'groove',11:'iron'},'edge'],
      ('iron','enamel'))
press('Headstock cap',(0,.939,-.306),'Y',chamfer(.726,.18,.032),.043,'steel',('iron','headmark'))
for sign in (-1,1):
    x=sign*.302
    lathe('Guide column',(x,0,.288),'Y',[(.204,.093),(.325,.093),(.357,.076),(.357,.044),
          (.911,.044),(.911,.066),(.96,.066)],['cast','zinc','iron','machined','iron','steel'],('iron','bolt'))
    lathe('Main bearing',(sign*.282,.79,0),'X',[(-.093,.129),(-.079,.151),(.079,.151),(.093,.129)],['edge','cast','edge'])
start('Cam')
# A split crank has no axle through the middle of the swinging rod.
for sign in (-1,1):
    lathe('Crank journal',(sign*.282,0,0),'X',[(-.169,.051),(.169,.051)],'steel',('bolt','bolt'))
for sign in (-1,1):
    lathe('Eccentric web',(sign*.10,0,0),'X',[(-.032,.181),(.032,.181)],'iron',('cast','cast'),16)
    lathe('Phase counterweight',(sign*.405,0,0),'X',[(-.029,.153),(-.02,.171),(.02,.171),(.029,.153)],
          ['steel','iron','steel'],('dial','dial'),16)
lathe('Crankpin',(0,.135,0),'X',[(-.105,.043),(.105,.043)],'machined')
start('Link')
web=[(-.067,0),(-.054,.046),(0,.068),(.054,.046),(.067,0),(.036,-.097),(.029,-.443),
     (.061,-.54),(.043,-.585),(0,-.601),(-.043,-.585),(-.061,-.54),(-.029,-.443),(-.036,-.097)]
press('Forged conrod',(0,0,0),'X',web,.074,'steel',('cast','cast'))
for y in (0,-.54):
    lathe('Bronze bushing',(0,y,0),'X',[(-.058,.05),(-.049,.061),(.049,.061),(.058,.05)],['edge','cast','edge'],('bolt','bolt'))
start('Slide')
lathe('Wrist pin',(0,.385,0),'X',[(-.167,.043),(.167,.043)],'steel',('bolt','bolt'))
for sign in (-1,1):
    # The two cheeks pass between the crank webs and the uprights, ahead of the journals.
    press('Yoke web',(sign*.149,0,0),'X',[(-.044,.348),(.249,.348),(.289,.393),(.30,.867),
          (.219,.872),(.192,.464),(-.044,.42)],.026,'cast')
sweep('Crosshead',(0,0,.288),'Y',chamfer(.727,.154,.039),[(.848,.943),(.859,1),(.918,1),(.934,.918)],
      ['steel','cast','edge'],('iron','satin'))
for x in (-.302,.302):
    lathe('Linear bearing',(x,.888,.288),'Y',[(-.052,.068),(.052,.068)],'iron',('groove','groove'))
start('Press')
profile=[(.262,.787),(.491,.787),(.789,.821),(.894,.797),(1.143,.797),(1.143,.884),
         (1.09,.931),(.435,.931),(.262,.903)]
press('Formed cantilever',(0,0,0),'X',profile,.31,{'*':'steel',6:'satin'},('press','press'))
lathe('Punch holder',(0,0,1),'Y',[(.764,.113),(.791,.113),(.801,.084),(.83,.084)],['cast','edge','iron'])
sweep('Hardened punch',(0,0,1),'Y',chamfer(.444,.357,.033),[(.747,.94),(.756,1),(.78,1),(.794,.863)],
      ['edge','steel','metal'],('machined','satin'))
# Two nested stages retain positive overlap at full extension without protruding through the rear wall.
start('ShuttleGuide')
for x in (-.205,.205):
    lathe('Fixed cross-feed cylinder',(x,.527,0),'Z',[(.105,.043),(.327,.043),(.33,.047),(.36,.047),(.36,.033),(.105,.033)],
          ['iron','edge','petrol','steel','groove','iron'],sides=12,closed=True)
start('ShuttleSleeve')
for x in (-.205,.205):
    lathe('Intermediate slide',(x,.527,0),'Z',[(-.138,.031),(.351,.031),(.361,.031),(.368,.029),(.368,.021),(-.138,.021)],
          ['steel','iron','edge','iron','groove','iron'],sides=12,closed=True)
start('Shuttle')
for x in (-.205,.205):
    lathe('Pusher rod',(x,.527,0),'Z',[(-.553,.019),(-.052,.019),(-.044,.026),(-.015,.026)],['machined','edge','iron'],sides=12)
sweep('Transfer shoe',(0,.531,0),'Z',chamfer(.457,.126,.018),[(-.032,.87),(-.019,1),(.032,1),(.049,.921)],
      ['steel','zinc','groove'],('metal','rubber'))
start('Signal')
sweep('Recessed pilot light',(0,0,0),'Y',chamfer(.07,.061,.009),
      [(-.011,1),(.006,1),(.01,.68),(.014,.68)],['iron','dark','steel'],('iron','lamp'))
