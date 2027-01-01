"""Offline UTM3, UTH1 and actuator registration checks. No UE or scene mutation."""
from pathlib import Path
from hashlib import sha256
import json, struct, sys
import numpy as np

ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'Evidence'/'Mechanics'
PAYLOAD=ROOT/'Content'/'Payload'
def text(buf):return buf.split(b'\0')[0].decode('ascii')

def parts(name):
    data=(PAYLOAD/(name+'.utm')).read_bytes()
    mark,n=struct.unpack_from('<4sI',data)
    assert mark==b'UTM3'
    pieces={};k=8
    for _ in range(n):
        ident,parent,x,y,z,nv,ni=struct.unpack_from('<24s24s3fII',data,k);k+=68
        id,p=text(ident),text(parent)
        assert id not in pieces and (not p or p in pieces)
        off=np.array([x,y,z])
        positions=np.ndarray((nv,3),dtype='<f4',buffer=data,offset=k,strides=(48,4)).copy();k+=nv*48
        triangles=np.frombuffer(data,dtype='<u4',count=ni,offset=k).reshape(-1,3).copy();k+=ni*4
        assert np.isfinite(positions).all() and len(triangles) and triangles.max()<nv
        pieces[id]=(p,off,positions,triangles)
    assert k==len(data)
    return dict(name=name,bytes=k,sha256=sha256(data).hexdigest(),parts=n,triangles=sum(len(t[3])for t in pieces.values())),pieces

