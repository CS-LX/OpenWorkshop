"""Pilot platform and running gear. Local +Z points to the nose."""
def radial_plate(name,axis,offset,blade,count,thickness,metal,cap):
    for i in range(count):
        a=2*pi*i/count
        c,s=math.cos(a),math.sin(a)
        press(name,offset,axis,[(c*x-s*y,s*x+c*y) for x,y in blade],thickness,metal,(cap,cap))

start('Helm')
for y in (.069,.927):
    casing('Step',(0,y,0),.963,.138,.96,'iron','grate',.037)
for sign in (-1,1):
    casing('Grab rail',(sign*.425,.602,0),.042,.042,.636,'stroke','stroke',.009)
    for z in (-.284,.284): casing('Rail stud',(sign*.399,.601,z),.102,.063,.052,'iron','bolt',.01)
    casing('Stanchion',(sign*.336,.5,0),.114,.724,.654,'petrol','zinc',.016)
    for z in (-.27,.27):
        casing('Reflector',(sign*.408,.72,z),.03,.185,.085,'stroke','stroke',.008)
casing('Pilot console',(0,.528,0),.733,.554,.847,'enamel','steel',.036)
casing('Sight panel',(0,.552,.435),.574,.344,.035,'iron','petrol',.008)
for x in (-.364,.364):
    casing('Nose marker',(x,.805,.416),.119,.09,.089,'iron','stroke',.015)
for x in (-.159,.159):
    lathe('Dial rim',(x,.55,.465),'Z',[(-.015,.108),(.015,.108)],'zinc',('iron','bolt'),12)
    press('Gauge mark',(x,.588,.483),'Z',chamfer(.019,.096,.002),.009,'stroke',('stroke','stroke'))
press('Heading',(0,.998,.015),'Y',[(-.216,.03),(0,.308),(.216,.03),(.085,.03),(.085,-.25),(-.085,-.25),(-.085,.03)],.004,'stroke',('stroke','stroke'))
for x in (-.36,.36):
    for z in (-.323,.323): fastener((x,.986,z))

start('Motor')
casing('Cradle',(0,.087,0),.992,.174,.916,'iron','zinc',.031)
casing('Motor case',(-.029,.505,0),.774,.711,.793,'petrol','vent',.046)
for x in (-.303,.22):
    casing('Cast end bell',(x,.504,0),.081,.758,.842,'steel','enamel',.016)
for z in (-.275,-.137,0,.137,.275):
    casing('Cooling rib',(-.036,.881,z),.579,.073,.067,'iron','zinc',.013)
for side in (-1,1):
    lathe('Fan throat',(side*.401,.5,0),'X',[(-.047,.314),(.047,.314),(.047,.271),(-.047,.271)],['iron','steel','cast','steel'],sides=16,closed=True)
lathe('Non-drive end',(-.435,.5,0),'X',[(-.012,.206),(.012,.206)],'steel',('fan','iron'))
start('MotorFan')
radial_plate('Fan blade','X',(0,0,0),[(.045,-.025),(.215,-.094),(.25,-.02),(.216,.032),(.042,.03)],7,.034,'steel','zinc')
lathe('Fan boss',(0,0,0),'X',[(-.074,.072),(.035,.072)],'iron',('iron','bolt'))

for name in ('Wheel','Steering'):
    start(name)
    # The steering knuckle swivels inside a pair of spherical sockets.
    for sign in (-1,1):
        end=(sign*.402,.473,0)
        lathe('Axle sleeve',end,'X',[(-.098,.119),(-.062,.139),(.062,.139),(.098,.119)],
              ['steel','petrol' if name=='Steering' else 'iron','steel'],('bolt','bolt'),12)
        lathe('Drive cup',(sign*.321,.473,0),'X',[(-.048,.086),(.048,.086)],'iron',('rim','rim'),10)
        if name=='Steering':
            press('Swivel seat',(sign*.317,.473,0),'X',chamfer(.392,.157,.038),.074,'iron',('steel','steel'))
            casing('Steering rack',(sign*.417,.616,0),.139,.159,.458,'petrol','stroke',.018)
            for z in (-.162,.162):
                fastener((sign*.417,.698,z))
            casing('Servo stripe',(sign*.417,.617,.228),.105,.097,.016,'iron','stroke',.004)
start('KingPin')
lathe('Live axle',(0,0,0),'X',[(-.334,.053),(.334,.053)],'machined',('bolt','bolt'))
start('RoadTire')
lathe('Road rubber',(0,0,0),'X',[(-.174,.257),(-.158,.386),(-.138,.444),(.138,.444),(.158,.386),(.174,.257)],
      ['dark','rubber','knurl','rubber','dark','iron'],sides=24,closed=True)
