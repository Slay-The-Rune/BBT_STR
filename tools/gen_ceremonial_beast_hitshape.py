# 生成 Combat/Patterns/DanmakuCeremonialBeastHitShape.cs：仪式兽横冲直撞的碰撞形状。
# 读原版 animations/monsters/ceremonial_beast 的 .skel（Spine 4.2 二进制）、.atlas、.png。
# 网格附件导出骨骼权重和三角形；鹿角两张区域贴图按不透明像素切成横条矩形。光晕/影子/特效/冲刺目标不算。
# 路径是本机 D:\modding\workspace 布局，换机器改 base 和输出路径。依赖 Pillow。
import struct,json,os
d=open(r"D:\modding\workspace\somethingmaybeuseful\sts2\animations\monsters\ceremonial_beast\ceremonial_beast.skel","rb").read()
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
        atts.append(dict(slot=slot,name=name,type="region",rot=rot,x=x,y=y,sx=sx,sy=sy,w=w,h=h))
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
        [rf() for _ in range(2*n)]
        tris=[vi() for _ in range((2*n-hull-2)*3)]
        if ne:
            [vi() for _ in range(vi())]; rf(); rf()
        atts.append(dict(slot=slot,name=name,type="mesh",v=v,wv=wv,hull=hull,tris=tris))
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
import math
from PIL import Image
base=r"D:\modding\workspace\somethingmaybeuseful\sts2\animations\monsters\ceremonial_beast"
# atlas
regions={}; cur=None
for line in open(base+r"\ceremonial_beast.atlas",encoding="utf8"):
    line=line.rstrip("\n")
    if not line.strip(): continue
    if ":" not in line:
        cur=line.strip(); regions[cur]={}
    elif cur:
        k,v=line.split(":",1); regions[cur][k.strip()]=[s.strip() for s in v.split(",")]
img=Image.open(base+r"\ceremonial_beast.png").convert("RGBA")
EXCL=("glow","shadow","blastwave","death_glow","FreezeFrame","plow","shine_line","slide_puff","eye anim")
verts=[]  # list of influences [(bone,x,y,w)]
tris=[]
used={}
def bidx(b):
    if b not in used: used[b]=len(used)
    return used[b]
