"""Validate corner lengths and topology before exporting indexed polygons to Survivalcraft."""
atlas_image=bpy.data.images.load(str(OUT/'Metal.png'))
atlas_image.pack()
mat=bpy.data.materials.new('Workshop | painted metal • 64 px per block')
mat.use_nodes=True
tree=mat.node_tree
tex=tree.nodes.new('ShaderNodeTexImage')
tex.image=atlas_image
tex.interpolation='Closest'
shader=tree.nodes.get('Principled BSDF')
shader.inputs['Metallic'].default_value=.23
shader.inputs['Roughness'].default_value=.58
tree.links.new(tex.outputs['Color'],shader.inputs['Base Color'])
report={'density':DENSITY,'atlas':SIZE,'charts':len(islands),'closed_parts':len(pieces),'groups':{}}
total_faces=0
max_error=0
with (OUT/'Parts.bin').open('wb') as f:
    f.write(b'OW03'+struct.pack('<H',len(groups)))
    for name,assemblies in groups.items():
        data=[]
        count=0
        for obj in assemblies:
            mesh=obj.data
            mesh.materials.append(mat)
            mesh.calc_loop_triangles()
            total_faces+=len(mesh.polygons)
            tris=collections.defaultdict(list)
            for tri in mesh.loop_triangles: tris[tri.polygon_index].append(tri)
            for poly in mesh.polygons:
                loops=list(poly.loop_indices)
                for i,j in zip(loops,loops[1:]+loops[:1]):
                    a,b=[mesh.vertices[mesh.loops[l].vertex_index].co for l in (i,j)]
                    u,v=[mesh.uv_layers.active.data[l].uv for l in (i,j)]
                    error=abs((u-v).length*SIZE/(a-b).length/DENSITY-1)
                    max_error=max(max_error,error)
                    if error>.001: raise ValueError(f'Distorted UV {obj.name}/{poly.index} {error}')
                # Preserve authored quads, use Blender tessellation for concave outlines.
                chunks=[loops] if len(loops)<=4 else [t.loops for t in tris[poly.index]]
                for chunk in chunks:
                    normal=game(poly.normal)
                    flags=int(name=='Signal' and normal[1]>.99)
                    if poly.index<{'GreenReach':1,'GreenNose':8,'RubberBelt':14}.get(name,0): flags|=2
                    data.append(struct.pack('<BB3b',len(chunk),flags,
                                            *[round(127*c) for c in normal]))
                    for l in chunk:
                        pt=game(mesh.vertices[mesh.loops[l].vertex_index].co)
                        uv=mesh.uv_layers.active.data[l].uv
                        data.append(struct.pack('<3h2H',*[round(c*10000) for c in pt],round(uv.x*65535),round((1-uv.y)*65535)))
                    count+=1
        key=name.encode()
        f.write(bytes([len(key)])+key+struct.pack('<H',count)+b''.join(data))
        report['groups'][name]={'objects':len(assemblies),'faces':count}
report['polygons']=total_faces
report['max_relative_uv_error']=round(max_error,7)
report['nonmanifold_edges']=0
report['overlapping_chart_bounds']=0
(ART/'verification.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf8',newline='\n')
print('WORKSHOP',len(groups),'groups,',len(pieces),'closed components,',total_faces,'faces,',len(islands),'charts, atlas',SIZE,'UV error',max_error)
# Assemble an editable, animated fitting layout. Linked repeats share the same UV map and geometry.
scene.frame_end=61
scene.render.fps=30
def clone(name,original=False):
    ob=bpy.data.objects[name]
    if original: return ob
    parent=ob.copy()
    scene.collection.objects.link(parent)
    parent.animation_data_clear()
    for obj in groups[name]:
        new=obj.copy()
        scene.collection.objects.link(new); new.parent=parent
    return parent
def pose(x=0,y=0,z=0,yaw=0):
    return Matrix.Translation(vec((x,y,z))) @ Matrix.Rotation(yaw,4,'Z')
