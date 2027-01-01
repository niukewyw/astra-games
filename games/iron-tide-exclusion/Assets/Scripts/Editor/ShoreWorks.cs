using System;
using UnityEditor;
using UnityEngine;

internal static class ShoreWorks
{
    public static void Register(Action<string,string,int,bool,float,float> convert)
    {
        StationArtImporter.Standard("FND_Arc",new Color(.18f,.47f,.53f),.18f,.62f,new Color(.075f,1.276f,1.39f));
        StationArtImporter.Standard("FND_Sodium",new Color(.718f,.241f,.046f),.16f,.56f,new Color(1.72f,.414f,.062f));
        StationArtImporter.Standard("FND_Trauma",new Color(.512f,.127f,.233f),.09f,.52f,new Color(1.32f,.057f,.483f));
        StationArtImporter.Standard("FND_Window",new Color(.073f,.115f,.148f),.62f,.863f,new Color(.011f,.027f,.035f));
        var wrap=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Art/Station/Shaders/ThermalWrap.shader");
        if(!wrap || ShaderUtil.ShaderHasError(wrap))throw new InvalidOperationException("Missing textile finish");
        void Cloth(string name,Color tint,float gloss,float webbing)
        {
            var material=StationArtImporter.Standard("FND_"+name,tint,.013f,gloss);
            material.shader=wrap;
            const string paint="Assets/Art/Foundry/Surfaces/FND_Ember";
            material.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(paint+"_BaseColor.png");
            material.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(paint+"_Normal.png"));
            material.SetTexture("_MetallicGlossMap",AssetDatabase.LoadAssetAtPath<Texture2D>(paint+"_MetallicGloss.png"));
            material.SetFloat("_Warp",webbing);
            EditorUtility.SetDirty(material);
        }
        Cloth("Tarpaulin",new Color(.599f,.262f,.134f),.389f,0f);
        Cloth("Webbing",new Color(.148f,.173f,.209f),.213f,1f);
        F17Textile.Install();
        // The suit shares the stock surface maps with the factory. Its paint
        // is warmer, with finer metal chips on the rolled edges of the shells.
        void Laminate(string id,string substrate,Color tint,float expose)
        {
            var finish=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Art/Foundry/FoundryFinish.shader");
            if(!finish || ShaderUtil.ShaderHasError(finish))throw new InvalidOperationException("Missing suit finish");
            var mat=StationArtImporter.Standard("FND_"+id,tint,.115f,.465f);
            mat.shader=finish;
            string path="Assets/Art/Foundry/Surfaces/FND_"+substrate;
            StationArtImporter.AssignMaps(mat,path+"_BaseColor.png",path+"_MetallicGloss.png",path+"_Normal.png");
            mat.SetFloat("_Reveal",expose);
            mat.SetFloat("_Cavity",.57f);
            mat.SetFloat("_BumpScale",.66f);
            mat.mainTextureScale=new Vector2(1.76f,1.76f);
            EditorUtility.SetDirty(mat);
        }
        Laminate("F17Shell","Ash",new Color(1.117f,1.052f,1.064f),.677f);
        Laminate("F17Oxide","Ochre",new Color(.978f,.731f,1.04f),.926f);
        F17Visor.Install();
        var meter=StationArtImporter.Standard("FND_SurgePanel",Color.white,0,.51f);
        var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Art/Station/Shaders/SurgePanel.shader");
        if(!shader || ShaderUtil.ShaderHasError(shader))throw new InvalidOperationException("Surge panel unavailable");
        if(meter.shader!=shader){meter.shader=shader;EditorUtility.SetDirty(meter);}
        void Build(string name,int triangles,float low,float high)
        {
            string id="FoundryShore"+name;
            convert("Assets/Art/Foundry/"+id+".fbx",id,triangles,false,low,high);
        }
        Build("Operator",58000,1.75f,1.80f);
        Build("Threshold",7300,.079f,.081f);
        Build("Platform",19500,.898f,.902f);
        Build("Step",6100,1.135f,1.174f);
        Build("Ramp",6100,1.135f,1.174f);
        Build("Incline",15900,2.32f,2.38f);
        Build("Gangway",5200,.48f,.54f);
        Build("ConsoleBase",36800,2.096f,2.104f);
        Build("Triage",18400,5.1f,5.55f);
        Build("Tarp",32500,1.993f,2.012f);
        Build("Compressor",26000,1.993f,2.012f);
        Build("Reel",41900,1.993f,2.012f);
        Build("Shield",20300,1.993f,2.012f);
        Build("OreLine",43100,35.5f,37.1f);
        Build("Tender",10000,3.25f,3.36f);
        Build("Head",33000,27.2f,28.2f);
        Build("Pier",19100,34f,36f);
        Build("Ward",28700,34f,36f);
        Build("Exchange",16000,27f,31f);
        Build("Vessels",42800,9.22f,9.53f);
        Build("Valve",19500,2.32f,2.37f);
    }
}
