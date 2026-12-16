"""Manufacturing profiles. Pivot frames and clearances match Motion.PoseParts."""
def foundation():
    sweep('Cast sole and register',(0,0,0),'Y',chamfer(.964,.936,.054),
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
lathe('Front bearing',(0,.49,.266),'Z',[(0,.247),(.036,.247),(.046,.215),(.046,.116),(.061,.116)],
      ['iron','zinc','metal','dark'],('iron','satin'),16)
press('Recessed contact strip',(0,.807,.048),'Y',chamfer(.213,.087,.016),.018,'iron',('iron','panel'))
start('Wheel')
lathe('Rolled rim',(0,0,.04),'Z',[(-.027,.26),(-.037,.271),(-.037,.295),(-.023,.31),
      (.024,.31),(.039,.294),(.039,.27),(.023,.26)],
      ['dark','iron','steel','rim','metal','iron','steel','dark'],sides=20,closed=True)
cross=[]
for j in range(4):
    for x,y in ((-.063,.064),(-.028,.249),(-.032,.274),(.032,.274),(.028,.249)):
        a=-j*pi/2
        cross.append((x*math.cos(a)-y*math.sin(a),x*math.sin(a)+y*math.cos(a)))
press('Cast four-spoke spider',(0,0,.036),'Z',cross,.041,'iron',('cast','cast'))
lathe('Keyed handwheel boss',(0,0,0),'Z',[(-.014,.086),(.068,.086),(.083,.073),(.083,.046),(.105,.046)],
      ['cast','edge','metal','iron'],('iron','bolt'))
lathe('Free-running handle',(0,.278,0),'Z',[(.065,.018),(.105,.018),(.116,.033),(.178,.033),(.186,.027)],
      ['machined','dark','knurl','dark'],('iron','dark'),10)

start('Shaft')
sweep('Pillow block base',(0,0,0),'Y',chamfer(.751,.779,.048),
      [(0,1),(.049,1),(.081,.923),(.144,.923),(.172,.868)],['iron','edge','apron','steel'])
for z in (-.233,.233):
    profile=[(-.306,.163),(.306,.163),(.306,.234),(.232,.277),(.185,.426),
             (.135,.483),(.079,.508),(-.079,.508),(-.135,.483),(-.185,.426),(-.232,.277),(-.306,.234)]
    press('Split bearing saddle',(0,0,z),'Z',profile,.157,'enamel',('cast','cast'))
    lathe('Bearing race',(0,.345,z),'Z',[(-.094,.128),(-.083,.153),(.083,.153),(.094,.128)],
          ['steel','iron','steel'],('groove','groove'))
# Fixed output indicator on the forward bearing cap. Each jaw is machined separately.
press('Outlet index',(0,.511,.233),'Y',chamfer(.159,.149,.014),.01,'iron',('iron','headmark'))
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
sweep('Bevel take-off housing',(0,0,0),'Z',chamfer(.389,.372,.062),
      [(-.056,.88),(-.042,1),(.042,1),(.056,.88)],['edge','cast','steel'],('cast','cast'))
start('Axle')
lathe('Splined stub',(0,0,0),'Z',[(.161,.079),(.417,.079),(.427,.101),(.467,.101),(.479,.08),(.5,.08)],
      ['machined','steel','key','metal','machined'],sides=10)
start('Roller')
table()
start('Drum')
lathe('Cold drawn roller',(0,0,0),'X',[(-.348,.049),(-.318,.077),(-.266,.077),
      (.266,.077),(.318,.077),(.348,.049)],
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
    profile=[(.268,.431),(.484,.431),(.484,.629),(.418,.698),(.225,.698),
             (.194,.674),(.194,.648),(.268,.648)]
    press('Bent wheel hood',(0,0,-.238),'Z',[(sign*x,y) for x,y in profile],.494,
          {'*':'enamel',1:'vent',3:'cover',6:'iron',7:'groove'},('service','service'))
start('Pinch')
lathe('Rubber nip wheel',(0,0,0),'Y',[(-.092,.086),(-.08,.098),(.068,.098),(.079,.087),
      (.079,.055),(.092,.055),(.092,.03),(.105,.03)],['dark','knurl','rubber','steel','iron','steel','dark'],('iron','bolt'))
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
lathe('Indexing disc',(0,0,0),'Y',[(-.031,.215),(-.022,.237),(.016,.237),(.025,.223)],
      ['cast','steel','edge'],('iron','turntable'),16)
press('Roll-formed fence',(0,.049,-.158),'X',[(-.026,-.025),(.029,-.025),(.029,-.009),(.001,-.009),
      (.001,.045),(-.026,.045)],.274,'cast',('zinc','zinc'))
start('Branch')
press('Branch index',(0,0,.406),'Y',chamfer(.19,.131,.014),.013,'iron',('iron','branch'))

start('Ram')
foundation()
# One continuous C-shaped upright with a rear web. Clearance in front of the crank is open.
section=[(-.366,-.322),(-.307,-.389),(.307,-.389),(.366,-.322),(.366,.08),(.325,.131),
         (.195,.131),(.174,.089),(.174,-.218),(.133,-.266),(-.133,-.266),(-.174,-.218),
         (-.174,.089),(-.195,.131),(-.325,.131),(-.366,.08)]
sweep('Portal frame',(0,0,0),'Y',section,[(.208,1.04),(.266,1.04),(.293,1),(.899,1),(.929,.965)],
      ['steel','edge',{'*':'cast',1:'vent',3:'service',15:'service',7:'iron',9:'groove',11:'iron'},'edge'],
      ('iron','enamel'))
press('Headstock cap',(0,.939,-.22),'Y',chamfer(.726,.35,.041),.043,'steel',('iron','headmark'))
for sign in (-1,1):
    x=sign*.274
    lathe('Guide column',(x,0,.222),'Y',[(.204,.093),(.325,.093),(.357,.076),(.357,.044),
          (.911,.044),(.911,.066),(.96,.066)],['cast','zinc','iron','machined','iron','steel'],('iron','bolt'))
    lathe('Main bearing',(sign*.282,.79,0),'X',[(-.093,.129),(-.079,.151),(.079,.151),(.093,.129)],['edge','cast','edge'])
start('Cam')
lathe('Eccentric spindle',(0,0,0),'X',[(-.451,.051),(.451,.051)],'steel',('bolt','bolt'))
for sign in (-1,1):
    lathe('Eccentric web',(sign*.116,0,0),'X',[(-.043,.181),(.043,.181)],'iron',('cast','cast'),16)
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
lathe('Wrist pin',(0,.385,0),'X',[(-.176,.043),(.176,.043)],'steel',('bolt','bolt'))
for sign in (-1,1):
    press('Yoke web',(sign*.144,0,0),'X',[(-.036,.35),(.099,.35),(.105,.429),(.14,.825),(.087,.872),(.039,.774),(.022,.474),(-.036,.415)],.062,'cast')
sweep('Crosshead',(0,0,.211),'Y',chamfer(.695,.187,.048),[(.796,.908),(.812,1),(.91,1),(.927,.918)],
      ['steel','cast','edge'],('iron','satin'))
for x in (-.274,.274):
    lathe('Linear bearing',(x,.861,.222),'Y',[(-.074,.068),(.074,.068)],'iron',('groove','groove'))
start('Press')
profile=[(.262,.787),(.491,.787),(.789,.821),(.894,.797),(1.143,.797),(1.143,.884),
         (1.09,.931),(.435,.931),(.262,.903)]
press('Formed cantilever',(0,0,0),'X',profile,.31,{'*':'steel',6:'satin'},('press','press'))
lathe('Punch holder',(0,0,1),'Y',[(.764,.113),(.791,.113),(.801,.084),(.83,.084)],['cast','edge','iron'])
sweep('Hardened punch',(0,0,1),'Y',chamfer(.444,.357,.033),[(.731,.94),(.742,1),(.78,1),(.794,.863)],
      ['edge','steel','metal'],('machined','satin'))
start('Shuttle')
for x in (-.116,.116):
    lathe('Pusher rod',(x,.552,0),'Z',[(-.537,.032),(-.073,.032),(-.045,.052),(-.015,.052)],['machined','edge','iron'],sides=8)
sweep('Transfer shoe',(0,.552,0),'Z',chamfer(.457,.166,.026),[(-.032,.87),(-.019,1),(.032,1),(.049,.921)],
      ['steel','zinc','groove'],('metal','rubber'))
start('Signal')
sweep('Recessed pilot light',(0,0,0),'Y',chamfer(.07,.061,.009),
      [(-.011,1),(.006,1),(.01,.68),(.014,.68)],['iron','dark','steel'],('iron','lamp'))
