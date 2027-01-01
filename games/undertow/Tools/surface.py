"""Build the small set of production master materials, headless or inside Editor."""
from pathlib import Path
import unreal as ue
assets=ue.AssetToolsHelpers.get_asset_tools()
lib=ue.EditorAssetLibrary
mel=ue.MaterialEditingLibrary
root=Path(ue.Paths.convert_relative_path_to_full(ue.Paths.project_dir()))
dest='/Game/Surface'
src=root/'Tools/Shaders'
print('UTPROBE surface',src)
def import_detail(stem):
    name=dest+'/'+stem
    if not lib.does_asset_exist(name):
        job=ue.AssetImportTask()
        for attr,val in [('automated',True),('destination_path',dest),('filename',str(root/'Design'/(stem+'.png'))),('replace_existing',False),('save',True)]:
            job.set_editor_property(attr,val)
        assets.import_asset_tasks([job])
        print('UTPROBE texture',stem,job.get_editor_property('imported_object_paths'))
    t=lib.load_asset(name)
    if not t:raise RuntimeError('Could not import '+stem)
    t.set_editor_property('srgb',True)
    if stem!='clouds':
        t.set_editor_property('power_of_two_mode',ue.TexturePowerOfTwoSetting.STRETCH_TO_POWER_OF_TWO)
    t.set_editor_property('never_stream',True)
    lib.save_loaded_asset(t,False)
    return t
sky=import_detail('clouds')
stone=import_detail('schist')
firn=import_detail('firn')
foam=import_detail('froth')
def material(name,unlit=False,two=False,alpha=None):
    global mat,memo,row
    memo={};row=0
    mat=lib.load_asset(dest+'/'+name) if lib.does_asset_exist(dest+'/'+name) else assets.create_asset(name,dest,ue.Material,ue.MaterialFactoryNew())
    mel.delete_all_material_expressions(mat)
    mat.set_editor_property('two_sided',two)
    mat.set_editor_property('shading_model',ue.MaterialShadingModel.MSM_UNLIT if unlit else ue.MaterialShadingModel.MSM_DEFAULT_LIT)
    if alpha:mat.set_editor_property('blend_mode',getattr(ue.BlendMode,'BLEND_'+alpha))
    return mat
def node(t,**kwargs):
    n=mel.create_material_expression(mat,getattr(ue,'MaterialExpression'+t),-1160,(len(memo)-2)*192)
    for k,v in kwargs.items():n.set_editor_property(k,v)
    return n
def input_node(name):
    if name not in memo:
        if name.startswith('Coord'):s=node('TextureCoordinate',coordinate_index=int(name[-1]))
        elif name=='AbsoluteP':s=node('WorldPosition')
        elif name=='Eye':s=node('CameraVectorWS')
        elif name=='Nrm':s=node('PixelNormalWS')
        elif name=='Tex':s=node('TextureObject',texture=sky)
        elif name=='Schist':s=node('TextureObject',texture=stone)
        elif name=='Firn':s=node('TextureObject',texture=firn)
        elif name=='Froth':s=node('TextureObject',texture=foam)
        elif name=='Geometric':s=node('VertexNormalWS')
        elif name=='ViewPlane':s=node('ScreenPosition')
        elif name in ('SeaMirror','Basin'):s=node('TextureObjectParameter',parameter_name=name,texture=sky)
        elif name=='DepthM':s=node('PixelDepth')
        elif name=='Tint':s=node('VertexColor')
        elif name=='Occl':return (input_node('Tint')[0],'A')
        elif name.endswith('A'):return (input_node(name[:-1])[0],'A')
        else:
            s=node('VectorParameter',parameter_name=name,default_value=ue.LinearColor(0,0,0,0))
        memo[name]=s
    return memo[name],''
def wire(prop,num,source,ports,connect=True):
    global row
    x=mel.create_material_expression(mat,ue.MaterialExpressionCustom,-530,row*340-270)
    row+=1
    x.set_editor_property('description','Pelagic / '+prop)
    x.set_editor_property('output_type',getattr(ue.CustomMaterialOutputType,'CMOT_FLOAT'+str(num)))
    x.set_editor_property('code',source)
    nodes=[]
    for port in ports.split():
        c=ue.CustomInput();c.set_editor_property('input_name',port);nodes.append(c)
    x.set_editor_property('inputs',nodes)
    for port in ports.split():
        q,out=input_node(port)
        if not mel.connect_material_expressions(q,out,x,port):
            raise RuntimeError('Expression failed '+port+' -> '+prop)
    if not connect:return x
    if not mel.connect_material_property(x,'',getattr(ue.MaterialProperty,'MP_'+prop)):
        raise RuntimeError('Property failed '+prop)
