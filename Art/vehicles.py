"""Pilot platform and running gear. Local +Z points to the nose."""
def radial_plate(name,axis,offset,blade,count,thickness,metal,cap):
    for i in range(count):
        a=2*pi*i/count
        c,s=math.cos(a),math.sin(a)
        press(name,offset,axis,[(c*x-s*y,s*x+c*y) for x,y in blade],thickness,metal,(cap,cap))

start('Helm')
# A standing platform with a recessed step and a folded, louvred equipment door.
casing('Sole',(0,.046,0),.958,.092,.963,'graphite','mill',.014)
for x in (-.367,.367):
    casing('Side web',(x,.501,-.025),.062,.823,.748,'mill','steel',.01)
    casing('Step stay',(x,.225,.324),.064,.089,.341,'mill','alloy',.008)
casing('Access step',(0,.257,.356),.775,.052,.268,'graphite','grate',.009)
casing('Step nosing',(0,.245,.488),.739,.034,.02,'graphite','alloy',.004)
casing('Instrument locker',(0,.552,-.074),.68,.675,.572,'putty','alloy',.018)
press('Door gasket',(0,.598,.217),'Z',chamfer(.606,.455,.017),.021,'graphite',('iron','graphite'))
press('Service hatch',(0,.598,.233),'Z',chamfer(.574,.424,.013),.019,'alloy',('mill','putty'))
for y in (.531,.607,.683):
    casing('Louvre',(0,y,.253),.401,.039,.031,'graphite','mill',.005)
for side in (-1,1):
    casing('Recessed handle',(side*.402,.501,-.065),.022,.085,.293,'iron','steel',.004)
    casing('Handle rail',(side*.417,.501,-.065),.026,.028,.256,'alloy','zinc',.005)
casing('Deck fold',(0,.931,0),.951,.09,.969,'graphite','grate',.018)
press('Heading',(0,.979,.015),'Y',[(-.156,.054),(0,.294),(.156,.054),(.052,.054),(.052,-.251),(-.052,-.251),(-.052,.054)],.006,'stroke',('stroke','stroke'))
for x in (-.399,.399):
    for z in (-.39,.39): fastener((x,.979,z))

start('Motor')
# A horizontal finned motor with two bolted feet, end bells and a junction box.
for x in (-.254,.236):
    casing('Mounting foot',(x,.043,0),.164,.086,.976,'graphite','mill',.009)
    for z in (-.387,.387): fastener((x,.09,z))
    press('Saddle',(x,0,0),'X',[(-.345,.076),(.345,.076),(.227,.329),(-.227,.329)],.102,'mill',('mill','mill'))
lathe('Stator',(-.025,.5,0),'X',[(-.306,.321),(.307,.321)],'mill',('iron','iron'),20)
radial_plate('Cooling fin','X',(-.025,.5,0),[(.316,-.013),(.369,-.013),(.369,.013),(.316,.013)],20,.568,'mill','alloy')
for side in (-1,1):
    lathe('End bell',(-.025+side*.312,.5,0),'X',[(-.043,.325),(-.027,.36),(.027,.36),(.043,.325)],
          ['mill','alloy','mill'],('mill','mill'),20)
lathe('Fan throat',(.404,.5,0),'X',[(-.086,.337),(.066,.337),(.066,.276),(-.086,.276)],
      ['graphite','alloy','iron','mill'],sides=20,closed=True)
lathe('Non-drive end',(-.401,.5,0),'X',[(-.066,.211),(-.025,.291),(.038,.291)],['mill','graphite'],('fan','iron'),20)
casing('Terminal box',(-.056,.856,0),.379,.14,.437,'graphite','mill',.015)
casing('Terminal lid',(-.056,.944,0),.406,.048,.47,'mill','alloy',.011)
for x in (-.207,.094):
    for z in (-.182,.182): fastener((x,.972,z))
start('MotorFan')
radial_plate('Fan blade','X',(0,0,0),[(.045,-.025),(.215,-.094),(.25,-.02),(.216,.032),(.042,.03)],7,.034,'graphite','mill')
lathe('Fan boss',(0,0,0),'X',[(-.101,.073),(.035,.073)],'iron',('iron','alloy'))

for name in ('Wheel','Steering'):
    start(name)
    # Only the centre bearing is common to both hands. The outer face ends at the hub.
    lathe('Centre bearing',(0,.471,0),'X',[(-.087,.062),(.087,.062)],'iron',('iron','iron'),16)

# Local +X is the inboard end. Mirror by rotating the assembly for a right-hand wheel.
start('KingPin')
lathe('Half shaft',(0,0,0),'X',[(.103,.053),(.206,.053),(.206,.045),(.375,.045)],
      ['graphite','steel','machined'],('iron','iron'),12)
for name in ('DriveMount','SteerMount'):
    start(name)
    casing('Axle beam',(.466,0,0),.068,.15,.95,'graphite','mill',.009)
    for z in (-.432,.432):
        fastener((.43,0,z),'X')
    if name=='DriveMount':
        lathe('Axle boss',(0,0,0),'X',[(.274,.087),(.295,.111),(.395,.111),(.451,.147)],
              ['alloy','graphite','mill'],('iron','mill'),12)
    else:
        press('Swivel housing',(.377,0,0),'X',chamfer(.414,.164,.038),.138,'mill',('graphite','mill'))
        for y in (-.096,.096):
            casing('Clevis arm',(.374,y,0),.158,.048,.412,'graphite','mill',.012)
        casing('Inspection mark',(.374,.125,0),.117,.012,.306,'stroke','stroke',.004)
        for z in (-.158,.158):
            fastener((.374,.131,z))
