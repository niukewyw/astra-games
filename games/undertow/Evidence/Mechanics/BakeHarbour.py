"""Build UTH1 collision acceleration for active harbour geometry, in metres.
Uses only the project's UTM3 surfaces and no artist application. With --check,
rebuild in memory and verify every byte against the current payload.
"""
from argparse import ArgumentParser
from io import BytesIO
from pathlib import Path
import json
import struct

from AuditJoints import sha256, parts, np, OUT, PAYLOAD

HEADER=struct.Struct('<24sIII')
NODE=struct.Struct('<6fII')
LEAF=12


def geometry(items, clip=False,ship=False):
    """Weld coincident positions across materials, retain triangle winding."""
    blocks=[]
    for spec,key,pose in items:
        _,offset,v,tri=spec[key]
        position=offset if pose is None else np.asarray(pose[:3])
        facing=1 if pose is None else pose[3]
        r=np.array([facing,facing,1],dtype='<f4')
        points=((v*r+position).astype('<f4'))[tri]
        if clip:
            # Keep the first rows of coastal rock and wall. Do not add fake
            # colliders across cranes, air, a partially open gate or water.
            high=points.max(axis=1)
            low=points.min(axis=1)
            keep=(low[:,0]<=484)&(high[:,0]>=-484)&(high[:,2]>=-12)&(low[:,2]<=112)
            keep&=(low[:,1]<=248)&(high[:,1]>=-248)
            points=points[keep]
        if len(points):blocks.append(points)
    faces=np.concatenate(blocks)
    normals=np.cross(faces[:,1]-faces[:,0],faces[:,2]-faces[:,0])
    if ship:
        # Some folded corners have nonzero faces only microns wide. Preserve
        # their actual vertices. Reject only collapsed triangles in the ship.
        f=faces.astype(np.float64)
        normals=np.cross(f[:,1]-f[:,0],f[:,2]-f[:,0])
    faces=faces[np.einsum('ij,ij->i',normals,normals)>(0. if ship else 1e-13)]
    xyz,idx=np.unique(faces.reshape(-1,3),axis=0,return_inverse=True)
    return xyz.astype('<f4'),idx.reshape(-1,3).astype('<u4')


def encoded(label,mesh):
    xyz,tri=mesh
    assert len(xyz)<1000000 and 0<len(tri)<1000000
    bounds=xyz[tri]
    lo=bounds.min(axis=1)
    hi=bounds.max(axis=1)
    centroid=(lo+hi)*.5
    order=np.arange(len(tri),dtype=np.int32)
    nodes=[]
    lookup=[]
    def branch(start,stop,depth):
        here=len(nodes)
        nodes.append(None)
        rows=order[start:stop]
        lower=lo[rows].min(axis=0)
        upper=hi[rows].max(axis=0)
        count=stop-start
        if count>LEAF:
            axis=int(np.argmax(upper-lower))
            mid=(start+stop)//2
            # Stable split even on rows of aligned, identical lamps.
            rows[:]=rows[np.argsort(centroid[rows,axis],kind='stable')]
            branch(start,mid,depth+1)
            index=branch(mid,stop,depth+1)
            count=0
        else:
            index=start
            lookup.append((start,stop,depth))
        nodes[here]=NODE.pack(*lower,*upper,index,count)
        return here
    branch(0,len(order),0)
    assert len(nodes)<400000 and max(d for a,b,d in lookup)<44
    assert np.all(np.sort(order)==np.arange(len(tri)))
    chunk=HEADER.pack(label.encode('ascii'),len(xyz),len(tri),len(nodes))
    chunk+=xyz.tobytes()+tri[order].tobytes()+b''.join(nodes)
    stats=dict(triangles=len(tri),vertices=len(xyz),boxes=len(nodes),leaves=len(lookup),
               depth=max(d for _,_,d in lookup),bytes=len(chunk),
               minimum=lo.min(axis=0).astype(float).round(4).tolist(),
               maximum=hi.max(axis=0).astype(float).round(4).tolist())
    return chunk,stats