def finish():
    mel.layout_material_expressions(mat)
    if '-nullrhi' not in ue.SystemLibrary.get_command_line().lower():
        mel.recompile_material(mat)
    lib.save_loaded_asset(mat,False)
    print('UTPROBE saved',mat.get_name())
def shader(name):return (src/(name+'.hlsl')).read_text(encoding='utf-8')+'\n'
noise=shader('noise')
def spectrum(skin=False):
    # Emitted once for the WPO and once for the physical slope/crest signal.
    raw=(root/'Source/Undertow/SeaSpectrum.inl').read_text(encoding='utf-8')
    waves=[[float(x.rstrip('f')) for x in line.strip().strip(',{}').split(',')]
           for line in raw.splitlines() if line.startswith('{')]
    assert len(waves)==12
    import math
    blocks=[]
    for i in range(0,len(waves),4):
        src=waves[i:i+4]
        def v(vals):return 'float4('+','.join('%.8f'%x for x in vals)+')'
        kx,ky,amp,phase,omega,sec=map(v,zip(*src))
        k=v([math.hypot(w[0],w[1]) for w in src])
        ages=[]
        if skin:
            # Jacobian of the horizontal displacement at four instants. For
            # sinusoidal components the recent past can be reconstructed from
            # the current sine and cosine without a second screen history.
            inv=v([1/math.hypot(w[0],w[1]) for w in src])
            for j,delay in enumerate((0.,.27,.84,1.72)):
                sn=v([math.sin(w[4]*delay) for w in src])
                co=v([math.cos(w[4]*delay) for w in src])
                sw='xyzw'[j]
                ages.append(f'''{{
                float4 old=s*{co}-c*{sn};
                float4 scale=h*old*{inv};
                squeezeX.{sw}+=dot(scale,ax*ax);
                squeezeY.{sw}+=dot(scale,ay*ay);
                squeezeZ.{sw}+=dot(scale,ax*ay);
                historyH.{sw}+=dot(h,old+small*(2.*old*old-1.));
                }}''')
        timeline=''.join(ages)
        blocks.append(f'''{{
            const float4 ax={kx};
            const float4 ay={ky};
            const float4 phase={phase};
            const float4 w={omega};
            const float4 small={sec};
            float4 h={amp}*Tide.z;
            float4 angle=sea.x*ax+sea.y*ay+(tm*w+phase);
            float4 s=sin(angle), c=cos(angle);
            elev+=dot(h,s+small*(2.*s*s-1.));
            float4 slope=h*c*(1.+4.*small*s);
            deriv+=float2(dot(slope,ax),dot(slope,ay));
            convergence+=dot(h*s,{k});
            orbital+=dot(slope,w);
            {timeline}
        }}''')
    return shader('surf').replace('//TIDE_SPECTRUM','\n'.join(blocks))

material('M_Alloy')
film=shader('wetline').replace('//WATER_ELEVATION',spectrum()+'\n float humidity=humid.a;')
memo['DampFilm']=wire('waterline',3,noise+film,'AbsoluteP Coord2 Coord3 Tide Wash Basin BasinUV BasinUVA',False)
memo['Strata']=wire('Bedrock',4,noise+shader('schist'),'Coord0 Coord1 Coord2 Coord3 Sector Geometric Schist Firn',False)
memo['Wear']=wire('Metal finishing',3,noise+shader('alloywear'),'Occl Coord0 Coord1 Coord2 Coord3 TideA Shipyard',False)
wire('BASE_COLOR',3,noise+shader('paint'),'Tint Occl Coord0 Coord1 Coord2 Coord3 TideA Shipyard DampFilm Sector Strata Wear')
wire('ROUGHNESS',1,noise+shader('grain'),'Coord0 Coord1 Coord2 Coord3 TideA Shipyard Tide DampFilm Wear')
wire('METALLIC',1,'return lerp(Coord0.x,0.14,TideA);','Coord0 TideA')
wire('SPECULAR',1,'return Coord1.y > 30.5 ? 0. : .49;','Coord1')
wire('AMBIENT_OCCLUSION',1,'return saturate(0.22+0.91*Occl);','Occl')
wire('EMISSIVE_COLOR',3,noise+shader('sheen'),'Tint Occl Coord0 Coord1 Coord2 Coord3 Nrm Eye Tide TideA Impact Sector Shipyard DampFilm Strata Wear')
wire('NORMAL',3,noise+shader('normal'),'Coord0 Coord1 Coord2 Coord3 TideA Shipyard Tide Strata Wear')
finish()
material('M_Berth')
memo['Stand']=wire('Footing',4,noise+shader('berth'),'Eye Coord2 Seat0 Seat1 Seat2 Seat3 Seat4 Seat5 Seat6 Seat7',False)
wire('BASE_COLOR',3,'return float3(.049,.048,.046)*Stand.w;','Stand')
wire('ROUGHNESS',1,'return .79;','')
wire('SPECULAR',1,'return .072*Stand.w;','Stand')
wire('EMISSIVE_COLOR',3,'return Stand.xyz;','Stand')
finish()
material('M_Sky',True,True)
wire('EMISSIVE_COLOR',3,noise+shader('sky'),'Tex Eye Tide Sector')
finish()