# A return on the beam for a frame on the end or above/below an axle.
start('ReturnArm')
casing('Bent end plate',(.472,0,.252),.054,.113,.496,'graphite','mill',.008)
start('RoadTire')
lathe('Solid tyre',(0,0,0),'X',[(-.159,.26),(-.159,.395),(-.13,.448),(.13,.448),(.159,.395),(.159,.26)],
      ['dark','rubber','knurl','rubber','dark','iron'],sides=28,closed=True)
radial_plate('Tread block','X',(0,0,0),[(.439,-.046),(.469,-.04),(.469,.04),(.439,.046)],28,.257,'dark','rubber')
lathe('Rim seat',(0,0,0),'X',[(-.162,.264),(.162,.264),(.162,.225),(-.162,.225)],
      ['graphite','alloy','mill','alloy'],sides=20,closed=True)
lathe('Pressed wheel disc',(0,0,0),'X',[(-.126,.128),(-.095,.192),(-.095,.228),(.095,.228),(.095,.192),(.126,.128)],
      ['alloy','mill','graphite','mill','alloy'],('alloy','alloy'),20)
for sign in (-1,1):
    lathe('Dust cap',(sign*.131,0,0),'X',[(-.029,.068),(.029,.068)],'graphite',('mill','mill'),12)
    for i in range(6):
        a=pi*i/3
        lathe('Wheel nut',(sign*.134,.102*math.cos(a),.102*math.sin(a)),'X',[(-.013,.018),(.013,.018)],'iron',('iron','iron'),6)

# An orange retaining ring remains visible from the outboard side even when the
# steering link is hidden behind the tyre. Keep the grease cap and nuts steel.
start('SteerRing')
for sign in (-1,1):
    lathe('Retaining ring',(sign*.134,0,0),'X',[(-.01,.086),(.01,.086),(.01,.065),(-.01,.065)],
          ['mill','stroke','graphite','stroke'],sides=16,closed=True)

start('Pontoon')
sweep('Welded float',(0,.425,0),'Z',chamfer(.875,.735,.192),[(-.497,.74),(-.328,1),(.203,1),(.414,.795),(.498,.552)],
      ['alloy','putty','alloy','alloy'],('alloy','alloy'))
for z in (-.272,.153):
    press('Steel strap',(0,.425,z),'Z',chamfer(.901,.759,.2),.054,'graphite',('mill','mill'))
    casing('Saddle',(0,.815,z),.672,.047,.073,'mill','alloy',.008)
    for x in (-.283,.283): fastener((x,.843,z))
lathe('Fill plug',(0,.797,-.043),'Y',[(-.014,.071),(.017,.071)],'graphite',('alloy','bolt'),8)
start('SideRail')
casing('Outrigger',(.466,0,0),.068,.122,.957,'graphite','mill',.008)
for z in (-.116,.116):
    casing('Bracket',(.452,0,z),.081,.115,.069,'mill','steel',.008)

for name,axis in (('Propeller','Z'),('LiftFan','Y')):
    start(name)
    at=(0,.5,0)
    lathe('Duct',at,axis,[(-.166,.443),(-.146,.461),(.146,.461),(.166,.443),(.166,.397),(-.166,.397)],
          ['alloy','mill','alloy','putty','graphite','putty'],sides=24,closed=True)
    if axis=='Z':
        casing('Transom rail',(0,.5,.463),.959,.123,.074,'graphite','mill',.008)
        lathe('Input shaft',(0,.5,.326),'Z',[(-.19,.117),(-.043,.117),(-.043,.075),(.09,.075),(.09,.111),(.128,.111)],
              ['iron','steel','machined','iron','mill'],('bolt','bolt'),12)
        casing('Motor strut',(0,.5,.136),.092,.856,.05,'mill','iron',.009)
        for sign in (-1,1):
            casing('Rudder hinge',(0,.5+sign*.376,-.222),.101,.083,.209,'graphite','alloy',.01)
    else:
        casing('Strut',(0,.37,0),.083,.055,.852,'mill','graphite',.009)
        casing('Strut',(0,.371,0),.855,.056,.083,'mill','graphite',.009)
    start('Screw' if axis=='Z' else 'Impeller')
    radial_plate('Swept blade',axis,(0,0,0),[(.065,-.035),(.277,-.14),(.345,-.094),(.365,-.008),(.259,.023),(.074,.038)],
                 4 if axis=='Z' else 6,.048,'mill','alloy')
    lathe('Spinner',(0,0,0),axis,[(-.144,.075),(-.093,.106),(.092,.106),(.145,.075)],['mill','graphite','mill'],('alloy','alloy'),12)
start('Rudder')
lathe('Pivot',(0,0,0),'Y',[(-.374,.034),(.374,.034)],'machined',('bolt','bolt'))
press('Vane',(0,0,-.057),'X',chamfer(.181,.59,.042),.066,'graphite',('stroke','stroke'))