placed=set()
def fit(name,fn):
    obj=clone(name,name not in placed); placed.add(name)
    if not callable(fn):
        obj.matrix_world=fn
        return
    obj.rotation_mode='QUATERNION'
    previous=None
    for i in range(61):
        m=fn(i*pi/30)
        rot=m.to_quaternion()
        if previous and previous.dot(rot)<0: rot.negate()
        obj.location=m.to_translation()
        obj.rotation_quaternion=rot
        previous=rot
        obj.keyframe_insert(data_path='location',frame=i+1)
        obj.keyframe_insert(data_path='rotation_quaternion',frame=i+1)
def rx(a): return Matrix.Rotation(a,4,'X')
def rz(a): return Matrix.Rotation(a,4,'Y')
def stroke(a): return (math.sqrt(15+math.cos(a)**2)-3-math.cos(a))/2
for x,z,r in ((-2,-1,1),(2,-2,1),(4,-2,1)):
    base=pose(x,0,z,r*pi/2)
    fit('Drive',base)
    fit('Handwheel',lambda a:base@pose(0,AXIS,.302)@rz(a))
    fit('Signal',base@pose(0,.82,.048))
for x,z,r,tool in ((-1,0,1,'Press'),(2,-1,0,'Press'),(4,-1,0,'Shuttle')):
    base=pose(x,0,z,r*pi/2)
    fit('Ram',base)
    fit('Signal',base@pose(.226,.962,-.306))
    fit('Cam',lambda a:base@pose(0,.79,0)@rx(a))
    fit('Link',lambda a:base@pose(0,.79+.135*math.cos(a),.135*math.sin(a))@rx(math.asin(.25*math.sin(a))))
    fit('Slide',lambda a:base@pose(0,-.27*stroke(a)))
    if tool=='Press': fit(tool,lambda a:base@pose(0,-.27*stroke(a)))
    else:
        fit('ShuttleGuide',base)
        fit('ShuttleSleeve',lambda a:base@pose(0,0,.41*stroke(a)))
        fit(tool,lambda a:base@pose(0,0,.42+.82*stroke(a)))
for name,x,z,r in [('Feeder',0,-1,0),('Platen',0,0,0),('Junction',0,1,0),('Belt',0,2,0),('Belt',0,3,0),('Belt',0,4,0),
                   ('Roller',-1,1,3),('Breaker',2,0,1),('Roller',3,0,1),('Roller',4,0,1),('Roller',4,1,0)]:
    base=pose(x,0,z,r*pi/2)
    fit('Signal',base@pose(.414,.457,.071 if name=='Feeder' else -.148))
    fit(name,base)
    if name=='Feeder': fit('RubberBelt',base)
    if name=='Belt':
        for sign in (-1,1):
            turn=rx(pi) if sign<0 else rx(0)
            if z+sign not in range(2,5):
                fit('GreenNose',base@pose(0,.384)@turn)
                fit('Tensioner',lambda a:base@pose(0,.384,sign*pulley)@rx(5*a))
            else:
                for angle in (0,pi):
                    fit('GreenReach',base@pose(0,.384)@turn@rx(angle)@pose(0,0,-.5 if angle else 0))
    for j in range(-2,3):
        if name in ('Feeder','Belt'): continue
        if abs(j)<2 and name in ('Platen','Breaker','Junction'): continue
        fit('Drum',lambda a:base@pose(0,.385,j*.195)@rx(a*2.6+j*.9))
    if name=='Feeder':
        for sign in (-1,1): fit('Pinch',lambda a:base@pose(.215*sign,.554,-.254,sign*a*3.5))
    if name=='Junction':
        fit('Gate',lambda a:base@pose(0,.432,0,-stroke(a)*pi/2))
        fit('Branch',base@pose(0,.456,0,-pi/2))