def export(region,yard,ferry,fittings,check,output):
    sources={'yard':yard[0]['sha256'],'portscale':fittings[0]['sha256']}
    mesh=yard[1]
    if region==0:
        # Runtime instances are positioned by Quay.cpp. GateP and GateS are
        # merged into one fixed world surface. The dock repeats every 184 m.
        shore=geometry([(mesh,'Dock',(0.,0.,0.,1))])
        gate=geometry([(mesh,'Gate',(-253.,170.*s,0.,s))for s in [-1,1]])
    else:
        prefix='fjord' if region==1 else 'caldera'
        base={}
        for suffix in ['yard','coast']:
            meta,base[suffix]=parts(prefix+suffix)
            sources[prefix+suffix]=meta['sha256']
        work=base['yard']
        shore_names=['Runway','Slip'] if region==1 else ['Powerhouse','Hall','Switchyard']
        shore_names.extend(k for k in work if k.startswith(('QuayPole','BurstGuard','Scarp')))
        rock_names=['Glacier','BlueSeracs','ShearedIce'] if region==1 else ['Palisade','Shoals','Foreshore']
        shore=geometry([(work,name,None)for name in shore_names]+[(base['coast'],name,None)for name in rock_names],True)
        gate=geometry([(work,name,None)for name in ['GateP','GateS']])
    masses=[('Shore',encoded('Shore',shore)),('Gate',encoded('Gate',gate)),('Ferry',ferry)]
    built=BytesIO()
    built.write(struct.pack('<4sI',b'UTH1',len(masses)))
    report={}
    for name,(chunk,data)in masses:
        built.write(chunk)
        report[name]=data
    data=built.getvalue()
    path=output/f'shore{region}.uth'
    if check:
        assert path.read_bytes()==data,path
    elif not path.exists() or path.read_bytes()!=data:
        stage=path.with_suffix('.uth.pending')
        stage.write_bytes(data)
        assert stage.read_bytes()==data
        stage.replace(path)
    print(path.name,sum(r['triangles']for r in report.values()),'triangles',len(data),'bytes')
    return dict(name=path.name,bytes=len(data),sha256=sha256(data).hexdigest(),source=sources,parts=report)


def run():
    parser=ArgumentParser(description=__doc__)
    parser.add_argument('--check',action='store_true')
    parser.add_argument('--region',type=int,choices=range(3))
    parser.add_argument('--inspection',action='store_true',help='Write a standalone rig for the independent passenger fitting audit only')
    parser.add_argument('--stage',type=Path,help='Separate test project, no writes to the production payload')
    args=parser.parse_args()
    root=args.stage if args.stage else None
    output=root/'Content/Payload' if root else PAYLOAD
    if not args.check:output.mkdir(exist_ok=True,parents=True)
    yard=parts('yard')
    # All three components move rigidly with Boat.Frame. The name "Passenger"
    # also includes the rail, line, ladder, drain and lifering meshes.
    fittings=parts('portscale')
    for key in ('Ferry','Saloon'):
        assert np.array_equal(yard[1][key][1],yard[1]['Ferry'][1])
    assert np.array_equal(fittings[1]['Passenger'][1],np.zeros(3))
    layers=[(yard[1],name,(0.,0.,0.,1)) for name in ('Ferry','Saloon')]
    layers.append((fittings[1],'Passenger',None))
    if args.inspection:
        assert not args.check
        audit=(root or PAYLOAD.parent.parent)/'Local/Contact/Passenger.uth'
        audit.parent.mkdir(exist_ok=True, parents=True)
        chunk,summary=encoded('Passenger',geometry(layers[-1:],ship=True))
        assert summary['triangles']==len(fittings[1]['Passenger'][3])
        audit.write_bytes(chunk)
        print(audit,summary['triangles'])
        return
    ferry=encoded('Ferry',geometry(layers,ship=True))
    count=sum(len(mesh[key][3]) for mesh,key,_ in layers)
    print('ship surface',count,'valid',ferry[1]['triangles'])
    assert count==ferry[1]['triangles'],'an unindexed fitting'
    ids=[args.region] if args.region is not None else range(3)
    results=[export(i,yard,ferry,fittings,args.check,output)for i in ids]
    if not args.check and args.region is None:
        ((root or OUT)/'Shore.json').write_text(json.dumps(results,indent=2),encoding='utf-8')

if __name__=='__main__':run()