def ocean(volume):
    name='M_Tide' if volume else 'M_Water'
    material(name,not volume,False)
    if volume:
        mat.set_editor_property('shading_model',ue.MaterialShadingModel.MSM_SINGLE_LAYER_WATER)
        mat.set_editor_property('tangent_space_normal',False)
    sea=spectrum()
    wake='Coord0 Tide Basin BasinUV BasinUVA'
    wire('WORLD_POSITION_OFFSET',3,sea+'\nreturn float3(0,0,100.*elev);',wake)
    if volume:
        memo['FloorDepth']=node('SceneDepthWithoutWater')
        memo['Bottom']=wire('Water depth',1,'return max(0.,(FloorDepth.r-DepthM)*.01);','FloorDepth DepthM',False)
    else:
        memo['Bottom']=node('Constant',r=25.)
    memo['Skin']=wire('Tide skin',4,noise+spectrum(True)+shader('whitewater'),wake+' Bottom Froth',False)
    light=shader('water').replace('#ifdef UT_VOLUME','#if '+str(int(volume)))
    wire('EMISSIVE_COLOR',3,light,'Skin Tex Eye DepthM Tide Sector ViewPlane SeaMirror Refraction Coord0')
    if volume:
        wire('BASE_COLOR',3,'return lerp(float3(.007,.015,.017),float3(.533,.61,.636),Skin.w);','Skin')
        wire('ROUGHNESS',1,'return .153+.086*saturate(DepthM*.000012)+.474*Skin.w;','Skin DepthM')
        wire('SPECULAR',1,'return lerp(.214,.148,Skin.w);','Skin')
        wire('NORMAL',3,'return normalize(float3(-Skin.xy*(1.-Skin.w*.34),1.));','Skin')
        wire('OPACITY',1,'return .064+.86*Skin.w;','Skin')
        output=node('SingleLayerWaterMaterialOutput')
        for k,size,code in [
            ('ScatteringCoefficients',3,'return lerp(lerp(float3(.00019,.00064,.00093),float3(.000447,.00146,.00207),Sector.x),float3(.00048,.000856,.00089),Sector.y);'),
            ('AbsorptionCoefficients',3,'return lerp(lerp(float3(.00912,.00422,.00304),float3(.00579,.00268,.00188),Sector.x),float3(.00764,.00463,.0048),Sector.y);'),
            ('PhaseG',1,'return .52;'),
            ('ColorScaleBehindWater',3,'return float3(.91,.974,1.);')]:
            ref=wire(k,size,code,'Sector',False)
            if not mel.connect_material_expressions(ref,'',output,k):raise RuntimeError("SINGLE LAYER "+k)
    finish()
ocean(False)
ocean(True)

material('M_Sparks',True,True,'ADDITIVE')
memo['SoftIntersection']=node('DepthFade',fade_distance_default=31.)
wire('EMISSIVE_COLOR',3,'return (Tint*Tint)*(1.2+Coord1.x);','Tint Coord1')
wire('OPACITY',1,shader('embers'),'Coord0 Coord1 Occl SoftIntersection')
finish()
material('M_Spray',True,True,'TRANSLUCENT')
memo['SoftIntersection']=node('DepthFade',fade_distance_default=48.)
wire('EMISSIVE_COLOR',3,shader('spraylight'),'Tint Coord0 Coord1 Coord2 Eye Tide')
wire('OPACITY',1,noise+shader('spray'),'Coord0 Coord1 Coord2 Occl SoftIntersection')
finish()
material('M_Porthole',True,False,'TRANSLUCENT')
wire('EMISSIVE_COLOR',3,'float3 r=reflect(-Eye,Nrm); float h=smoothstep(-.2,.47,r.z); return lerp(float3(.004,.011,.024),float3(.012,.033,.066),h);','Eye Nrm')
wire('OPACITY',1,'return .72+.22*pow(1.-saturate(dot(Eye,Nrm)),4.);','Eye Nrm')
finish()
material('M_Glass',True,True,'TRANSLUCENT')
wire('EMISSIVE_COLOR',3,'return Tint*Tint*(1.4+Tide.y);','Tint Tide')
wire('OPACITY',1,noise+shader('drops'),'Coord0 Tide Sector')
finish()