report=[]
for a in atts:
    s=slots[a['slot']]
    if s['att']!=a['name']: continue
    if any(e in s['name'] or e in a['name'] for e in EXCL): continue
    if a['type']=='mesh':
        b0=len(verts)
        if a['wv']:
            for inf in a['wv']: verts.append([(bidx(b),x,y,w) for b,x,y,w in inf])
        else:
            for x,y in a['v']: verts.append([(bidx(s['bone']),x,y,1.0)])
        n=len(verts)-b0
        assert max(a['tris'])<n, (s['name'],max(a['tris']),n)
        tris += [b0+t for t in a['tris']]
        report.append((s['name'],'mesh',n,len(a['tris'])//3))
    elif a['type']=='region':
        r=regions[a['name']]
        bx,by,bw,bh=map(int,r['bounds'])
        ox,oy,ow,oh=map(int,r.get('offsets',[0,0,bw,bh]))
        assert 'rotate' not in r
        rsx=a['w']/ow*a['sx']; rsy=a['h']/oh*a['sy']
        lx0=-a['w']/2*a['sx']+ox*rsx; ly0=-a['h']/2*a['sy']+oy*rsy
        cr=math.cos(math.radians(a['rot'])); sr=math.sin(math.radians(a['rot']))
        def loc(px,py):
            lx=lx0+px*rsx; ly=ly0+(bh-py)*rsy
            return (a['x']+lx*cr-ly*sr, a['y']+lx*sr+ly*cr)
        C=6; crop=img.crop((bx,by,bx+bw,by+bh)); al=crop.getchannel("A").load()
        rows=0; nq=0
        for cy in range(0,bh,C):
            run=None
            cols=list(range(0,bw,C))
            filled=[]
            for cx in cols:
                tot=0; on=0
                for yy in range(cy,min(cy+C,bh)):
                    for xx in range(cx,min(cx+C,bw)):
                        tot+=1; on+= al[xx,yy]>64
                filled.append(on/tot>=0.3)
            i=0
            while i<len(cols):
                if not filled[i]: i+=1; continue
                j=i
                while j+1<len(cols) and filled[j+1]: j+=1
                x0=cols[i]; x1=min(cols[j]+C,bw); y0=cy; y1=min(cy+C,bh)
                b0=len(verts); bi=bidx(s['bone'])
                for (px,py) in ((x0,y0),(x1,y0),(x1,y1),(x0,y1)):
                    X,Y=loc(px,py); verts.append([(bi,X,Y,1.0)])
                tris += [b0,b0+1,b0+2,b0,b0+2,b0+3]; nq+=1
                i=j+1
        report.append((s['name'],'region',nq*4,nq*2))
for r_ in report: print(r_)
names=[None]*len(used)
for b,i in used.items(): names[i]=bones[b]['name']
print("bones used",len(names),"verts",len(verts),"tris",len(tris)//3)
# setup world for sanity
W=[None]*len(bones)
for i,b in enumerate(bones):
    r=math.radians(b['rot']); la=math.cos(r)*b['sx']; lb=math.cos(r+math.pi/2)*b['sy']; lc=math.sin(r)*b['sx']; ld=math.sin(r+math.pi/2)*b['sy']
    if b['parent'] is None: W[i]=(la,lb,lc,ld,b['x'],b['y'])
    else:
        pa,pb,pc,pd,px,py=W[b['parent']]
        W[i]=(pa*la+pb*lc,pa*lb+pb*ld,pc*la+pd*lc,pc*lb+pd*ld,pa*b['x']+pb*b['y']+px,pc*b['x']+pd*b['y']+py)
rev={i:b for b,i in used.items()}
xs=[];ys=[]
for inf in verts:
    X=Y=0
    for bi,x,y,w in inf:
        a_,b_,c_,d_,wx,wy=W[rev[bi]]; X+=w*(a_*x+b_*y+wx); Y+=w*(c_*x+d_*y+wy)
    xs.append(X); ys.append(Y)
print("setup aabb x",round(min(xs)),round(max(xs)),"y",round(min(ys)),round(max(ys)))
for nm in ("head","face","eye","antler_twist","neck","cog","arm_hoof_f","leg_hoof_b","root_adjust"):
    i=[k for k,b in enumerate(bones) if b['name']==nm][0]; print(nm,[round(v) for v in W[i][4:]])
# emit C#
starts=[0]; ib=[]; xyw=[]
for inf in verts:
    for bi,x,y,w in inf: ib.append(bi); xyw += [x,y,w]
    starts.append(len(ib))
def fl(v): 
    s=("%.2f"%v).rstrip('0').rstrip('.'); return (s if s not in ("-0","") else "0")+"f"
def chunk(items,per=24):
    return "\n".join("        "+", ".join(items[i:i+per])+"," for i in range(0,len(items),per))
cs=[]
cs.append("// <auto-generated>\n// 由 tools/gen_ceremonial_beast_hitshape.py 从原版 ceremonial_beast.skel / .atlas / .png 生成，不要手改。\n// </auto-generated>\n")
cs.append("namespace BBT_STR.Combat.Patterns;\n")
cs.append("/// <summary>\n/// 仪式兽画出来的形状，用作横冲直撞的碰撞。\n/// 网格附件照原样带骨骼权重和三角形；鹿角两张贴图按不透明像素切成横条小矩形。光晕、影子、特效、冲刺目标不算。\n/// 坐标是骨骼本地坐标（Spine 单位，Y 朝上），运行时按骨骼当前世界矩阵蒙皮。\n/// </summary>\ninternal static class DanmakuCeremonialBeastHitShape\n{")
cs.append("    internal static readonly string[] Bones =\n    [\n"+chunk(['"%s"'%n for n in names],8)+"\n    ];\n")
cs.append("    /// <summary>第 i 个顶点的影响在 <see cref=\"InfluenceBone\"/> 里占 [VertexStart[i], VertexStart[i+1])。</summary>\n    internal static readonly int[] VertexStart =\n    [\n"+chunk([str(v) for v in starts],32)+"\n    ];\n")
cs.append("    internal static readonly int[] InfluenceBone =\n    [\n"+chunk([str(v) for v in ib],32)+"\n    ];\n")
cs.append("    /// <summary>每个影响三个数：骨骼本地 x、y、权重。</summary>\n    internal static readonly float[] InfluenceXyw =\n    [\n"+chunk([fl(v) for v in xyw],24)+"\n    ];\n")
cs.append("    internal static readonly int[] Triangles =\n    [\n"+chunk([str(v) for v in tris],36)+"\n    ];\n}\n")
out="\n".join(cs)
open(r"D:\modding\workspace\BBT_STR\Combat\Patterns\DanmakuCeremonialBeastHitShape.cs","w",encoding="utf8",newline="\n").write(out)
print("written", len(out))