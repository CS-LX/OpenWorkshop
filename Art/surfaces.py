"""One packed, non-overlapping atlas. Paint features in absolute texels, not percentages of a face."""
from math import ceil
from mathutils import geometry
PAD=2
for ch in islands:
    q=np.asarray([uv for _,_,coords in ch.faces for uv in coords])
    ch.lo=q.min(axis=0)
    ch.size=(q.max(axis=0)-ch.lo)*DENSITY
    ch.w,ch.h=[max(1,ceil(v-1e-6))+2*PAD for v in ch.size]
    ch.flip=ch.h>ch.w and ch.kind!='pvc'
    if ch.flip: ch.w,ch.h=ch.h,ch.w
    if ch.kind in ('pvc','mat'):
        assert round(ch.size[0]) in (32,64,136) and not ch.flip
        ch.w+=128 if ch.kind=='pvc' else 136

def layout(side):
    # Sort by short dimension. Fit into the tightest free horizontal span.
    rows=[]
    for ch in sorted(islands,key=lambda i:(-i.h,-i.w)):
        choices=[row for row in rows if row[2]+ch.w<=side and row[1]>=ch.h]
        if choices: row=max(choices,key=lambda row:row[2])
        else:
            top=sum(row[1] for row in rows)
            if top+ch.h>side or ch.w>side: return False
            row=[top,ch.h,0]
            rows.append(row)
        ch.x,ch.y=row[2],row[0]
        row[2]+=ch.w
    return True
SIZE=512
while not layout(SIZE): SIZE*=2
assert SIZE<=2048
def pixel(ch,uv):
    u,v=(np.array(uv)-ch.lo)*DENSITY
    if ch.flip: u,v=v,u
    # Center subpixel strips on a texel; all distances remain physical.
    return ch.x+PAD+u,ch.y+PAD+v

# Select seams from actual UV discontinuities (including the single cut on a cylindrical band).
for ch in islands:
    for obj,idx,uv in ch.faces:
        mesh=obj.data
        for loop,p in zip(mesh.polygons[idx].loop_indices,uv):
            u,v=pixel(ch,p)
            mesh.uv_layers.active.data[loop].uv=(u/SIZE,1-v/SIZE)
for obj in pieces:
    mesh=obj.data
    edge_uv={}
    for poly in mesh.polygons:
        ids=list(poly.loop_indices)
        for i,j in zip(ids,ids[1:]+ids[:1]):
            a,b=mesh.loops[i],mesh.loops[j]
            uv=mesh.uv_layers.active.data
            pair={a.vertex_index:uv[i].uv.copy(),b.vertex_index:uv[j].uv.copy()}
            if a.edge_index in edge_uv:
                mesh.edges[a.edge_index].use_seam=any((val-edge_uv[a.edge_index][k]).length>1e-6 for k,val in pair.items())
            edge_uv[a.edge_index]=pair

# Geometric ambient occlusion is confined to each moving assembly. At a seam use the
# corner normals of the actual fabrication, never a permanent cast shadow from a neighbor.
trees={}
for key,objects in groups.items():
    points=[]; faces=[]
    for obj in objects:
        base=len(points)
        points.extend(v.co[:] for v in obj.data.vertices)
        faces.extend([[base+i for i in p.vertices] for p in obj.data.polygons])
    trees[key]=BVHTree.FromPolygons(points,faces)
def occlusion(obj,poly):
    tree=trees[obj.parent.name]
    n=poly.normal
    tangent=n.orthogonal().normalized()
    side=n.cross(tangent)
    directions=[(n*.59+math.cos(a)*tangent+math.sin(a)*side).normalized() for a in (0,1.26,2.51,3.77,5.03)]
    values=[]
    for i in poly.vertices:
        p=obj.data.vertices[i].co*.925+poly.center*.075+n*.001
        factors=[tree.ray_cast(p,d,.172)[3] for d in directions]
        values.append(1-.27*sum(1-v/.172 for v in factors if v is not None)/len(directions))
    return values