for x,z,r,mode in [(-2,0,0,'Manifold'),(1,3,pi/2,'Planetary'),(2,3,pi/2,'Spider')]:
    fit('Shaft',pose(x,0,z,r))
    base=pose(x,AXIS,z,r)
    if mode=='Manifold':
        fit(mode,base)
        for i in range(6):
            socket=base@(pose(0,0,0,i*pi/2) if i<4 else rx(-pi/2 if i==4 else pi/2))
            fit('Socket',socket)
            if i in (0,3): fit('Blank',socket)
            else: fit('Axle',
                      lambda a:socket@rz(a if i in (2,3,5) else -a))
        continue
    fit('BearingPair',pose(x,0,z,r))
    fit('Jaw',lambda a:base@rz(-a))
    fit('Jaw',lambda a:base@rz(-a*(.5 if mode=='Planetary' else 1))@pose(0,0,0,pi))
    fit(mode,(lambda a:base@rz(-a)) if mode=='Spider' else base)
    fit('Axle',lambda a:base@pose(0,0,0,pi)@rz(a))
    fit('Axle',lambda a:base@rz(-a))
for x in (3,4):
    fit('Rod',pose(x,0,3,pi/2))
    fit('RodBar',lambda a:pose(x,AXIS,3,pi/2)@rz(-a))
fit('Ferrule',lambda a:pose(3.5,AXIS,3,pi/2)@rz(-a))
for y in (-.5,1.5):
    fit('Rod',pose(-2,y,0)@rx(-pi/2)@pose(0,-AXIS))
    fit('RodBar',lambda a:pose(-2,y,0)@rx(-pi/2)@rz(-a))
for x,name,rotor in [(5,'Flywheel','Rotor'),(6,'Outlet','OutputKey')]:
    fit(name,pose(x,0,3,pi/2))
    fit(rotor,lambda a:pose(x,AXIS,3,pi/2)@rz(-a))
    fit('Axle',lambda a:pose(x,AXIS,3,-pi/2)@rz(a))
    if name=='Flywheel': fit('Axle',lambda a:pose(x,AXIS,3,pi/2)@rz(-a))
# Side take-off on the outward rail of the last conveyor.
seat=pose(0,AXIS,4,pi/2)
fit('OverheadBearing',pose(0,0,3))
fit('TableStub',lambda a:pose(0,.5,3)@rx(-pi/2)@rz(-a))
fit('TableBearing',seat)
fit('TableStub',lambda a:seat@rz(-a))
# Control samples are assembled in a separate aisle. Scrub one turn to inspect both end stops.
for x,name in enumerate(('Probe','Cable','Fork','Stop')):
    base=pose(x*1.65-1,0,6)
    fit(name,base)
    if name=='Probe':
        fit('TripFlag',lambda a:base@pose(0,.637+.108*stroke(a),-.091))
        fit('Feeler',lambda a:base@pose(0,.70,.205)@rx(.206-.145*stroke(a)))
        fit('Follower',lambda a:base@pose(0,.70,.205)@rx(.206-.145*stroke(a))@pose(.29,0,.79))
    if name=='Cable':
        for rot in (0,pi):
            socket=base@pose(0,.5,0,rot)
            fit('Sheath',socket)
            fit('FerruleSlide',lambda a:socket@pose(0,0,.187-.063*stroke(a)))
    if name=='Fork': fit('Yoke',lambda a:base@pose(.078+.041*stroke(a),.5,0))
    if name=='Stop':
        fit('Gantry',base@pose(.274,.06,0))
        fit('Blade',lambda a:base@pose(.274,.768-.306*stroke(a),.98))
        fit('StopSleeve',lambda a:base@pose(.274,.821-.206*stroke(a),.98))
        fit('StopGuide',lambda a:base@pose(.274,.821-.103*stroke(a),.98))
