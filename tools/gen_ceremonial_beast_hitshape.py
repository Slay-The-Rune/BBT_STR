# 生成 Combat/Patterns/DanmakuCeremonialBeastHitShape.cs：仪式兽横冲直撞的碰撞形状。
# 读原版 animations/monsters/ceremonial_beast 的 .skel（Spine 4.2 二进制）、.atlas、.png。
# 网格附件和区域贴图按贴图透明度切开，只留不透明部分；光晕/影子/特效/冲刺目标不算。可选参数：检查图输出路径。
# 依赖 Pillow。用 --help 查看素材目录、C# 输出及可选预览参数。
import argparse
import math
import struct
from pathlib import Path

parser = argparse.ArgumentParser(description="Generate the ceremonial beast hit shape.")
parser.add_argument("--source-dir", type=Path, required=True, help="Directory containing ceremonial_beast.skel, .atlas and .png")
parser.add_argument("--output", type=Path, required=True, help="Generated C# file")
parser.add_argument("--preview", type=Path, help="Optional PNG preview")
args = parser.parse_args()
source = args.source_dir.resolve()
inputs = [source / f"ceremonial_beast.{suffix}" for suffix in ("skel", "atlas", "png")]
for path in inputs:
    if not path.is_file():
        parser.error(f"missing input: {path}")
outputs = [path.resolve() for path in (args.output, args.preview) if path is not None]
if set(inputs) & set(outputs) or len(outputs) != len(set(outputs)):
    parser.error("the input, C# output and preview must be distinct files")

from PIL import Image, ImageDraw

skeleton_path, atlas_path, image_path = inputs
d = skeleton_path.read_bytes()
p=0
def rb():
    global p; v=d[p]; p+=1; return v
def vi():
    global p
    r=0; s=0
    while True:
        b=rb(); r|=(b&0x7f)<<s; s+=7
        if not b&0x80: break
    return r
def rs():
    global p
    n=vi()
    if n==0: return None
    s=d[p:p+n-1].decode('utf8','replace'); p+=n-1; return s
def rf():
    global p; v=struct.unpack('>f',d[p:p+4])[0]; p+=4; return v
def ri():
    global p; v=struct.unpack('>i',d[p:p+4])[0]; p+=4; return v
p=8; ver=rs(); [rf() for _ in range(4)]; rf(); ne=rb()
if ne: rf(); rs(); rs()
strings=[rs() for _ in range(vi())]
def rref():
    i=vi(); return None if i==0 else strings[i-1]
bones=[]
for i in range(vi()):
    name=rs(); par=None if i==0 else vi()
    vals=[rf() for _ in range(8)]; vi(); rb()
    if ne: ri(); rs(); rb()
    bones.append(dict(name=name,parent=par,rot=vals[0],x=vals[1],y=vals[2],sx=vals[3],sy=vals[4]))
slots=[]
for i in range(vi()):
    name=rs(); bi=vi(); ri(); ri(); att=rref(); vi()
    if ne: rb()
    slots.append(dict(name=name,bone=bi,att=att))
print("slots",len(slots),"p",p)
nik=vi(); print("ik",nik)
for i in range(nik):
    nm=rs(); vi(); bs=[vi() for _ in range(vi())]; tg=vi(); fl=rb()
    if fl&32 and fl&64: rf()
    if fl&128: rf()
    print(" ik",nm,[bones[b]['name'] for b in bs],"->",bones[tg]['name'])
ntc=vi(); print("transform",ntc)
for i in range(ntc):
    nm=rs(); vi(); bs=[vi() for _ in range(vi())]; tg=vi(); fl=rb()
    for bit in (8,16,32,64,128):
        if fl&bit: rf()
    fl2=rb()
    for bit in (1,2,4,8,16,32,64):
        if fl2&bit: rf()
    print(" tc",nm,[bones[b]['name'] for b in bs],"->",bones[tg]['name'])