rng=np.random.default_rng(555)
base={'iron':67,'frame':94,'steel':161,'machined':206,'zinc':188,'rubber':28,'dark':42,
      'enamel':208,'cast':154,'metal':177,'groove':54,'satin':193,'bolt':113,
      'rail':193,'sill':166,'apron':155,'grate':101,'direction':202,'hazard':55,
      'edge':189,'rim':77,'key':149,'cover':203,'service':201,'vent':195,'grip':36,
      'knurl':36,'panel':51,'ground':185,'fan':111,'dial':161,'roller':191,
      'pan':87,'arrow':206,'turntable':88,'press':148,'lamp':255,
      'flatmark':68,'toothmark':68,'branch':53,'headmark':197}
base.update(shaftsteel=174,inertia=64,cap=95,flange=178,roller=148,ground=92,knurl=28,rim=56,key=106,witness=84,rail=57,direction=62,pvc=83,mat=45)
base.update(petrol=83,stroke=164,braid=34,wire=117)
base.update(mill=133,graphite=73,putty=193,alloy=173)
atlas=np.zeros((SIZE,SIZE,3),dtype=np.uint8)
guide=np.full_like(atlas,[27,31,34])
used=np.zeros((SIZE,SIZE),dtype=np.uint8)
def trace(a,b):
    steps=ceil(math.dist(a,b))+1
    x,y=np.linspace(a,b,steps).astype(int).T
    guide[y,x]=[211,232,225]