def frame(no):
    name=f'm0{no+1}'
    report,rig=parts(name)
    def pick(*a):return a[no]
    expected={'Pelvis':('',(0,0,pick(40,32,43))),'Hull':('Pelvis',(0,0,pick(44,35,46))),
        'Head':('Hull',(pick(2,4,2),0,pick(65,51,66)))}
    for sign,key in [(-1,'P'),(1,'S')]:
        arm=(0,sign*pick(15,18,13),pick(60,49,61))
        hand='Talon' if sign<0 else 'Press'
        expected.update({'Hip'+key:('Pelvis',(0,sign*pick(6,7,5),pick(40,32,43))),
           'Leg'+key:('Hip'+key,(4,sign*pick(8.4,11,8),pick(24.6,19.5,25))),
           'Foot'+key:('Leg'+key,(pick(-.6,-1,-1),sign*pick(10.5,13,12),pick(6,5,5))),
           'Cap'+key:('Hull',arm),'Arm'+key:('Hull',arm),
           'Tool'+key:('Arm'+key,(-3,sign*pick(19,22,17),pick(46,34,46))),
           hand:('Tool'+key,(1,sign*pick(21,24,19),pick(38,24,35)))})
        for digit,parent in [('Knuckle',hand),('Curl','Knuckle'+key),('Thumb',hand)]:
            assert rig[digit+key][0]==parent
    elbow=np.asarray(expected['ToolP'][1])
    # A V3 payload remains usable as a historical baseline only. The live
    # armament check requires the new outlet spigot and independent bolt.
    revised='Fairlead' in rig
    report['actuators']='nine-tools' if revised else 'legacy-three'
    if '--fleet' in sys.argv or '--v5' in sys.argv:assert revised,(name,'legacy payload')
    outlet=np.array([4,pick(-8.,-11.,-7.2),pick(-21.,-23.8,-20.2)])
    pivot=outlet+np.array([0.,0.,1.2]) if revised else np.array([4.,-4.,-10.8])
    length=pick(31,35,49) if revised else pick(43,43,49)
    if revised:
        expected['Fairlead']=('ToolP',elbow+pivot+[0,0,pick(8.9,9.42,6.79)])
        prior=pick([.31,-6.84,-4.67],[.59,-9.21,-5.14],[1.04,-5.94,-5.37])
        final=pick([.31,-8.99,-4.67],[.59,-10.86,-5.14],[1.04,-7.84,-5.37])
        extended=float(np.linalg.norm(rig['Winch'][1]-elbow-final))<1e-4
        if '--v5' in sys.argv:assert extended,(name,'old wheel centre')
        expected['Winch']=('ToolP',elbow+(final if extended else prior))
        report['outboardDrum']=extended
        if extended and no==2:
            expected['RailB']=('ToolP',elbow+[4,-1,-25])
            expected['RailC']=('ToolP',elbow+[4,-1,-34])
    for part,x,y,z in [('Bolt',*pivot),('Blade',4,-5,-12),('BladeB',4,-5,-22),('BladeC',4,-5,-32),
                      ('Breech',4,-1,-9),('Rails',4,-1,-18),('Muzzle',4,-1,8-length)]:
        expected[part]=('ToolP',elbow+np.array([x,y,z]))
    errors=[]
    for part,(p,v) in expected.items():
        own,off,_,_=rig[part]
        assert own==p,(part,own,p)
        errors.append(float(np.linalg.norm(v-off)))
    report['maxPinErrorM']=max(errors)
    assert max(errors)<1e-4,(name,[(part,error) for part,error in zip(expected,errors) if error>=1e-4])
    def points(part):return rig[part][2]+rig[part][1]
    report['extrema']={}
    for part in ['FootP','FootS','Bolt','Blade','BladeB','BladeC','Muzzle','KnuckleS','CurlS','Press','ArmP','ToolP','Hull']:
        base=elbow if part in ['Bolt','Blade','BladeB','BladeC','Muzzle'] else rig['Press'][1] if part in ['KnuckleS','CurlS','Press'] else 0.
        p=points(part)-base
        tip=p[p[:,2]<p[:,2].min()+.035]
        report['extrema'][part]=[v.round(4).tolist() for v in [p.min(axis=0),p.max(axis=0),tip.mean(axis=0)]]
    rail=points('Muzzle')-elbow
    blade=points('BladeC')-elbow
    report['muzzleRimPastAxisM']=round(-report['extrema']['Muzzle'][0][2]-length,4)
    chord=np.array([.5877852523,-.809016994,0.])
    normal=np.array([.809016994,.5877852523,0.])
    if revised and no==1:
        local=blade-[5.02,-5.,-40.36]
        body=local@np.stack([chord,normal,[0.,0.,1.]]).T
        extremes=np.stack([body.min(axis=0),body.max(axis=0)])
        report['maulBoundsM']=extremes.round(4).tolist()
        report['maulFaceErrorM']=float(np.abs(np.abs(extremes[:,0])-6.25).max())
        assert report['maulFaceErrorM']<.14,(name,'hammer reach',extremes)
    elif revised and no==2:
        right=np.array([5.02,-5.,-44.])+4.*chord
        tips=right+np.outer([3.8,-3.8],normal)
        deltas=[float(np.linalg.norm(blade-x,axis=1).min()) for x in tips]
        report['crescentTipNearestVertexM']=deltas
        assert max(deltas)<.15,(name,'hook tips',deltas)
    else:
        report['bladeTipErrorM']=float(np.linalg.norm(np.array(report['extrema']['BladeC'][2])-[5.02,-5,pick(-51,-44,-44)]))
        assert report['bladeTipErrorM']<.15,(name,'heavy blade',report['bladeTipErrorM'])
    if revised and no<2:
        # Split each lip into its own aperture before finding its centre.
        # Combining all of them would hide a transposed port assignment.
        tubes=pick([0.,-3.09,3.09],[-2.69,2.69],[0.])
        cloud=rail[rail[:,2]<-length+.19]+[-4.,1.,length]
        labels=np.abs(cloud[:,1,None]-np.array(tubes)).argmin(axis=1)
        ports=[]
        for k,tube in enumerate(tubes):
            edge=cloud[labels==k]
            assert len(edge)>=8,(name,'missing bore',k)
            mid=.5*(edge.min(axis=0)+edge.max(axis=0))
            error=np.linalg.norm(mid[:2]-[0.,tube])
            ports.append({'index':k,'axisErrorM':float(error),'endZ':float(edge[:,2].min())})
            assert error<.15 and abs(edge[:,2].min())<.15,(name,k,error,mid)
        report['ports']=ports
    print(name,report['triangles'], 'pinsM',max(errors),'blade', report['extrema']['BladeC'][2],'rail',report['extrema']['Muzzle'][2],
        'sole',report['extrema']['FootS'][0][2],'press',report['extrema']['CurlS'][:2])
    return report