npc=vi(); print("path",npc)
for i in range(npc):
    nm=rs(); vi(); rb(); bs=[vi() for _ in range(vi())]; vi(); fl=rb()
    if fl&128: rf()
    for _ in range(5): rf()
nph=vi(); print("physics",nph)
for i in range(nph):
    nm=rs(); vi(); bi=vi(); fl=rb()
    for bit in (2,4,8,16,32): 
        if fl&bit: rf()
    if fl&64: rf()
    rb(); rf(); rf(); rf()
    if fl&128: rf()
    rf(); rf(); fl2=rb()
    if fl2&128: rf()
    print(" ph",nm,bones[bi]['name'])
print("p before skins",p)
def rverts(weighted):
    vc=vi()
    if not weighted:
        return [(rf(),rf()) for _ in range(vc)], None
    out=[]
    for i in range(vc):
        bc=vi(); inf=[]
        for k in range(bc):
            b=vi(); x=rf(); y=rf(); w=rf(); inf.append((b,x,y,w))
        out.append(inf)
    return None,out
atts=[]
def rattach(slot,aname):
    fl=rb()
    name=rref() if fl&8 else aname
    t=fl&7
    if t==0:
        path=rref() if fl&16 else None
        if fl&32: ri()
        if fl&64: vi();vi();vi();vi()
        rot=rf() if fl&128 else 0.0
        x,y,sx,sy,w,h=[rf() for _ in range(6)]
        atts.append(dict(slot=slot,name=name,path=path,type="region",rot=rot,x=x,y=y,sx=sx,sy=sy,w=w,h=h))
    elif t==1:
        v,wv=rverts(fl&16!=0)
        if ne: ri()
        atts.append(dict(slot=slot,name=name,type="bbox",v=v,wv=wv))
    elif t==2:
        path=rref() if fl&16 else None
        if fl&32: ri()
        if fl&64: vi();vi();vi();vi()
        hull=vi(); v,wv=rverts(fl&128!=0)
        n=len(v) if v else len(wv)
        uvs=[rf() for _ in range(2*n)]
        tris=[vi() for _ in range((2*n-hull-2)*3)]
        if ne:
            [vi() for _ in range(vi())]; rf(); rf()
        atts.append(dict(slot=slot,name=name,path=path,type="mesh",v=v,wv=wv,hull=hull,tris=tris,uvs=uvs))
    elif t==3:
        if fl&16: rref()
        if fl&32: ri()
        if fl&64: vi();vi();vi();vi()
        vi(); rref()
        if ne: rf(); rf()
        atts.append(dict(slot=slot,name=name,type="linked"))
    elif t==4:
        v,wv=rverts(fl&64!=0); n=len(v) if v else len(wv)
        [rf() for _ in range(n//3)]
        if ne: ri()
    elif t==5:
        rf(); rf(); rf()
        if ne: ri()
    elif t==6:
        vi(); rverts(fl&16!=0)
        if ne: ri()
    else: raise Exception("att type %d at %d"%(t,p))
# default skin
sc=vi(); print("default skin slots",sc)
for i in range(sc):
    si=vi()
    for ii in range(vi()):
        an=rref(); rattach(si,an)
# 贴图上的判定格：C 个图集像素一格，格里不透明（alpha>ALPHA）的像素占到 FILL 才算实心。
# 图集 scale 0.32、鹿缩放约 0.39，一格图集像素约 1.2 屏幕像素。
C=2; ALPHA=64; FILL=0.5
regions={}; cur=None
for line in atlas_path.read_text(encoding="utf8").splitlines():
    line=line.rstrip("\n")
    if not line.strip(): continue
    if ":" not in line:
        cur=line.strip(); regions[cur]={}
    elif cur:
        k,v=line.split(":",1); regions[cur][k.strip()]=[s.strip() for s in v.split(",")]
with Image.open(image_path) as source_image:
    img = source_image.convert("RGBA")
PW,PH=img.size
alpha=img.getchannel("A").load()
GW=(PW+C-1)//C; GH=(PH+C-1)//C
solid=[[False]*GW for _ in range(GH)]
for gy in range(GH):
    for gx in range(GW):
        tot=on=0
        for yy in range(gy*C,min(gy*C+C,PH)):
            for xx in range(gx*C,min(gx*C+C,PW)):
                tot+=1; on+=alpha[xx,yy]>ALPHA
        solid[gy][gx]=on>=FILL*tot
EXCL=("glow","shadow","blastwave","death_glow","FreezeFrame","plow","shine_line","slide_puff","eye anim")

def page_xy(reg,ru,rv):
    """区域归一化 UV（rv 朝下，含裁掉的透明边）→ 图集页像素，照 spine-csharp MeshAttachment.UpdateRegion。"""
    bx,by,bw,bh=map(int,reg['bounds'])
    ox,oy,ow,oh=map(int,reg.get('offsets',[0,0,bw,bh]))
    rot=reg.get('rotate',['0'])[0]
    if rot in ('90','true'):
        # 页里占 bh×bw；packedWidth=bh, packedHeight=bw
        return (bx-(oh-oy-bh)+rv*oh, by-(ow-ox-bw)+(1-ru)*ow)
    assert rot in ('0','false'), rot
    return (bx-ox+ru*ow, by-(oh-oy-bh)+rv*oh)

verts=[]   # 源顶点：[(bone,x,y,w)]
src=[]     # 源三角形 (i0,i1,i2)
pages=[]   # 每个源三角形在图集页上的三个点
used={}
def bidx(b):
    if b not in used: used[b]=len(used)
    return used[b]
report=[]
for a in atts:
    s=slots[a['slot']]
    if s['att']!=a['name']: continue
    if any(e in s['name'] or e in a['name'] for e in EXCL): continue
    reg=regions[a['path'] or a['name']]
    b0=len(verts)
    if a['type']=='mesh':
        if a['wv']:
            for inf in a['wv']: verts.append([(bidx(b),x,y,w) for b,x,y,w in inf])
        else:
            for x,y in a['v']: verts.append([(bidx(s['bone']),x,y,1.0)])
        n=len(verts)-b0
        pts=[page_xy(reg,a['uvs'][2*i],a['uvs'][2*i+1]) for i in range(n)]
        t=a['tris']
        for k in range(0,len(t),3):
            src.append((b0+t[k],b0+t[k+1],b0+t[k+2])); pages.append((pts[t[k]],pts[t[k+1]],pts[t[k+2]]))
    elif a['type']=='region':
        hw=a['w']/2*a['sx']; hh=a['h']/2*a['sy']
        cr=math.cos(math.radians(a['rot'])); sr=math.sin(math.radians(a['rot']))
        corners=[(-hw,hh,0,0),(hw,hh,1,0),(hw,-hh,1,1),(-hw,-hh,0,1)]  # 本地 Y 朝上：上边是 rv=0
        pts=[]
        for lx,ly,ru,rv in corners:
            verts.append([(bidx(s['bone']),a['x']+lx*cr-ly*sr,a['y']+lx*sr+ly*cr,1.0)])
            pts.append(page_xy(reg,ru,rv))
        for (i,j,k) in ((0,1,2),(0,2,3)):
            src.append((b0+i,b0+j,b0+k)); pages.append((pts[i],pts[j],pts[k]))
    else:
        continue
    report.append(s['name'])

def clip(poly,axis,val,keep_ge):
    out=[]
    n=len(poly)
    for i in range(n):
        p=poly[i]; q=poly[(i+1)%n]
        pin=(p[axis]>=val) if keep_ge else (p[axis]<=val)
        qin=(q[axis]>=val) if keep_ge else (q[axis]<=val)
        if pin: out.append(p)
        if pin!=qin:
            t=(val-p[axis])/(q[axis]-p[axis])
            out.append(tuple(p[m]+(q[m]-p[m])*t for m in range(len(p))))
    return out

def area(poly):
    s=0
    for i in range(len(poly)):
        x0,y0=poly[i][0],poly[i][1]; x1,y1=poly[(i+1)%len(poly)][0],poly[(i+1)%len(poly)][1]
        s+=x0*y1-x1*y0
    return abs(s)/2

pv=[]; pkey={}; ptris=[]
def pvert(ti,b1,b2):
    k=(ti,round(b1,4),round(b2,4))
    if k not in pkey: pkey[k]=len(pv); pv.append(k)
    return pkey[k]
tot_area=0; kept_area=0
for ti,(P0,P1,P2) in enumerate(pages):
    tri=[(P0[0],P0[1],0.0,0.0),(P1[0],P1[1],1.0,0.0),(P2[0],P2[1],0.0,1.0)]
    A=area(tri)
    if A<1e-6: continue
    tot_area+=A
    ys=[p[1] for p in tri]
    for gy in range(max(0,int(min(ys)//C)),min(GH,int(max(ys)//C)+1)):
        band=clip(clip(tri,1,gy*C,True),1,gy*C+C,False)
        if len(band)<3: continue
        xs=[p[0] for p in band]
        gx=max(0,int(min(xs)//C)); gx1=min(GW-1,int(max(xs)//C))
        while gx<=gx1:
            if not solid[gy][gx]: gx+=1; continue
            g0=gx
            while gx+1<=gx1 and solid[gy][gx+1]: gx+=1
            piece=clip(clip(band,0,g0*C,True),0,gx*C+C,False)
            gx+=1
            if len(piece)<3 or area(piece)<1e-3: continue
            kept_area+=area(piece)
            ids=[pvert(ti,p[2],p[3]) for p in piece]
            for m in range(1,len(ids)-1):
                if len({ids[0],ids[m],ids[m+1]})==3: ptris += [ids[0],ids[m],ids[m+1]]
print("slots",len(report),"src verts",len(verts),"src tris",len(src))
print("pieces verts",len(pv),"tris",len(ptris)//3,"kept area %.1f%%"%(100*kept_area/tot_area))
# 骨骼名
names=[None]*len(used)
for b,i in used.items(): names[i]=bones[b]['name']
# 原姿势下画一张检查图：灰=源网格，红=实心判定
W=[None]*len(bones)
for i,b in enumerate(bones):
    r=math.radians(b['rot']); la=math.cos(r)*b['sx']; lb=math.cos(r+math.pi/2)*b['sy']; lc=math.sin(r)*b['sx']; ld=math.sin(r+math.pi/2)*b['sy']
    if b['parent'] is None: W[i]=(la,lb,lc,ld,b['x'],b['y'])
    else:
        pa,pb,pc,pd,px,py=W[b['parent']]
        W[i]=(pa*la+pb*lc,pa*lb+pb*ld,pc*la+pd*lc,pc*lb+pd*ld,pa*b['x']+pb*b['y']+px,pc*b['x']+pd*b['y']+py)
rev={i:b for b,i in used.items()}
sv=[]
for inf in verts:
    X=Y=0
    for bi,x,y,w in inf:
        a_,b_,c_,d_,wx,wy=W[rev[bi]]; X+=w*(a_*x+b_*y+wx); Y+=w*(c_*x+d_*y+wy)
    sv.append((X,-Y))
def piece_xy(k):
    ti,b1,b2=k; i0,i1,i2=src[ti]; b0=1-b1-b2
    return (b0*sv[i0][0]+b1*sv[i1][0]+b2*sv[i2][0], b0*sv[i0][1]+b1*sv[i1][1]+b2*sv[i2][1])
pp=[piece_xy(k) for k in pv]
xs=[p[0] for p in sv]; ys=[p[1] for p in sv]
S=0.5; ox=-min(xs)+10; oy=-min(ys)+10
im=Image.new("RGB",(int((max(xs)-min(xs))*S)+20,int((max(ys)-min(ys))*S)+20),(255,255,255))
dr=ImageDraw.Draw(im)
for i0,i1,i2 in src:
    dr.polygon([((sv[i][0]+ox)*S,(sv[i][1]+oy)*S) for i in (i0,i1,i2)],outline=(190,190,190))
for k in range(0,len(ptris),3):
    dr.polygon([((pp[i][0]+ox)*S,(pp[i][1]+oy)*S) for i in ptris[k:k+3]],fill=(230,40,90))
if args.preview:
    im.save(args.preview)
    print("preview", args.preview)
# emit C#
starts=[0]; ib=[]; xyw=[]
for inf in verts:
    for bi,x,y,w in inf: ib.append(bi); xyw += [x,y,w]
    starts.append(len(ib))
def fl(v,f="%.2f"):
    s=(f%v).rstrip('0').rstrip('.'); return (s if s not in ("-0","") else "0")+"f"
def chunk(items,per=24):
    return "\n".join("        "+", ".join(items[i:i+per])+"," for i in range(0,len(items),per))
srcflat=[i for t in src for i in t]
cs=[]
cs.append("// <auto-generated>\n// 由 tools/gen_ceremonial_beast_hitshape.py 从原版 ceremonial_beast.skel / .atlas / .png 生成，不要手改。\n// </auto-generated>\n")
cs.append("namespace BBT_STR.Combat.Patterns;\n")
cs.append("/// <summary>\n/// 仪式兽画出来的形状，用作横冲直撞的碰撞。\n/// 源网格：网格附件照原样带骨骼权重和三角形，鹿角等区域贴图是两个三角形的方片；光晕、影子、特效、冲刺目标不算。\n/// 判定块：把每个源三角形按贴图透明度切开，只留不透明的部分（%d×%d 图集像素一格），透明边全去掉。\n/// 每个判定块顶点记成所在源三角形里的重心坐标：蒙皮在三角形内是线性的，蒙完源顶点再插值就是精确位置。\n/// 源顶点坐标是骨骼本地坐标（Spine 单位，Y 朝上），运行时按骨骼当前世界矩阵蒙皮。\n/// </summary>\ninternal static class DanmakuCeremonialBeastHitShape\n{" % (C,C))
cs.append("    internal static readonly string[] Bones =\n    [\n"+chunk(['"%s"'%n for n in names],8)+"\n    ];\n")
cs.append("    /// <summary>第 i 个源顶点的影响在 <see cref=\"InfluenceBone\"/> 里占 [VertexStart[i], VertexStart[i+1])。</summary>\n    internal static readonly int[] VertexStart =\n    [\n"+chunk([str(v) for v in starts],32)+"\n    ];\n")
cs.append("    internal static readonly int[] InfluenceBone =\n    [\n"+chunk([str(v) for v in ib],32)+"\n    ];\n")
cs.append("    /// <summary>每个影响三个数：骨骼本地 x、y、权重。</summary>\n    internal static readonly float[] InfluenceXyw =\n    [\n"+chunk([fl(v) for v in xyw],24)+"\n    ];\n")
cs.append("    /// <summary>源三角形，三个一组，指向源顶点。</summary>\n    internal static readonly int[] SourceTriangles =\n    [\n"+chunk([str(v) for v in srcflat],36)+"\n    ];\n")
cs.append("    /// <summary>判定块顶点所在的源三角形。</summary>\n    internal static readonly int[] PieceSource =\n    [\n"+chunk([str(k[0]) for k in pv],32)+"\n    ];\n")
cs.append("    /// <summary>判定块顶点在源三角形里的重心坐标 (b1, b2)，b0 = 1 - b1 - b2。</summary>\n    internal static readonly float[] PieceBary =\n    [\n"+chunk([fl(v,"%.4f") for k in pv for v in (k[1],k[2])],24)+"\n    ];\n")
cs.append("    /// <summary>判定三角形，三个一组，指向判定块顶点。</summary>\n    internal static readonly int[] Triangles =\n    [\n"+chunk([str(v) for v in ptris],36)+"\n    ];\n}\n")
out="\n".join(cs)
args.output.write_text(out, encoding="utf8", newline="\n")
print("written", args.output, len(out))