def paint(ch):
    w,h=ch.size
    k=ch.kind
    ys,xs=np.mgrid[:ch.h,:ch.w]
    if ch.flip: xs,ys=ys,xs
    x=np.clip(xs-PAD+.5,.02,max(.02,w-.02))
    y=np.clip(ys-PAD+.5,.02,max(.02,h-.02))
    period=128 if k=='pvc' else 136
    if k in ('pvc','mat'): x=(xs-PAD+.5)%period
    X=x-w/2; Y=y-h/2
    edge=np.minimum(np.minimum(x,w-x),np.minimum(y,h-y))
    a=base[k]+rng.normal(0,1.9,x.shape)
    if k=='grate':
        # Alternating pairs of raised tread lozenges on a zinc perimeter.
        u=(x+y)%12; v=(y-x)%12
        ridge=((abs(u-3)<1.25)&(abs(v-4)<3))|((abs(v-10)<1.25)&(abs(u-8)<3))
        a+=np.where(edge<2,49,np.where(ridge,27,-5))
    if k in ('machined','roller','satin','ground','steel','zinc'):
        a+=np.sin(y*2.5)*1.4+rng.normal(0,1.3,(1,ch.w))
    if k in ('zinc','cast','iron','pan'): a+=rng.normal(0,3,x.shape)
    if k in ('enamel','cover','service','vent','rail','sill','apron','press','ground','fan','direction'):
        a-=np.where(edge<1,23,np.where(edge<2,5,0))
        a+=np.where((y>h-2)&(y<=h-1),11,0)
    if k in ('sill','rail','apron'):
        a-=np.where((x>1)&(x<2),22,0)
        a-=np.where((abs(X)<.8)&(np.mod(y+2,12)<1.7),26,0)
    if k in ('cover','service','vent','fan') and min(w,h)>10:
        e=np.minimum(w/2-abs(X)-4,h/2-abs(Y)-4)
        a-=np.where((e>0)&(e<1.15),29,np.where(e>0,7,0))
        a+=np.where((e>1.15)&(e<2.1),6,0)
        for dx in (3,w-3):
            for dy in (3,h-3):
                a-=np.where((x-dx)**2+(y-dy)**2<1.84,42,0)
        if k=='vent':
            # Slats follow the long axis of the press-braked wall.
            inside=(abs(X)<w*.34)&(abs(Y)<h*.31)
            slat=np.mod(x,4)
            a=np.where(inside,np.where(slat<1,65,np.where(slat<2,106,np.where(slat<3,215,182))),a)
        if k=='fan':
            a=np.where((X*X+Y*Y)<(min(w,h)*.35)**2,np.where((x%4<1)|(y%4<1),101,34),a)
        if k=='service': a-=np.where((abs(X)<w*.17)&(abs(Y+h*.14)<.92),44,0)
    if k in ('direction','turntable','branch','headmark'):
        mid=h*.81 if k=='direction' else h*.5
        if k=='turntable':
            a+=np.where((abs(X)<9)&(abs(Y)<9)&(x%6<3),26,0)
        size={'direction':3.85,'headmark':7.5,'branch':4.5,'turntable':7.5}[k]
        stripe=(abs((y-mid)+abs(X)-size*.5)<size*.32)&(abs(X)<size)
        if k=='direction':
            stripe |= (abs((y-mid+5)+abs(X)-size*.5)<1.26)&(abs(X)<size)
        if k=='headmark': stripe |= ((abs(X)<2)&(y<mid)&(y>mid-7))
        a=np.where(stripe,231 if k in ('direction','branch','turntable') else 39,a)
    if k in ('flatmark','toothmark'):
        shape=abs(Y)<1.12 if k=='flatmark' else abs(Y-(abs(x%6-3)-1.5)*1.2)<1.3
        a=np.where(shape&(abs(X)<w*.405),225,a)
    if k=='ground':
        a+=np.where((abs(X)>w*.42)|(abs(Y)>h*.41),61,0)
        for i in (4,w-4):
            for j in (4,h-4): a-=np.where((x-i)**2+(y-j)**2<1.8,52,0)
    if k in ('key','roller','rim'):
        a-=np.where((abs(x-3)<1.1)&(y>h*.11)&(y<h*.29),49,0)
        a+=np.where((abs(x-5)<1.05)&(y>h*.11)&(y<h*.29),73,0)
    if k=='knurl': a+=np.where(((x+y*.42)%3)<1,7,-4)
    if k=='dial':
        r=np.sqrt(X*X+Y*Y)
        a=np.where((r>7.5)|(r<3),62,a)
        a=np.where((Y>1.5)&(abs(X)<1),38,a)
    if k=='bolt': a-=np.where(X*X+Y*Y<1.65,62,0)
    if k=='pan': a+=np.where(((x+y)%6<1)|((x-y)%6<1),10,-2)
    if k=='lamp': a[:]=255
    if k in ('mill','graphite','putty','alloy'):
        a+=np.where(edge<.75,-13,0)
        if k in ('mill','alloy'): a+=2*np.sin(y*2.35)
    rgb=np.stack([a,a,a],axis=-1)
    if k in ('mill','graphite'): rgb+=np.array([-11,0,5])
    if k=='putty': rgb+=np.array([4,2,-6])
    if k=='alloy': rgb+=np.array([-3,0,2])
    if k in ('rail','direction'):
        rgb[:,:,0]-=5
        rgb[:,:,2]+=4
    if k=='petrol': rgb+=np.array([-38,-4,12])
    if k=='stroke':
        rgb+=np.array([52,-23,-111])
        rgb[edge<.8]=[105,74,44]
    if k in ('wire','braid'):
        rgb+=np.where(((x-y*.7)%4<1.2)|((x+y*.7)%4<1.2),6,-2)[:,:,None]
        rgb+=np.array([-4,1,6])
    if k=='shaftsteel':
        # Cold drawn steel, unpainted. Slight longitudinal grain moves with the facets.
        grain=3*np.cos(2*pi*x/w)+1.5*np.sin(18*pi*x/w)
        rgb+=grain[:,:,None]+np.array([-3,0,3])
    if k=='inertia':
        rgb+=np.array([-12,-3,5])
        rgb[(abs(X)<3)|(abs(X-7)<1)]=[220,187,76]
        rgb[(y<1.4)|(y>h-1.4)]=[105,115,121]
    if k=='cap':
        rgb[:]=[57,83,102]
        rgb[(abs(X)<1.1)&(abs(Y)<2.3)]=[182,199,204]
        rgb[(abs(X)<2.3)&(abs(Y)<1.1)]=[182,199,204]
    if k=='flange':
        for angle in np.linspace(0,2*pi,8,endpoint=False):
            hole=(X-11.4*math.cos(angle))**2+(Y-11.4*math.sin(angle))**2
            rgb[hole<2.5]=[62,68,73]
    if k=='witness':
        # One broad enamel witness line, set back from each turned shoulder.
        rgb[(x>w*.22)&(x<w*.34)]=[226,186,68]
        rgb[(x>w*.34)&(x<w*.38)]=[41,43,42]
    if k=='rim':
        rgb+=np.array([43,-10,-16])
    if k=='branch':
        rgb[~stripe]=[42,79,112]
    if k in ('pvc','mat'):
        # Paint a matte fabric-backed cover. Only the surface that meets the product travels.
        yarn=np.random.default_rng(759).normal(0,2.4,(ch.h,period))
        a=base[k]+yarn[ys,(xs-PAD)%period]+np.where((x.astype(int)+y.astype(int))%2,1,-1)
        a+=np.where((x+y*.24)%(period//2)<1.3,10,0)
        a-=np.where((y<1.6)|(y>h-1.6),14,0)
        rgb=np.stack([a,a,a],axis=-1)
        if k=='pvc': rgb+=np.array([-42,14,-18])
        rgb[((x+y*.24)%(period//2)<2.5)&(y<5)&(y>2)]=[174,177,162]
        if k=='pvc':
            rgb[((x+y*.24)%64<2.6)&(y>h-5)&(y<h-2)]=[176,182,166]
            rgb[((x+y*.24)%128<3)&(y<8)&(y>5)]=[146,158,137]
        return rgb
    if k in ('steel','machined','roller','zinc','satin'): rgb[:,:,2]+=2
    if k in ('hazard','press'):
        area=(x>0) if k=='hazard' else ((x>w-17)&(x<w-2)&(y>1.8)&(y<5.5))
        rgb[area]=[41,40,38]
        rgb[area&((x+y)%6<3)]=[222,196,46]
    if k=='lamp': return rgb
    # Bake local corner AO across connected strips, caps and forged webs. Concave caps use
    # Blender's tessellation. Dilated chart borders keep mip filtering away from other parts.
    ao=np.ones(x.shape)
    for obj,idx,uv in ch.faces:
        poly=obj.data.polygons[idx]
        vals=occlusion(obj,poly)
        if min(vals)>.993: continue
        points=(np.asarray(uv)-ch.lo)*DENSITY
        if len(points)==4:
            tri=[(0,1,2),(0,2,3)]
        else:
            tri=geometry.tessellate_polygon([[Vector((p[0],p[1],0)) for p in points]])
        for i,j,l in tri:
            (ax,ay),(bx,by),(cx,cy)=points[[i,j,l]]
            det=(by-cy)*(ax-cx)+(cx-bx)*(ay-cy)
            if abs(det)<1e-7: continue
            u=((by-cy)*(x-cx)+(cx-bx)*(y-cy))/det
            v=((cy-ay)*(x-cx)+(ax-cx)*(y-cy))/det
            mask=(u>=-.001)&(v>=-.001)&(u+v<=1.001)
            ao[mask]=vals[i]*u[mask]+vals[j]*v[mask]+vals[l]*(1-u[mask]-v[mask])
    return rgb*ao[:,:,None]

for ch in islands:
    y=slice(ch.y,ch.y+ch.h); x=slice(ch.x,ch.x+ch.w)
    assert not np.any(used[y,x])
    used[y,x]=1
    atlas[y,x]=np.clip(paint(ch),0,255).astype('uint8')
    guide[y,x]=[44,59,63]
    for obj,idx,uv in ch.faces:
        poly=[pixel(ch,p) for p in uv]
        for a,b in zip(poly,poly[1:]+poly[:1]): trace(a,b)

def write_png(path,arr):
    def chunk(tag,data):
        return struct.pack('>I',len(data))+tag+data+struct.pack('>I',zlib.crc32(tag+data)&0xffffffff)
    header=struct.pack('>IIBBBBB',arr.shape[1],arr.shape[0],8,2,0,0,0)
    image=b''.join(bytes([0])+row.tobytes() for row in arr)
    path.write_bytes(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',header)+chunk(b'IDAT',zlib.compress(image,9))+chunk(b'IEND',b''))
write_png(OUT/'Metal.png',atlas)
write_png(ART/'UV.png',guide)