def creature(name):
    report,rig=parts(name)
    root=rig['Body'][1]
    scale=1.+float(root[2])/18.
    edition='_s01' if root[2]>.005 else ''
    if '--s01' in sys.argv:assert edition=='_s01',(name,'pre-expansion body')
    anchors=ROOT/'Art'/'Abyss'/(name+edition+'.anchors.json')
    doc=json.loads(anchors.read_text())
    data=(PAYLOAD/(name+'.uth')).read_bytes()
    if edition:
        assert abs(scale-doc['variant']['scale'])<1e-6
        assert doc['mesh_sha256']==report['sha256']
        assert doc['hull_sha256']==sha256(data).hexdigest()
        low=min(float(pivot[2]+pts[:,2].min())for _,pivot,pts,_ in rig.values())
        assert abs(low+18.)<1e-4,(name,'foot plane',low)
        report.update(footPlaneM=low)
    report.update(anchors=anchors.name,morphology=scale,rootM=root.tolist())
    magic,n=struct.unpack_from('<4sI',data)
    assert magic==b'UTH1' and n==len(rig)<=64
    errors=[];count=0;k=8;depth=0;seen=set();leaves=0;slack=0.
    for _ in range(n):
        key,nv,nf,nn=struct.unpack_from('<24sIII',data,k);k+=36
        key=text(key);parent,pivot,vertices,faces=rig[key]
        assert key not in seen and parent==doc['joints'][key]['parent']
        seen.add(key)
        errors.append(float(np.linalg.norm(pivot-np.array(doc['joints'][key]['pivot']))))
        assert nv<=1000000 and nf<=1000000 and nn<=400000
        pos=np.frombuffer(data,dtype='<f4',count=nv*3,offset=k).reshape(-1,3);k+=12*nv
        tri=np.frombuffer(data,dtype='<u4',count=nf*3,offset=k).reshape(-1,3);k+=12*nf
        assert np.array_equal(pos,vertices)
        p=vertices[faces];cross=np.cross(p[:,1]-p[:,0],p[:,2]-p[:,0])
        actual=faces[np.einsum('ij,ij->i',cross,cross)>1e-13]
        def ordered(x):
            codes=(x[:,0].astype(np.uint64)<<40)+(x[:,1].astype(np.uint64)<<20)+x[:,2]
            return np.sort(codes)
        assert np.array_equal(ordered(actual),ordered(tri)),key
        # Check every stored box as well as traversal. A structurally valid tree
        # can still miss a collision if even one leaf no longer encloses its mesh.
        node=np.frombuffer(data,dtype=[('lo','<f4',3),('hi','<f4',3),('start','<u4'),('count','<u4')],count=nn,offset=k)
        lo=node['lo'];hi=node['hi'];leaf=node['count']!=0
        assert np.isfinite(lo).all() and np.isfinite(hi).all() and (lo<=hi).all()
        todo=[(0,0)];cursor=0
        for i in range(nn):
            j,d=todo.pop();assert j==i and d<=44
            *bounds,b,c=struct.unpack_from('<6fII',data,k);k+=32
            depth=max(depth,d)
            if c:
                assert b==cursor and c>0 and b+c<=nf
                cursor+=c
            else:
                assert i+1<b<nn
                todo.extend([(b,d+1),(i+1,d+1)])
        assert not todo and cursor==nf
        first=np.flatnonzero(~leaf)
        if len(first):
            for child in (first+1,node['start'][first]):
                slack=max(slack,float((lo[first]-lo[child]).max()),float((hi[child]-hi[first]).max()))
        begin=node['start'][leaf]
        assert np.all(begin<nf) and len(begin)>0
        points=pos[tri]
        mins=np.minimum.reduceat(points.min(axis=1),begin,axis=0)
        maxs=np.maximum.reduceat(points.max(axis=1),begin,axis=0)
        slack=max(slack,float((lo[leaf]-mins).max()),float((maxs-hi[leaf]).max()))
        assert slack<1e-5,(key,slack)
        leaves+=len(begin)
        count+=nf
    assert len(data)==k and max(errors)<1e-4
    report.update(maxPinErrorM=max(errors),depth=depth,leafBoxes=leaves,boundOverrunM=slack,collisionTriangles=count,uthSHA256=sha256(data).hexdigest())
    print(name,n,count,'pinsM',max(errors),'depth',depth,'leaves',leaves,'boxOverrunM',slack)
    return report
if __name__=='__main__':
    tests=[x for x in sys.argv[1:] if x not in ('--fleet','--v5','--s01')] or ['m01','m02','m03','k01','k02','k03']
    results=[frame(int(t[-1])-1)if t[0]=='m' else creature(t) for t in tests]
    dest=OUT/('Pins.json' if len(tests)==6 else 'Portable'+'/pins_'+'_'.join(tests)+'.json')
    dest.parent.mkdir(parents=True,exist_ok=True)
    dest.write_text(json.dumps(results,indent=2))