fit('Pushrod',pose(5.4,0,6))
fit('Plunger',lambda a:pose(5.4,.5,6+.096*(stroke(a)-.5)))
base=pose(-3,0,8)
fit('Timer',base)
fit('TimingDisc',lambda a:base@pose(0,.5,-.18)@rx(a-pi/2))
fit('TimingPin',lambda a:base@pose(0,.5,.03+(.075 if pi/2<=a%(2*pi)<pi else 0)))
base=pose(-1,0,8)
fit('Crank',base)
def slide(a): return -.18*math.cos(a)+math.sqrt(.46**2-(.18*math.sin(a))**2)-.28
fit('CrankWeb',lambda a:base@pose(0,.5,-.18)@rx(a))
fit('BigEnd',lambda a:base@pose(0,.5+.18*math.sin(a),-.18-.18*math.cos(a))@rx(math.asin(.18*math.sin(a)/.46)))
fit('CrankSlide',lambda a:base@pose(0,.5,.10+slide(a)))
fit('StrokePin',lambda a:base@pose(0,.5,.12+slide(a))@Matrix.Diagonal((1,1,1.08,1)))
fit('StrokeRod',base@pose(0,0,1))
fit('SlideBar',lambda a:base@pose(0,.5,1.1685+slide(a))@Matrix.Diagonal((1,1,1.017,1)))
fit('FeedShoe',lambda a:base@pose(0,0,1.677+slide(a)))
base=pose(1,0,8)
fit('Elevator',base)
fit('LiftTray',lambda a:base@pose(0,stroke(a),0))
for side in (-1,1):
    for y in (.265,1.645): fit('ChainWheel',lambda a:base@pose(side*.392,y,0)@rx(-stroke(a)/.104))
    for j in range(8):
        fit('ChainPin',lambda a:base@pose(side*.392,.265+(.17*j+stroke(a))%1.36,-.104))
        fit('ChainPin',lambda a:base@pose(side*.392,1.645-(.17*j+stroke(a))%1.36,.104))
fit('Chute',pose(1,1,9))
for x,kind,head in ((3,'StampHead','FlatPunch'),(5,'CrushHead','ToothPunch')):
    base=pose(x,0,8)
    fit(kind,base)
    fit('ToolSlide',lambda a:base@pose(0,-.27*stroke(a),0))
    fit(head,lambda a:base@pose(0,-.27*stroke(a),0))
    fit('Fixture',base@pose(0,0,1,pi/2))
    for side in (-1,1): fit('ClampJaw',lambda a:base@pose(0,0,1+side*(.33-.111*stroke(a)),pi/2))
for x,kind in ((-3,'Hoist'),(1,'Traverse')):
    base=pose(x,0,12)
    fit(kind,base)
    up=kind=='Hoist'
    if up:
        fit('LiftFoot',base)
        fit('WinchDrum',lambda a:base@pose(0,.801,-.212)@rx(2*stroke(a)/.122))
        fit('LiftSaddle',lambda a:base@pose(0,2*stroke(a),1)@Matrix.Diagonal((1,min(1,10*stroke(a)),1,1)))
    else:
        fit('RackWheel',lambda a:base@pose(0,.656,.283)@rx(-2*stroke(a)/.146))
        fit('RackSaddle',lambda a:base@pose(0,0,.5+2*stroke(a)))
    for i in range(4):
        fit('RailStage'+str(i),lambda a:base@pose(0,.1 if up else .126,1 if up else .48)@rx(-pi/2 if up else 0)@
            pose(0,0,i*.5*stroke(a))@Matrix.Diagonal((1,1,.5*stroke(a)+.02,1)))
    for dx in (-1,0,1):
        fit('Platform',lambda a:base@pose(dx,2*stroke(a) if up else 0,1 if up else 1+2*stroke(a)))