radial_plate('Tread bar','X',(0,0,0),[(.434,-.044),(.469,-.037),(.469,.037),(.434,.044)],24,.274,'dark','rubber')
lathe('Deep steel rim',(0,0,0),'X',[(-.179,.26),(.179,.26),(.179,.217),(-.179,.217)],['iron','zinc','steel','zinc'],sides=16,closed=True)
lathe('Hub',(0,0,0),'X',[(-.135,.216),(.135,.216)],'iron',('petrol','petrol'),16)
for sign in (-1,1):
    radial_plate('Wheel spoke','X',(sign*.144,0,0),[(.071,-.031),(.208,-.036),(.208,.036),(.071,.031)],6,.025,'iron','zinc')
    lathe('Flange',(sign*.163,0,0),'X',[(-.024,.094),(.024,.094)],'iron',('stroke','stroke'),10)

start('Pontoon')
for sign in (-1,1):
    press('Socket',(sign*.476,.5,0),'X',chamfer(.32,.218,.02),.048,'iron',('bolt','bolt'))

sweep('Hull',(0,.416,0),'Z',chamfer(.913,.724,.161),[(-.498,.62),(-.297,1),(.31,1),(.497,.55)],
      ['steel','enamel','steel'],('petrol','petrol'))
for z in (-.254,.254):
    press('Girth band',(0,.416,z),'Z',chamfer(.94,.761,.167),.077,'petrol',('iron','iron'))
casing('Flotation rail',(0,.81,0),.852,.123,.765,'petrol','grate',.023)
for z in (-.258,.258):
    casing('Retaining strap',(0,.881,z),.823,.027,.078,'iron','steel',.006)
    for x in (-.31,.31): fastener((x,.892,z))
lathe('Fill plug',(0,.885,0),'Y',[(-.015,.1),(.024,.1)],'iron',('steel','bolt'),8)
for sign in (-1,1):
    casing('Gunwale',(sign*.418,.787,0),.154,.115,.779,'stroke','stroke',.014)
    for z in (-.25,.25): fastener((sign*.418,.843,z))

for name,axis in (('Propeller','Z'),('LiftFan','Y')):
    start(name)
    at=(0,.5,0)
    lathe('Duct',at,axis,[(-.192,.439),(-.154,.475),(.155,.475),(.192,.439),(.192,.397),(-.192,.397)],
          ['steel','petrol','steel','enamel','iron','enamel'],sides=24,closed=True)
    for sign in (-1,1):
        casing('Cross bearers',(sign*.464,.5,0),.072,.172,.267,'iron','steel',.016)
    if axis=='Z':
        lathe('Input shaft',(0,.5,.326),'Z',[(-.173,.126),(-.043,.126),(-.043,.08),(.112,.08),(.112,.132),(.174,.132)],
              ['iron','steel','machined','iron','petrol'],('bolt','bolt'),12)
        casing('Motor strut',(0,.5,.151),.103,.856,.071,'steel','iron',.009)
        for sign in (-1,1):
            casing('Rudder hinge',(0,.5+sign*.376,-.214),.107,.092,.213,'iron','zinc',.012)
    else:
        casing('Strut',(0,.35,0),.096,.076,.852,'steel','iron',.009)
        casing('Strut',(0,.351,0),.855,.078,.096,'steel','iron',.009)
    start('Screw' if axis=='Z' else 'Impeller')
    radial_plate('Swept blade',axis,(0,0,0),[(.065,-.035),(.277,-.14),(.345,-.094),(.365,-.008),(.259,.023),(.074,.038)],
                 4 if axis=='Z' else 6,.048,'steel','zinc')
    radial_plate('Blade tip',axis,(0,0,0),[(.303,-.108),(.344,-.088),(.362,-.013),(.312,-.004)],
                 4 if axis=='Z' else 6,.052,'stroke','stroke')
    lathe('Spinner',(0,0,0),axis,[(-.144,.081),(-.093,.113),(.092,.113),(.145,.077)],['steel','iron','steel'],('stroke','stroke'),12)
start('Rudder')
lathe('Pivot',(0,0,0),'Y',[(-.374,.034),(.374,.034)],'machined',('bolt','bolt'))
press('Vane',(0,0,-.057),'X',chamfer(.181,.59,.042),.066,'petrol',('stroke','stroke'))
