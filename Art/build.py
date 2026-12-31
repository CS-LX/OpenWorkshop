"""Blender 5.0 • blender -b --factory-startup --python-exit-code 1 -P build.py
Generate a UV-mapped, editable production library. Lengths in game blocks (X right, Y up, Z feed).
Every fabrication is a closed indexed surface, not a collection of overlapping primitives.
"""
import bpy, bmesh, math, struct, zlib, json, itertools, collections
import numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from pathlib import Path

ART=Path(__file__).resolve().parent
OUT=ART.parent/'Assets'/'Workshop'
OUT.mkdir(exist_ok=True,parents=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
scene=bpy.context.scene
pi=math.pi
DENSITY=64
islands=[]
pieces=[]
groups={}
def src(name):
    p=ART/name
    exec(compile(p.read_text(encoding='utf8'),str(p),'exec'),globals())
def vec(p): return Vector((p[0],-p[2],p[1]))
def game(p): return (p.x,p.z,-p.y)

class Chart:
    def __init__(self,kind):
        self.kind=kind
        self.faces=[]
        islands.append(self)
    def add(self,obj,face,coords):
        self.faces.append((obj,face,coords))

def start(name):
    global group
    group=bpy.data.objects.new(name,None)
    group.empty_display_type='PLAIN_AXES'
    group.empty_display_size=.12
    scene.collection.objects.link(group)
    groups[name]=[]

def project(verts):
    # Orthogonal local basis, no normalization to a square.
    u=(verts[1]-verts[0]).normalized()
    normal=(verts[1]-verts[0]).cross(verts[-1]-verts[0]).normalized()
    v=normal.cross(u)
    return [(u.dot(p-verts[0]),v.dot(p-verts[0])) for p in verts]

def part(name,points,polygons):
    mesh=bpy.data.meshes.new(name)
    xyz=[vec(p) for p in points]
    mesh.from_pydata(xyz,[],[p[0] for p in polygons])
    mesh.update()
    obj=bpy.data.objects.new(name,mesh)
    scene.collection.objects.link(obj)
    obj.parent=group
    groups[group.name].append(obj)
    pieces.append(obj)
    bm=bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.faces.index_update()
    if any(not e.is_manifold or not e.is_contiguous for e in bm.edges):
        raise ValueError(name+' is not a closed, orientable shell')
    if min(f.calc_area() for f in bm.faces)<1e-9 or bm.calc_volume()<1e-9:
        raise ValueError(name+' has a zero-area face or zero volume')
    for e in bm.edges:
        a,b=e.link_faces
        e.seam=polygons[a.index][1] is not polygons[b.index][1]
        e.smooth=False
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    mesh.uv_layers.new(name='Manufacturing UV')
    for poly,(idx,ch,uv) in zip(mesh.polygons,polygons):
        if set(poly.vertices)!=set(idx): raise ValueError('Face indices changed: '+name)
        coords=dict(zip(idx,uv))
        ch.add(obj,poly.index,[coords[i] for i in poly.vertices])

def chamfer(w,h,r):
    x=w/2; y=h/2
    return [(-x+r,-y),(x-r,-y),(x,-y+r),(x,y-r),(x-r,y),(-x+r,y),(-x,y-r),(-x,-y+r)]
def circle(n,phase=0):
    return [(math.cos(i*2*pi/n+phase),math.sin(i*2*pi/n+phase)) for i in range(n)]

def sweep(name,at,axis,outline,sections,coat,ends=('metal','metal'),closed=False,roundpart=False):
    """Bridge corresponding loops. Station = axial distance, section scale.
    Continuous strips follow true chord lengths. Flat end faces keep planar UVs.
    A taper is unfolded by its slant height; annular shoulders are mapped radially.
    """
    n=len(outline)
    pts=[]
    faces=[]
    for z,r in sections:
        for x,y in outline:
            p={'Z':(x*r,y*r,z),'Y':(x*r,z,y*r),'X':(z,y*r,x*r)}[axis]
            pts.append(tuple(a+b for a,b in zip(at,p)))
    if not closed:
        for k in (0,len(sections)-1):
            ids=[k*n+i for i in range(n)]
            faces.append((ids,Chart(ends[0 if not k else 1]),[(x*sections[k][1],y*sections[k][1]) for x,y in outline]))
    for k in range(len(sections)-(0 if closed else 1)):
        t=(k+1)%len(sections)
        z0,r0=sections[k]
        z1,r1=sections[t]
        surface=coat[k] if isinstance(coat,list) else coat
        # A split down the back of each cylinder, one island per lathed band.
        strip=Chart(surface) if roundpart else None
        # Develop the conical portions as true annular sectors. The arc angle is measured
        # between the vertices of the polygonal cross section, not on an ideal smooth cone.
        if roundpart and r0!=r1 and z0!=z1:
            half=math.atan2(abs(r0-r1)*math.sin(pi/n),math.hypot(z1-z0,(r0-r1)*math.cos(pi/n)))
            factor=math.sin(pi/n)/math.sin(half)
            def sector(i,r):
                return (r*factor*math.cos(2*i*half),r*factor*math.sin(2*i*half))
        offset=0
        for j in range(n):
            h=(j+1)%n
            ids=[k*n+j,k*n+h,t*n+h,t*n+j]
            if strip and r0==r1:
                u=offset+math.dist(outline[j],outline[h])*r0
                v=abs(z1-z0)
                uv=[(offset,0),(u,0),(u,v),(offset,v)]
                offset=u
            elif strip and z0==z1:
                uv=[(outline[i%n][0]*sections[i//n][1],outline[i%n][1]*sections[i//n][1]) for i in ids]
            elif strip:
                uv=[sector(j,r0),sector(j+1,r0),sector(j+1,r1),sector(j,r1)]
            else:
                uv=project([vec(pts[i]) for i in ids])
            tag=surface.get(j,surface.get('*','metal')) if isinstance(surface,dict) else surface
            faces.append((ids,strip or Chart(tag),uv))
    part(name,pts,faces)

def lathe(name,at,axis,profile,material,ends=('machined','machined'),sides=12,closed=False):
    sweep(name,at,axis,circle(sides,pi/sides),profile,material,ends,closed,True)
def press(name,at,axis,shape,thick,mat,ends=('metal','metal')):
    sweep(name,at,axis,shape,[(-thick/2,1),(thick/2,1)],mat,ends)
def fastener(at,axis='Y'):
    lathe('M12 socket',at,axis,[(-.009,.023),(.009,.023)],'zinc',('bolt','bolt'),6)

src('components.py')
src('controls.py')
src('extensions.py')
src('assembly.py')
src('motion_units.py')
src('mobile.py')
src('vehicles.py')
src('surfaces.py')
src('export.py')