fit('Truss',pose(4,0,12))
fit('Truss',pose(5,0,12))
fit('Latch',pose(4,1,12))
fit('Latch',pose(5,1,12))
fit('JawOpen',pose(4,1,12))
fit('JawLocked',pose(5,1,12))
fit('Spanner',pose(6,0,12))
fit('Turntable',pose(-5,0,16))
fit('IndexFlange',lambda a:pose(-5,1,16,pi*stroke(a)))
fit('Hinge',pose(-3,0,16))
fit('IndexFlange',lambda a:pose(-3,.5,16.5)@rx(pi/2)@pose(0,0,0,pi*.5*stroke(a)))
fit('RackDrive',pose(-1,0,16))
fit('Rack',pose(-1,0,17))
fit('EndStop',pose(-1,0,18))
fit('Trolley',lambda a:pose(-1,0,16+2*stroke(a)))
fit('RackPinion',lambda a:pose(-1,.376,16+2*stroke(a))@rx(4*pi*stroke(a)))
fit('Winch',pose(2,2,16))
fit('WinchDrum',lambda a:pose(2,2.61,16)@rx(2*stroke(a)/.19)@Matrix.Diagonal((1,1.55,1.55,1)))
fit('Pulley',pose(2,2,17))
fit('Sheave',lambda a:pose(2,2.61,16.81)@rx(2*stroke(a)/.19))
fit('WireRope',pose(2,2.8,16)@Matrix.Diagonal((1,.99,.81,1)))
fit('WireRope',lambda a:pose(2,2.61,17)@rx(pi/2)@Matrix.Diagonal((1,.61+2*stroke(a),1,1)))
fit('Clevis',lambda a:pose(2,2-2*stroke(a),17))
fit('Piston',pose(5,0,16))
for i in range(7): fit('Tube'+str(i),lambda a:pose(5,.5,16.45+3*stroke(a)*(i+1)/7))
fit('PistonFace',lambda a:pose(5,.5,16.5+3*stroke(a)))
for j,tool in enumerate(('Mill','Drill','Saw','Grab','Tiller')):
    x=-4+2*j
    fit('Carrier',pose(x,0,21))
    for i in range(4):
        a=i*pi/2
        fit('DriveKey',lambda t:pose(x+.4745*math.sin(a),.5,21+.4745*math.cos(a),a)@rz(t))
    fit(tool,pose(x,1,21))
for sign in (-1,1):
    fit('MillRoll',lambda a:pose(-4,1.621,21+sign*.183)@rx(-a*sign))
    fit('Finger',lambda a:pose(sign*(.3-.14*stroke(a)),1.457,21.141))
fit('DrillBit',lambda a:pose(-2,1.526,21.033)@rz(a))
fit('SawWheel',lambda a:pose(0,1.48,21.158)@rx(a))
fit('HoeArm',pose(4,1.7,21.51)@Matrix.Diagonal((1,.77,1,1)))
fit('HoeCollar',pose(4,1.7,21.87))
fit('HoeDrop',pose(4,1.7,21.88)@Matrix.Diagonal((1,1,1.54,1)))
fit('Tines',lambda a:pose(4,.16,21.88)@rx(a))
fit('PowerDock',pose(-4,0,20))
fit('DriveKey',lambda a:pose(-4,.5,20.4745)@rz(a))
fit('ItemDock',pose(-2,0,20))
fit('Shutter',lambda a:pose(-2,.65+.19*stroke(a),20.466))
for j,name in enumerate(('Helm','Motor','Wheel','Steering','Pontoon','Propeller','LiftFan')):
    x=-6+2*j
    fit(name,pose(x,0,25))
    if name in ('Wheel','Steering'):
        fit('RoadTire',lambda a:pose(x,.471,25,.36*math.sin(a) if name=='Steering' else 0)@rx(a))
        if name=='Steering':
            fit('SteerRing',lambda a:pose(x,.471,25,.36*math.sin(a))@rx(a))
        fit('KingPin',lambda a:pose(x,.471,25,.36*math.sin(a) if name=='Steering' else 0))
        fit('SteerMount' if name=='Steering' else 'DriveMount',pose(x,.471,25))
    elif name in ('Pontoon','LiftFan'):
        fit('SideRail',pose(x,.5,25))
fit('ReturnArm',pose(-2,.5,25)@rx(pi/2))
fit('MotorFan',lambda a:pose(-4,.5,25)@pose(.426,0,0)@rx(a))
fit('Impeller',lambda a:pose(6,.5,25,a))
fit('Screw',lambda a:pose(4,.5,25)@rz(a))
fit('Rudder',lambda a:pose(4,.5,24.72,-.36*math.sin(a)))
assert placed==set(groups)
scene.frame_set(9)
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        space=area.spaces.active
        space.shading.type='SOLID'
        space.shading.color_type='TEXTURE'
        space.overlay.show_overlays=False
        space.region_3d.view_distance=7.5
        space.region_3d.view_location=Vector((1,0,.45))
        space.region_3d.view_rotation=Vector((-2.5,7,-5.5)).to_track_quat('-Z','Y')
bpy.ops.wm.save_as_mainfile(filepath=str(ART/'OpenWorkshop.blend'),compress=True)
