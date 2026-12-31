"""Cable controls. Local +Z is the working side. The cable centre is at Y=.5."""
def shoe():
    sweep('Pressed fixing shoe',(0,0,0),'Y',chamfer(.475,.474,.046),
          [(0,.95),(.022,1),(.061,1),(.078,.9)],['iron','steel','edge'],('iron','zinc'))
    for x in (-.167,.167): fastener((x,.081,-.137))

def pedestal():
    shoe()
    # Tapered ribbed pedestal leaves the four surrounding cable approaches open.
    press('Tapered support',(0,0,0),'X',[(-.08,.077),(.176,.077),(.176,.147),(.129,.196),
          (.121,.448),(-.119,.448),(-.119,.299),(-.062,.162)],.235,
          {'*':'cast',4:'groove',5:'iron'},('service','service'))
    sweep('Pull box',(0,.5,.022),'Z',chamfer(.36,.30,.048),
          [(-.19,.85),(-.17,1),(.123,1),(.15,.88),(.216,.88)],
          ['iron','enamel','steel','petrol'],('cast','steel'))

start('Probe')
pedestal()
press('Follower bracket',(0,0,0),'X',[(.025,.635),(.061,.73),(.153,.775),
      (.245,.775),(.293,.712),(.293,.555),(.197,.503),(.147,.61)],.135,'iron',('steel','steel'))
lathe('Follower shoulder pin',(0,.70,.205),'X',[(-.152,.044),(-.13,.063),(.13,.063),(.152,.044)],
      ['zinc','iron','zinc'],('bolt','bolt'),10)

# The curved arm is one stamped blank. An eccentric boss carries the nitrile roller.
start('Feeler')
press('Bell crank',(0,0,0),'X',[(-.064,-.037),(-.047,-.074),(.062,-.082),
      (.13,-.045),(.722,-.035),(.787,-.05),(.827,-.029),(.827,.026),
      (.791,.052),(.67,.031),(.14,.055),(.064,.082),(-.035,.073),(-.066,.044)],
      .096,'zinc',('satin','satin'))
lathe('Friction pivot',(0,0,0),'X',[(-.098,.076),(.098,.076)],'iron',('stroke','stroke'),12)
start('Follower')
lathe('Offset roller journal',(0,0,0),'X',[(-.325,.032),(-.082,.032),(-.082,.046),(.04,.046)],
      ['machined','iron','steel'],('bolt','steel'),10)
lathe('Rolling contact',(0,0,0),'Z',[(-.104,.055),(-.093,.072),(.085,.072),(.099,.055)],
      ['iron','grip','steel'],('dial','bolt'),12)

start('Stop')
shoe()
# Folded C-frame and bronze-coloured witness edge. The cantilever only extends over a valid track.
press('Bent guide upright',(0,0,0),'X',[(-.172,.076),(.178,.076),(.178,.158),(.142,.218),
      (.142,.734),(.322,.791),(.322,.923),(-.136,.923),(-.172,.886)],
      .294,{'*':'cast',3:'iron',5:'petrol',6:'steel'},('enamel','enamel'))
press('Guide inspection hatch',(0,.499,-.179),'Z',chamfer(.265,.308,.03),.035,'iron',('service','cast'))
# Wide mounting saddle keeps either handed cantilever seated outside a full-length blank.
press('Cantilever saddle',(0,.861,.252),'X',chamfer(.145,.117,.017),.632,'iron',('steel','steel'))
start('Gantry')
press('Rolled cantilever',(0,.848,0),'X',[(.22,-.062),(.738,-.05),(.828,-.067),
      (1.122,-.067),(1.164,-.022),(1.164,.062),(.22,.062)],.118,
      {'*':'zinc',0:'iron',5:'satin'},('steel','steel'))
lathe('Slide bushing',(0,0,.98),'Y',[(.756,.08),(.795,.08),(.805,.099),(.909,.099),(.927,.081)],
      ['iron','machined','petrol','zinc'],('iron','iron'),10)
start('Blade')
lathe('Polished slide',(0,0,0),'Y',[(.028,.045),(.043,.045),(.055,.026),(.181,.026)],
      ['iron','steel','machined'],('zinc','steel'),10)
press('Replaceable stop blade',(0,.024,0),'X',[(-.266,-.009),(-.235,-.021),(.236,-.021),(.267,-.009),
      (.267,.013),(.231,.023),(-.229,.023),(-.266,.012)],.078,'iron',('hazard','hazard'))

start('StopSleeve')
lathe('Retracting blade sleeve',(0,0,0),'Y',[(0,.032),(.014,.04),(.134,.04),(.15,.034)],
      ['steel','machined','iron'],('iron','steel'),10)
start('StopGuide')
lathe('Outer blade sleeve',(0,0,0),'Y',[(0,.048),(.014,.054),(.15,.054)],
      ['iron','steel'],('iron','steel'),10)

start('Fork')
pedestal()
lathe('Fork barrel',(0,.5,0),'Z',[(.21,.111),(.253,.144),(.364,.144),(.382,.124),(.389,.099)],
      ['steel','petrol','zinc','iron'],('iron','machined'),12)
start('Yoke')
lathe('Fork slide',(0,0,.346),'X',[(-.16,.052),(.004,.052),(.018,.043)],['machined','edge'],('iron','bolt'),10)
# The curved relief in the shift fork clears the rotating jaw. +X is the output shaft.
press('Forked shift lever',(0,0,0),'X',[(.303,-.047),(.672,-.047),(.789,-.122),(.89,-.171),
      (1.031,-.171),(1.062,-.195),(.913,-.211),(.767,-.192),(.656,-.092),(.371,-.092),
      (.321,-.069)],.029,'iron',('steel','steel'))
press('Upper tine and spine',(0,0,0),'X',[(.303,-.047),(.675,-.047),(.785,.102),(.9,.171),
      (1.036,.171),(1.068,.192),(.912,.21),(.782,.185),(.656,.074),(.318,.064)],
      .029,'cast',('zinc','zinc'))
for y in (-.177,.177):
    lathe('Replaceable slipper',(0,y,1),'X',[(-.016,.024),(.016,.024)],'iron',('stroke','stroke'),8)

start('Cable')
# Compact cast equaliser. Straight, corner, tee and vertical routes share the same ferrules.
sweep('Equaliser housing',(0,.5,0),'Y',chamfer(.257,.257,.045),
      [(-.124,.83),(-.105,1),(.086,1),(.126,.82)],['iron','petrol','steel'],('cast','satin'))
start('Sheath')
lathe('Bowden sheath',(0,0,0),'Z',[(.109,.046),(.264,.046),(.264,.066),(.291,.066),
      (.31,.047),(.5,.047)],['machined','iron','zinc','steel','braid'],('dark','dark'),8)
start('FerruleSlide')
lathe('Tension witness sleeve',(0,0,0),'Z',[(0,.055),(.014,.063),(.055,.063),(.071,.055)],
      ['iron','stroke','steel'],('iron','steel'),8)

start('TripFlag')
# Amplified mechanical telltale. Stays inside the head while the linkage is slack.
press('Pull indicator',(0,-.041,0),'Z',chamfer(.097,.121,.011),.055,'iron',('stroke','stroke'))
press('Flag cap',(0,.014,0),'Y',chamfer(.109,.068,.012),.021,'iron',('steel','stroke'))

start('Pushrod')
lathe('Linear guide',(0,.5,0),'Z',[(-.106,.054),(-.106,.081),(-.082,.101),(.082,.101),
      (.106,.081),(.106,.054)],['steel','iron','petrol','iron','steel','groove'],sides=8,closed=True)
for end in (-1,1):
    lathe('Linkage socket',(0,.5,end*.443),'Z',[(-.057,.037),(-.057,.057),(.057,.057),(.057,.037)],
          ['steel','iron','steel','groove'],sides=8,closed=True)
start('Plunger')
lathe('Push-pull link',(0,0,0),'Z',[(-.45,.035),(-.261,.035),(-.261,.061),(-.198,.061),
      (-.198,.041),(.198,.041),(.198,.061),(.261,.061),(.261,.035),(.45,.035)],
      ['shaftsteel','steel','stroke','iron','machined','iron','stroke','steel','shaftsteel'],('steel','steel'),8)
